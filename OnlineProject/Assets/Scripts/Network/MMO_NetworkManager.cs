using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;
using Mirror;
using MMO.Unity.Connections.Gateway;
using MMO.Unity.Core.Protocol;
using UnityEngine;
using UnityEngine.SceneManagement;

public class MMO_NetworkManager : NetworkManager
{
    [Header("Gateway")]
    [SerializeField] private string gatewayHost = "127.0.0.1";
    [SerializeField] private int gatewayPort = 8000;

    private readonly ConcurrentQueue<Action> mainThreadActions = new ConcurrentQueue<Action>();
    private CancellationTokenSource lifetimeCancellation;
    private GatewayConnection gateway;

    public new static MMO_NetworkManager singleton => NetworkManager.singleton as MMO_NetworkManager;
    public bool IsGatewayConnected => gateway != null && gateway.IsConnected;
    public bool IsGatewayConnecting { get; private set; }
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
        base.Awake();
        if (NetworkManager.singleton != this) return;

        ReadCommandLineArguments();
        lifetimeCancellation = new CancellationTokenSource();
        gateway = new GatewayConnection(message => Enqueue(() => Debug.Log(message)));
        gateway.LoginResult += result => Enqueue(() => HandleLoginResult(result));
        gateway.CharacterListResult += result => Enqueue(() => CharacterListResult?.Invoke(result));
        gateway.CharacterCreateResult += result => Enqueue(() => CharacterCreateResult?.Invoke(result));
        gateway.CharacterSelectResult += result => Enqueue(() => HandleCharacterSelectResult(result));
        gateway.Disconnected += () => Enqueue(HandleGatewayDisconnected);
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
        IsGatewayConnecting = true;
        GatewayStatus = $"Connecting to {gatewayHost}:{gatewayPort}...";
        try
        {
            await gateway.StartAsync(gatewayHost, gatewayPort, lifetimeCancellation.Token);
            GatewayStatus = "Connected.";
        }
        catch (Exception exception)
        {
            GatewayStatus = $"Connection failed: {exception.Message}";
            Debug.LogException(exception);
        }
        finally
        {
            IsGatewayConnecting = false;
        }
    }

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
        if (result.Success) SelectedCharacter = result.Character;
        CharacterSelectResult?.Invoke(result);
    }

    private void HandleGatewayDisconnected()
    {
        AccountId = null;
        SelectedCharacter = null;
        GatewayStatus = "Disconnected. Reconnecting...";
        if (SceneManager.GetActiveScene().name != "Init") SceneManager.LoadScene("Init");
    }

    private void ReadCommandLineArguments()
    {
        string[] arguments = Environment.GetCommandLineArgs();
        for (int index = 0; index < arguments.Length - 1; index++)
        {
            if (string.Equals(arguments[index], "-gatewayHost", StringComparison.OrdinalIgnoreCase))
                gatewayHost = arguments[++index];
            else if (string.Equals(arguments[index], "-gatewayPort", StringComparison.OrdinalIgnoreCase) &&
                     int.TryParse(arguments[++index], out int parsedPort) && parsedPort is > 0 and <= ushort.MaxValue)
                gatewayPort = parsedPort;
        }
    }

    private void Enqueue(Action action) => mainThreadActions.Enqueue(action);

    public override void OnDestroy()
    {
        if (NetworkManager.singleton == this)
        {
            lifetimeCancellation?.Cancel();
            gateway?.Dispose();
            lifetimeCancellation?.Dispose();
        }
        base.OnDestroy();
    }
}
