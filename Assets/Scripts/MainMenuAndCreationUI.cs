using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[DefaultExecutionOrder(-120)]
[DisallowMultipleComponent]
public sealed class MainMenuAndCreationUI : MonoBehaviour
{
    [SerializeField] private PlayerMovementController player;
    [SerializeField] private Camera mainCamera;
    [SerializeField] private FrostFreeCamera orbit;
    [SerializeField] private CameraViewManager views;
    [SerializeField] private FrostHUDManager hud;
    [SerializeField] private FrostWorldChronicle chronicle;
    [SerializeField] private Transform panorama;
    [SerializeField] private GameObject maleModel;
    [SerializeField] private GameObject femaleModel;
    [SerializeField, Min(0.1f)] private float cameraTransitionSeconds = 0.95f;

    private static readonly Color32 Paper = new Color32(14, 33, 48, 222);
    private static readonly Color32 Ink = new Color32(230, 245, 251, 255);
    private static readonly Color32 Frost = new Color32(155, 219, 239, 255);
    private static readonly Color32 ButtonColor = new Color32(43, 75, 93, 242);
    private static readonly Color32 Chosen = new Color32(73, 125, 149, 255);

    public IReadOnlyList<CharacterTraitPool.Trait> SelectedTraits { get; private set; }
    public bool IsFemale { get; private set; }
    public bool HasEnteredWorld { get; private set; }

    private RectTransform canvas, main, creation, notice;
    private Text[] traitValues, traitLabels;
    private Image maleButton, femaleButton;
    private Font font, dynamicFont;
    private bool wasViewsEnabled, wasHudEnabled, wasChronicleEnabled, controlsHeld, wasControlAllowed;
    private bool transitioning, entering;
    private float elapsed;
    private Vector3 from, to;
    private Quaternion fromRotation, toRotation;

    private void Start()
    {
        if (player == null || mainCamera == null || orbit == null || panorama == null ||
            maleModel == null || femaleModel == null)
        {
            Debug.LogWarning("[霜雪宗] 启动菜单缺少场景引用，请重新运行建角装配菜单。", this);
            return;
        }

        wasControlAllowed = player.ControlAllowed;
        SuspendGameplay();
        mainCamera.transform.SetPositionAndRotation(panorama.position, panorama.rotation);
        ResolveFont();
        CreateUi();
    }

    private void SuspendGameplay()
    {
        wasViewsEnabled = views != null && views.enabled;
        wasHudEnabled = hud != null && hud.enabled;
        wasChronicleEnabled = chronicle != null && chronicle.enabled;
        if (views != null) views.enabled = false;
        if (hud != null) hud.enabled = false;
        if (chronicle != null) chronicle.enabled = false;
        player.SetControlAllowed(false);
        orbit.SetFollowing(false);
        controlsHeld = true;
    }

    private void ReleaseGameplay(bool entered)
    {
        if (!controlsHeld)
            return;
        controlsHeld = false;
        if (orbit != null)
        {
            orbit.ResetBehind();
            orbit.SetFollowing(true);
        }
        ToggleFlightCanvas(true);
        if (player != null) player.SetControlAllowed(entered || wasControlAllowed);
        if (views != null) views.enabled = wasViewsEnabled;
        if (hud != null) hud.enabled = wasHudEnabled;
        if (chronicle != null) chronicle.enabled = wasChronicleEnabled;
    }

    private void ToggleFlightCanvas(bool visible)
    {
        if (player == null) return;
        var flightUi = player.transform.Find("Canvas_御剑形态");
        if (flightUi != null && flightUi.gameObject.activeSelf != visible)
            flightUi.gameObject.SetActive(visible);
    }

    private void LateUpdate()
    {
        if (!controlsHeld)
            return;
        ToggleFlightCanvas(false);
        if (!transitioning)
            return;

        elapsed += Time.unscaledDeltaTime;
        float t = Mathf.Clamp01(elapsed / cameraTransitionSeconds);
        float eased = Mathf.SmoothStep(0f, 1f, t);
        mainCamera.transform.SetPositionAndRotation(Vector3.Lerp(from, to, eased),
            Quaternion.Slerp(fromRotation, toRotation, eased));
        if (t < 1f) return;
        transitioning = false;
        if (entering)
        {
            HasEnteredWorld = true;
            canvas.gameObject.SetActive(false);
            ReleaseGameplay(true);
        }
    }

    private void MoveCamera(Vector3 position, Quaternion rotation)
    {
        from = mainCamera.transform.position;
        fromRotation = mainCamera.transform.rotation;
        to = position;
        toRotation = rotation;
        elapsed = 0f;
        transitioning = true;
    }

    private void BeginCreation()
    {
        main.gameObject.SetActive(false);
        creation.gameObject.SetActive(true);
        RollTraits();
        SelectModel(false);
    }

    public void OpenMainMenu()
    {
        if (canvas == null || controlsHeld)
            return;

        HasEnteredWorld = false;
        entering = false;
        transitioning = false;
        SuspendGameplay();
        mainCamera.transform.SetPositionAndRotation(panorama.position, panorama.rotation);
        canvas.gameObject.SetActive(true);
        notice.gameObject.SetActive(false);
        creation.gameObject.SetActive(false);
        creation.GetComponent<CanvasGroup>().interactable = true;
        main.gameObject.SetActive(true);
    }

    private void SelectModel(bool female)
    {
        IsFemale = female;
        Transform selected = female ? femaleModel.transform : maleModel.transform;
        maleModel.SetActive(!female);
        femaleModel.SetActive(female);
        maleButton.color = female ? ButtonColor : Chosen;
        femaleButton.color = female ? Chosen : ButtonColor;
        var renderers = selected.GetComponentsInChildren<Renderer>();
        Bounds bounds = new Bounds(player.transform.position + Vector3.up * 0.85f, Vector3.one * 1.75f);
        if (renderers.Length > 0)
        {
            bounds = renderers[0].bounds;
            foreach (var renderer in renderers.Skip(1)) bounds.Encapsulate(renderer.bounds);
        }

        Vector3 target = bounds.center + Vector3.up * 0.05f;
        Vector3 offset = (player.transform.forward + player.transform.right * 0.38f + Vector3.up * 0.13f).normalized;
        float range = Mathf.Max(2.8f, bounds.size.y * 1.8f);
        // A nearby wall may make a front quarter view unusable. Try the other side before moving in.
        float clearance = PreviewClearance(target, offset, range);
        if (clearance < range - 0.1f)
        {
            Vector3 alternative = Vector3.Reflect(offset, player.transform.right);
            float otherClearance = PreviewClearance(target, alternative, range);
            if (otherClearance > clearance)
            {
                offset = alternative;
                clearance = otherClearance;
            }
        }
        Vector3 position = target + offset * clearance;
        Quaternion centered = Quaternion.LookRotation(target - position);
        Vector3 aim = target + centered * Vector3.right * (clearance * 0.25f);
        MoveCamera(position, Quaternion.LookRotation(aim - position));
    }

    private float PreviewClearance(Vector3 target, Vector3 offset, float range)
    {
        float usable = range;
        foreach (var hit in Physics.SphereCastAll(target, 0.12f, offset, range, ~0, QueryTriggerInteraction.Ignore))
            if (!hit.collider.transform.IsChildOf(player.transform))
                usable = Mathf.Min(usable, Mathf.Max(0.25f, hit.distance - 0.15f));
        return usable;
    }

    private void RollTraits()
    {
        SelectedTraits = CharacterTraitPool.RollAllTraits();
        for (int i = 0; i < SelectedTraits.Count; i++)
        {
            traitLabels[i].text = SelectedTraits[i].Category;
            traitValues[i].text = SelectedTraits[i].Text;
        }
    }

    private void FinishCreation()
    {
        if (entering) return;
        entering = true;
        creation.GetComponent<CanvasGroup>().interactable = false;
        orbit.ResetBehind();
        orbit.GetBehindPose(out Vector3 position, out Quaternion rotation);
        MoveCamera(position, rotation);
    }

    private void CreateUi()
    {
        if (EventSystem.current == null)
            new GameObject("EventSystem_建角", typeof(EventSystem), typeof(StandaloneInputModule)).transform.SetParent(transform, false);

        canvas = Rect(transform, "Canvas_启动与建角");
        var overlay = canvas.gameObject.AddComponent<Canvas>();
        overlay.renderMode = RenderMode.ScreenSpaceOverlay;
        overlay.sortingOrder = 100;
        var scaler = canvas.gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1280, 720);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
        canvas.gameObject.AddComponent<GraphicRaycaster>();

        main = Full(canvas, "启动主菜单");
        FullShade(main, new Color32(10, 24, 38, 58));
        var menu = Panel(main, "霜华笺", new Vector2(0, 0.5f), new Vector2(52, 0), new Vector2(366, 368));
        TextAt(menu, "《霜华笺·霜雪宗》", 35, 22, 49, 322, 75, Ink, TextAnchor.MiddleCenter);
        Rule(menu, 32, 153, 302);
        ButtonAt(menu, "新的游戏", 32, 172, 302, 46, BeginCreation);
        ButtonAt(menu, "读取存档", 32, 231, 302, 43, () => notice.gameObject.SetActive(true));
        ButtonAt(menu, "退出游戏", 32, 285, 302, 43, Quit);
        notice = Full(main, "读档提示");
        FullShade(notice, new Color32(7, 18, 30, 119));
        var dialog = Panel(notice, "暂无存档", new Vector2(.5f, .5f), Vector2.zero, new Vector2(478, 156));
        TextAt(dialog, "暂无存档记录（存档功能待后续接入）", 19, 24, 24, 430, 45, Ink, TextAnchor.MiddleCenter);
        ButtonAt(dialog, "返回", 156, 89, 166, 39, () => notice.gameObject.SetActive(false));
        notice.gameObject.SetActive(false);

        creation = Full(canvas, "创建角色");
        creation.gameObject.AddComponent<CanvasGroup>();
        FullShade(creation, new Color32(10, 24, 38, 36));
        var roles = Panel(creation, "选择主角", new Vector2(0, 0), new Vector2(36, 35), new Vector2(350, 111));
        TextAt(roles, "选择主角", 19, 18, 10, 312, 28, Frost);
        maleButton = ButtonAt(roles, "男修（男主）", 18, 48, 150, 44, () => SelectModel(false));
        femaleButton = ButtonAt(roles, "女修（女主）", 181, 48, 150, 44, () => SelectModel(true));

        var details = Panel(creation, "出生词条", new Vector2(1, .5f), new Vector2(-37, 0), new Vector2(385, 501));
        TextAt(details, "出生词条", 31, 23, 18, 339, 45, Ink);
        Rule(details, 24, 76, 337);
        traitLabels = new Text[6];
        traitValues = new Text[6];
        for (int i = 0; i < traitValues.Length; i++)
        {
            float row = 89 + i * 45;
            traitLabels[i] = TextAt(details, "", 16, 25, row, 109, 35, Frost);
            traitValues[i] = TextAt(details, "", 21, 132, row, 230, 35, Ink);
            Rule(details, 24, row + 38, 337);
        }
        ButtonAt(details, "重随命格", 24, 372, 337, 41, RollTraits);
        ButtonAt(details, "踏入霜雪宗", 24, 426, 337, 49, FinishCreation).color = Chosen;
        ButtonAt(creation, "返回主菜单", 35, 29, 151, 36, ReturnToMenu);
        creation.gameObject.SetActive(false);
    }

    private void ReturnToMenu()
    {
        if (entering) return;
        creation.gameObject.SetActive(false);
        main.gameObject.SetActive(true);
        MoveCamera(panorama.position, panorama.rotation);
    }

    private static void Quit()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    private void ResolveFont()
    {
        string sample = CharacterTraitPool.FontSample +
            "霜华笺霜雪宗新的游戏读取存档退出暂无记录功能待后续接入返回选择主角男女修出生词条重随命格踏主菜单（）";
        var installed = Font.GetOSInstalledFontNames();
        string[] preferred = { "Microsoft YaHei UI", "Microsoft YaHei", "SimSun", "SimHei", "Microsoft JhengHei",
            "PingFang SC", "Heiti SC", "Noto Sans CJK SC", "Source Han Sans SC", "WenQuanYi Micro Hei", "Arial Unicode MS" };
        var candidates = preferred.Where(name => installed.Contains(name, System.StringComparer.OrdinalIgnoreCase)).ToArray();
        if (candidates.Length > 0)
        {
            dynamicFont = Font.CreateDynamicFontFromOSFont(candidates, 23);
            if (dynamicFont != null)
            {
                dynamicFont.RequestCharactersInTexture(sample, 23);
                font = dynamicFont;
                if (sample.All(font.HasCharacter))
                    return;
            }
        }

        if (font == null)
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (!sample.All(font.HasCharacter))
            Debug.LogWarning("[霜雪宗] 当前系统字体缺少部分中文字形，建角词条保留中文原文。", this);
    }

    private RectTransform Panel(Transform parent, string name, Vector2 anchor, Vector2 position, Vector2 size)
    {
        var panel = Rect(parent, name);
        panel.anchorMin = panel.anchorMax = panel.pivot = anchor;
        panel.anchoredPosition = position;
        panel.sizeDelta = size;
        var image = panel.gameObject.AddComponent<Image>();
        image.color = Paper;
        image.raycastTarget = true;
        return panel;
    }

    private void Rule(Transform parent, float x, float y, float width)
    {
        var rule = Position(parent, "银线", x, y, width, 1);
        var image = rule.gameObject.AddComponent<Image>();
        image.color = new Color32(139, 193, 211, 106);
        image.raycastTarget = false;
    }

    private Image ButtonAt(Transform parent, string caption, float x, float y, float width, float height,
        UnityEngine.Events.UnityAction action)
    {
        var rect = Position(parent, caption, x, y, width, height);
        var image = rect.gameObject.AddComponent<Image>();
        image.color = ButtonColor;
        var button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        button.onClick.AddListener(action);
        TextAt(rect, caption, 18, 4, 0, width - 8, height, Ink, TextAnchor.MiddleCenter);
        return image;
    }

    private Text TextAt(Transform parent, string value, int size, float x, float y, float width, float height,
        Color color, TextAnchor alignment = TextAnchor.MiddleLeft)
    {
        var label = Position(parent, "文字", x, y, width, height).gameObject.AddComponent<Text>();
        label.font = font;
        label.fontSize = size;
        label.text = value;
        label.color = color;
        label.alignment = alignment;
        label.raycastTarget = false;
        label.supportRichText = false;
        return label;
    }

    private static RectTransform Position(Transform parent, string name, float x, float y, float width, float height)
    {
        var rect = Rect(parent, name);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(x, -y);
        rect.sizeDelta = new Vector2(width, height);
        return rect;
    }

    private static void FullShade(Transform parent, Color color)
    {
        var image = Full(parent, "暗纹").gameObject.AddComponent<Image>();
        image.color = color;
    }

    private static RectTransform Full(Transform parent, string name)
    {
        var rect = Rect(parent, name);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        return rect;
    }

    private static RectTransform Rect(Transform parent, string name)
    {
        var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
        rect.SetParent(parent, false);
        return rect;
    }

    private void OnDisable()
    {
        if (canvas != null)
            canvas.gameObject.SetActive(false);
        ReleaseGameplay(false);
    }

    private void OnDestroy()
    {
        if (dynamicFont != null)
            Destroy(dynamicFont);
    }
}
