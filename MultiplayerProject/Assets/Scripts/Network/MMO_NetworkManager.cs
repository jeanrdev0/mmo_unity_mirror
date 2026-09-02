using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Mirror;
using MMO.Unity.Connections.Gateway;
using MMO.Unity.Connections.InstanceManager;
using MMO.Unity.Connections.Master;
using MMO.Unity.Core.Protocol;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

public class MMO_NetworkManager : NetworkManager
{
    private const int NetworkSendRate = 30;
    private const int ClientTargetFrameRate = 60;
    private const double DynamicInstanceIdleTimeoutSeconds = 5d * 60d;
    private const double InstanceManagerWatchdogSeconds = 30d;

    public enum RuntimeMode { Client, World, Instance }

    [Header("Gateway")]
    [SerializeField] private string gatewayHost = "127.0.0.1";
    [SerializeField] private int gatewayPort = 8000;

    [Header("World")]
    [SerializeField] private string masterHost = "127.0.0.1";
    [SerializeField] private int masterPort = 7000;
    [SerializeField] private string instanceId = "world-1";
    [SerializeField] private string advertisedHost = "127.0.0.1";
    [SerializeField] private ushort mirrorPort = 7777;
    [SerializeField] private ushort advertisedPort;

    [Header("Dynamic Instance")]
    [SerializeField] private string managerHost = "127.0.0.1";
    [SerializeField] private int managerPort = 9000;
    [SerializeField] private InstanceType instanceType = InstanceType.Dungeon;
    [SerializeField] private string instanceScene = "Dungeon";

    private readonly ConcurrentQueue<Action> mainThreadActions = new ConcurrentQueue<Action>();
    private CancellationTokenSource lifetimeCancellation;
    private GatewayConnection gateway;
    private WorldMasterConnection worldMaster;
    private DynamicInstanceConnection dynamicInstance;
    private double instanceEmptySince = -1d;
    private double instanceManagerUnavailableSince = -1d;
    private bool instanceShutdownRequested;
    private bool instanceTravelActive;
    private bool suppressTravelDisconnect;
    private PanelRenderer gamePanelRenderer;
    private VisualElement travelOverlay;
    private VisualElement travelLoading;
    private VisualElement travelError;
    private Label travelErrorMessage;
    private Button travelErrorButton;
    private string pendingTravelError;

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
    public event Action<CharacterDeleteResultMessage> CharacterDeleteResult;
    public event Action<CharacterSelectResultMessage> CharacterSelectResult;

    public override void Awake()
    {
        sendRate = NetworkSendRate;
        base.Awake();
        if (NetworkManager.singleton != this) return;

        ReadCommandLineArguments();
        if (advertisedPort == 0)
            advertisedPort = mirrorPort;
        ConfigureRuntimeFrameRate();
        lifetimeCancellation = new CancellationTokenSource();
        if (StartupMode != RuntimeMode.Client) return;

        SceneManager.sceneLoaded += OnClientSceneLoaded;

        gateway = new GatewayConnection(message => Enqueue(() => Debug.Log(message)));
        gateway.LoginResult += result => Enqueue(() => HandleLoginResult(result));
        gateway.CharacterListResult += result => Enqueue(() => CharacterListResult?.Invoke(result));
        gateway.CharacterCreateResult += result => Enqueue(() => CharacterCreateResult?.Invoke(result));
        gateway.CharacterDeleteResult += result => Enqueue(() => CharacterDeleteResult?.Invoke(result));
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
        MonitorDynamicInstanceIdle();
        MonitorInstanceManagerWatchdog();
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
            advertisedPort,
            maxConnections,
            () => NetworkServer.connections.Count,
            () => NetworkServer.active && SceneManager.GetActiveScene().name == "World"
                ? InstanceState.Ready
                : InstanceState.Starting,
            message => Enqueue(() => Debug.Log(message)));
        await worldMaster.StartAsync(masterHost, masterPort, lifetimeCancellation.Token);
    }

    public async Task StartInstanceAsync()
    {
        if (StartupMode != RuntimeMode.Instance || dynamicInstance != null) return;
        if (transport is PortTransport portTransport) portTransport.Port = mirrorPort;
        onlineScene = instanceScene;
        StartServer();

        while (NetworkServer.active && SceneManager.GetActiveScene().name != instanceScene)
            await Task.Yield();
        if (!NetworkServer.active) return;

        instanceManagerUnavailableSince = Time.realtimeSinceStartupAsDouble;
        dynamicInstance = new DynamicInstanceConnection(
            instanceId,
            instanceType,
            advertisedHost,
            advertisedPort,
            maxConnections,
            () => NetworkServer.connections.Count,
            () => instanceShutdownRequested
                ? InstanceState.Stopping
                : NetworkServer.active && SceneManager.GetActiveScene().name == instanceScene
                    ? InstanceState.Ready
                    : InstanceState.Starting,
            message => Enqueue(() => Debug.Log(message)),
            () => Enqueue(BeginInstanceManagerWatchdog),
            () => Enqueue(CancelInstanceManagerWatchdog));

        try
        {
            await dynamicInstance.StartAsync(
                masterHost,
                masterPort,
                managerHost,
                managerPort,
                lifetimeCancellation.Token);
        }
        catch (OperationCanceledException) when (lifetimeCancellation.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            Debug.LogWarning($"[Unity/Instance] Could not register instance: {exception.Message}");
            ShutdownDynamicInstance("Initial service connection failed.");
        }
    }

    private void MonitorDynamicInstanceIdle()
    {
        if (StartupMode != RuntimeMode.Instance || !NetworkServer.active || instanceShutdownRequested)
            return;

        if (NetworkServer.connections.Count > 0)
        {
            instanceEmptySince = -1d;
            return;
        }

        double now = Time.realtimeSinceStartupAsDouble;
        if (instanceEmptySince < 0d)
        {
            instanceEmptySince = now;
            return;
        }

        if (now - instanceEmptySince < DynamicInstanceIdleTimeoutSeconds)
            return;

        ShutdownDynamicInstance("No players for 5 minutes.");
    }

    private void BeginInstanceManagerWatchdog()
    {
        if (StartupMode != RuntimeMode.Instance || instanceShutdownRequested ||
            instanceManagerUnavailableSince >= 0d)
        {
            return;
        }

        instanceManagerUnavailableSince = Time.realtimeSinceStartupAsDouble;
        Debug.LogWarning("[Unity/Instance] Instance Manager connection lost. Waiting up to 30 seconds.");
    }

    private void CancelInstanceManagerWatchdog()
    {
        if (StartupMode != RuntimeMode.Instance || instanceShutdownRequested)
            return;

        if (instanceManagerUnavailableSince >= 0d)
            Debug.Log("[Unity/Instance] Instance Manager connection restored.");
        instanceManagerUnavailableSince = -1d;
    }

    private void MonitorInstanceManagerWatchdog()
    {
        if (StartupMode != RuntimeMode.Instance || instanceShutdownRequested ||
            instanceManagerUnavailableSince < 0d)
        {
            return;
        }

        if (Time.realtimeSinceStartupAsDouble - instanceManagerUnavailableSince < InstanceManagerWatchdogSeconds)
            return;

        ShutdownDynamicInstance("Instance Manager was unavailable for 30 seconds.");
    }

    private void ShutdownDynamicInstance(string reason)
    {
        if (StartupMode != RuntimeMode.Instance || instanceShutdownRequested)
            return;

        instanceShutdownRequested = true;
        Debug.Log($"[Unity/Instance] {reason} Shutting down '{instanceId}'.");
        dynamicInstance?.Dispose();
        if (NetworkServer.active)
            StopServer();

#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    public Task<GameTicketValidateResultMessage> ValidateGameTicketAsync(string ticket) =>
        worldMaster != null
            ? worldMaster.ValidateTicketAsync(ticket, lifetimeCancellation.Token)
            : dynamicInstance != null
                ? dynamicInstance.ValidateTicketAsync(ticket, lifetimeCancellation.Token)
                : Task.FromResult(new GameTicketValidateResultMessage { Error = "Master connection is unavailable." });

    public Task<InstanceTravelResultMessage> RequestInstanceTravelAsync(
        long characterId,
        InstanceType destinationType) =>
        worldMaster != null
            ? worldMaster.RequestTravelAsync(characterId, destinationType, lifetimeCancellation.Token)
            : dynamicInstance != null
                ? dynamicInstance.RequestTravelAsync(characterId, destinationType, lifetimeCancellation.Token)
                : Task.FromResult(new InstanceTravelResultMessage { Error = "Master connection is unavailable." });

    public void BeginInstanceTravel(InstanceTravelResultMessage result)
    {
        if (!result.Success || string.IsNullOrWhiteSpace(result.Ticket) ||
            string.IsNullOrWhiteSpace(result.ServerHost) || result.ServerPort is <= 0 or > ushort.MaxValue ||
            string.IsNullOrWhiteSpace(result.SceneName))
        {
            Debug.LogError($"Invalid instance travel result: {result.Error}");
            FailInstanceTravel(result.Error);
            return;
        }

        _ = ChangeInstanceAsync(result);
    }

    public void BeginInstanceTravelLoading()
    {
        if (StartupMode != RuntimeMode.Client)
            return;

        instanceTravelActive = true;
        pendingTravelError = null;
        ApplyTravelViewState();
    }

    public void FailInstanceTravel(string error)
    {
        if (StartupMode != RuntimeMode.Client)
            return;

        instanceTravelActive = false;
        pendingTravelError = string.IsNullOrWhiteSpace(error)
            ? "Could not enter the destination."
            : error;
        ApplyTravelViewState();
    }

    public void CompleteInstanceTravel()
    {
        if (!instanceTravelActive)
            return;

        instanceTravelActive = false;
        suppressTravelDisconnect = false;
        pendingTravelError = null;
        ApplyTravelViewState();
    }

    private async Task ChangeInstanceAsync(InstanceTravelResultMessage result)
    {
        if (NetworkClient.active)
        {
            suppressTravelDisconnect = true;
            StopClient();
            while (NetworkClient.active) await Task.Yield();
        }

        networkAddress = result.ServerHost;
        onlineScene = result.SceneName;
        if (transport is PortTransport portTransport) portTransport.Port = (ushort)result.ServerPort;
        ((MMO_Authenticator)authenticator).SetTicket(result.Ticket);
        StartClient();
    }

    public override void OnClientDisconnect()
    {
        base.OnClientDisconnect();

        if (!instanceTravelActive)
            return;

        if (suppressTravelDisconnect)
        {
            suppressTravelDisconnect = false;
            return;
        }

        FailInstanceTravel("Could not connect to the destination server. Please restart the game and try again.");
    }

    public Task<bool> LoginAsync(string username, string password) =>
        gateway.LoginAsync(username, password, lifetimeCancellation.Token);

    public Task<bool> RequestCharactersAsync() =>
        gateway.RequestCharactersAsync(lifetimeCancellation.Token);

    public Task<bool> CreateCharacterAsync(string characterName) =>
        gateway.CreateCharacterAsync(characterName, lifetimeCancellation.Token);

    public Task<bool> SelectCharacterAsync(long characterId) =>
        gateway.SelectCharacterAsync(characterId, lifetimeCancellation.Token);

    public Task<bool> DeleteCharacterAsync(long characterId, string confirmationName) =>
        gateway.DeleteCharacterAsync(characterId, confirmationName, lifetimeCancellation.Token);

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
            {
                string mode = arguments[++index];
                StartupMode = string.Equals(mode, "world", StringComparison.OrdinalIgnoreCase)
                    ? RuntimeMode.World
                    : string.Equals(mode, "instance", StringComparison.OrdinalIgnoreCase)
                        ? RuntimeMode.Instance
                        : RuntimeMode.Client;
            }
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
            else if (string.Equals(arguments[index], "-advertisedPort", StringComparison.OrdinalIgnoreCase) &&
                     ushort.TryParse(arguments[++index], out ushort parsedAdvertisedPort))
                advertisedPort = parsedAdvertisedPort;
            else if (string.Equals(arguments[index], "-managerHost", StringComparison.OrdinalIgnoreCase))
                managerHost = arguments[++index];
            else if (string.Equals(arguments[index], "-managerPort", StringComparison.OrdinalIgnoreCase) &&
                     int.TryParse(arguments[++index], out int parsedManagerPort) && parsedManagerPort is > 0 and <= ushort.MaxValue)
                managerPort = parsedManagerPort;
            else if (string.Equals(arguments[index], "-instanceType", StringComparison.OrdinalIgnoreCase) &&
                     Enum.TryParse(arguments[++index], true, out InstanceType parsedInstanceType))
                instanceType = parsedInstanceType;
            else if (string.Equals(arguments[index], "-scene", StringComparison.OrdinalIgnoreCase))
                instanceScene = arguments[++index];
            else if (string.Equals(arguments[index], "-maxPlayers", StringComparison.OrdinalIgnoreCase) &&
                     int.TryParse(arguments[++index], out int parsedMaxPlayers) && parsedMaxPlayers > 0)
                maxConnections = parsedMaxPlayers;
        }
    }

    private void Enqueue(Action action) => mainThreadActions.Enqueue(action);

    private void OnClientSceneLoaded(Scene scene, LoadSceneMode _)
    {
        if (scene.name != "World" && scene.name != "Dungeon")
            return;

        BindGamePanelRenderer();
    }

    private void BindGamePanelRenderer()
    {
        PanelRenderer renderer = FindAnyObjectByType<PanelRenderer>();
        if (renderer == gamePanelRenderer)
            return;

        UnbindGamePanelRenderer();
        gamePanelRenderer = renderer;
        if (gamePanelRenderer != null)
            gamePanelRenderer.RegisterUIReloadCallback(OnGameUiReloaded);
    }

    private void OnGameUiReloaded(PanelRenderer _, VisualElement rootElement)
    {
        if (travelErrorButton != null)
            travelErrorButton.clicked -= DismissTravelError;

        travelOverlay = rootElement.Q<VisualElement>("travel-overlay");
        travelLoading = rootElement.Q<VisualElement>("travel-loading");
        travelError = rootElement.Q<VisualElement>("travel-error");
        travelErrorMessage = rootElement.Q<Label>("travel-error-message");
        travelErrorButton = rootElement.Q<Button>("travel-error-button");

        if (travelOverlay == null || travelLoading == null || travelError == null ||
            travelErrorMessage == null || travelErrorButton == null)
        {
            Debug.LogError("GameTemplate.uxml does not contain all travel UI elements.");
            return;
        }

        travelErrorButton.clicked += DismissTravelError;
        ApplyTravelViewState();
    }

    private void ApplyTravelViewState()
    {
        if (travelOverlay == null || travelLoading == null || travelError == null)
            return;

        bool hasError = !string.IsNullOrWhiteSpace(pendingTravelError);
        travelOverlay.style.display = instanceTravelActive || hasError
            ? DisplayStyle.Flex
            : DisplayStyle.None;
        travelLoading.style.display = instanceTravelActive ? DisplayStyle.Flex : DisplayStyle.None;
        travelError.style.display = hasError ? DisplayStyle.Flex : DisplayStyle.None;
        if (hasError && travelErrorMessage != null)
            travelErrorMessage.text = pendingTravelError;
    }

    private void DismissTravelError()
    {
        pendingTravelError = null;
        ApplyTravelViewState();
    }

    private void UnbindGamePanelRenderer()
    {
        if (travelErrorButton != null)
            travelErrorButton.clicked -= DismissTravelError;
        if (gamePanelRenderer != null)
            gamePanelRenderer.UnregisterUIReloadCallback(OnGameUiReloaded);

        gamePanelRenderer = null;
        travelOverlay = null;
        travelLoading = null;
        travelError = null;
        travelErrorMessage = null;
        travelErrorButton = null;
    }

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
        player.characterId = authentication.CharacterId;
        playerObject.name = $"{authentication.CharacterName} [characterId={authentication.CharacterId}]";
        NetworkServer.AddPlayerForConnection(connection, playerObject);
    }

    public override void OnDestroy()
    {
        if (NetworkManager.singleton == this)
        {
            SceneManager.sceneLoaded -= OnClientSceneLoaded;
            UnbindGamePanelRenderer();
            lifetimeCancellation?.Cancel();
            gateway?.Dispose();
            worldMaster?.Dispose();
            dynamicInstance?.Dispose();
            lifetimeCancellation?.Dispose();
        }
        base.OnDestroy();
    }
}
