using System;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[DisallowMultipleComponent]
[DefaultExecutionOrder(90)]
public sealed class CameraViewManager : MonoBehaviour
{
    private static readonly string[] ChineseLabels =
    {
        "御剑飞行", "宗门全景", "山门·霜照阙", "凝笺主殿", "寒墨书楼", "月霜台"
    };

    private static readonly string[] FallbackLabels =
    {
        "Flight", "Panorama", "Mountain Gate", "Main Hall", "Library", "Moon Platform"
    };

    private static readonly string[] PreferredFonts =
    {
        "Microsoft YaHei UI", "Microsoft YaHei", "Microsoft JhengHei UI", "SimHei", "SimSun",
        "PingFang SC", "Hiragino Sans GB", "Noto Sans CJK SC", "Source Han Sans SC", "WenQuanYi Micro Hei",
        "DengXian", "Arial Unicode MS", "Arial"
    };

    [SerializeField] private SwordFlightController flightController;
    [SerializeField] private Camera mainCamera;
    [SerializeField] private Transform[] viewPoints = Array.Empty<Transform>();
    [SerializeField] private float[] focusDistances = Array.Empty<float>();
    [SerializeField, Min(0.05f)] private float transitionDuration = 1.25f;
    [SerializeField, Range(20f, 95f)] private float scenicFov = 54f;
    [SerializeField, Min(0f)] private float orbitDegreesPerPixel = 0.17f;
    [SerializeField, Range(0f, 80f)] private float orbitYawLimit = 45f;
    [SerializeField, Range(0f, 45f)] private float orbitPitchLimit = 19f;

    public int CurrentViewIndex { get; private set; }
    public bool IsTransitioning { get; private set; }

    private Vector3 followOffset;
    private Quaternion followRotation;
    private float followFov;
    private Vector3 startPosition;
    private Quaternion startRotation;
    private float startFov;
    private float transitionTime;
    private Vector3 lastMousePosition;
    private float orbitYaw;
    private float orbitPitch;
    private bool isOrbiting;
    private bool initialized;
    private bool wasFlightEnabled;
    private PlayerMovementController movement;
    private FrostFreeCamera orbit;
    private GameObject hud;
    private Font generatedFont;
    private Button[] buttons;
    private Image[] indicators;

    private void Start()
    {
        if (flightController == null)
            flightController = FindFirstObjectByType<SwordFlightController>();
        if (mainCamera == null)
            mainCamera = Camera.main;

        if (flightController == null || mainCamera == null)
        {
            Debug.LogWarning("[霜雪宗] 观景切换需要御剑主角和主摄像机。", this);
            return;
        }

        Transform player = flightController.transform;
        movement = player.GetComponent<PlayerMovementController>();
        orbit = mainCamera.GetComponent<FrostFreeCamera>();
        if (mainCamera.transform.IsChildOf(player))
        {
            followOffset = player.InverseTransformPoint(mainCamera.transform.position);
            followRotation = Quaternion.Inverse(player.rotation) * mainCamera.transform.rotation;
        }
        else
        {
            followOffset = new Vector3(0f, 2.8f, -7.5f);
            followRotation = Quaternion.Euler(12f, 0f, 0f);
        }

        followFov = mainCamera.fieldOfView;
        wasFlightEnabled = flightController.enabled;
        initialized = true;
        CreateHud();
        RefreshButtons();
    }

    private void OnEnable()
    {
        if (hud != null)
            hud.SetActive(true);
    }

    private void OnDisable()
    {
        if (hud != null)
            hud.SetActive(false);
        if (!initialized || flightController == null || mainCamera == null)
            return;

        if (CurrentViewIndex != 0 || IsTransitioning)
        {
            GetFollowPose(out Vector3 position, out Quaternion rotation);
            mainCamera.transform.SetPositionAndRotation(position, rotation);
            mainCamera.fieldOfView = followFov;
        }
        if (movement != null)
            movement.SetControlAllowed(true);
        else
            flightController.enabled = wasFlightEnabled;
        if (orbit != null)
        {
            orbit.ResetBehind();
            orbit.SetFollowing(true);
        }
        CurrentViewIndex = 0;
        IsTransitioning = false;
        isOrbiting = false;
        RefreshButtons();
    }

    private void OnDestroy()
    {
        if (generatedFont != null)
            Destroy(generatedFont);
    }

    public void SelectView(int index)
    {
        if (!initialized || !isActiveAndEnabled || flightController == null || mainCamera == null ||
            index == CurrentViewIndex || !IsViewAvailable(index))
            return;

        startPosition = mainCamera.transform.position;
        startRotation = mainCamera.transform.rotation;
        startFov = mainCamera.fieldOfView;
        bool leavingFlight = CurrentViewIndex == 0 && !IsTransitioning;

        CurrentViewIndex = index;
        IsTransitioning = true;
        transitionTime = 0f;
        isOrbiting = false;
        orbitYaw = orbitPitch = 0f;
        if (movement != null)
            movement.SetControlAllowed(false);
        else
            flightController.enabled = false;
        if (orbit != null)
            orbit.SetFollowing(false);
        if (leavingFlight && movement == null)
            followFov = mainCamera.fieldOfView;
        // Disabling flight resets its FOV immediately. Keep the starting frame continuous.
        mainCamera.fieldOfView = startFov;
        RefreshButtons();
    }

    private bool IsViewAvailable(int index)
    {
        return index == 0 ||
               (index > 0 && index < ChineseLabels.Length && index <= viewPoints.Length &&
                viewPoints[index - 1] != null);
    }

    private void Update()
    {
        if (!initialized)
            return;

#if ENABLE_LEGACY_INPUT_MANAGER
        for (int i = 0; i < ChineseLabels.Length; i++)
        {
            if (Input.GetKeyDown((KeyCode)((int)KeyCode.Alpha1 + i)) ||
                Input.GetKeyDown((KeyCode)((int)KeyCode.Keypad1 + i)))
            {
                SelectView(i);
                break;
            }
        }

        HandleOrbit();
#endif
    }

    private void HandleOrbit()
    {
#if ENABLE_LEGACY_INPUT_MANAGER
        if (CurrentViewIndex == 0)
            return;

        if (Input.GetMouseButtonDown(1))
        {
            isOrbiting = EventSystem.current == null || !EventSystem.current.IsPointerOverGameObject();
            lastMousePosition = Input.mousePosition;
        }
        if (!isOrbiting || !Input.GetMouseButton(1))
        {
            isOrbiting = false;
            return;
        }

        Vector3 position = Input.mousePosition;
        Vector3 delta = position - lastMousePosition;
        lastMousePosition = position;
        orbitYaw = Mathf.Clamp(orbitYaw + delta.x * orbitDegreesPerPixel, -orbitYawLimit, orbitYawLimit);
        orbitPitch = Mathf.Clamp(orbitPitch - delta.y * orbitDegreesPerPixel, -orbitPitchLimit, orbitPitchLimit);
#endif
    }

    private void LateUpdate()
    {
        if (!initialized || mainCamera == null || flightController == null)
            return;

        if (CurrentViewIndex != 0 && !IsViewAvailable(CurrentViewIndex))
            SelectView(0);

        Vector3 destination;
        Quaternion orientation;
        if (CurrentViewIndex == 0)
        {
            GetFollowPose(out destination, out orientation);
            if (!IsTransitioning && (orbit != null || mainCamera.transform.IsChildOf(flightController.transform)))
                return;
        }
        else
        {
            GetScenicPose(CurrentViewIndex - 1, out destination, out orientation);
        }

        float targetFov = CurrentViewIndex == 0 ? followFov : scenicFov;
        if (!IsTransitioning)
        {
            mainCamera.transform.SetPositionAndRotation(destination, orientation);
            return;
        }

        transitionTime += Time.unscaledDeltaTime;
        float t = Mathf.Clamp01(transitionTime / Mathf.Max(0.05f, transitionDuration));
        float eased = Mathf.SmoothStep(0f, 1f, t);
        mainCamera.transform.SetPositionAndRotation(Vector3.Lerp(startPosition, destination, eased),
            Quaternion.Slerp(startRotation, orientation, eased));
        mainCamera.fieldOfView = Mathf.Lerp(startFov, targetFov, eased);
        if (t >= 1f)
        {
            IsTransitioning = false;
            if (CurrentViewIndex == 0)
            {
                if (movement != null)
                    movement.SetControlAllowed(true);
                else
                    flightController.enabled = true;
                if (orbit != null)
                {
                    orbit.ResetBehind();
                    orbit.SetFollowing(true);
                }
            }
        }
    }

    private void GetFollowPose(out Vector3 position, out Quaternion rotation)
    {
        if (orbit != null)
        {
            orbit.GetBehindPose(out position, out rotation);
            return;
        }
        Transform player = flightController.transform;
        position = player.TransformPoint(followOffset);
        rotation = player.rotation * followRotation;
    }

    private void GetScenicPose(int index, out Vector3 position, out Quaternion rotation)
    {
        Transform view = viewPoints[index];
        float distance = index < focusDistances.Length && focusDistances[index] > 0.1f
            ? focusDistances[index] : 18f;
        Vector3 target = view.position + view.forward * distance;
        Quaternion yaw = Quaternion.AngleAxis(orbitYaw, Vector3.up);
        Quaternion pitch = Quaternion.AngleAxis(orbitPitch, yaw * view.right);
        position = target + pitch * yaw * (view.position - target);
        rotation = Quaternion.LookRotation(target - position, Vector3.up);
    }

    private void CreateHud()
    {
        hud = new GameObject("Canvas_观景切换栏", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler),
            typeof(GraphicRaycaster));
        hud.transform.SetParent(transform, false);
        var canvas = hud.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 20;
        var scaler = hud.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1280f, 720f);
        scaler.matchWidthOrHeight = 0f;

        if (EventSystem.current == null)
            new GameObject("EventSystem_观景", typeof(EventSystem), typeof(StandaloneInputModule))
                .transform.SetParent(hud.transform, false);

        var bar = new GameObject("观景栏", typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup));
        var rect = (RectTransform)bar.transform;
        rect.SetParent(hud.transform, false);
        rect.anchorMin = new Vector2(0.09f, 0f);
        rect.anchorMax = new Vector2(0.91f, 0f);
        rect.pivot = new Vector2(0.5f, 0f);
        rect.anchoredPosition = new Vector2(0f, 24f);
        rect.sizeDelta = new Vector2(0f, 54f);
        var backdrop = bar.GetComponent<Image>();
        backdrop.color = new Color32(19, 38, 57, 212);
        var layout = bar.GetComponent<HorizontalLayoutGroup>();
        layout.padding = new RectOffset(9, 9, 8, 8);
        layout.spacing = 7f;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = true;

        Font font = FindFont(out bool useChinese);
        string[] labels = useChinese ? ChineseLabels : FallbackLabels;
        buttons = new Button[labels.Length];
        indicators = new Image[labels.Length];
        for (int i = 0; i < labels.Length; i++)
        {
            int index = i;
            var entry = new GameObject(labels[i], typeof(RectTransform), typeof(Image), typeof(Button),
                typeof(LayoutElement));
            entry.transform.SetParent(bar.transform, false);
            entry.GetComponent<LayoutElement>().preferredWidth = i == 2 ? 186f : 162f;
            var button = entry.GetComponent<Button>();
            button.targetGraphic = entry.GetComponent<Image>();
            button.interactable = IsViewAvailable(i);
            button.onClick.AddListener(() => SelectView(index));
            buttons[i] = button;

            var indicator = new GameObject("选中标记", typeof(RectTransform), typeof(Image));
            var line = (RectTransform)indicator.transform;
            line.SetParent(entry.transform, false);
            line.anchorMin = new Vector2(0.13f, 0f);
            line.anchorMax = new Vector2(0.87f, 0f);
            line.pivot = new Vector2(0.5f, 0f);
            line.anchoredPosition = Vector2.zero;
            line.sizeDelta = new Vector2(0f, 2f);
            indicators[i] = indicator.GetComponent<Image>();
            indicators[i].color = new Color32(160, 225, 252, 255);
            indicators[i].raycastTarget = false;

            var label = new GameObject("文字", typeof(RectTransform), typeof(Text));
            var textRect = (RectTransform)label.transform;
            textRect.SetParent(entry.transform, false);
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = new Vector2(5f, 3f);
            textRect.offsetMax = new Vector2(-5f, -3f);
            var caption = label.GetComponent<Text>();
            caption.font = font;
            caption.text = $"{i + 1}  {labels[i]}";
            caption.alignment = TextAnchor.MiddleCenter;
            caption.fontSize = 19;
            caption.resizeTextForBestFit = true;
            caption.resizeTextMinSize = 12;
            caption.resizeTextMaxSize = 19;
            caption.color = new Color32(232, 245, 255, 255);
            caption.raycastTarget = false;
        }
    }

    private void RefreshButtons()
    {
        if (buttons == null)
            return;

        for (int i = 0; i < buttons.Length; i++)
        {
            bool active = CurrentViewIndex == i;
            var colors = buttons[i].colors;
            colors.normalColor = active ? new Color32(71, 122, 153, 242) : new Color32(39, 69, 91, 215);
            colors.selectedColor = colors.normalColor;
            colors.highlightedColor = new Color32(89, 141, 169, 245);
            colors.pressedColor = new Color32(54, 95, 125, 255);
            colors.disabledColor = new Color32(33, 48, 63, 160);
            buttons[i].colors = colors;
            indicators[i].enabled = active;
        }
    }

    private Font FindFont(out bool useChinese)
    {
        string required = string.Concat(ChineseLabels);
        string[] installed = Font.GetOSInstalledFontNames();
        var candidates = PreferredFonts.Where(name => installed.Contains(name, StringComparer.OrdinalIgnoreCase)).ToArray();
        if (candidates.Length > 0)
        {
            generatedFont = Font.CreateDynamicFontFromOSFont(candidates, 19);
            if (generatedFont != null)
            {
                generatedFont.RequestCharactersInTexture(required, 19, FontStyle.Normal);
                if (required.All(generatedFont.HasCharacter))
                {
                    useChinese = true;
                    return generatedFont;
                }
                Destroy(generatedFont);
                generatedFont = null;
            }
        }

        Font builtin = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        useChinese = builtin != null && required.All(builtin.HasCharacter);
        if (!useChinese)
            Debug.LogWarning("[霜雪宗] 系统字体缺少观景栏需要的中文字形，本次显示英文标签。", this);
        return builtin;
    }
}
