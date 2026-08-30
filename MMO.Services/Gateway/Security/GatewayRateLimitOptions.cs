namespace MMO.Gateway.Security;

public sealed class GatewayRateLimitOptions
{
    public int MaxConnections { get; init; } = 10_000;
    public int MaxConnectionsPerIp { get; init; } = 10;
    public int MaxPacketsPerSecond { get; init; } = 10;
    public int MaxBytesPerSecond { get; init; } = 256 * 1024;
}
