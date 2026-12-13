using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(CharacterController))]
public sealed class SwordFlightController : MonoBehaviour
{
    [Header("场景引用")]
    [SerializeField] private Transform visualContainer;
    [SerializeField] private Camera flightCamera;
    [SerializeField] private TrailRenderer swordTrail;

    [Header("水平飞行")]
    [SerializeField, Min(0f)] private float cruiseSpeed = 19f;
    [SerializeField, Min(0f)] private float reverseSpeed = 5f;
    [SerializeField, Min(0f)] private float sprintSpeed = 53f;
    [SerializeField, Min(1f)] private float dualModeForwardSpeedMultiplier = 10f;
    [SerializeField, Min(0.01f)] private float acceleration = 11f;
    [SerializeField, Min(0.01f)] private float sprintAcceleration = 23f;
    [SerializeField, Min(0.01f)] private float coastDeceleration = 7f;
    [SerializeField, Min(0f)] private float coastDamping = 1.35f;
    [SerializeField, Min(0.01f)] private float brakeDeceleration = 24f;

    [Header("转向与升降")]
    [SerializeField, Min(0f)] private float yawSpeed = 95f;
    [SerializeField, Min(0.01f)] private float yawAcceleration = 245f;
    [SerializeField, Min(0f)] private float climbSpeed = 9f;
    [SerializeField, Min(0f)] private float diveSpeed = 11f;
    [SerializeField, Min(0.01f)] private float verticalAcceleration = 13f;
    [SerializeField, Min(0.01f)] private float verticalDeceleration = 16f;

    [Header("灵气")]
    [SerializeField] private bool unlimitedSpirit;
    [SerializeField, Min(1f)] private float maxSpirit = 100f;
    [SerializeField, Min(0f)] private float sprintSpiritPerSecond = 22f;
    [SerializeField, Min(0f)] private float spiritRecoveryPerSecond = 14f;
    [SerializeField, Min(0f)] private float spiritRecoveryDelay = 0.55f;

    [Header("御剑姿态")]
    [SerializeField, Range(0f, 60f)] private float maxRoll = 28f;
    [SerializeField, Range(0f, 60f)] private float maxPitch = 20f;
    [SerializeField, Min(0.01f)] private float attitudeResponse = 7f;
    [SerializeField, Min(0f)] private float hoverAmplitude = 0.045f;
    [SerializeField, Min(0f)] private float hoverFrequency = 0.68f;
    [SerializeField, Min(0.01f)] private float hoverFullBelowSpeed = 2.2f;
    [SerializeField, Min(0f)] private float trailMinimumSpeed = 1.2f;

    [Header("镜头")]
    [SerializeField, Range(1f, 179f)] private float normalFieldOfView = 60f;
    [SerializeField, Range(1f, 179f)] private float sprintFieldOfView = 76f;
    [SerializeField, Min(0.01f)] private float fieldOfViewResponse = 6f;

    public float CurrentSpeed { get; private set; }
    public float CurrentSpirit => Mathf.Clamp(spirit, 0f, MaxSpirit);
    public float MaxSpirit => Mathf.Max(1f, maxSpirit) + cultivationSpiritBonus;
    public bool IsSprinting { get; private set; }
    public bool IsPlayerControlActive => isActiveAndEnabled && (movement == null || movement.ControlAllowed);
    private PlayerMovementController movement;

    private CharacterController motor;
    private Vector3 planarVelocity;
    private Vector3 visualRestPosition;
    private Quaternion visualRestRotation;
    private float verticalVelocity;
    private float yawRate;
    private float spirit;
    private float recoveryDelayRemaining;
    private float boostBonus;
    private float boostRemaining;
    private float pitch;
    private float roll;
    private float hoverWeight;
    private float hoverPhase;
    private float originalFieldOfView;
    private float cultivationSpiritBonus;
    private float cultivationSpeedMultiplier = 1f;
    private bool exhaustedThisPress;

    private void Awake()
    {
        motor = GetComponent<CharacterController>();
        movement = GetComponent<PlayerMovementController>();
        if (visualContainer == null)
            visualContainer = transform.Find("VisualContainer");
        if (flightCamera == null)
            flightCamera = GetComponentInChildren<Camera>(true);
        if (flightCamera == null)
            flightCamera = Camera.main;
        if (swordTrail == null && visualContainer != null)
            swordTrail = visualContainer.GetComponentInChildren<TrailRenderer>(true);

        if (visualContainer != null)
        {
            visualRestPosition = visualContainer.localPosition;
            visualRestRotation = visualContainer.localRotation;
        }
        if (flightCamera != null)
            originalFieldOfView = flightCamera.fieldOfView;

        spirit = MaxSpirit;
    }

    private void OnEnable()
    {
        if (swordTrail != null)
            swordTrail.emitting = false;
#if !ENABLE_LEGACY_INPUT_MANAGER
        Debug.LogWarning("[霜雪宗] 御剑键盘使用旧版 Input。请在 Player Settings 中选择 Input Manager 或 Both。", this);
#endif
    }

    private void Update()
    {
        if (movement != null && (!movement.ControlAllowed || !movement.IsFlying))
        {
            CurrentSpeed = movement.GroundSpeed;
            if (movement.ControlAllowed)
                UpdateSpirit(false, false, Time.deltaTime);
            return;
        }

        float forward = 0f;
        float turn = 0f;
        float vertical = 0f;
        bool sprintHeld = false;
#if ENABLE_LEGACY_INPUT_MANAGER
        forward = KeyAxis(Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow),
            Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow));
        turn = KeyAxis(Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow),
            Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow));
        vertical = KeyAxis(Input.GetKey(KeyCode.Space),
            Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.C));
        sprintHeld = Input.GetKey(KeyCode.LeftShift);
#endif
        StepFlight(forward, turn, vertical, sprintHeld, Time.deltaTime);
    }

    /// <summary>
    /// 临时增加前飞速度并回复灵气。boostSpeed 为额外速度（米/秒），duration 为秒。
    /// 重复触发时保留较大的速度加成和较长的剩余时间。
    /// </summary>
    public void AddBoost(float boostSpeed, float duration, float recoverSpirit)
    {
        if (IsPositiveFinite(recoverSpirit))
        {
            spirit = Mathf.Min(MaxSpirit, CurrentSpirit + recoverSpirit);
            if (spirit > 0f)
                exhaustedThisPress = false;
        }

        if (!IsPositiveFinite(boostSpeed) || !IsPositiveFinite(duration))
            return;

        boostBonus = boostRemaining > 0f ? Mathf.Max(boostBonus, boostSpeed) : boostSpeed;
        boostRemaining = Mathf.Max(boostRemaining, duration);
    }

    /// <summary>应用当前境界的总加成。重复读取同一存档时不会叠加。</summary>
    public void SetCultivationBonuses(float extraMaxSpirit, float speedMultiplier)
    {
        float previousMax = MaxSpirit;
        cultivationSpiritBonus = IsPositiveFinite(extraMaxSpirit) ? extraMaxSpirit : 0f;
        cultivationSpeedMultiplier = IsPositiveFinite(speedMultiplier) ? Mathf.Max(1f, speedMultiplier) : 1f;
        spirit = Mathf.Clamp(spirit + Mathf.Max(0f, MaxSpirit - previousMax), 0f, MaxSpirit);
    }

    private void StepFlight(float forward, float turn, float vertical, bool sprintHeld, float dt)
    {
        if (dt <= 0f || motor == null || !motor.enabled)
            return;

        UpdateSpirit(sprintHeld, forward < 0f, dt);
        float activeBoost = boostRemaining > 0f ? boostBonus : 0f;
        boostRemaining = Mathf.Max(0f, boostRemaining - dt);

        yawRate = Mathf.MoveTowards(yawRate, turn * yawSpeed, yawAcceleration * dt);
        bool cameraDirected = movement != null && flightCamera != null && forward >= 0f && (forward > 0f || IsSprinting);
        Vector3 cameraForward = cameraDirected ? flightCamera.transform.forward : transform.forward;
        if (!cameraDirected)
            transform.Rotate(Vector3.up, yawRate * dt, Space.World);
        Vector3 heading = cameraDirected ? cameraForward : transform.forward;
        heading.y = 0f;
        float cameraXZ = heading.magnitude;
        heading = cameraXZ > 0.001f ? heading / cameraXZ : transform.forward;
        if (cameraDirected)
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(heading),
                1f - Mathf.Exp(-yawSpeed * dt * Mathf.Deg2Rad * 6f));

        float targetSpeed = 0f;
        float forwardMultiplier = movement != null ? dualModeForwardSpeedMultiplier : 1f;
        if (forward < 0f)
            targetSpeed = -reverseSpeed * cultivationSpeedMultiplier;
        else if (forward > 0f || IsSprinting || activeBoost > 0f)
            targetSpeed = (IsSprinting ? Mathf.Max(sprintSpeed, cruiseSpeed) : cruiseSpeed) *
                cultivationSpeedMultiplier * forwardMultiplier + activeBoost;

        float planarAcceleration = IsSprinting || activeBoost > 0f ? sprintAcceleration : acceleration;
        if (forward < 0f && Vector3.Dot(planarVelocity, heading) > 0f)
            planarAcceleration = brakeDeceleration;
        else if (Mathf.Abs(targetSpeed) < 0.001f || planarVelocity.sqrMagnitude > targetSpeed * targetSpeed)
            planarAcceleration = coastDeceleration +
                Mathf.Max(0f, planarVelocity.magnitude - Mathf.Abs(targetSpeed)) * coastDamping;
        if (targetSpeed > reverseSpeed || planarVelocity.magnitude > cruiseSpeed)
            planarAcceleration *= forwardMultiplier;
        float horizontalFactor = cameraDirected ? cameraXZ : 1f;
        planarVelocity = Vector3.MoveTowards(planarVelocity, heading * (targetSpeed * horizontalFactor), planarAcceleration * dt);

        float targetVertical = vertical * (vertical >= 0f ? climbSpeed : diveSpeed) * cultivationSpeedMultiplier;
        float verticalResponse = Mathf.Approximately(vertical, 0f) ? verticalDeceleration : verticalAcceleration;
        if (cameraDirected)
        {
            targetVertical += Mathf.Max(0f, Vector3.Dot(planarVelocity, heading)) * cameraForward.y /
                Mathf.Max(0.1f, cameraXZ);
            verticalResponse = Mathf.Max(verticalResponse, planarAcceleration);
        }
        else if (movement != null && Mathf.Abs(verticalVelocity) > Mathf.Max(climbSpeed, diveSpeed) * cultivationSpeedMultiplier)
        {
            verticalResponse = (verticalDeceleration + Mathf.Abs(verticalVelocity - targetVertical) * coastDamping) *
                forwardMultiplier;
        }
        verticalVelocity = Mathf.MoveTowards(verticalVelocity, targetVertical, verticalResponse * dt);

        Vector3 start = transform.position;
        var collisions = motor.Move((planarVelocity + Vector3.up * verticalVelocity) * dt);
        Vector3 actualVelocity = (transform.position - start) / dt;
        if ((collisions & CollisionFlags.Sides) != 0)
        {
            var actualPlanar = new Vector3(actualVelocity.x, 0f, actualVelocity.z);
            planarVelocity = Vector3.ClampMagnitude(actualPlanar, planarVelocity.magnitude);
        }
        if ((verticalVelocity > 0f && (collisions & CollisionFlags.Above) != 0) ||
            (verticalVelocity < 0f && (collisions & CollisionFlags.Below) != 0))
            verticalVelocity = 0f;

        CurrentSpeed = actualVelocity.magnitude;
        if (swordTrail != null)
            swordTrail.emitting = CurrentSpeed > trailMinimumSpeed;
    }

    private void UpdateSpirit(bool sprintHeld, bool braking, float dt)
    {
        if (!sprintHeld)
            exhaustedThisPress = false;

        spirit = unlimitedSpirit ? MaxSpirit : CurrentSpirit;
        IsSprinting = sprintHeld && !braking && (unlimitedSpirit || (!exhaustedThisPress && spirit > 0f));
        if (IsSprinting)
        {
            recoveryDelayRemaining = spiritRecoveryDelay;
            if (!unlimitedSpirit)
            {
                spirit = Mathf.Max(0f, spirit - sprintSpiritPerSecond * dt);
                exhaustedThisPress = spirit <= 0f;
                if (exhaustedThisPress)
                    IsSprinting = false;
            }
        }
        else
        {
            float recoveryTime = Mathf.Max(0f, dt - recoveryDelayRemaining);
            recoveryDelayRemaining = Mathf.Max(0f, recoveryDelayRemaining - dt);
            spirit = Mathf.Min(MaxSpirit, spirit + spiritRecoveryPerSecond * recoveryTime);
        }
    }

    private void LateUpdate()
    {
        UpdatePresentation(Time.deltaTime);
    }

    private void UpdatePresentation(float dt)
    {
        float response = 1f - Mathf.Exp(-attitudeResponse * dt);
        if (visualContainer != null && (movement == null || movement.IsFlying && movement.ControlAllowed))
        {
            float turnAmount = yawSpeed > 0f ? Mathf.Clamp(yawRate / yawSpeed, -1f, 1f) : 0f;
            float verticalMax = (verticalVelocity >= 0f ? climbSpeed : diveSpeed) * cultivationSpeedMultiplier;
            float verticalAmount = verticalMax > 0f ? Mathf.Clamp(verticalVelocity / verticalMax, -1f, 1f) : 0f;
            roll = Mathf.Lerp(roll, -turnAmount * maxRoll, response);
            pitch = Mathf.Lerp(pitch, -verticalAmount * maxPitch, response);
            hoverWeight = Mathf.Lerp(hoverWeight, 1f - Mathf.Clamp01(CurrentSpeed / hoverFullBelowSpeed), response);
            hoverPhase = Mathf.Repeat(hoverPhase + dt * hoverFrequency * Mathf.PI * 2f, Mathf.PI * 2f);
            visualContainer.localRotation = visualRestRotation * Quaternion.Euler(pitch, 0f, roll);
            visualContainer.localPosition = visualRestPosition + Vector3.up *
                (Mathf.Sin(hoverPhase) * hoverAmplitude * hoverWeight);
        }

        if (flightCamera != null && !flightCamera.orthographic && (movement == null || movement.ControlAllowed))
        {
            float targetFov = IsSprinting ? sprintFieldOfView : normalFieldOfView;
            flightCamera.fieldOfView = Mathf.Lerp(flightCamera.fieldOfView, targetFov,
                1f - Mathf.Exp(-fieldOfViewResponse * dt));
        }
    }

    private void OnDisable()
    {
        ResetFlightMotion();
        if (flightCamera != null)
            flightCamera.fieldOfView = originalFieldOfView;
    }

    public void ResetFlightMotion()
    {
        IsSprinting = false;
        CurrentSpeed = 0f;
        planarVelocity = Vector3.zero;
        verticalVelocity = yawRate = 0f;
        pitch = roll = hoverWeight = 0f;
        if (swordTrail != null)
            swordTrail.emitting = false;
        if (visualContainer != null)
            visualContainer.SetLocalPositionAndRotation(visualRestPosition, visualRestRotation);
    }

    private static float KeyAxis(bool positive, bool negative)
    {
        return (positive ? 1f : 0f) - (negative ? 1f : 0f);
    }

    private static bool IsPositiveFinite(float value)
    {
        return value > 0f && !float.IsInfinity(value);
    }
}
