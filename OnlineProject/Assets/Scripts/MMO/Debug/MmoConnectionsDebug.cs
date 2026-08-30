using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;
using MMO.Unity.Connections.Gateway;
using MMO.Unity.Connections.InstanceManager;
using MMO.Unity.Connections.Master;
using MMO.Unity.Core.Protocol;
using UnityEngine;

namespace MMO.Unity.Debugging
{
    public sealed class MmoConnectionsDebug : MonoBehaviour
    {
        [Header("Services")]
        [SerializeField] private string masterHost = "127.0.0.1";
        [SerializeField] private int masterPort = 7000;
        [SerializeField] private string gatewayHost = "127.0.0.1";
        [SerializeField] private int gatewayPort = 8000;
        [SerializeField] private string instanceManagerHost = "127.0.0.1";
        [SerializeField] private int instanceManagerPort = 9000;

        [Header("World")]
        [SerializeField] private string worldId = "world-unity-test";
        [SerializeField] private string worldAdvertisedHost = "127.0.0.1";
        [SerializeField] private int worldMirrorPort = 7777;
        [SerializeField] private int worldMaxPlayers = 1000;

        [Header("Dynamic instance")]
        [SerializeField] private string dynamicInstanceId = "dungeon-unity-test";
        [SerializeField] private InstanceType dynamicInstanceType = InstanceType.Dungeon;
        [SerializeField] private string dynamicAdvertisedHost = "127.0.0.1";
        [SerializeField] private int dynamicMirrorPort = 7778;
        [SerializeField] private int dynamicMaxPlayers = 5;

        private readonly ConcurrentQueue<string> pendingLogs = new ConcurrentQueue<string>();
        private readonly ConcurrentQueue<LoginResultMessage> pendingLoginResults =
            new ConcurrentQueue<LoginResultMessage>();
        private CancellationTokenSource shutdown;
        private GatewayConnection gateway;
        private WorldMasterConnection world;
        private DynamicInstanceConnection dynamicInstance;
        private string activeConnection = "None";
        private string username = "admin";
        private string password = "admin";
        private string loginStatus = "Not authenticated";
        private bool loginPending;

        private void Start()
        {
            shutdown = new CancellationTokenSource();
        }

        private void OnGUI()
        {
            GUILayout.BeginArea(new Rect(16, 16, 300, 350), GUI.skin.box);
            GUILayout.Label("MMO Connection Debug");
            GUILayout.Label($"Active: {activeConnection}");

            GUI.enabled = activeConnection == "None";
            if (GUILayout.Button("Connect as Client")) ConnectClient();
            if (GUILayout.Button("Connect as World")) ConnectWorld();
            if (GUILayout.Button("Connect as Instance")) ConnectInstance();

            GUI.enabled = activeConnection != "None";
            if (GUILayout.Button("Disconnect")) DisconnectCurrent();
            GUI.enabled = true;

            if (activeConnection == "Client → Gateway" && gateway != null)
            {
                GUILayout.Space(12);
                GUILayout.Label(gateway.IsConnected ? "Gateway connected" : "Connecting to Gateway...");

                if (gateway.IsConnected)
                {
                    GUILayout.Label("Username");
                    username = GUILayout.TextField(username, 32);
                    GUILayout.Label("Password");
                    password = GUILayout.PasswordField(password, '*', 32);

                    GUI.enabled = !loginPending && !string.IsNullOrWhiteSpace(username) && !string.IsNullOrEmpty(password);
                    if (GUILayout.Button(loginPending ? "Logging in..." : "Login")) SubmitLogin();
                    GUI.enabled = true;
                    GUILayout.Label(loginStatus);
                }
            }

            GUILayout.EndArea();
        }

        private void ConnectClient()
        {
            activeConnection = "Client → Gateway";
            gateway = new GatewayConnection(PostLog);
            gateway.LoginResult += result => pendingLoginResults.Enqueue(result);
            Observe(gateway.StartAsync(gatewayHost, gatewayPort, shutdown.Token), "Gateway");
        }

        private void ConnectWorld()
        {
            activeConnection = "World → Master";
            world = new WorldMasterConnection(
                worldId,
                worldAdvertisedHost,
                worldMirrorPort,
                worldMaxPlayers,
                () => 0,
                () => InstanceState.Ready,
                PostLog);
            Observe(world.StartAsync(masterHost, masterPort, shutdown.Token), "World");
        }

        private void ConnectInstance()
        {
            activeConnection = "Instance → Master + InstanceManager";
            dynamicInstance = new DynamicInstanceConnection(
                dynamicInstanceId,
                dynamicInstanceType,
                dynamicAdvertisedHost,
                dynamicMirrorPort,
                dynamicMaxPlayers,
                () => 0,
                () => InstanceState.Ready,
                PostLog);
            Observe(dynamicInstance.StartAsync(
                masterHost,
                masterPort,
                instanceManagerHost,
                instanceManagerPort,
                shutdown.Token), "Dynamic instance");
        }

        private void DisconnectCurrent()
        {
            StopConnections(true);
            activeConnection = "None";
            loginPending = false;
            loginStatus = "Not authenticated";
            PostLog("[Unity/Debug] Disconnected current role.");
        }

        private void StopConnections(bool createNewToken)
        {
            shutdown?.Cancel();
            gateway?.Dispose();
            world?.Dispose();
            dynamicInstance?.Dispose();
            gateway = null;
            world = null;
            dynamicInstance = null;
            shutdown?.Dispose();
            shutdown = createNewToken ? new CancellationTokenSource() : null;
        }

        private void Update()
        {
            while (pendingLogs.TryDequeue(out string message))
                UnityEngine.Debug.Log(message, this);

            while (pendingLoginResults.TryDequeue(out LoginResultMessage result))
            {
                loginPending = false;
                loginStatus = result.Success
                    ? $"Login successful. AccountId: {result.AccountId}"
                    : $"Login failed: {result.Error}";
                UnityEngine.Debug.Log($"[Unity/Login] {loginStatus}", this);
            }
        }

        private async void SubmitLogin()
        {
            loginPending = true;
            loginStatus = "Authenticating...";

            try
            {
                bool sent = await gateway.LoginAsync(username, password, shutdown.Token);
                if (!sent)
                {
                    loginPending = false;
                    loginStatus = "Could not send login request.";
                }
            }
            catch (OperationCanceledException)
            {
                loginPending = false;
            }
            catch (Exception exception)
            {
                loginPending = false;
                loginStatus = $"Login error: {exception.Message}";
            }
        }

        private async void Observe(Task task, string connectionName)
        {
            try
            {
                await task;
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception exception)
            {
                PostLog($"[Unity/{connectionName}] Failed: {exception}");
            }
        }

        private void PostLog(string message) => pendingLogs.Enqueue(message);

        private void OnDestroy()
        {
            StopConnections(false);
        }
    }
}
