using Mirror;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

[DisallowMultipleComponent]
[RequireComponent(typeof(NetworkIdentity))]
public class PlayerCamera : NetworkBehaviour
{
    [Header("References")]
    [SerializeField] Transform target;
    [SerializeField] Camera controlledCamera;

    [Header("Camera Defaults")]
    [SerializeField] Vector2 thirdPersonOffset = new(0f, 1.75f);
    [SerializeField] Vector2 thirdPersonOffsetMultiplier = Vector2.zero;
    [SerializeField] float distance = 7.5f;
    [SerializeField] float minDistance = 2.5f;
    [SerializeField] float maxDistance = 15f;
    [SerializeField] float zoomSpeed = 1f;
    [SerializeField] float horizontalSensitivity = 2f;
    [SerializeField] float verticalSensitivity = 2f;
    [SerializeField] float minVerticalAngle = -70f;
    [SerializeField] float maxVerticalAngle = 70f;
    [SerializeField] float freeLookDragThreshold = 40f;
    [SerializeField] bool lockCursorWhileRotating = true;

    [Header("Collision")]
    [SerializeField] LayerMask viewBlockingLayers = ~0;
    [SerializeField, Min(0.01f)] float collisionRadius = 0.25f;
    [SerializeField, Min(0f)] float collisionPadding = 0.1f;

    readonly RaycastHit[] collisionHits = new RaycastHit[16];
    Vector2 rotation;
    Vector2 leftDragStart;
    bool leftDragStarted;

    public bool IsControllingCharacterFacing { get; private set; }
    public Vector3 PlanarForward
    {
        get
        {
            if (controlledCamera == null)
                return transform.forward;

            Vector3 forward = controlledCamera.transform.forward;
            forward.y = 0f;
            return forward.sqrMagnitude > 0.0001f ? forward.normalized : transform.forward;
        }
    }

    public override void OnStartLocalPlayer()
    {
        target = target != null ? target : transform;
        controlledCamera = controlledCamera != null ? controlledCamera : Camera.main;
        InitializeRotation();
    }

    void LateUpdate()
    {
        if (!isLocalPlayer)
            return;

        if (target == null)
            target = transform;
        if (controlledCamera == null)
        {
            controlledCamera = Camera.main;
            InitializeRotation();
        }

        Mouse mouse = Mouse.current;
        if (controlledCamera == null || mouse == null)
            return;

        bool pointerOverUi = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
        bool rotating = false;
        IsControllingCharacterFacing = false;

        if (!pointerOverUi)
        {
            Vector2 mousePosition = mouse.position.ReadValue();
            if (mouse.leftButton.wasPressedThisFrame)
            {
                leftDragStart = mousePosition;
                leftDragStarted = true;
            }
            if (mouse.leftButton.wasReleasedThisFrame)
                leftDragStarted = false;

            float dragDistance = leftDragStarted ? Vector2.Distance(leftDragStart, mousePosition) : 0f;
            bool freeLook = mouse.leftButton.isPressed && !mouse.rightButton.isPressed &&
                            (dragDistance >= freeLookDragThreshold || Cursor.lockState == CursorLockMode.Locked);
            bool forcedLook = mouse.rightButton.isPressed;
            IsControllingCharacterFacing = forcedLook;

            if (freeLook || forcedLook)
            {
                rotating = true;
                Vector2 delta = mouse.delta.ReadValue();
                rotation.x += delta.x * horizontalSensitivity * 0.05f;
                rotation.y -= delta.y * verticalSensitivity * 0.05f;
                rotation.y = Mathf.Clamp(rotation.y, minVerticalAngle, maxVerticalAngle);

            }

            float scroll = mouse.scroll.ReadValue().y;
            if (!Mathf.Approximately(scroll, 0f))
                distance = Mathf.Clamp(distance - Mathf.Sign(scroll) * zoomSpeed, minDistance, maxDistance);
        }

        if (lockCursorWhileRotating)
            Cursor.lockState = rotating ? CursorLockMode.Locked : CursorLockMode.None;

        Quaternion cameraRotation = Quaternion.Euler(rotation.y, rotation.x, 0f);
        controlledCamera.transform.rotation = cameraRotation;

        Vector3 localOffset = new(
            thirdPersonOffset.x + thirdPersonOffsetMultiplier.x * distance,
            thirdPersonOffset.y + thirdPersonOffsetMultiplier.y * distance,
            0f);
        Vector3 focusPoint = target.TransformPoint(localOffset);
        Vector3 direction = -(cameraRotation * Vector3.forward);
        float finalDistance = distance;

        int hitCount = Physics.SphereCastNonAlloc(
            focusPoint,
            collisionRadius,
            direction,
            collisionHits,
            distance,
            viewBlockingLayers,
            QueryTriggerInteraction.Ignore);

        float nearestHitDistance = float.PositiveInfinity;
        for (int i = 0; i < hitCount; ++i)
        {
            RaycastHit hit = collisionHits[i];
            if (hit.collider == null || (target != null && hit.collider.transform.IsChildOf(target)))
                continue;

            nearestHitDistance = Mathf.Min(nearestHitDistance, hit.distance);
        }

        if (!float.IsPositiveInfinity(nearestHitDistance))
            finalDistance = Mathf.Max(0f, nearestHitDistance - collisionPadding);

        controlledCamera.transform.position = focusPoint + direction * finalDistance;
    }

    void InitializeRotation()
    {
        if (controlledCamera == null)
            return;

        Vector3 angles = controlledCamera.transform.eulerAngles;
        rotation = new Vector2(angles.y, NormalizeAngle(angles.x));
    }

    void OnDisable()
    {
        IsControllingCharacterFacing = false;
        if (isLocalPlayer && lockCursorWhileRotating)
            Cursor.lockState = CursorLockMode.None;
    }

    protected override void OnValidate()
    {
        base.OnValidate();
        minDistance = Mathf.Max(0f, minDistance);
        maxDistance = Mathf.Max(minDistance, maxDistance);
        distance = Mathf.Clamp(distance, minDistance, maxDistance);
        maxVerticalAngle = Mathf.Max(minVerticalAngle, maxVerticalAngle);
        collisionRadius = Mathf.Max(0.01f, collisionRadius);
        collisionPadding = Mathf.Max(0f, collisionPadding);
    }

    static float NormalizeAngle(float angle) => angle > 180f ? angle - 360f : angle;
}
