namespace MMO.Gateway.Registry;

public sealed class MasterConnectionState
{
    private int registered;

    public bool IsRegistered => Volatile.Read(ref registered) != 0;

    public void MarkRegistered() => Volatile.Write(ref registered, 1);
    public void MarkDisconnected() => Volatile.Write(ref registered, 0);
}
