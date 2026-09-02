using System.Collections.Concurrent;
using MMO.Core.Enums;
using MMO.Core.Messages;
using MMO.Core.Networking;
using MMO.MasterServer.Registry;

namespace MMO.MasterServer.Handlers;

public sealed class InstanceAllocationService(
    SocketServer server,
    ServiceRegistry services,
    InstanceRegistry instances)
{
    private static readonly TimeSpan LaunchTimeout = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan RegistrationTimeout = TimeSpan.FromSeconds(30);
    private readonly ConcurrentDictionary<string, TaskCompletionSource<InstanceLaunchResultMessage>> requests = [];
    private readonly SemaphoreSlim allocationLock = new(1, 1);

    public void Register() => server.RegisterHandler<InstanceLaunchResultMessage>(OnLaunchResultAsync);

    public async Task<InstanceAllocationResult> GetOrStartAsync(
        InstanceType instanceType,
        CancellationToken cancellationToken = default)
    {
        InstanceConnection? available = instances.GetAvailable(instanceType);
        if (available is not null) return InstanceAllocationResult.Succeeded(available);
        if (instanceType == InstanceType.World)
            return InstanceAllocationResult.Failed("World server is unavailable.");

        await allocationLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            available = instances.GetAvailable(instanceType);
            if (available is not null) return InstanceAllocationResult.Succeeded(available);

            ServiceConnection? manager = services.GetByType(ServiceType.InstanceManager);
            if (manager is null)
                return InstanceAllocationResult.Failed("Instance Manager is unavailable.");

            string requestId = Guid.NewGuid().ToString("N");
            TaskCompletionSource<InstanceLaunchResultMessage> completion =
                new(TaskCreationOptions.RunContinuationsAsynchronously);
            if (!requests.TryAdd(requestId, completion))
                return InstanceAllocationResult.Failed("Could not allocate the instance request.");

            try
            {
                bool sent = await server.SendAsync(manager.ConnectionId, new InstanceLaunchRequestMessage
                {
                    RequestId = requestId,
                    InstanceType = instanceType
                }, cancellationToken).ConfigureAwait(false);
                if (!sent) return InstanceAllocationResult.Failed("Could not contact Instance Manager.");

                InstanceLaunchResultMessage launchResult;
                try
                {
                    launchResult = await completion.Task.WaitAsync(LaunchTimeout, cancellationToken).ConfigureAwait(false);
                }
                catch (TimeoutException)
                {
                    return InstanceAllocationResult.Failed("Instance startup timed out.");
                }

                if (!launchResult.Success || string.IsNullOrWhiteSpace(launchResult.InstanceId))
                    return InstanceAllocationResult.Failed(launchResult.Error ?? "Instance startup failed.");

                DateTimeOffset deadline = DateTimeOffset.UtcNow.Add(RegistrationTimeout);
                while (DateTimeOffset.UtcNow < deadline)
                {
                    InstanceConnection? instance = instances.GetByInstanceId(launchResult.InstanceId);
                    if (instance?.State == InstanceState.Ready && instance.Players < instance.MaxPlayers)
                        return InstanceAllocationResult.Succeeded(instance);
                    await Task.Delay(250, cancellationToken).ConfigureAwait(false);
                }

                return InstanceAllocationResult.Failed("The instance started but did not register with Master.");
            }
            finally
            {
                requests.TryRemove(requestId, out _);
            }
        }
        finally
        {
            allocationLock.Release();
        }
    }

    private Task OnLaunchResultAsync(int connectionId, InstanceLaunchResultMessage result)
    {
        ServiceConnection? service = services.GetByConnection(connectionId);
        if (service?.ServiceType != ServiceType.InstanceManager || string.IsNullOrWhiteSpace(result.RequestId))
            return Task.CompletedTask;

        if (requests.TryGetValue(result.RequestId, out TaskCompletionSource<InstanceLaunchResultMessage>? completion))
            completion.TrySetResult(result);
        return Task.CompletedTask;
    }
}

public sealed record InstanceAllocationResult(InstanceConnection? Instance, string? Error)
{
    public bool Success => Instance is not null;
    public static InstanceAllocationResult Succeeded(InstanceConnection instance) => new(instance, null);
    public static InstanceAllocationResult Failed(string error) => new(null, error);
}
