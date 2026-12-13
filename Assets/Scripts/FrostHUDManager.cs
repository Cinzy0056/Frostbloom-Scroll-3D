using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[DisallowMultipleComponent]
[DefaultExecutionOrder(110)]
public sealed class FrostHUDManager : MonoBehaviour
{
    [SerializeField] private FrostWorldChronicle chronicle;
    [SerializeField] private SwordFlightController flightController;
    [SerializeField] private PlayerMovementController playerMovement;
    [SerializeField] private MainMenuAndCreationUI startupMenu;
    [SerializeField] private SpiritOpportunityNode[] opportunities;
    [SerializeField, Min(1f)] private float eventDisplaySeconds = 6f;
    [SerializeField, Min(1f)] private float insightDisplaySeconds = 8f;

    private readonly Color32 textColor = new Color32(233, 245, 255, 255);
    private readonly Color32 mutedColor = new Color32(186, 213, 229, 255);
    private readonly Color32 panelColor = new Color32(16, 34, 48, 211);
    private readonly Color32 accentColor = new Color32(124, 220, 249, 255);
    private Font font;
    private Font systemFont;
    private bool chinese;
    private RectTransform canvasRoot;
    private Text date, hourCountdown, speed, spirit, prompt, bookEntries, traitSummary, traitDetails, flightButton;
    private RectTransform spiritFill, hourFill, book, traitsPanel, saveModal;
    private IReadOnlyList<CharacterTraitPool.Trait> displayedTraits;
    private bool pauseForInsight, pauseForSave;
    private ScrollRect bookScroll;
    private CanvasGroup worldToast, insightToast;
    private Text worldHeading, worldBody, insightHeading, insightBody;
    private float worldUntil, insightUntil;
    private bool subscribed;

    private void Start()
    {
        if (chronicle == null)
            chronicle = FindFirstObjectByType<FrostWorldChronicle>();
        if (flightController == null)
            flightController = FindFirstObjectByType<SwordFlightController>();
        if (playerMovement == null && flightController != null)
            playerMovement = flightController.GetComponent<PlayerMovementController>();
        if (startupMenu == null)
            startupMenu = FindFirstObjectByType<MainMenuAndCreationUI>();
        if (opportunities == null || opportunities.Length == 0)
            opportunities = FindObjectsByType<SpiritOpportunityNode>(FindObjectsSortMode.None);
        if (chronicle == null)
            return;

        ResolveFont();
        BuildHud();
        playerMovement?.SetSharedFlightHud(true);
        Subscribe();
        RefreshStatus();
    }

    private void OnEnable()
    {
        if (canvasRoot != null)
        {
            canvasRoot.gameObject.SetActive(true);
            playerMovement?.SetSharedFlightHud(true);
            Subscribe();
        }
    }

    private void OnDisable()
    {
        if (subscribed && chronicle != null)
        {
            chronicle.WorldEventOccurred -= ShowWorldEvent;
            chronicle.InsightRecorded -= ShowInsight;
        }
        subscribed = false;
        ReleaseInsightPause();
        CloseSaveModal();
        insightUntil = worldUntil = 0f;
        playerMovement?.SetSharedFlightHud(false);
        if (canvasRoot != null)
            canvasRoot.gameObject.SetActive(false);
    }

    private void OnDestroy()
    {
        if (systemFont != null)
            Destroy(systemFont);
    }

    private void Subscribe()
    {
        if (subscribed || chronicle == null)
            return;
        chronicle.WorldEventOccurred += ShowWorldEvent;
        chronicle.InsightRecorded += ShowInsight;
        subscribed = true;
    }

    private void Update()
    {
        if (canvasRoot == null || chronicle == null)
            return;

        RefreshStatus();
        var nearest = FindNearestOpportunity();
        prompt.transform.parent.gameObject.SetActive(nearest != null);
        if (nearest != null)
        {
            SetText(prompt, chinese ? $"[按 F 参悟机缘 · {nearest.Title}]" : $"[F · Contemplate {nearest.EnglishTitle}]");
#if ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKeyDown(KeyCode.F) && nearest.TryContemplate(flightController))
                prompt.transform.parent.gameObject.SetActive(false);
#endif
        }

        UpdateToast(worldToast, worldUntil);
        UpdateToast(insightToast, insightUntil);
        if (pauseForInsight && Time.unscaledTime >= insightUntil)
            ReleaseInsightPause();
    }

    private SpiritOpportunityNode FindNearestOpportunity()
    {
        if (flightController == null || !flightController.isActiveAndEnabled)
            return null;

        SpiritOpportunityNode nearest = null;
        float nearestDistance = float.PositiveInfinity;
        Vector3 position = flightController.transform.position;
        foreach (var node in opportunities)
        {
            if (node == null || !node.IsInReach(flightController) || chronicle.HasInsight(node.Id))
                continue;

            float distance = (position - node.transform.position).sqrMagnitude;
            if (distance < nearestDistance)
            {
                nearest = node;
                nearestDistance = distance;
            }
        }
        return nearest;
    }

    private void RefreshStatus()
    {
        SetText(date, chronicle.Date(chinese));
        SetText(hourCountdown, $"{Mathf.CeilToInt(chronicle.SecondsUntilNextHour):00}s" +
            (chronicle.IsInSpecialEvent ? Local(" · 暂停", " · Paused") : ""));
        hourFill.anchorMax = new Vector2(1f - chronicle.HourProgress, 1f);
        RefreshTraits();
        if (playerMovement != null)
        {
            SetText(flightButton, playerMovement.IsMountedOrMounting ? Local("落剑 (V)", "Land (V)") : Local("御剑 (V)", "Mount (V)"));
            flightButton.GetComponentInParent<Button>().interactable = playerMovement.ControlAllowed;
        }
        if (flightController == null)
            return;

        SetText(speed, $"{flightController.CurrentSpeed:0.0} m/s");
        SetText(spirit, $"{Local("灵气", "Spirit")}  {flightController.CurrentSpirit:0}/{flightController.MaxSpirit:0}");
        float ratio = Mathf.Clamp01(flightController.CurrentSpirit / flightController.MaxSpirit);
        if (!Mathf.Approximately(spiritFill.anchorMax.x, ratio))
            spiritFill.anchorMax = new Vector2(ratio, 1f);
    }

    private void ShowWorldEvent(FrostWorldChronicle.WorldRecord record)
    {
        worldHeading.text = Local("沧海桑田", "World Chronicle") + "  ·  " + RecordDate(record.historicHour, record.hour, record.season);
        worldBody.text = FrostWorldChronicle.EventText(record, chinese);
        worldUntil = Time.unscaledTime + eventDisplaySeconds;
        UpdateToast(worldToast, worldUntil);
        RefreshBookIfOpen();
    }

    private void ShowInsight(FrostWorldChronicle.InsightRecord record, bool breakthrough)
    {
        string result = breakthrough
            ? $" · {Local("突破至", "Attained")} {chronicle.RealmName(chinese)}"
            : "";
        insightHeading.text = (chinese ? record.title : record.englishTitle) + result;
        string reflection = chinese ? record.reflection : record.englishReflection;
        insightBody.text = $"{reflection}\n{Local("修为", "Cultivation")} +{record.cultivation}  ·  {Local("灵气上限提升", "Spirit capacity increased")}";
        insightUntil = Time.unscaledTime + insightDisplaySeconds;
        if (!pauseForInsight)
        {
            chronicle.EnterSpecialEvent();
            pauseForInsight = true;
        }
        UpdateToast(insightToast, insightUntil);
        RefreshBookIfOpen();
    }

    private static void UpdateToast(CanvasGroup toast, float until)
    {
        float remaining = until - Time.unscaledTime;
        toast.alpha = Mathf.Clamp01(remaining / 1.3f);
        toast.gameObject.SetActive(remaining > 0f);
    }

    private void BuildHud()
    {
        canvasRoot = NewRect(transform, "Canvas_修仙仪表盘", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        var canvas = canvasRoot.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 21;
        var scaler = canvas.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1280f, 720f);
        scaler.matchWidthOrHeight = 0.25f;
        if (EventSystem.current == null)
            new GameObject("EventSystem_修仙", typeof(EventSystem), typeof(StandaloneInputModule))
                .transform.SetParent(canvasRoot, false);

        var upperLeft = Panel(canvasRoot, "时辰", new Vector2(0f, 1f), new Vector2(22f, -22f), new Vector2(260f, 79f));
        TextAt(upperLeft, Local("霜雪宗 · 永雪", "Shuangxue Sect · Everlasting Snow"), 18, 12, 5, 235, 28);
        date = TextAt(upperLeft, "", 16, 12, 33, 150, 25, mutedColor);
        hourCountdown = TextAt(upperLeft, "", 14, 158, 33, 90, 25, mutedColor, TextAnchor.MiddleRight);
        hourFill = BuildProgress(upperLeft, "时辰倒计时", 63, 236);

        var lowerLeft = Panel(canvasRoot, "御剑状态", Vector2.zero, new Vector2(22f, 92f), new Vector2(274f, 133f));
        traitSummary = AddButton(lowerLeft, Local("出生词条", "Birth Traits"), new Vector2(0, 1), new Vector2(12, -9),
            new Vector2(250, 30), () => traitsPanel.gameObject.SetActive(!traitsPanel.gameObject.activeSelf));
        spirit = TextAt(lowerLeft, "", 14, 12, 44, 145, 21, mutedColor);
        speed = TextAt(lowerLeft, "", 15, 158, 44, 104, 21, accentColor, TextAnchor.MiddleRight);
        spiritFill = BuildProgress(lowerLeft, "灵气槽", 70, 250);
        flightButton = AddButton(lowerLeft, Local("御剑 (V)", "Mount (V)"), new Vector2(0, 1), new Vector2(12, -87),
            new Vector2(250, 34), () => playerMovement?.ToggleFlight());
        traitsPanel = Panel(canvasRoot, "完整出生词条", Vector2.zero, new Vector2(22, 235), new Vector2(274, 177));
        traitDetails = TextAt(traitsPanel, "", 16, 12, 9, 250, 157, textColor, TextAnchor.UpperLeft);
        traitDetails.lineSpacing = 1.23f;
        traitsPanel.gameObject.SetActive(false);

        var topRight = new Vector2(1, 1);
        AddButton(canvasRoot, Local("保存进度", "Save Progress"), topRight, new Vector2(-22, -22), new Vector2(120, 34), OpenSaveModal);
        AddButton(canvasRoot, Local("返回主菜单", "Main Menu"), topRight, new Vector2(-150, -22), new Vector2(127, 34),
            () => startupMenu?.OpenMainMenu());
        AddButton(canvasRoot, Local("霜华笺·机缘录", "Frostbloom Journal"), topRight,
            new Vector2(-22, -64), new Vector2(181, 32), ToggleBook);
        BuildBook();
        var hint = Panel(canvasRoot, "参悟提示", new Vector2(0.5f, 0f), new Vector2(0f, 92f), new Vector2(412f, 38f));
        prompt = TextAt(hint, "", 16, 6, 0, 400, 38, textColor, TextAnchor.MiddleCenter);
        hint.gameObject.SetActive(false);

        worldToast = BuildToast("沧海桑田", new Vector2(0.5f, 1f), new Vector2(0f, -22f),
            new Vector2(383f, 87f), out worldHeading, out worldBody);
        insightToast = BuildToast("参悟心得", new Vector2(0.5f, 0f), new Vector2(0f, 144f),
            new Vector2(446f, 104f), out insightHeading, out insightBody);
        BuildSaveModal();
    }

    private RectTransform BuildProgress(Transform parent, string name, float top, float width)
    {
        var track = Panel(parent, name, new Vector2(0, 1), new Vector2(12, -top),
            new Vector2(width, 5), new Color32(72, 104, 123, 220));
        var fill = NewRect(track, "进度", typeof(Image));
        Stretch(fill, Vector2.zero, Vector2.zero);
        var image = fill.GetComponent<Image>();
        image.color = accentColor;
        image.raycastTarget = false;
        return fill;
    }

    private void RefreshTraits()
    {
        var selected = startupMenu != null ? startupMenu.SelectedTraits : null;
        if (ReferenceEquals(displayedTraits, selected) && !string.IsNullOrEmpty(traitDetails.text))
            return;
        displayedTraits = selected;
        bool available = selected != null && selected.Count > 0;
        traitSummary.text = available && chinese
            ? $"{selected[0].Text} · {selected[1].Text}  ▸" : Local("出生词条  ▸", "Birth Traits  >");
        traitDetails.text = available
            ? string.Join("\n", selected.Select(trait => $"{trait.Category}  ·  {trait.Text}"))
            : Local("尚未建角。", "No character created yet.");
    }

    private void BuildSaveModal()
    {
        saveModal = NewRect(canvasRoot, "存档提示", typeof(Image));
        Stretch(saveModal, Vector2.zero, Vector2.zero);
        saveModal.GetComponent<Image>().color = new Color32(7, 18, 30, 135);
        var card = Panel(saveModal, "保存进度", new Vector2(.5f, .5f), Vector2.zero, new Vector2(500, 158));
        TextAt(card, Local("存档框架已预留，具体序列化逻辑待接入", "The save framework is reserved. Serialization will be connected later."),
            18, 25, 22, 450, 60, textColor, TextAnchor.MiddleCenter);
        AddButton(card, Local("关闭", "Close"), new Vector2(.5f, 0), new Vector2(0, 19), new Vector2(130, 34), CloseSaveModal);
        saveModal.gameObject.SetActive(false);
    }

    private void OpenSaveModal()
    {
        if (pauseForSave) return;
        chronicle.EnterSpecialEvent();
        pauseForSave = true;
        saveModal.gameObject.SetActive(true);
    }

    private void CloseSaveModal()
    {
        if (pauseForSave && chronicle != null)
            chronicle.ExitSpecialEvent();
        pauseForSave = false;
        if (saveModal != null)
            saveModal.gameObject.SetActive(false);
    }

    private void ReleaseInsightPause()
    {
        if (pauseForInsight && chronicle != null)
            chronicle.ExitSpecialEvent();
        pauseForInsight = false;
    }

    private string RecordDate(bool hourBased, int hour, int season) => hourBased
        ? FrostWorldChronicle.FormatHour(hour, chinese) : FrostWorldChronicle.FormatDate(season, chinese);

    private void BuildBook()
    {
        book = Panel(canvasRoot, "机缘录", new Vector2(1f, 1f), new Vector2(-22f, -105f), new Vector2(347f, 372f));
        book.gameObject.AddComponent<ScrollRect>();
        bookScroll = book.GetComponent<ScrollRect>();
        bookScroll.horizontal = false;
        bookScroll.movementType = ScrollRect.MovementType.Clamped;
        bookScroll.scrollSensitivity = 28f;
        book.GetComponent<Image>().raycastTarget = true;

        var viewport = NewRect(book, "可滚动视口", typeof(RectMask2D), typeof(Image));
        Stretch(viewport, new Vector2(13f, 10f), new Vector2(-13f, -10f));
        viewport.GetComponent<Image>().color = Color.clear;
        var contents = NewRect(viewport, "札记", typeof(Text), typeof(ContentSizeFitter));
        contents.anchorMin = new Vector2(0f, 1f);
        contents.anchorMax = new Vector2(1f, 1f);
        contents.pivot = new Vector2(0.5f, 1f);
        contents.anchoredPosition = Vector2.zero;
        contents.sizeDelta = Vector2.zero;
        var fitter = contents.GetComponent<ContentSizeFitter>();
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        bookEntries = contents.GetComponent<Text>();
        ConfigureText(bookEntries, 15, textColor, TextAnchor.UpperLeft);
        bookEntries.lineSpacing = 1.15f;
        bookScroll.viewport = viewport;
        bookScroll.content = contents;
        book.gameObject.SetActive(false);
    }

    private void ToggleBook()
    {
        book.gameObject.SetActive(!book.gameObject.activeSelf);
        if (book.gameObject.activeSelf)
        {
            RefreshBookIfOpen();
            Canvas.ForceUpdateCanvases();
            bookScroll.verticalNormalizedPosition = 1f;
        }
    }

    private void RefreshBookIfOpen()
    {
        if (!book.gameObject.activeSelf)
            return;

        var text = new StringBuilder();
        text.AppendLine(Local("已参悟机缘", "Insights Recorded")).AppendLine();
        if (chronicle.Insights.Count == 0)
            text.AppendLine(Local("尚无记载。", "No entries yet."));
        foreach (var entry in chronicle.Insights.Reverse())
        {
            text.AppendLine(chinese ? entry.title : entry.englishTitle)
                .AppendLine(RecordDate(entry.historicHour, entry.hour, entry.season))
                .AppendLine(chinese ? entry.reflection : entry.englishReflection).AppendLine();
        }

        text.AppendLine().AppendLine(Local("沧海桑田", "World Chronicle")).AppendLine();
        if (chronicle.WorldHistory.Count == 0)
            text.AppendLine(Local("尚无记载。", "No entries yet."));
        foreach (var entry in chronicle.WorldHistory.Reverse())
        {
            text.AppendLine(RecordDate(entry.historicHour, entry.hour, entry.season))
                .AppendLine(FrostWorldChronicle.EventText(entry, chinese)).AppendLine();
        }
        bookEntries.text = text.ToString();
    }

    private CanvasGroup BuildToast(string name, Vector2 anchor, Vector2 position, Vector2 size,
        out Text heading, out Text body)
    {
        var panel = Panel(canvasRoot, name, anchor, position, size, new Color32(22, 42, 54, 232));
        Panel(panel, "卷轴边", new Vector2(0f, 1f), new Vector2(0f, 0f),
            new Vector2(3f, size.y), new Color32(125, 199, 224, 171));
        heading = TextAt(panel, "", 16, 16, 7, size.x - 32, 26f, accentColor);
        body = TextAt(panel, "", 16, 16, 36, size.x - 32, size.y - 42, textColor, TextAnchor.UpperLeft);
        var group = panel.gameObject.AddComponent<CanvasGroup>();
        group.alpha = 0f;
        group.blocksRaycasts = false;
        panel.gameObject.SetActive(false);
        return group;
    }

    private Text AddButton(Transform parent, string label, Vector2 anchor, Vector2 position, Vector2 size,
        UnityEngine.Events.UnityAction action)
    {
        var rect = Panel(parent, label.Length > 0 ? label : "流速", anchor, position, size, new Color32(45, 86, 110, 230));
        var image = rect.GetComponent<Image>();
        image.raycastTarget = true;
        var button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        var colors = button.colors;
        colors.highlightedColor = new Color32(191, 229, 247, 255);
        colors.pressedColor = new Color32(143, 195, 221, 255);
        button.colors = colors;
        button.onClick.AddListener(action);
        return TextAt(rect, label, 15, 2, 0, size.x - 4f, size.y, textColor, TextAnchor.MiddleCenter);
    }

    private RectTransform Panel(Transform parent, string name, Vector2 anchor, Vector2 position, Vector2 size,
        Color32? color = null)
    {
        var rect = NewRect(parent, name, typeof(Image));
        rect.anchorMin = rect.anchorMax = rect.pivot = anchor;
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
        var image = rect.GetComponent<Image>();
        image.color = color ?? panelColor;
        image.raycastTarget = false;
        return rect;
    }

    private Text TextAt(Transform parent, string content, int size, float x, float y, float width, float height,
        Color32? color = null, TextAnchor alignment = TextAnchor.MiddleLeft)
    {
        var rect = NewRect(parent, "文字", typeof(Text));
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
        rect.anchoredPosition = new Vector2(x, -y);
        rect.sizeDelta = new Vector2(width, height);
        var label = rect.GetComponent<Text>();
        ConfigureText(label, size, color ?? textColor, alignment);
        label.text = content;
        return label;
    }

    private void ConfigureText(Text label, int size, Color32 color, TextAnchor alignment)
    {
        label.font = font;
        label.fontSize = size;
        label.color = color;
        label.alignment = alignment;
        label.raycastTarget = false;
        label.supportRichText = false;
        label.verticalOverflow = VerticalWrapMode.Overflow;
    }

    private static RectTransform NewRect(Transform parent, string name, params System.Type[] components)
    {
        var rect = (RectTransform)new GameObject(name, new[] { typeof(RectTransform) }.Concat(components).ToArray()).transform;
        rect.SetParent(parent, false);
        return rect;
    }

    private static void Stretch(RectTransform rect, Vector2 min, Vector2 max)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = min;
        rect.offsetMax = max;
    }

    private string Local(string zh, string en) => chinese ? zh : en;

    private static void SetText(Text target, string value)
    {
        if (target.text != value)
            target.text = value;
    }

    private void ResolveFont()
    {
        string[] candidates =
        {
            "Microsoft YaHei UI", "Microsoft YaHei", "Microsoft JhengHei", "SimHei", "SimSun",
            "PingFang SC", "Noto Sans CJK SC", "Source Han Sans SC", "WenQuanYi Micro Hei", "Arial Unicode MS"
        };
        string[] installed = Font.GetOSInstalledFontNames();
        var matching = candidates.Where(candidate => installed.Contains(candidate, System.StringComparer.OrdinalIgnoreCase)).ToArray();
        string sample = FrostWorldChronicle.ChineseFontSample + CharacterTraitPool.FontSample +
            "第一二三四五六七八九十日时霜雪宗永雪历年灵气暂停按参悟机缘霜华笺录心得突破至修为上限提升已尚无记载沧海桑田出生词条御剑落剑保存进度返回主菜单档框架预留具体序列化逻辑待接入关闭未建角";
        foreach (var node in opportunities)
            if (node != null)
                sample += node.Title + node.Reflection;
        foreach (var entry in chronicle.Insights)
            sample += entry.title + entry.reflection;

        if (matching.Length > 0)
        {
            systemFont = Font.CreateDynamicFontFromOSFont(matching, 19);
            if (systemFont != null)
            {
                systemFont.RequestCharactersInTexture(sample, 19, FontStyle.Normal);
                chinese = sample.All(character => char.IsWhiteSpace(character) || systemFont.HasCharacter(character));
                if (chinese)
                {
                    font = systemFont;
                    return;
                }
            }
        }

        font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        chinese = font != null && sample.All(character => char.IsWhiteSpace(character) || font.HasCharacter(character));
        if (!chinese)
            Debug.LogWarning("[霜雪宗] 系统缺少部分中文字形，修仙 HUD 使用英文标签。", this);
    }
}
