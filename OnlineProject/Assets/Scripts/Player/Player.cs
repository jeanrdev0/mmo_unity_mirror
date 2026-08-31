using Mirror;
using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(NetworkIdentity))]
public class Player : Entity
{
    [SyncVar]
    public string playerName;

    public static Player LocalPlayer { get; private set; }
    public string PlayerName => playerName;

    public override void OnStartLocalPlayer()
    {
        LocalPlayer = this;
    }

    public override void OnStopLocalPlayer()
    {
        if (LocalPlayer == this)
            LocalPlayer = null;

        base.OnStopLocalPlayer();
    }

    void OnDestroy()
    {
        if (LocalPlayer == this)
            LocalPlayer = null;
    }
}
