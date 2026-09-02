using Mirror;
using MMO.Unity.Core.Protocol;
using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(Collider))]
public sealed class InstancePortal : MonoBehaviour
{
    [SerializeField] private InstanceType destinationType = InstanceType.Dungeon;
    private void OnTriggerEnter(Collider other)
    {
        if (!NetworkServer.active)
            return;

        Player player = other.GetComponentInParent<Player>();
        if (player == null || player.connectionToClient == null)
            return;

        player.RequestInstanceTravel(destinationType);
    }

    private void OnValidate()
    {
        Collider portalCollider = GetComponent<Collider>();
        if (portalCollider != null)
            portalCollider.isTrigger = true;
    }
}
