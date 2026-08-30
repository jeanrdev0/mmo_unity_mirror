using System.Net;

namespace MMO.Gateway.Registry;

public sealed record GatewayClientConnection(
    int ConnectionId,
    IPAddress RemoteAddress,
    DateTimeOffset ConnectedAt);
