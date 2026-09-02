using System;
using System.Threading.Tasks;
using Mirror;
using MMO.Unity.Core.Protocol;
using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(NetworkIdentity))]
public class Player : Entity
{
    [SyncVar]
    public string playerName;

    [SyncVar]
    public long characterId;

    private bool travelPending;

    public static Player LocalPlayer { get; private set; }
    public string PlayerName => playerName;

    public override void OnStartLocalPlayer()
    {
        LocalPlayer = this;
        MMO_NetworkManager.singleton?.CompleteInstanceTravel();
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

    [Server]
    public void RequestInstanceTravel(InstanceType destinationType)
    {
        if (connectionToClient == null || travelPending)
            return;

        travelPending = true;
        GetComponent<PlayerMovement>()?.ServerSetTravelLocked(true);
        TargetTravelStarted(connectionToClient);
        _ = RequestTravelAsync(destinationType);
    }

    private async Task RequestTravelAsync(InstanceType destinationType)
    {
        try
        {
            MMO_NetworkManager manager = MMO_NetworkManager.singleton;
            InstanceTravelResultMessage result = manager == null
                ? new InstanceTravelResultMessage { Error = "Game server is unavailable." }
                : await manager.RequestInstanceTravelAsync(characterId, destinationType);

            if (this == null || connectionToClient == null)
                return;

            if (!result.Success)
            {
                CancelTravel(result.Error ?? "Could not enter the destination.");
                return;
            }

            TargetTravelReady(
                connectionToClient,
                result.Ticket,
                result.InstanceId,
                result.ServerHost,
                result.ServerPort,
                result.SceneName);
        }
        catch (Exception exception)
        {
            if (this == null)
                return;

            Debug.LogException(exception);
            if (connectionToClient != null)
                CancelTravel("Could not enter the destination.");
        }
    }

    [Server]
    private void CancelTravel(string error)
    {
        travelPending = false;
        GetComponent<PlayerMovement>()?.ServerSetTravelLocked(false);
        if (connectionToClient != null)
            TargetTravelFailed(connectionToClient, error);
    }

    [TargetRpc]
    private void TargetTravelStarted(NetworkConnectionToClient _)
    {
        MMO_NetworkManager.singleton?.BeginInstanceTravelLoading();
    }

    [TargetRpc]
    private void TargetTravelFailed(NetworkConnectionToClient _, string error)
    {
        Debug.LogWarning($"Instance travel failed: {error}");
        MMO_NetworkManager.singleton?.FailInstanceTravel(error);
    }

    [TargetRpc]
    private void TargetTravelReady(
        NetworkConnectionToClient _,
        string ticket,
        string destinationInstanceId,
        string serverHost,
        int serverPort,
        string sceneName)
    {
        MMO_NetworkManager.singleton?.BeginInstanceTravel(new InstanceTravelResultMessage
        {
            Success = true,
            Ticket = ticket,
            InstanceId = destinationInstanceId,
            ServerHost = serverHost,
            ServerPort = serverPort,
            SceneName = sceneName
        });
    }
}
