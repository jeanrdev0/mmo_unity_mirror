using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Mirror;
using MMO.Unity.Connections.Gateway;
using MMO.Unity.Connections.Master;
using MMO.Unity.Core.Protocol;
using UnityEngine;
using UnityEngine.SceneManagement;

public class MMO_NetworkManager : NetworkManager
{
    private const int NetworkSendRate = 30;
    private const int ClientTargetFrameRate = 60;

    public enum RuntimeMode { Client, World }

    [Header("Gateway")]
    [SerializeField] private string gatewayHost = "127.0.0.1";
    [SerializeField] private int gatewayPort = 8000;

    [Header("World")]
    [SerializeField] private string masterHost = "127.0.0.1";
    [SerializeField] private int masterPort = 7000;
    [SerializeField] private string instanceId = "world-1";
    [SerializeField] private string advertisedHost = "127.0.0.1";
    [SerializeField] private ushort mirrorPort = 7777;

    private readonly ConcurrentQueue<Action> mainThreadActions = new ConcurrentQueue<Action>();
    private CancellationTokenSource lifetimeCancellation;
    private GatewayConnection gateway;
    private WorldMasterConnection worldMaster;

    public new static MMO_NetworkManager singleton => NetworkManager.singleton as MMO_NetworkManager;
    public bool IsGatewayConnected => gateway != null && gateway.IsConnected;
    public RuntimeMode StartupMode { get; private set; } = RuntimeMode.Client;
    public bool IsGatewayConnecting { get; private set; }
    public bool IsGatewayReady { get; private set; }
    public bool GatewayConnectionFinished { get; private set; }
    private bool gatewayStarted;
    public string GatewayStatus { get; private set; } = "Not connected.";
    public long? AccountId { get; private set; }
    public CharacterInfoMessage SelectedCharacter { get; private set; }

    public event Action<LoginResultMessage> LoginResult;
    public event Action<CharacterListResultMessage> CharacterListResult;
    public event Action<CharacterCreateResultMessage> CharacterCreateResult;
    public event Action<CharacterSelectResultMessage> CharacterSelectResult;

    public override void Awake()
    {
        sendRate = NetworkSendRate;
        base.Awake();
        if (NetworkManager.singleton != this) return;

        ReadCommandLineArguments();
        ConfigureRuntimeFrameRate();
        lifetimeCancellation = new CancellationTokenSource();
        if (StartupMode == RuntimeMode.World) return;

        gateway = new GatewayConnection(message => Enqueue(() => Debug.Log(message)));
        gateway.LoginResult += result => Enqueue(() => HandleLoginResult(result));
        gateway.CharacterListResult += result => Enqueue(() => CharacterListResult?.Invoke(result));
        gateway.CharacterCreateResult += result => Enqueue(() => CharacterCreateResult?.Invoke(result));
        gateway.CharacterSelectResult += result => Enqueue(() => HandleCharacterSelectResult(result));
        gateway.StatusReceived += status => Enqueue(() => HandleGatewayStatus(status));
        gateway.Disconnected += () => Enqueue(HandleGatewayDisconnected);
    }

    public override void OnValidate()
    {
        sendRate = NetworkSendRate;
        base.OnValidate();
    }

    private void ConfigureRuntimeFrameRate()
    {
        if (StartupMode == RuntimeMode.Client)
        {
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = ClientTargetFrameRate;
            return;
        }

        Application.targetFrameRate = NetworkSendRate;
    }

    public override void Update()
    {
        base.Update();
        while (mainThreadActions.TryDequeue(out Action action)) action();
    }

    public async Task ConnectGatewayAsync()
    {
        if (IsGatewayConnected || IsGatewayConnecting || gatewayStarted) return;
        gatewayStarted = true;
        GatewayConnectionFinished = false;
        IsGatewayConnecting = true;
        GatewayStatus = $"Connecting to {gatewayHost}:{gatewayPort}...";
        try
        {
            await gateway.StartAsync(gatewayHost, gatewayPort, lifetimeCancellation.Token);
            GatewayStatus = "Connected.";
        }
        catch (Exception exception) when (exception is SocketException or IOException or ObjectDisposedException)
        {
            GatewayStatus = "Could not connect to the server. Please restart the game and try again.";
            GatewayConnectionFinished = true;
            Debug.LogWarning($"[Unity/Gateway] Server unavailable at {gatewayHost}:{gatewayPort}.");
        }
        catch (Exception exception)
        {
            GatewayStatus = "An unexpected connection error occurred. Please restart the game and try again.";
            GatewayConnectionFinished = true;
            Debug.LogException(exception);
        }
        finally
        {
            IsGatewayConnecting = false;
        }
    }

    public async Task StartWorldAsync()
    {
        if (StartupMode != RuntimeMode.World || worldMaster != null) return;
        if (transport is PortTransport portTransport) portTransport.Port = mirrorPort;
        onlineScene = "World";
        StartServer();

        while (NetworkServer.active && SceneManager.GetActiveScene().name != "World")
            await Task.Yield();
        if (!NetworkServer.active) return;

        worldMaster = new WorldMasterConnection(
            instanceId,
            advertisedHost,
            mirrorPort,
            maxConnections,
            () => NetworkServer.connections.Count,
            () => NetworkServer.active && SceneManager.GetActiveScene().name == "World"
                ? InstanceState.Ready
                : InstanceState.Starting,
            message => Enqueue(() => Debug.Log(message)));
        await worldMaster.StartAsync(masterHost, masterPort, lifetimeCancellation.Token);
    }

    public Task<GameTicketValidateResultMessage> ValidateGameTicketAsync(string ticket) =>
        worldMaster == null
            ? Task.FromResult(new GameTicketValidateResultMessage { Error = "Master connection is unavailable." })
            : worldMaster.ValidateTicketAsync(ticket, lifetimeCancellation.Token);

    public Task<bool> LoginAsync(string username, string password) =>
        gateway.LoginAsync(username, password, lifetimeCancellation.Token);

    public Task<bool> RequestCharactersAsync() =>
        gateway.RequestCharactersAsync(lifetimeCancellation.Token);

    public Task<bool> CreateCharacterAsync(string characterName) =>
        gateway.CreateCharacterAsync(characterName, lifetimeCancellation.Token);

    public Task<bool> SelectCharacterAsync(long characterId) =>
        gateway.SelectCharacterAsync(characterId, lifetimeCancellation.Token);

    private void HandleLoginResult(LoginResultMessage result)
    {
        if (result.Success)
        {
            AccountId = result.AccountId;
            SceneManager.LoadScene("CharacterSelect");
        }
        LoginResult?.Invoke(result);
    }

    private void HandleCharacterSelectResult(CharacterSelectResultMessage result)
    {
        if (result.Success)
        {
            SelectedCharacter = result.Character;
            networkAddress = result.ServerHost;
            onlineScene = result.SceneName;
            if (transport is PortTransport portTransport) portTransport.Port = (ushort)result.ServerPort;
            ((MMO_Authenticator)authenticator).SetTicket(result.Ticket);
            StartClient();
        }
        CharacterSelectResult?.Invoke(result);
    }

    private void HandleGatewayDisconnected()
    {
        AccountId = null;
        SelectedCharacter = null;
        IsGatewayReady = false;
        GatewayConnectionFinished = true;
        if (string.IsNullOrWhiteSpace(GatewayStatus) || GatewayStatus == "Connected.")
            GatewayStatus = "Server connection was lost. Please restart the game and try again.";
        if (SceneManager.GetActiveScene().name != "Init") SceneManager.LoadScene("Init");
    }

    private void HandleGatewayStatus(GatewayStatusMessage status)
    {
        IsGatewayReady = status.Ready;
        GatewayConnectionFinished = true;
        GatewayStatus = string.IsNullOrWhiteSpace(status.Message)
            ? status.Ready ? "Server ready." : "Server unavailable."
            : status.Message;
    }

    private void ReadCommandLineArguments()
    {
        string[] arguments = Environment.GetCommandLineArgs();
        for (int index = 0; index < arguments.Length - 1; index++)
        {
            if (string.Equals(arguments[index], "-mode", StringComparison.OrdinalIgnoreCase))
                StartupMode = string.Equals(arguments[++index], "world", StringComparison.OrdinalIgnoreCase)
                    ? RuntimeMode.World
                    : RuntimeMode.Client;
            else if (string.Equals(arguments[index], "-gatewayHost", StringComparison.OrdinalIgnoreCase))
                gatewayHost = arguments[++index];
            else if (string.Equals(arguments[index], "-gatewayPort", StringComparison.OrdinalIgnoreCase) &&
                     int.TryParse(arguments[++index], out int parsedPort) && parsedPort is > 0 and <= ushort.MaxValue)
                gatewayPort = parsedPort;
            else if (string.Equals(arguments[index], "-masterHost", StringComparison.OrdinalIgnoreCase))
                masterHost = arguments[++index];
            else if (string.Equals(arguments[index], "-masterPort", StringComparison.OrdinalIgnoreCase) &&
                     int.TryParse(arguments[++index], out int parsedMasterPort) && parsedMasterPort is > 0 and <= ushort.MaxValue)
                masterPort = parsedMasterPort;
            else if (string.Equals(arguments[index], "-instanceId", StringComparison.OrdinalIgnoreCase))
                instanceId = arguments[++index];
            else if (string.Equals(arguments[index], "-advertisedHost", StringComparison.OrdinalIgnoreCase))
                advertisedHost = arguments[++index];
            else if (string.Equals(arguments[index], "-mirrorPort", StringComparison.OrdinalIgnoreCase) &&
                     ushort.TryParse(arguments[++index], out ushort parsedMirrorPort))
                mirrorPort = parsedMirrorPort;
        }
    }

    private void Enqueue(Action action) => mainThreadActions.Enqueue(action);

    public override void OnServerAddPlayer(NetworkConnectionToClient connection)
    {
        if (connection.identity != null)
            return;

        if (connection.authenticationData is not GameAuthenticationData authentication)
        {
            connection.Disconnect();
            return;
        }

        Transform startPosition = GetStartPosition();
        GameObject playerObject = startPosition == null
            ? Instantiate(playerPrefab)
            : Instantiate(playerPrefab, startPosition.position, startPosition.rotation);
        Player player = playerObject.GetComponent<Player>();
        player.playerName = authentication.CharacterName;
        playerObject.name = $"{authentication.CharacterName} [characterId={authentication.CharacterId}]";
        NetworkServer.AddPlayerForConnection(connection, playerObject);
    }

    public override void OnDestroy()
    {
        if (NetworkManager.singleton == this)
        {
            lifetimeCancellation?.Cancel();
            gateway?.Dispose();
            worldMaster?.Dispose();
            lifetimeCancellation?.Dispose();
        }
        base.OnDestroy();
    }
}
