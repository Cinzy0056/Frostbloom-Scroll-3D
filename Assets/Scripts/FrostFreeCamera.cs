using UnityEngine;
using UnityEngine.EventSystems;

[DefaultExecutionOrder(80)]
[DisallowMultipleComponent]
public class FrostFreeCamera : MonoBehaviour
{
    [SerializeField] private Transform target;
    [SerializeField] private bool lockCursorWhileFollowing;
    [SerializeField] private float focusHeight = 1.45f;
    [SerializeField, Range(3, 35)] private float distance = 6.5f;
    [SerializeField, Min(0.1f)] private float sensitivity = 3.6f;
    [SerializeField, Min(0.1f)] private float zoomSpeed = 4f;
    [SerializeField, Min(0.1f)] private float smoothing = 15f;

    private const float MinDistance = 3f;
    private const float MaxDistance = 35f;
    private const float BehindPitch = 12f;
    private readonly RaycastHit[] hits = new RaycastHit[24];
    private float yaw, pitch = BehindPitch, zoom, desiredDistance;
    private Vector3 trackedTargetPosition;
    private bool cursorOwned;
    private bool cameraLocked;

    public bool IsCameraLocked
    {
        get => cameraLocked;
        set => SetFollowing(!value);
    }
    public bool IsMouseLookMode => lockCursorWhileFollowing;

    protected virtual void Awake()
    {
        if (target == null)
            target = FindFirstObjectByType<PlayerMovementController>()?.transform;
        if (transform.parent != null)
            transform.SetParent(null, true);
        zoom = desiredDistance = Mathf.Clamp(distance, MinDistance, MaxDistance);
        ResetBehind();
    }

    public void ResetBehind()
    {
        if (target != null)
        {
            yaw = target.eulerAngles.y;
            trackedTargetPosition = target.position;
        }
        pitch = BehindPitch;
    }

    public void SetFollowing(bool value)
    {
        cameraLocked = !value;
        if (value && target != null)
            trackedTargetPosition = target.position;
        if (!value)
            ReleaseCursor();
    }

    public void GetBehindPose(out Vector3 position, out Quaternion rotation)
    {
        GetPose(target != null ? target.eulerAngles.y : yaw, BehindPitch,
            zoom > 0f ? zoom : Mathf.Clamp(distance, MinDistance, MaxDistance), out position, out rotation);
    }

    protected virtual void LateUpdate()
    {
        if (IsCameraLocked || target == null)
            return;

#if ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(KeyCode.Tab))
            lockCursorWhileFollowing = !lockCursorWhileFollowing;
        bool alt = Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);
        bool direct = lockCursorWhileFollowing && !alt && Application.isFocused;
        if (direct)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            cursorOwned = true;
        }
        else
        {
            ReleaseCursor();
        }

        // Check the held button every frame so a drag also works after leaving a HUD element.
        if (!alt && (direct || Input.GetMouseButton(1)))
            ApplyLook(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y"));

        bool pointerOnUi = !direct && EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
        if (!pointerOnUi)
            ApplyZoom(Input.mouseScrollDelta.y);
#endif

        float dt = Time.unscaledDeltaTime;
        float amount = 1f - Mathf.Exp(-smoothing * dt);
        zoom = Mathf.Lerp(zoom, desiredDistance, 1f - Mathf.Exp(-12f * dt));
        GetPose(yaw, pitch, zoom, out Vector3 position, out Quaternion rotation);
        // Carry translation independently from target rotation to keep sprint framing stable.
        transform.position += target.position - trackedTargetPosition;
        trackedTargetPosition = target.position;
        Vector3 focus = target.position + Vector3.up * focusHeight;
        float safeDistance = Vector3.Distance(position, focus);
        transform.position = safeDistance + 0.2f < zoom && safeDistance < Vector3.Distance(transform.position, focus)
            ? position : Vector3.Lerp(transform.position, position, amount);
        Vector3 sight = focus - transform.position;
        if (sight.sqrMagnitude > 0.001f)
            rotation = Quaternion.LookRotation(sight, Vector3.up);
        transform.rotation = Quaternion.Slerp(transform.rotation, rotation, amount);
    }

    private void ApplyLook(float x, float y)
    {
        yaw = Mathf.Repeat(yaw + x * sensitivity, 360f);
        pitch = Mathf.Clamp(pitch - y * sensitivity, -35f, 75f);
    }

    private void ApplyZoom(float scroll) =>
        desiredDistance = Mathf.Clamp(desiredDistance - scroll * zoomSpeed, MinDistance, MaxDistance);

    private void GetPose(float viewYaw, float viewPitch, float range, out Vector3 position, out Quaternion rotation)
    {
        rotation = Quaternion.Euler(viewPitch, viewYaw, 0f);
        position = transform.position;
        if (target == null)
            return;

        Vector3 focus = target.position + Vector3.up * focusHeight;
        Vector3 back = rotation * Vector3.back;
        float available = range;
        int count = Physics.SphereCastNonAlloc(focus, 0.18f, back, hits, range, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
            if (!hits[i].collider.transform.IsChildOf(target))
                available = Mathf.Min(available, Mathf.Max(0.25f, hits[i].distance - 0.08f));
        position = focus + back * available;
    }

    protected virtual void OnDisable() => ReleaseCursor();

    private void ReleaseCursor()
    {
        if (!cursorOwned)
            return;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        cursorOwned = false;
    }
}
