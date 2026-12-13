using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[DefaultExecutionOrder(-10)]
[RequireComponent(typeof(CharacterController), typeof(SwordFlightController))]
[DisallowMultipleComponent]
public sealed class PlayerMovementController : MonoBehaviour
{
    [SerializeField] private Camera viewCamera;
    [SerializeField] private GameObject swordModel;
    [SerializeField] private GameObject swordTrail;
    [SerializeField] private Transform characters;
    [SerializeField, Min(0.1f)] private float walkSpeed = 5.5f;
    [SerializeField, Min(0.1f)] private float turnResponse = 13f;
    [SerializeField, Min(0.1f)] private float jumpHeight = 1.15f;
    [SerializeField, Min(0.1f)] private float gravity = 22f;
    [SerializeField, Min(0.1f)] private float landingSpeed = 12f;
    [SerializeField, Min(0.1f)] private float mountHeight = 1.2f;
    [SerializeField, Min(0.1f)] private float mountSpeed = 4.8f;

    public bool IsFlying { get; private set; }
    public bool IsMountedOrMounting => IsFlying || liftRemaining > 0f;
    public bool ControlAllowed { get; private set; } = true;
    public float GroundSpeed { get; private set; }

    private CharacterController motor;
    private SwordFlightController flight;
    private float verticalSpeed, liftRemaining;
    private bool descendingFromFlight;
    private Text toggleLabel;
    private Button toggleButton;
    private Font generatedFont;
    private bool chinese;
    private bool sharedHud;

    private void Awake()
    {
        motor = GetComponent<CharacterController>();
        flight = GetComponent<SwordFlightController>();
        if (viewCamera == null)
            viewCamera = Camera.main;
        SetSwordVisible(false);
    }

    private void Start() => CreateButton();

    private void Update()
    {
        if (!ControlAllowed)
            return;
        Vector2 input = Vector2.zero;
        bool jump = false;
#if ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(KeyCode.V))
            ToggleFlight();
        input = new Vector2((Input.GetKey(KeyCode.D) ? 1 : 0) - (Input.GetKey(KeyCode.A) ? 1 : 0),
            (Input.GetKey(KeyCode.W) ? 1 : 0) - (Input.GetKey(KeyCode.S) ? 1 : 0));
        jump = Input.GetKeyDown(KeyCode.Space);
#endif
        StepMovement(input, jump, Time.deltaTime);
    }

    private void StepMovement(Vector2 input, bool jump, float dt)
    {
        if (dt <= 0f || !motor.enabled)
            return;
        if (liftRemaining > 0f)
        {
            float rise = Mathf.Min(liftRemaining, mountSpeed * dt);
            var hit = motor.Move(Vector3.up * rise);
            liftRemaining = (hit & CollisionFlags.Above) != 0 ? 0f : liftRemaining - rise;
            if (liftRemaining <= 0f)
            {
                IsFlying = true;
                RefreshButton();
            }
            return;
        }
        if (IsFlying)
            return;
        if (descendingFromFlight && !motor.isGrounded)
            input = Vector2.zero;

        Vector3 forward = viewCamera != null ? viewCamera.transform.forward : transform.forward;
        forward.y = 0f;
        forward = forward.sqrMagnitude > 0.001f ? forward.normalized : transform.forward;
        Vector3 direction = Vector3.ClampMagnitude(forward * input.y + Vector3.Cross(Vector3.up, forward) * input.x, 1f);
        if (direction.sqrMagnitude > 0.001f)
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(direction),
                1f - Mathf.Exp(-turnResponse * dt));

        if (motor.isGrounded && verticalSpeed <= 0f)
        {
            descendingFromFlight = false;
            verticalSpeed = jump ? Mathf.Sqrt(2f * gravity * jumpHeight) : -2f;
        }
        else
            verticalSpeed = Mathf.Max(verticalSpeed - gravity * dt, descendingFromFlight ? -landingSpeed : -32f);

        Vector3 before = transform.position;
        var flags = motor.Move((direction * walkSpeed + Vector3.up * verticalSpeed) * dt);
        if ((flags & CollisionFlags.Above) != 0 && verticalSpeed > 0f)
            verticalSpeed = 0f;
        if ((flags & CollisionFlags.Below) != 0 && verticalSpeed < 0f)
            verticalSpeed = -2f;
        Vector3 delta = transform.position - before;
        delta.y = 0f;
        GroundSpeed = delta.magnitude / dt;
        SetAnimationSpeed(GroundSpeed);
    }

    public void ToggleFlight()
    {
        if (!ControlAllowed)
            return;
        if (IsFlying || liftRemaining > 0f)
        {
            IsFlying = false;
            liftRemaining = 0f;
            descendingFromFlight = true;
            verticalSpeed = 0f;
            flight.ResetFlightMotion();
            SetSwordVisible(false);
        }
        else
        {
            flight.ResetFlightMotion();
            verticalSpeed = GroundSpeed = 0f;
            liftRemaining = mountHeight;
            SetSwordVisible(true);
            SetAnimationSpeed(0f);
        }
        RefreshButton();
    }

    public void SetControlAllowed(bool value)
    {
        ControlAllowed = value;
        if (!value)
        {
            GroundSpeed = 0f;
            flight.ResetFlightMotion();
            SetAnimationSpeed(0f);
        }
        RefreshButton();
    }

    public void SetSharedFlightHud(bool value)
    {
        sharedHud = value;
        if (toggleButton != null)
            toggleButton.transform.root.Find("Canvas_御剑形态")?.gameObject.SetActive(!value);
    }

    private void SetSwordVisible(bool value)
    {
        if (characters != null)
        {
            Vector3 position = characters.localPosition;
            position.y = value ? 0.12f : 0f;
            characters.localPosition = position;
        }
        if (swordModel != null)
            swordModel.SetActive(value);
        if (swordTrail != null)
            swordTrail.SetActive(value);
    }

    private void SetAnimationSpeed(float value)
    {
        if (characters == null)
            return;
        var animator = characters.GetComponentInChildren<Animator>();
        if (animator != null && animator.runtimeAnimatorController != null &&
            animator.parameters.Any(p => p.name == "Speed" && p.type == AnimatorControllerParameterType.Float))
            animator.SetFloat("Speed", value);
    }

    private void CreateButton()
    {
        var ui = new GameObject("Canvas_御剑形态", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        ui.transform.SetParent(transform, false);
        var canvas = ui.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 22;
        var scaler = ui.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1280, 720);
        if (EventSystem.current == null)
            new GameObject("EventSystem_御剑", typeof(EventSystem), typeof(StandaloneInputModule)).transform.SetParent(ui.transform, false);

        var entry = new GameObject("御剑切换", typeof(RectTransform), typeof(Image), typeof(Button));
        var rect = (RectTransform)entry.transform;
        rect.SetParent(ui.transform, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(1, 0);
        rect.anchoredPosition = new Vector2(-22, 94);
        rect.sizeDelta = new Vector2(125, 37);
        entry.GetComponent<Image>().color = new Color32(30, 68, 92, 230);
        toggleButton = entry.GetComponent<Button>();
        toggleButton.targetGraphic = entry.GetComponent<Image>();
        toggleButton.onClick.AddListener(ToggleFlight);
        var caption = new GameObject("文字", typeof(RectTransform), typeof(Text));
        var textRect = (RectTransform)caption.transform;
        textRect.SetParent(rect, false);
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = textRect.offsetMax = Vector2.zero;
        toggleLabel = caption.GetComponent<Text>();
        string[] fonts = { "Microsoft YaHei UI", "Microsoft YaHei", "SimSun", "PingFang SC", "Noto Sans CJK SC" };
        var installed = Font.GetOSInstalledFontNames();
        var matching = fonts.Where(installed.Contains).ToArray();
        if (matching.Length > 0)
            generatedFont = Font.CreateDynamicFontFromOSFont(matching, 17);
        chinese = generatedFont != null && "御剑落".All(generatedFont.HasCharacter);
        toggleLabel.font = chinese ? generatedFont : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        toggleLabel.fontSize = 17;
        toggleLabel.alignment = TextAnchor.MiddleCenter;
        toggleLabel.color = new Color32(229, 247, 255, 255);
        toggleLabel.raycastTarget = false;
        RefreshButton();
        ui.SetActive(!sharedHud);
    }

    private void RefreshButton()
    {
        if (toggleLabel == null)
            return;
        toggleButton.interactable = ControlAllowed;
        bool mounted = IsFlying || liftRemaining > 0f;
        toggleLabel.text = "V  " + (chinese ? mounted ? "落剑" : "御剑" : mounted ? "Land" : "Mount");
    }

    private void OnDestroy()
    {
        if (generatedFont != null)
            Destroy(generatedFont);
    }
}
