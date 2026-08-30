using MMO.Core.Enums;

namespace MMO.MasterServer.Registry;

public sealed record ServiceConnection(int ConnectionId, string ServiceId, ServiceType ServiceType);
