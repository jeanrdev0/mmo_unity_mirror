using System;
using Mirror;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

[DisallowMultipleComponent]
[RequireComponent(typeof(NetworkIdentity))]
[RequireComponent(typeof(NetworkTransformUnreliable))]
[RequireComponent(typeof(CharacterController))]
public sealed class PlayerMovement : Movement
{
    private const float InputSendRate = 30f;

    [Header("Input Actions")]
    [SerializeField] InputActionAsset inputActions = null;
    [SerializeField] string moveActionName = "Player/Move";
    [SerializeField] string jumpActionName = "Player/Jump";
    [SerializeField] string descendActionName = "Player/Crouch";

    [Header("Ground Movement")]
    [SerializeField, Min(0f)] float moveSpeed = 7f;
    [SerializeField, Range(0.1f, 1f)] float backwardSpeedMultiplier = 0.5f;
    [SerializeField, Range(0f, 1f)] float airControl = 0.1f;
    [SerializeField, Min(0f)] float rotationSharpness = 18f;
    [SerializeField] Camera movementCamera;
    [SerializeField] PlayerCamera playerCamera;

    [Header("Jump and Fall")]
    [SerializeField, Min(0f)] float jumpHeight = 1.35f;
    [SerializeField] float gravity = -28f;
    [SerializeField, Min(0f)] float terminalFallSpeed = 50f;
    [SerializeField, Min(0f)] float groundedForce = 2f;
    [SerializeField, Min(0f)] float coyoteTime = 0.12f;
    [SerializeField, Min(0f)] float jumpBufferTime = 0.12f;

    /* Point-and-click movement disabled. Kept here for easy restoration.
    [Header("Point and Click")]
    [SerializeField] bool pointAndClickEnabled = true;
    [SerializeField] LayerMask pointAndClickGroundLayers = 1 << 3;
    [SerializeField, Min(1f)] float maxClickRayDistance = 1000f;
    [SerializeField, Min(0f)] float clickDragThreshold = 12f;
    [SerializeField, Min(0f)] float maximumClickDistance = 100f;
    [SerializeField, Min(0.05f)] float clickRequestInterval = 0.1f;
    */

    [Header("Server Navigation")]
    [SerializeField, Min(0.01f)] float navMeshSampleRadius = 2f;
    [SerializeField, Min(0.01f)] float cornerReachDistance = 0.3f;
    [SerializeField, Min(0.01f)] float stoppingDistance = 0.18f;
    [SerializeField, Min(0.01f)] float slowdownDistance = 1.25f;
    [SerializeField] int navMeshAreaMask = NavMesh.AllAreas;

    [Header("Future Flight")]
    [SerializeField, Min(0f)] float flightSpeed = 9f;
    [SerializeField, Min(0f)] float flightVerticalSpeed = 6f;
    [SerializeField, Min(0f)] float flightAcceleration = 30f;

    [Header("Input Network")]
    [SerializeField, Min(0.1f)] float serverInputTimeout = 0.5f;
    [SerializeField, Range(0.01f, 0.2f)] float minimumServerInputInterval = 0.015f;
    [SerializeField, Min(0.05f)] float minimumJumpRequestInterval = 0.1f;

    [Header("Prediction and Reconciliation")]
    [SerializeField, Range(5f, 60f)] float reconciliationRate = 20f;
    [SerializeField, Min(0f)] float reconciliationDeadZone = 0.08f;
    [SerializeField, Min(0.01f)] float hardSnapDistance = 1.5f;
    [SerializeField, Min(0f)] float correctionSpeed = 10f;
    [SerializeField, Min(0f)] float rotationCorrectionSharpness = 16f;
    [SerializeField, Min(0.01f)] float remoteTeleportDistance = 5f;

    [SyncVar(hook = nameof(OnReplicatedSpeedChanged))]
    float replicatedMoveSpeed = 7f;

    [SyncVar(hook = nameof(OnAuthoritativeStateChanged))]
    MovementState authoritativeState = MovementState.Idle;

    [SyncVar(hook = nameof(OnAuthoritativeFlyingChanged))]
    bool authoritativeFlying;

    [SyncVar(hook = nameof(OnTravelLockedChanged))]
    bool travelLocked;

    CharacterController characterController;
    NetworkTransformBase networkTransform;
    InputAction moveAction;
    InputAction jumpAction;
    InputAction descendAction;

    Vector3 planarVelocity;
    float verticalVelocity;
    float coyoteTimer;
    float jumpBufferTimer;
    MovementState predictedState;

    Vector3 localDesiredDirection;
    Vector3 localFacingDirection;
    bool localJumpHeld;
    bool localDescendHeld;
    double nextInputSendTime;
    uint localInputSequence;

    Vector3 serverDesiredDirection;
    Vector3 serverFacingDirection;
    bool serverJumpHeld;
    bool serverDescendHeld;
    bool serverJumpQueued;
    double lastServerInputTime;
    double nextAcceptedInputTime;
    double nextAcceptedJumpTime;
    double nextReconciliationTime;
    // double nextClickRequestTime; // Point-and-click disabled.
    uint lastProcessedInputSequence;
    bool serverFlightAllowed;

    NavMeshPath localNavMeshPath;
    Vector3[] localPathCorners = Array.Empty<Vector3>();
    int localPathCornerIndex;
    bool hasLocalPath;
    bool localPathCancelable;
    // bool clickCandidate;          // Point-and-click disabled.
    // Vector2 clickStartPosition;   // Point-and-click disabled.

    NavMeshPath serverNavMeshPath;
    Vector3[] serverPathCorners = Array.Empty<Vector3>();
    int serverPathCornerIndex;
    bool hasServerPath;
    bool serverPathCancelable;

    Vector3 predictionCorrection;
    Quaternion authoritativeRotationTarget;
    bool hasRotationCorrection;

    Vector3 remoteVelocity;
    Vector3 previousRemotePosition;
    GameObject cachedUiSelection;
    bool cachedUiSelectionBlocksInput;

    public event Action<MovementState, MovementState> MovementStateChanged;

    Vector3 AppliedVelocity => planarVelocity + Vector3.up * verticalVelocity;
    bool IsSimulationGrounded => !authoritativeFlying && characterController != null && characterController.isGrounded;

    public override Vector3 Velocity
    {
        get
        {
            if (!isServer && !isLocalPlayer)
                return remoteVelocity;

            float visibleVerticalVelocity = IsSimulationGrounded && verticalVelocity < 0f
                ? 0f
                : verticalVelocity;
            return planarVelocity + Vector3.up * visibleVerticalVelocity;
        }
    }

    public override bool IsMoving => Velocity.sqrMagnitude > 0.001f;
    public override float Speed => replicatedMoveSpeed;
    public override MovementState State => isLocalPlayer && !isServer ? predictedState : authoritativeState;
    public override bool IsGrounded => State != MovementState.Airborne && State != MovementState.Flying;
    public override bool IsFlying => State == MovementState.Flying;
    public bool ServerFlightAllowed => serverFlightAllowed;
    public bool HasClickDestination => hasLocalPath || hasServerPath;
    public bool InputBlocked { get; set; }

    void Reset()
    {
        syncDirection = SyncDirection.ServerToClient;
        NetworkTransformBase transformSync = GetComponent<NetworkTransformBase>();
        if (transformSync != null)
            transformSync.syncDirection = SyncDirection.ServerToClient;
    }

    void Awake()
    {
        characterController = GetComponent<CharacterController>();
        networkTransform = GetComponent<NetworkTransformBase>();
        playerCamera = playerCamera != null ? playerCamera : GetComponent<PlayerCamera>();
        if (enabled && networkTransform != null)
        {
            networkTransform.syncDirection = SyncDirection.ServerToClient;
            if (networkTransform.target == null)
                networkTransform.target = transform;
        }

        if (enabled)
            syncDirection = SyncDirection.ServerToClient;
        localNavMeshPath = new NavMeshPath();
        serverNavMeshPath = new NavMeshPath();
        previousRemotePosition = transform.position;
        authoritativeRotationTarget = transform.rotation;
        localFacingDirection = transform.forward;
        serverFacingDirection = transform.forward;
    }

    public override void OnStartServer()
    {
        if (!enabled)
            return;

        characterController.enabled = true;
        replicatedMoveSpeed = moveSpeed;
        planarVelocity = Vector3.zero;
        verticalVelocity = -groundedForce;
        lastServerInputTime = NetworkTime.time;
        nextReconciliationTime = NetworkTime.time;

        if (networkTransform != null)
            networkTransform.enabled = true;
    }

    public override void OnStartClient()
    {
        if (!enabled)
            return;

        previousRemotePosition = transform.position;
        remoteVelocity = Vector3.zero;

        if (!isServer && !isLocalPlayer)
            characterController.enabled = false;
    }

    public override void OnStartLocalPlayer()
    {
        if (!enabled)
            return;

        movementCamera = movementCamera != null ? movementCamera : Camera.main;
        EnableInputActions();
        predictedState = authoritativeState;

        if (!isServer)
        {
            characterController.enabled = true;
            planarVelocity = Vector3.zero;
            verticalVelocity = -groundedForce;

            // Server snapshots still reach this component, but its interpolation
            // Update must not overwrite owner-side prediction.
            if (networkTransform != null)
                networkTransform.enabled = false;
        }
    }

    public override void OnStopLocalPlayer()
    {
        if (!enabled)
            return;

        DisableInputActions();
        CancelLocalPath(false);
        if (networkTransform != null && !isServer)
            networkTransform.enabled = true;
        base.OnStopLocalPlayer();
    }

    void Update()
    {
        float deltaTime = Time.deltaTime;

        if (isLocalPlayer)
            UpdateLocalInput(deltaTime);

        if (isServer)
            UpdateServerSimulation(deltaTime);
        else if (isLocalPlayer && characterController.enabled)
        {
            SimulateMovement(
                localDesiredDirection,
                localFacingDirection,
                false,
                localJumpHeld,
                localDescendHeld,
                deltaTime,
                false);
            ApplyPredictionCorrection(deltaTime);
        }
    }

    void LateUpdate()
    {
        if (isServer || isLocalPlayer)
            return;

        float deltaTime = Time.deltaTime;
        if (deltaTime <= 0f)
            return;

        Vector3 positionDelta = transform.position - previousRemotePosition;
        previousRemotePosition = transform.position;
        if (positionDelta.sqrMagnitude >= remoteTeleportDistance * remoteTeleportDistance)
        {
            remoteVelocity = Vector3.zero;
            return;
        }

        float smoothing = 1f - Mathf.Exp(-15f * deltaTime);
        remoteVelocity = Vector3.Lerp(remoteVelocity, positionDelta / deltaTime, smoothing);
        if (authoritativeState == MovementState.Idle && positionDelta.sqrMagnitude < 0.0001f)
            remoteVelocity = Vector3.zero;
    }

    void UpdateLocalInput(float deltaTime)
    {
        // UpdatePointAndClickInput(); // Point-and-click disabled.

        bool inputBlocked = InputBlocked || travelLocked || IsTypingInUi();
        Vector2 moveInput = inputBlocked ? Vector2.zero : ReadMoveInput();
        bool hasManualInput = moveInput.sqrMagnitude > 0.0001f;

        /* Point-and-click destinations no longer compete with manual movement.
        if (hasManualInput && hasLocalPath && localPathCancelable)
        {
            CancelLocalPath(false);
            if (isServer)
                CancelServerPath();
            else
                CmdCancelPointDestination();
        }
        */

        localFacingDirection = GetMovementFacingDirection();
        localDesiredDirection = hasLocalPath
            ? GetLocalPathDirection()
            : hasManualInput ? GetFacingRelativeDirection(moveInput, localFacingDirection) : Vector3.zero;
        localJumpHeld = !inputBlocked && IsJumpHeld();
        localDescendHeld = !inputBlocked && IsDescendHeld();
        bool jumpPressed = !inputBlocked && WasJumpPressedThisFrame();

        if (isServer)
        {
            ApplyServerInput(localDesiredDirection, localFacingDirection, localJumpHeld, localDescendHeld, ++localInputSequence);
            if (jumpPressed)
                serverJumpQueued = true;
        }
        else
        {
            SendInputIfNeeded();
            if (jumpPressed)
                CmdRequestJump(localInputSequence);

            // Prediction applies jump immediately instead of waiting for the command round trip.
            if (jumpPressed)
                jumpBufferTimer = jumpBufferTime;
        }
    }

    void SendInputIfNeeded()
    {
        double now = NetworkTime.time;
        if (now < nextInputSendTime)
            return;

        nextInputSendTime = now + 1d / InputSendRate;
        CmdSubmitInput(localDesiredDirection, localFacingDirection, localJumpHeld, localDescendHeld, ++localInputSequence);
    }

    [Command(channel = Channels.Unreliable)]
    void CmdSubmitInput(
        Vector3 desiredDirection,
        Vector3 facingDirection,
        bool jumpHeld,
        bool descendHeld,
        uint sequence)
    {
        if (travelLocked)
            return;

        double now = NetworkTime.time;
        if (now < nextAcceptedInputTime || !IsFinite(desiredDirection) || !IsFinite(facingDirection))
            return;

        nextAcceptedInputTime = now + minimumServerInputInterval;
        ApplyServerInput(desiredDirection, facingDirection, jumpHeld, descendHeld, sequence);
    }

    [Command]
    void CmdRequestJump(uint sequence)
    {
        if (travelLocked)
            return;

        double now = NetworkTime.time;
        if (now < nextAcceptedJumpTime)
            return;

        nextAcceptedJumpTime = now + minimumJumpRequestInterval;
        lastProcessedInputSequence = Math.Max(lastProcessedInputSequence, sequence);
        serverJumpQueued = true;
        lastServerInputTime = now;
    }

    void ApplyServerInput(
        Vector3 desiredDirection,
        Vector3 facingDirection,
        bool jumpHeld,
        bool descendHeld,
        uint sequence)
    {
        desiredDirection.y = 0f;
        serverDesiredDirection = Vector3.ClampMagnitude(desiredDirection, 1f);
        facingDirection.y = 0f;
        if (facingDirection.sqrMagnitude > 0.0001f)
            serverFacingDirection = facingDirection.normalized;
        serverJumpHeld = jumpHeld;
        serverDescendHeld = descendHeld;
        lastProcessedInputSequence = sequence;
        lastServerInputTime = NetworkTime.time;
    }

    [Server]
    void UpdateServerSimulation(float deltaTime)
    {
        if (travelLocked)
        {
            serverDesiredDirection = Vector3.zero;
            serverJumpHeld = false;
            serverDescendHeld = false;
            serverJumpQueued = false;
            CancelServerPath();
        }

        if (NetworkTime.time - lastServerInputTime > serverInputTimeout)
        {
            serverDesiredDirection = Vector3.zero;
            serverJumpHeld = false;
            serverDescendHeld = false;
        }

        Vector3 desiredDirection = hasServerPath
            ? GetServerPathDirection()
            : serverDesiredDirection;
        Vector3 facingDirection = hasServerPath && desiredDirection.sqrMagnitude > 0.0001f
            ? desiredDirection.normalized
            : serverFacingDirection;
        bool jumpPressed = serverJumpQueued;
        serverJumpQueued = false;

        SimulateMovement(
            desiredDirection,
            facingDirection,
            jumpPressed,
            serverJumpHeld,
            serverDescendHeld,
            deltaTime,
            true);

        if (connectionToClient != null && NetworkTime.time >= nextReconciliationTime)
        {
            nextReconciliationTime = NetworkTime.time + 1d / reconciliationRate;
            TargetReconcile(
                transform.position,
                transform.rotation,
                planarVelocity,
                verticalVelocity,
                authoritativeState,
                authoritativeFlying,
                lastProcessedInputSequence);
        }
    }

    void SimulateMovement(
        Vector3 desiredDirection,
        Vector3 facingDirection,
        bool jumpPressed,
        bool jumpHeld,
        bool descendHeld,
        float deltaTime,
        bool authoritative)
    {
        if (authoritativeFlying)
        {
            float verticalInput = (jumpHeld ? 1f : 0f) - (descendHeld ? 1f : 0f);
            RotateTowards(facingDirection, deltaTime);
            planarVelocity = Vector3.MoveTowards(
                planarVelocity,
                desiredDirection * flightSpeed,
                flightAcceleration * deltaTime);
            verticalVelocity = Mathf.MoveTowards(
                verticalVelocity,
                verticalInput * flightVerticalSpeed,
                flightAcceleration * deltaTime);
            characterController.Move(AppliedVelocity * deltaTime);
            SetSimulationState(MovementState.Flying, authoritative);
            return;
        }

        bool groundedBeforeMove = characterController.isGrounded;
        coyoteTimer = groundedBeforeMove ? coyoteTime : Mathf.Max(0f, coyoteTimer - deltaTime);
        if (jumpPressed)
            jumpBufferTimer = jumpBufferTime;
        else
            jumpBufferTimer = Mathf.Max(0f, jumpBufferTimer - deltaTime);

        RotateTowards(facingDirection, deltaTime);
        Vector3 targetVelocity = desiredDirection * replicatedMoveSpeed;
        if (groundedBeforeMove)
        {
            // Ground movement is intentionally immediate and has no acceleration.
            planarVelocity = targetVelocity;
        }
        else if (desiredDirection.sqrMagnitude > 0.0001f)
        {
            // Preserve jump momentum while allowing only a small trajectory correction.
            float airControlT = 1f - Mathf.Exp(-airControl * deltaTime);
            planarVelocity = Vector3.Lerp(planarVelocity, targetVelocity, airControlT);
        }

        if (groundedBeforeMove && verticalVelocity < 0f)
            verticalVelocity = -groundedForce;

        if (jumpBufferTimer > 0f && coyoteTimer > 0f)
        {
            verticalVelocity = Mathf.Sqrt(jumpHeight * -2f * gravity);
            jumpBufferTimer = 0f;
            coyoteTimer = 0f;
        }
        else
        {
            verticalVelocity = Mathf.Max(verticalVelocity + gravity * deltaTime, -terminalFallSpeed);
        }

        CollisionFlags collisions = characterController.Move(AppliedVelocity * deltaTime);
        bool groundedAfterMove = (collisions & CollisionFlags.Below) != 0 || characterController.isGrounded;
        if (groundedAfterMove && verticalVelocity < 0f)
            verticalVelocity = -groundedForce;
        else if ((collisions & CollisionFlags.Above) != 0 && verticalVelocity > 0f)
            verticalVelocity = 0f;

        MovementState state = !groundedAfterMove
            ? MovementState.Airborne
            : planarVelocity.sqrMagnitude > 0.01f ? MovementState.Running : MovementState.Idle;
        SetSimulationState(state, authoritative);
    }

    void SetSimulationState(MovementState state, bool authoritative)
    {
        if (authoritative)
        {
            if (authoritativeState != state)
                authoritativeState = state;
        }
        else
        {
            predictedState = state;
        }
    }

    [TargetRpc(channel = Channels.Unreliable)]
    void TargetReconcile(
        Vector3 serverPosition,
        Quaternion serverRotation,
        Vector3 serverPlanarVelocity,
        float serverVerticalVelocity,
        MovementState serverState,
        bool serverFlying,
        uint acknowledgedInputSequence)
    {
        if (isServer || !isLocalPlayer || !IsFinite(serverPosition))
            return;

        Vector3 error = serverPosition - transform.position;
        if (error.sqrMagnitude >= hardSnapDistance * hardSnapDistance)
        {
            TeleportLocal(serverPosition, serverRotation);
            predictionCorrection = Vector3.zero;
            planarVelocity = serverPlanarVelocity;
            verticalVelocity = serverVerticalVelocity;
        }
        else if (error.sqrMagnitude > reconciliationDeadZone * reconciliationDeadZone)
        {
            predictionCorrection = error;
            planarVelocity = Vector3.Lerp(planarVelocity, serverPlanarVelocity, 0.35f);
            verticalVelocity = Mathf.Lerp(verticalVelocity, serverVerticalVelocity, 0.35f);
        }
        else
        {
            predictionCorrection = Vector3.zero;
        }

        authoritativeRotationTarget = serverRotation;
        hasRotationCorrection = true;
        authoritativeFlying = serverFlying;
        predictedState = serverState;

        // Kept for diagnostics and future full input replay.
        _ = acknowledgedInputSequence;
    }

    void ApplyPredictionCorrection(float deltaTime)
    {
        if (predictionCorrection.sqrMagnitude > 0.000001f)
        {
            Vector3 correctionStep = Vector3.MoveTowards(
                Vector3.zero,
                predictionCorrection,
                correctionSpeed * deltaTime);
            characterController.Move(correctionStep);
            predictionCorrection -= correctionStep;
        }

        if (!hasRotationCorrection)
            return;

        float rotationT = 1f - Mathf.Exp(-rotationCorrectionSharpness * deltaTime);
        transform.rotation = Quaternion.Slerp(transform.rotation, authoritativeRotationTarget, rotationT);
        if (Quaternion.Angle(transform.rotation, authoritativeRotationTarget) < 0.1f)
            hasRotationCorrection = false;
    }

    [Server]
    public override bool ServerMoveTo(Vector3 destination)
    {
        if (travelLocked)
            return false;

        if (!TryCalculateServerPath(destination, false, out Vector3 validDestination))
            return false;

        if (connectionToClient != null)
            TargetSetServerPath(validDestination, false);
        return true;
    }

    [Server]
    public override void ServerStop()
    {
        CancelServerPath();
        serverDesiredDirection = Vector3.zero;
        serverJumpHeld = false;
        serverDescendHeld = false;
        serverJumpQueued = false;
        planarVelocity = Vector3.zero;
        if (!authoritativeFlying)
            verticalVelocity = -groundedForce;

        if (connectionToClient != null)
            TargetStopMovement();
    }

    [Server]
    public void ServerSetTravelLocked(bool locked)
    {
        if (travelLocked == locked)
            return;

        travelLocked = locked;
        if (locked)
            ServerStop();
    }

    [Server]
    public override bool ServerWarp(Vector3 destination)
    {
        if (!IsFinite(destination) ||
            !NavMesh.SamplePosition(destination, out NavMeshHit hit,
                navMeshSampleRadius, navMeshAreaMask))
            return false;

        CancelServerPath();
        TeleportLocal(hit.position, transform.rotation);
        planarVelocity = Vector3.zero;
        verticalVelocity = authoritativeFlying ? 0f : -groundedForce;

        if (networkTransform != null)
            networkTransform.ServerTeleport(hit.position, transform.rotation);
        if (connectionToClient != null)
            TargetResetPrediction(hit.position, transform.rotation, authoritativeFlying);
        return true;
    }

    [Server]
    public override void ServerSetSpeed(float speed)
    {
        if (!float.IsFinite(speed))
            return;

        replicatedMoveSpeed = Mathf.Max(0f, speed);
        moveSpeed = replicatedMoveSpeed;
    }

    [Server]
    public void ServerSetFlightPermission(bool allowed, bool enableFlight = false)
    {
        serverFlightAllowed = allowed;
        authoritativeFlying = allowed && enableFlight;
        verticalVelocity = authoritativeFlying ? 0f : -groundedForce;
    }

    [TargetRpc]
    void TargetSetServerPath(Vector3 destination, bool cancelable)
    {
        if (isLocalPlayer && TrySetLocalWorldDestination(destination))
            localPathCancelable = cancelable;
    }

    [TargetRpc]
    void TargetStopMovement()
    {
        if (!isLocalPlayer)
            return;

        CancelLocalPath(false);
        planarVelocity = Vector3.zero;
        verticalVelocity = authoritativeFlying ? 0f : -groundedForce;
        predictionCorrection = Vector3.zero;
    }

    [TargetRpc]
    void TargetResetPrediction(Vector3 position, Quaternion rotation, bool flying)
    {
        if (!isLocalPlayer)
            return;

        CancelLocalPath(false);
        TeleportLocal(position, rotation);
        authoritativeFlying = flying;
        planarVelocity = Vector3.zero;
        verticalVelocity = flying ? 0f : -groundedForce;
        predictionCorrection = Vector3.zero;
    }

    /* Point-and-click movement disabled.
    void UpdatePointAndClickInput()
    {
        Mouse mouse = Mouse.current;
        if (!pointAndClickEnabled || authoritativeFlying || mouse == null)
        {
            clickCandidate = false;
            return;
        }

        Vector2 mousePosition = mouse.position.ReadValue();
        if (mouse.leftButton.wasPressedThisFrame)
        {
            clickStartPosition = mousePosition;
            clickCandidate = !InputBlocked && !IsTypingInUi() && !IsPointerOverUi() &&
                             !mouse.rightButton.isPressed;
        }

        if (clickCandidate && mouse.leftButton.isPressed &&
            Vector2.Distance(clickStartPosition, mousePosition) > clickDragThreshold)
            clickCandidate = false;

        if (!mouse.leftButton.wasReleasedThisFrame)
            return;

        bool shouldMove = clickCandidate && !IsPointerOverUi();
        clickCandidate = false;
        if (shouldMove)
            TryRequestPointDestination(mousePosition);
    }

    void TryRequestPointDestination(Vector2 screenPosition)
    {
        if (movementCamera == null)
            movementCamera = Camera.main;
        if (movementCamera == null)
            return;

        Ray ray = movementCamera.ScreenPointToRay(screenPosition);
        if (!Physics.Raycast(ray, out RaycastHit hit, maxClickRayDistance,
                pointAndClickGroundLayers, QueryTriggerInteraction.Ignore) ||
            !TrySetLocalWorldDestination(hit.point))
            return;

        localPathCancelable = true;
        if (isServer)
        {
            Vector3 delta = hit.point - transform.position;
            if (delta.sqrMagnitude <= maximumClickDistance * maximumClickDistance)
                TryCalculateServerPath(hit.point, true, out _);
        }
        else
        {
            CmdRequestPointDestination(hit.point);
        }
    }

    [Command]
    void CmdRequestPointDestination(Vector3 destination)
    {
        double now = NetworkTime.time;
        if (now < nextClickRequestTime || !IsFinite(destination))
            return;

        nextClickRequestTime = now + clickRequestInterval;
        Vector3 delta = destination - transform.position;
        if (delta.sqrMagnitude <= maximumClickDistance * maximumClickDistance)
            TryCalculateServerPath(destination, true, out _);
    }

    [Command]
    void CmdCancelPointDestination()
    {
        if (serverPathCancelable)
            CancelServerPath();
    }

    */

    bool TrySetLocalWorldDestination(Vector3 destination)
    {
        if (!TryCalculatePath(transform.position, destination, localNavMeshPath, out Vector3 validDestination))
            return false;

        Vector3[] corners = localNavMeshPath.corners;
        if (corners.Length < 2)
            return false;

        localPathCorners = corners;
        localPathCornerIndex = 1;
        hasLocalPath = true;
        _ = validDestination;
        return true;
    }

    [Server]
    bool TryCalculateServerPath(Vector3 destination, bool cancelable, out Vector3 validDestination)
    {
        validDestination = default;
        if (!TryCalculatePath(transform.position, destination, serverNavMeshPath, out validDestination))
            return false;

        Vector3[] corners = serverNavMeshPath.corners;
        if (corners.Length < 2)
            return false;

        serverPathCorners = corners;
        serverPathCornerIndex = 1;
        hasServerPath = true;
        serverPathCancelable = cancelable;
        return true;
    }

    bool TryCalculatePath(Vector3 start, Vector3 destination, NavMeshPath path, out Vector3 validDestination)
    {
        validDestination = default;
        if (!IsFinite(destination) ||
            !NavMesh.SamplePosition(start, out NavMeshHit startHit, navMeshSampleRadius, navMeshAreaMask) ||
            !NavMesh.SamplePosition(destination, out NavMeshHit destinationHit, navMeshSampleRadius, navMeshAreaMask))
            return false;

        path.ClearCorners();
        if (!NavMesh.CalculatePath(startHit.position, destinationHit.position,
                navMeshAreaMask, path) || path.status != NavMeshPathStatus.PathComplete)
            return false;

        validDestination = destinationHit.position;
        return true;
    }

    Vector3 GetLocalPathDirection()
    {
        Vector3 direction = GetPathDirection(
            transform.position,
            localPathCorners,
            ref localPathCornerIndex,
            out bool finished);
        if (finished)
            CancelLocalPath(false);
        return direction;
    }

    [Server]
    Vector3 GetServerPathDirection()
    {
        Vector3 direction = GetPathDirection(
            transform.position,
            serverPathCorners,
            ref serverPathCornerIndex,
            out bool finished);
        if (finished)
        {
            CancelServerPath();
            if (connectionToClient != null)
                TargetStopServerPath();
        }
        return direction;
    }

    Vector3 GetPathDirection(
        Vector3 position,
        Vector3[] corners,
        ref int cornerIndex,
        out bool finished)
    {
        while (cornerIndex < corners.Length)
        {
            bool finalCorner = cornerIndex == corners.Length - 1;
            Vector3 toCorner = corners[cornerIndex] - position;
            toCorner.y = 0f;
            float reachDistance = finalCorner ? stoppingDistance : cornerReachDistance;
            if (toCorner.sqrMagnitude <= reachDistance * reachDistance)
            {
                cornerIndex++;
                continue;
            }

            finished = false;
            float inputScale = finalCorner
                ? Mathf.Clamp01(toCorner.magnitude / slowdownDistance)
                : 1f;
            return toCorner.normalized * inputScale;
        }

        finished = true;
        return Vector3.zero;
    }

    void CancelLocalPath(bool notifyServer)
    {
        bool wasCancelable = localPathCancelable;
        hasLocalPath = false;
        localPathCancelable = false;
        localPathCorners = Array.Empty<Vector3>();
        localPathCornerIndex = 0;

        /* Point-and-click cancellation disabled.
        if (notifyServer && wasCancelable && !isServer)
            CmdCancelPointDestination();
        */
        _ = notifyServer;
        _ = wasCancelable;
    }

    [Server]
    void CancelServerPath()
    {
        hasServerPath = false;
        serverPathCancelable = false;
        serverPathCorners = Array.Empty<Vector3>();
        serverPathCornerIndex = 0;
    }

    [TargetRpc]
    void TargetStopServerPath()
    {
        if (isLocalPlayer)
            CancelLocalPath(false);
    }

    void TeleportLocal(Vector3 position, Quaternion rotation)
    {
        bool wasEnabled = characterController != null && characterController.enabled;
        if (wasEnabled)
            characterController.enabled = false;
        transform.SetPositionAndRotation(position, rotation);
        if (wasEnabled)
            characterController.enabled = true;
    }

    void EnableInputActions()
    {
        if (inputActions == null)
            return;

        moveAction = inputActions.FindAction(moveActionName, false);
        jumpAction = inputActions.FindAction(jumpActionName, false);
        descendAction = inputActions.FindAction(descendActionName, false);
        moveAction?.Enable();
        jumpAction?.Enable();
        descendAction?.Enable();
    }

    void DisableInputActions()
    {
        moveAction?.Disable();
        jumpAction?.Disable();
        descendAction?.Disable();
        moveAction = null;
        jumpAction = null;
        descendAction = null;
    }

    Vector2 ReadMoveInput()
    {
        if (moveAction != null)
            return Vector2.ClampMagnitude(moveAction.ReadValue<Vector2>(), 1f);

        Keyboard keyboard = Keyboard.current;
        if (keyboard == null)
            return Vector2.zero;
        float horizontal = (keyboard.dKey.isPressed ? 1f : 0f) - (keyboard.aKey.isPressed ? 1f : 0f);
        float vertical = (keyboard.wKey.isPressed ? 1f : 0f) - (keyboard.sKey.isPressed ? 1f : 0f);
        return Vector2.ClampMagnitude(new Vector2(horizontal, vertical), 1f);
    }

    bool WasJumpPressedThisFrame()
    {
        if (jumpAction != null)
            return jumpAction.WasPressedThisFrame();
        Keyboard keyboard = Keyboard.current;
        return keyboard != null && keyboard.spaceKey.wasPressedThisFrame;
    }

    bool IsJumpHeld()
    {
        if (jumpAction != null)
            return jumpAction.IsPressed();
        Keyboard keyboard = Keyboard.current;
        return keyboard != null && keyboard.spaceKey.isPressed;
    }

    bool IsDescendHeld()
    {
        if (descendAction != null)
            return descendAction.IsPressed();
        Keyboard keyboard = Keyboard.current;
        return keyboard != null && (keyboard.leftCtrlKey.isPressed || keyboard.rightCtrlKey.isPressed);
    }

    Vector3 GetMovementFacingDirection()
    {
        if (playerCamera != null && playerCamera.IsControllingCharacterFacing)
            return playerCamera.PlanarForward;

        Vector3 forward = transform.forward;
        forward.y = 0f;
        return forward.sqrMagnitude > 0.0001f ? forward.normalized : Vector3.forward;
    }

    Vector3 GetFacingRelativeDirection(Vector2 input, Vector3 forward)
    {
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.0001f)
            forward = transform.forward;
        forward.Normalize();

        Vector3 right = Vector3.Cross(Vector3.up, forward);
        if (right.sqrMagnitude > 0.0001f)
            right.Normalize();

        Vector3 direction = Vector3.ClampMagnitude(forward * input.y + right * input.x, 1f);
        float speedMultiplier = input.y < 0f
            ? Mathf.Lerp(1f, backwardSpeedMultiplier, Mathf.Clamp01(-input.y))
            : 1f;
        return direction * speedMultiplier;
    }

    void RotateTowards(Vector3 direction, float deltaTime)
    {
        if (direction.sqrMagnitude < 0.0001f)
            return;
        Quaternion targetRotation = Quaternion.LookRotation(direction, Vector3.up);
        float rotationT = 1f - Mathf.Exp(-rotationSharpness * deltaTime);
        transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, rotationT);
    }

    void OnReplicatedSpeedChanged(float _, float newSpeed)
    {
        moveSpeed = newSpeed;
    }

    void OnAuthoritativeStateChanged(MovementState oldState, MovementState newState)
    {
        MovementStateChanged?.Invoke(oldState, newState);
    }

    void OnAuthoritativeFlyingChanged(bool _, bool flying)
    {
        if (!flying && verticalVelocity > 0f)
            verticalVelocity = 0f;
    }

    void OnTravelLockedChanged(bool _, bool locked)
    {
        if (!locked || !isLocalPlayer)
            return;

        CancelLocalPath(false);
        localDesiredDirection = Vector3.zero;
        localJumpHeld = false;
        localDescendHeld = false;
        planarVelocity = Vector3.zero;
        predictionCorrection = Vector3.zero;
    }

    bool IsTypingInUi()
    {
        GameObject selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
        if (selected == null)
        {
            cachedUiSelection = null;
            cachedUiSelectionBlocksInput = false;
            return false;
        }
        if (selected == cachedUiSelection)
            return cachedUiSelectionBlocksInput;

        cachedUiSelection = selected;
        cachedUiSelectionBlocksInput = selected.GetComponent("InputField") != null ||
                                       selected.GetComponent("TMP_InputField") != null;
        return cachedUiSelectionBlocksInput;
    }

    static bool IsPointerOverUi()
    {
        return EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
    }

    protected override void OnValidate()
    {
        base.OnValidate();
        moveSpeed = Mathf.Max(0f, moveSpeed);
        backwardSpeedMultiplier = Mathf.Clamp(backwardSpeedMultiplier, 0.1f, 1f);
        rotationSharpness = Mathf.Max(0f, rotationSharpness);
        jumpHeight = Mathf.Max(0f, jumpHeight);
        gravity = Mathf.Min(-0.01f, gravity);
        terminalFallSpeed = Mathf.Max(0f, terminalFallSpeed);
        groundedForce = Mathf.Max(0f, groundedForce);
        coyoteTime = Mathf.Max(0f, coyoteTime);
        jumpBufferTime = Mathf.Max(0f, jumpBufferTime);
        /* Point-and-click validation disabled.
        maxClickRayDistance = Mathf.Max(1f, maxClickRayDistance);
        clickDragThreshold = Mathf.Max(0f, clickDragThreshold);
        maximumClickDistance = Mathf.Max(0f, maximumClickDistance);
        clickRequestInterval = Mathf.Max(0.05f, clickRequestInterval);
        */
        navMeshSampleRadius = Mathf.Max(0.01f, navMeshSampleRadius);
        cornerReachDistance = Mathf.Max(0.01f, cornerReachDistance);
        stoppingDistance = Mathf.Max(0.01f, stoppingDistance);
        slowdownDistance = Mathf.Max(stoppingDistance, slowdownDistance);
        flightSpeed = Mathf.Max(0f, flightSpeed);
        flightVerticalSpeed = Mathf.Max(0f, flightVerticalSpeed);
        flightAcceleration = Mathf.Max(0f, flightAcceleration);
        serverInputTimeout = Mathf.Max(0.1f, serverInputTimeout);
        minimumServerInputInterval = Mathf.Clamp(minimumServerInputInterval, 0.01f, 0.2f);
        minimumJumpRequestInterval = Mathf.Max(0.05f, minimumJumpRequestInterval);
        reconciliationRate = Mathf.Clamp(reconciliationRate, 5f, 60f);
        reconciliationDeadZone = Mathf.Max(0f, reconciliationDeadZone);
        hardSnapDistance = Mathf.Max(0.01f, hardSnapDistance);
        correctionSpeed = Mathf.Max(0f, correctionSpeed);
        rotationCorrectionSharpness = Mathf.Max(0f, rotationCorrectionSharpness);
        remoteTeleportDistance = Mathf.Max(0.01f, remoteTeleportDistance);

        if (enabled)
        {
            syncDirection = SyncDirection.ServerToClient;
            NetworkTransformBase transformSync = GetComponent<NetworkTransformBase>();
            if (transformSync != null)
            {
                transformSync.syncDirection = SyncDirection.ServerToClient;
                if (transformSync.target == null)
                    transformSync.target = transform;
            }
        }
    }

    static bool IsFinite(Vector3 value)
    {
        return float.IsFinite(value.x) && float.IsFinite(value.y) && float.IsFinite(value.z);
    }
}
