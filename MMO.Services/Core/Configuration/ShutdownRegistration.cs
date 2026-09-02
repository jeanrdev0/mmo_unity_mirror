using System.Runtime.InteropServices;

namespace MMO.Core.Configuration;

public sealed class ShutdownRegistration : IDisposable
{
    private readonly CancellationTokenSource cancellation;
    private readonly PosixSignalRegistration? terminationSignal;
    private int disposed;

    public ShutdownRegistration(CancellationTokenSource cancellation)
    {
        this.cancellation = cancellation;
        Console.CancelKeyPress += HandleCancelKeyPress;

        if (!OperatingSystem.IsWindows())
        {
            terminationSignal = PosixSignalRegistration.Create(
                PosixSignal.SIGTERM,
                context =>
                {
                    context.Cancel = true;
                    RequestShutdown();
                });
        }
    }

    private void HandleCancelKeyPress(object? sender, ConsoleCancelEventArgs eventArgs)
    {
        eventArgs.Cancel = true;
        RequestShutdown();
    }

    private void RequestShutdown()
    {
        if (!cancellation.IsCancellationRequested)
            cancellation.Cancel();
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0)
            return;

        Console.CancelKeyPress -= HandleCancelKeyPress;
        terminationSignal?.Dispose();
    }
}
