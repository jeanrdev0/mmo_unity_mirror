using MMO.Core.Enums;

namespace MMO.InstanceManager.Services;

public interface IInstanceLauncher : IAsyncDisposable
{
    Task<InstanceLaunchOutcome> LaunchAsync(
        InstanceType instanceType,
        CancellationToken cancellationToken);
}
