using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using MMO.Core.Enums;
using MMO.InstanceManager.Registry;

namespace MMO.InstanceManager.Services;

public sealed class DockerInstanceLauncher : IInstanceLauncher
{
    private const string ManagedLabel = "com.mmo.managed-by";
    private const string ManagedLabelValue = "instance-manager";
    private static readonly TimeSpan RegistrationTimeout = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan ContainerPollInterval = TimeSpan.FromSeconds(2);

    private readonly InstanceRegistry registry;
    private readonly DockerEngineClient docker;
    private readonly string masterHost;
    private readonly int masterPort;
    private readonly string managerHost;
    private readonly int managerPort;
    private readonly string advertisedHost;
    private readonly string image;
    private readonly string network;
    private readonly int containerPort;
    private readonly int maxPlayers;
    private readonly int portStart;
    private readonly int portEnd;
    private readonly object portSync = new();
    private readonly HashSet<int> allocatedPorts = [];
    private readonly ConcurrentDictionary<string, ContainerHandle> containers = new(StringComparer.OrdinalIgnoreCase);
    private readonly CancellationTokenSource lifetime = new();
    private int nextPort;
    private int disposed;

    private DockerInstanceLauncher(
        InstanceRegistry registry,
        DockerEngineClient docker,
        string masterHost,
        int masterPort,
        string managerHost,
        int managerPort)
    {
        this.registry = registry;
        this.docker = docker;
        this.masterHost = masterHost;
        this.masterPort = masterPort;
        this.managerHost = managerHost;
        this.managerPort = managerPort;

        advertisedHost = GetString("MMO_INSTANCE_ADVERTISED_HOST", "127.0.0.1");
        image = GetString("MMO_DOCKER_INSTANCE_IMAGE", "mmo-unity-server:dev");
        network = GetString("MMO_DOCKER_NETWORK", "mmo-network");
        containerPort = GetInt("MMO_DOCKER_INSTANCE_PORT", 7777, 1, ushort.MaxValue);
        maxPlayers = GetInt("MMO_INSTANCE_MAX_PLAYERS", 5, 1, 1000);
        portStart = GetInt("MMO_INSTANCE_PORT_START", 10000, 1, ushort.MaxValue);
        portEnd = GetInt("MMO_INSTANCE_PORT_END", 12000, portStart, ushort.MaxValue);
        nextPort = portStart;
    }

    public static async Task<DockerInstanceLauncher> CreateAsync(
        InstanceRegistry registry,
        string masterHost,
        int masterPort,
        string managerHost,
        int managerPort,
        CancellationToken cancellationToken)
    {
        string endpoint = GetString("MMO_DOCKER_ENDPOINT", "unix:///var/run/docker.sock");
        DockerEngineClient docker = new(endpoint);
        DockerInstanceLauncher launcher = new(
            registry,
            docker,
            masterHost,
            masterPort,
            managerHost,
            managerPort);

        try
        {
            await docker.InitializeAsync(cancellationToken).ConfigureAwait(false);
            await launcher.RemoveOrphanedContainersAsync(cancellationToken).ConfigureAwait(false);
            return launcher;
        }
        catch
        {
            launcher.lifetime.Dispose();
            docker.Dispose();
            throw;
        }
    }

    public Task<InstanceLaunchOutcome> LaunchAsync(
        InstanceType instanceType,
        CancellationToken cancellationToken) =>
        LaunchAsync(instanceType, portEnd - portStart + 1, cancellationToken);

    private async Task<InstanceLaunchOutcome> LaunchAsync(
        InstanceType instanceType,
        int attemptsRemaining,
        CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref disposed) != 0, this);
        if (instanceType == InstanceType.World)
            return InstanceLaunchOutcome.Failed("World is not managed by Instance Manager.");

        int port = ReservePort();
        if (port == 0)
            return InstanceLaunchOutcome.Failed("No dynamic instance ports are available.");

        string instanceId = $"{instanceType.ToString().ToLowerInvariant()}-{Guid.NewGuid():N}"[..17];
        string containerName = $"mmo-instance-{instanceId}";
        string sceneName = GetSceneName(instanceType);
        string? containerId = null;

        try
        {
            containerId = await docker.CreateInstanceContainerAsync(
                containerName,
                image,
                network,
                containerPort,
                port,
                BuildArguments(instanceType, sceneName, instanceId, port),
                new Dictionary<string, string>
                {
                    [ManagedLabel] = ManagedLabelValue,
                    ["com.mmo.instance-id"] = instanceId,
                    ["com.mmo.instance-type"] = instanceType.ToString()
                },
                cancellationToken).ConfigureAwait(false);

            ContainerHandle handle = new(containerId, port);
            containers[instanceId] = handle;
            await docker.StartContainerAsync(containerId, cancellationToken).ConfigureAwait(false);

            Console.WriteLine(
                $"[InstanceManager] Started {instanceType} container '{containerName}' " +
                $"on {advertisedHost}:{port}/udp.");

            DateTimeOffset deadline = DateTimeOffset.UtcNow.Add(RegistrationTimeout);
            while (DateTimeOffset.UtcNow < deadline)
            {
                cancellationToken.ThrowIfCancellationRequested();

                ManagedInstance? instance = registry.GetByInstanceId(instanceId);
                if (instance?.State == InstanceState.Ready)
                {
                    _ = ObserveContainerAsync(instanceId, handle, lifetime.Token);
                    return InstanceLaunchOutcome.Succeeded(instanceId);
                }

                if (!await docker.IsContainerRunningAsync(containerId, cancellationToken).ConfigureAwait(false))
                {
                    ReleaseTracking(instanceId, handle);
                    return InstanceLaunchOutcome.Failed("Instance container exited before registering.");
                }

                await Task.Delay(250, cancellationToken).ConfigureAwait(false);
            }

            await RemoveContainerAsync(instanceId, handle, CancellationToken.None).ConfigureAwait(false);
            return InstanceLaunchOutcome.Failed("Instance did not register before the startup timeout.");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            if (containerId is null)
                ReleasePort(port);
            throw;
        }
        catch (Exception exception)
        {
            bool portConflict = IsPortConflict(exception.Message);
            if (containerId is null)
            {
                ReleasePort(port);
            }
            else
            {
                await RemoveContainerAsync(
                    instanceId,
                    new ContainerHandle(containerId, port),
                    CancellationToken.None).ConfigureAwait(false);
            }

            if (portConflict && attemptsRemaining > 1)
            {
                Console.WriteLine($"[InstanceManager] Port {port}/udp is busy; trying the next port.");
                return await LaunchAsync(instanceType, attemptsRemaining - 1, cancellationToken).ConfigureAwait(false);
            }

            if (portConflict)
                return InstanceLaunchOutcome.Failed("All dynamic instance ports are already in use.");

            return InstanceLaunchOutcome.Failed($"Could not start the Docker instance: {exception.Message}");
        }
    }

    private IReadOnlyList<string> BuildArguments(
        InstanceType instanceType,
        string sceneName,
        string instanceId,
        int advertisedPort) =>
    [
        "-batchmode",
        "-nographics",
        "-logFile", "-",
        "-mode", "instance",
        "-instanceType", instanceType.ToString(),
        "-scene", sceneName,
        "-masterHost", masterHost,
        "-masterPort", masterPort.ToString(CultureInfo.InvariantCulture),
        "-managerHost", managerHost,
        "-managerPort", managerPort.ToString(CultureInfo.InvariantCulture),
        "-instanceId", instanceId,
        "-advertisedHost", advertisedHost,
        "-mirrorPort", containerPort.ToString(CultureInfo.InvariantCulture),
        "-advertisedPort", advertisedPort.ToString(CultureInfo.InvariantCulture),
        "-maxPlayers", maxPlayers.ToString(CultureInfo.InvariantCulture)
    ];

    private async Task RemoveOrphanedContainersAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<string> stale = await docker
            .ListContainerIdsByLabelAsync($"{ManagedLabel}={ManagedLabelValue}", cancellationToken)
            .ConfigureAwait(false);

        foreach (string containerId in stale)
        {
            await docker.RemoveContainerAsync(containerId, cancellationToken).ConfigureAwait(false);
            Console.WriteLine($"[InstanceManager] Removed orphaned instance container {ShortId(containerId)}.");
        }
    }

    private async Task ObserveContainerAsync(
        string instanceId,
        ContainerHandle handle,
        CancellationToken cancellationToken)
    {
        try
        {
            while (await docker.IsContainerRunningAsync(handle.Id, cancellationToken).ConfigureAwait(false))
                await Task.Delay(ContainerPollInterval, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine(
                $"[InstanceManager] Could not monitor container for '{instanceId}': {exception.Message}");
        }
        finally
        {
            ReleaseTracking(instanceId, handle);
        }

        Console.WriteLine($"[InstanceManager] Container for '{instanceId}' stopped.");
    }

    private int ReservePort()
    {
        lock (portSync)
        {
            int portCount = portEnd - portStart + 1;
            for (int attempt = 0; attempt < portCount; attempt++)
            {
                int candidate = nextPort;
                nextPort = candidate >= portEnd ? portStart : candidate + 1;
                if (allocatedPorts.Add(candidate))
                    return candidate;
            }

            return 0;
        }
    }

    private void ReleasePort(int port)
    {
        lock (portSync)
            allocatedPorts.Remove(port);
    }

    private void ReleaseTracking(string instanceId, ContainerHandle handle)
    {
        if (containers.TryRemove(new KeyValuePair<string, ContainerHandle>(instanceId, handle)))
            ReleasePort(handle.Port);
    }

    private async Task RemoveContainerAsync(
        string instanceId,
        ContainerHandle handle,
        CancellationToken cancellationToken)
    {
        ReleaseTracking(instanceId, handle);
        await docker.RemoveContainerAsync(handle.Id, cancellationToken).ConfigureAwait(false);
    }

    private static string GetSceneName(InstanceType instanceType) => instanceType switch
    {
        InstanceType.Dungeon => "Dungeon",
        InstanceType.Arena => "Arena",
        InstanceType.Battleground => "Battleground",
        _ => "World"
    };

    private static string GetString(string variable, string defaultValue)
    {
        string? value = Environment.GetEnvironmentVariable(variable);
        return string.IsNullOrWhiteSpace(value) ? defaultValue : value.Trim();
    }

    private static int GetInt(string variable, int defaultValue, int minimum, int maximum)
    {
        string? value = Environment.GetEnvironmentVariable(variable);
        return int.TryParse(value, out int parsed) && parsed >= minimum && parsed <= maximum
            ? parsed
            : defaultValue;
    }

    private static string ShortId(string containerId) =>
        containerId.Length <= 12 ? containerId : containerId[..12];

    private static bool IsPortConflict(string message) =>
        message.Contains("port is already allocated", StringComparison.OrdinalIgnoreCase) ||
        message.Contains("ports are not available", StringComparison.OrdinalIgnoreCase) ||
        message.Contains("address already in use", StringComparison.OrdinalIgnoreCase);

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0)
            return;

        lifetime.Cancel();
        foreach ((string instanceId, ContainerHandle handle) in containers.ToArray())
        {
            try
            {
                await RemoveContainerAsync(instanceId, handle, CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception exception)
            {
                Console.Error.WriteLine(
                    $"[InstanceManager] Could not stop container for '{instanceId}': {exception.Message}");
            }
        }

        lifetime.Dispose();
        docker.Dispose();
    }

    private sealed record ContainerHandle(string Id, int Port);
}

internal sealed class DockerEngineClient : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly HttpClient client;
    private string? apiPrefix;

    public DockerEngineClient(string endpoint)
    {
        Uri endpointUri = new(endpoint, UriKind.Absolute);
        if (!string.Equals(endpointUri.Scheme, "unix", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("MMO_DOCKER_ENDPOINT must use the unix:// scheme.");

        string socketPath = Uri.UnescapeDataString(endpointUri.AbsolutePath);
        SocketsHttpHandler handler = new()
        {
            ConnectCallback = async (_, cancellationToken) =>
            {
                Socket socket = new(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
                try
                {
                    await socket.ConnectAsync(
                        new UnixDomainSocketEndPoint(socketPath),
                        cancellationToken).ConfigureAwait(false);
                    return new NetworkStream(socket, ownsSocket: true);
                }
                catch
                {
                    socket.Dispose();
                    throw;
                }
            }
        };

        client = new HttpClient(handler)
        {
            BaseAddress = new Uri("http://docker-engine"),
            Timeout = TimeSpan.FromSeconds(30)
        };
    }

    public async Task InitializeAsync(CancellationToken cancellationToken)
    {
        using HttpResponseMessage ping = await SendAsync(
            HttpMethod.Get,
            "/_ping",
            null,
            cancellationToken,
            HttpStatusCode.OK).ConfigureAwait(false);

        using HttpResponseMessage versionResponse = await SendAsync(
            HttpMethod.Get,
            "/version",
            null,
            cancellationToken,
            HttpStatusCode.OK).ConfigureAwait(false);
        DockerVersionResponse? version = await versionResponse.Content
            .ReadFromJsonAsync<DockerVersionResponse>(JsonOptions, cancellationToken)
            .ConfigureAwait(false);

        if (version is null || !IsValidApiVersion(version.ApiVersion))
            throw new InvalidOperationException("Docker Engine returned an invalid API version.");

        apiPrefix = $"/v{version.ApiVersion}";
        Console.WriteLine($"[InstanceManager] Docker Engine API {version.ApiVersion} connected.");
    }

    public async Task<IReadOnlyList<string>> ListContainerIdsByLabelAsync(
        string label,
        CancellationToken cancellationToken)
    {
        string filters = JsonSerializer.Serialize(
            new Dictionary<string, string[]> { ["label"] = [label] },
            JsonOptions);
        using HttpResponseMessage response = await SendAsync(
            HttpMethod.Get,
            Api($"/containers/json?all=true&filters={Uri.EscapeDataString(filters)}"),
            null,
            cancellationToken,
            HttpStatusCode.OK).ConfigureAwait(false);
        List<DockerContainerListItem>? containers = await response.Content
            .ReadFromJsonAsync<List<DockerContainerListItem>>(JsonOptions, cancellationToken)
            .ConfigureAwait(false);
        return containers?.Select(container => container.Id).ToArray() ?? [];
    }

    public async Task<string> CreateInstanceContainerAsync(
        string name,
        string image,
        string network,
        int containerPort,
        int hostPort,
        IReadOnlyList<string> arguments,
        IReadOnlyDictionary<string, string> labels,
        CancellationToken cancellationToken)
    {
        string portKey = $"{containerPort}/udp";
        object body = new
        {
            Image = image,
            Cmd = arguments,
            Labels = labels,
            ExposedPorts = new Dictionary<string, object> { [portKey] = new { } },
            HostConfig = new
            {
                AutoRemove = true,
                NetworkMode = network,
                PortBindings = new Dictionary<string, object>
                {
                    [portKey] = new[]
                    {
                        new
                        {
                            HostIp = "0.0.0.0",
                            HostPort = hostPort.ToString(CultureInfo.InvariantCulture)
                        }
                    }
                }
            }
        };

        using HttpResponseMessage response = await SendAsync(
            HttpMethod.Post,
            Api($"/containers/create?name={Uri.EscapeDataString(name)}"),
            body,
            cancellationToken,
            HttpStatusCode.Created).ConfigureAwait(false);
        DockerCreateResponse? created = await response.Content
            .ReadFromJsonAsync<DockerCreateResponse>(JsonOptions, cancellationToken)
            .ConfigureAwait(false);

        return string.IsNullOrWhiteSpace(created?.Id)
            ? throw new InvalidOperationException("Docker Engine did not return the container id.")
            : created.Id;
    }

    public async Task StartContainerAsync(string containerId, CancellationToken cancellationToken)
    {
        using HttpResponseMessage response = await SendAsync(
            HttpMethod.Post,
            Api($"/containers/{containerId}/start"),
            null,
            cancellationToken,
            HttpStatusCode.NoContent,
            HttpStatusCode.NotModified).ConfigureAwait(false);
    }

    public async Task<bool> IsContainerRunningAsync(
        string containerId,
        CancellationToken cancellationToken)
    {
        using HttpResponseMessage response = await SendAsync(
            HttpMethod.Get,
            Api($"/containers/{containerId}/json"),
            null,
            cancellationToken,
            HttpStatusCode.OK,
            HttpStatusCode.NotFound).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound)
            return false;

        DockerInspectResponse? inspection = await response.Content
            .ReadFromJsonAsync<DockerInspectResponse>(JsonOptions, cancellationToken)
            .ConfigureAwait(false);
        return inspection?.State.Running == true;
    }

    public async Task RemoveContainerAsync(string containerId, CancellationToken cancellationToken)
    {
        using HttpResponseMessage response = await SendAsync(
            HttpMethod.Delete,
            Api($"/containers/{containerId}?force=true"),
            null,
            cancellationToken,
            HttpStatusCode.NoContent,
            HttpStatusCode.NotFound).ConfigureAwait(false);
    }

    private async Task<HttpResponseMessage> SendAsync(
        HttpMethod method,
        string path,
        object? body,
        CancellationToken cancellationToken,
        params HttpStatusCode[] acceptedStatusCodes)
    {
        using HttpRequestMessage request = new(method, path);
        if (body is not null)
        {
            string json = JsonSerializer.Serialize(body, JsonOptions);
            request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        }

        HttpResponseMessage response = await client
            .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);
        if (acceptedStatusCodes.Contains(response.StatusCode))
            return response;

        HttpStatusCode statusCode = response.StatusCode;
        string? reasonPhrase = response.ReasonPhrase;
        string error = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        response.Dispose();
        throw new InvalidOperationException(
            $"Docker Engine returned {(int)statusCode} ({reasonPhrase}): {error}");
    }

    private string Api(string path) => apiPrefix is null
        ? throw new InvalidOperationException("Docker Engine client is not initialized.")
        : apiPrefix + path;

    private static bool IsValidApiVersion(string? version)
    {
        if (string.IsNullOrWhiteSpace(version))
            return false;

        string[] parts = version.Split('.');
        return parts.Length == 2 && parts.All(part => int.TryParse(part, out _));
    }

    public void Dispose() => client.Dispose();

    private sealed class DockerVersionResponse
    {
        [JsonPropertyName("ApiVersion")]
        public string ApiVersion { get; init; } = string.Empty;
    }

    private sealed class DockerContainerListItem
    {
        [JsonPropertyName("Id")]
        public string Id { get; init; } = string.Empty;
    }

    private sealed class DockerCreateResponse
    {
        [JsonPropertyName("Id")]
        public string Id { get; init; } = string.Empty;
    }

    private sealed class DockerInspectResponse
    {
        [JsonPropertyName("State")]
        public DockerContainerState State { get; init; } = new();
    }

    private sealed class DockerContainerState
    {
        [JsonPropertyName("Running")]
        public bool Running { get; init; }
    }
}
