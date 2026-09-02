using MMO.Core.Enums;

namespace MMO.MasterServer.Registry;

public sealed class ServiceRegistry
{
    private readonly object syncRoot = new();
    private readonly Dictionary<int, ServiceConnection> byConnection = [];
    private readonly Dictionary<string, ServiceConnection> byServiceId = new(StringComparer.OrdinalIgnoreCase);

    public bool TryRegister(int connectionId, string serviceId, ServiceType serviceType, out ServiceConnection? service)
    {
        service = null;
        if (string.IsNullOrWhiteSpace(serviceId)) return false;
        serviceId = serviceId.Trim();

        lock (syncRoot)
        {
            if (byServiceId.TryGetValue(serviceId, out ServiceConnection? existing))
            {
                if (existing.ConnectionId == connectionId && existing.ServiceType == serviceType)
                {
                    service = existing;
                    return true;
                }
                return false;
            }

            if (byConnection.TryGetValue(connectionId, out ServiceConnection? previous))
                byServiceId.Remove(previous.ServiceId);

            service = new ServiceConnection(connectionId, serviceId, serviceType);
            byConnection[connectionId] = service;
            byServiceId[serviceId] = service;
            return true;
        }
    }

    public ServiceConnection? Remove(int connectionId)
    {
        lock (syncRoot)
        {
            if (!byConnection.Remove(connectionId, out ServiceConnection? service)) return null;
            byServiceId.Remove(service.ServiceId);
            return service;
        }
    }

    public ServiceConnection? GetByConnection(int connectionId)
    {
        lock (syncRoot)
            return byConnection.GetValueOrDefault(connectionId);
    }

    public ServiceConnection? GetByType(ServiceType serviceType)
    {
        lock (syncRoot)
            return byConnection.Values.FirstOrDefault(service => service.ServiceType == serviceType);
    }
}
