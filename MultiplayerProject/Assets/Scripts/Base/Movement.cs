using Mirror;
using UnityEngine;

public enum MovementState : byte
{
    Idle,
    Running,
    Airborne,
    Flying
}

public abstract class Movement : NetworkBehaviour
{
    public abstract Vector3 Velocity { get; }
    public abstract bool IsMoving { get; }
    public abstract float Speed { get; }
    public abstract MovementState State { get; }
    public abstract bool IsGrounded { get; }
    public abstract bool IsFlying { get; }

    public abstract bool ServerMoveTo(Vector3 destination);

    public abstract void ServerStop();

    public abstract bool ServerWarp(Vector3 destination);

    public abstract void ServerSetSpeed(float speed);
}
