using MMO.Core.Enums;
using MMO.Core.Messages;
using MMO.Core.Networking;
using MMO.InstanceManager.Registry;
using MMO.InstanceManager.Services;

namespace MMO.InstanceManager.Handlers;

public sealed class InstanceLaunchHandler(
    SocketClient masterClient,
    InstanceRegistry registry,
    InstanceProcessLauncher launcher,
    CancellationToken shutdownToken)
{
    private readonly SemaphoreSlim launchLock = new(1, 1);

    public void Register() => masterClient.RegisterHandler<InstanceLaunchRequestMessage>(LaunchAsync);

    private async Task LaunchAsync(InstanceLaunchRequestMessage request)
    {
        InstanceLaunchResultMessage result = new() { RequestId = request.RequestId };
        if (string.IsNullOrWhiteSpace(request.RequestId) || request.InstanceType == InstanceType.World)
        {
            result.Error = "Invalid instance launch request.";
            await masterClient.SendAsync(result, shutdownToken).ConfigureAwait(false);
            return;
        }

        await launchLock.WaitAsync(shutdownToken).ConfigureAwait(false);
        try
        {
            ManagedInstance? available = registry.GetAvailable(request.InstanceType);
            if (available is not null)
            {
                result.Success = true;
                result.InstanceId = available.InstanceId;
            }
            else
            {
                InstanceLaunchOutcome outcome = await launcher
                    .LaunchAsync(request.InstanceType, shutdownToken)
                    .ConfigureAwait(false);
                result.Success = outcome.Success;
                result.InstanceId = outcome.InstanceId;
                result.Error = outcome.Error;
            }
        }
        catch (OperationCanceledException) when (shutdownToken.IsCancellationRequested)
        {
            return;
        }
        catch (Exception exception)
        {
            result.Error = $"Instance launch failed: {exception.Message}";
        }
        finally
        {
            launchLock.Release();
        }

        await masterClient.SendAsync(result, shutdownToken).ConfigureAwait(false);
    }
}
