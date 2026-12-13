using System;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class FrostWorldChronicle : MonoBehaviour
{
    public const float SecondsPerHour = 60f;
    public const int HoursPerDay = 12;

    [Serializable]
    public sealed class InsightRecord
    {
        public string id, title, reflection, englishTitle, englishReflection;
        public int season, cultivation;
        public int hour;
        public bool historicHour;
    }

    [Serializable]
    public sealed class WorldRecord
    {
        public int eventIndex, season;
        public int hour;
        public bool historicHour;
    }

    [Serializable]
    private sealed class SaveState
    {
        public int version = 2;
        public int hour, nextEventHour, cultivation;
        public int age = 18;
        public double secondsIntoHour;
        public List<InsightRecord> insights = new List<InsightRecord>();
        public List<WorldRecord> events = new List<WorldRecord>();
    }

    private static readonly string[] Seasons = { "春", "夏", "秋", "冬" };
    private static readonly string[] Hours = { "子", "丑", "寅", "卯", "辰", "巳", "午", "未", "申", "酉", "戌", "亥" };
    private static readonly string[] RomanizedHours = { "Zi", "Chou", "Yin", "Mao", "Chen", "Si", "Wu", "Wei", "Shen", "You", "Xu", "Hai" };
    private static readonly string[] EnglishSeasons = { "Spring", "Summer", "Autumn", "Winter" };
    private static readonly string[] Realms = { "练气一层", "练气二层", "筑基期", "筑基中期", "金丹初期" };
    private static readonly string[] EnglishRealms = { "Qi Refinement I", "Qi Refinement II", "Foundation", "Mid Foundation", "Early Golden Core" };
    private static readonly int[] Thresholds = { 0, 20, 55, 95, 145 };
    private static readonly int[] LifeLimits = { 120, 145, 200, 260, 340 };

    private static readonly string[,] EventTexts =
    {
        { "万年玄冰裂隙开启，凝笺主殿灵气微颤。", "Ancient ice has split. The Main Hall trembles with a trace of spirit qi." },
        { "寒星挟雪而落，月霜台浮现一道悟痕。", "A cold star fell through the snow. A trace of insight appeared on Moon Terrace." },
        { "外围冰晶林海风声忽止，有半卷古书露出雪面。", "The outer ice grove fell silent. Half an ancient scroll surfaced in the snow." },
        { "风雪暂歇，云海之上游过一线极光。", "The snowfall paused. A ribbon of aurora crossed the sea of clouds." },
        { "高空残阁传来三声古琴，尾音迟迟未散。", "Three notes rose from the floating ruins. The last lingered in the air." },
        { "霜照阙下旧灯自明，青焰照见被雪埋没的旧阶。", "An old lamp lit itself beneath the gate, revealing steps buried in snow." },
        { "寒墨书楼一夜无风，空案上却多了一页未干的墨笺。", "The library stood windless. An ink-wet page appeared on an empty desk." },
        { "浮冰群缓缓易位，云间露出一条罕有人行的旧航道。", "The drifting floes shifted, revealing an old route through the clouds." }
    };

    [SerializeField] private SwordFlightController flightController;
    [SerializeField] private string saveSlot = "main";
    [SerializeField, Min(0f)] private float timeScaleMultiplier = 1f;
    [SerializeField, Min(1)] private int earliestEventDays = 2;
    [SerializeField, Min(1)] private int latestEventDays = 4;
    [SerializeField, Min(0f)] private float spiritPerRealm = 15f;
    [SerializeField, Min(0f)] private float spiritPerInsight = 5f;
    [SerializeField, Min(0f)] private float speedBonusPerRealm = 0.075f;

    private SaveState state;
    private bool dirty;
    private float flushIn;
    private int specialEventDepth;

    private string SaveKey => "FrostbloomScroll.Chronicle.v1." + saveSlot;
    public int Age => state.age;
    public int Cultivation => state.cultivation;
    public int Lifespan => LifeLimits[RealmIndex];
    public int ElapsedHours => state.hour;
    public int Day => state.hour / HoursPerDay + 1;
    public int HourIndex => state.hour % HoursPerDay;
    public float HourProgress => Mathf.Clamp01((float)(state.secondsIntoHour / SecondsPerHour));
    public float SecondsUntilNextHour => (float)(SecondsPerHour - state.secondsIntoHour);
    public bool IsInSpecialEvent => specialEventDepth > 0;
    public IReadOnlyList<InsightRecord> Insights => state.insights;
    public IReadOnlyList<WorldRecord> WorldHistory => state.events;
    public event Action<WorldRecord> WorldEventOccurred;
    public event Action<InsightRecord, bool> InsightRecorded;

    private int RealmIndex
    {
        get
        {
            for (int i = Thresholds.Length - 1; i > 0; i--)
                if (state.cultivation >= Thresholds[i])
                    return i;
            return 0;
        }
    }

    private void Awake()
    {
        state = new SaveState();
        string json = PlayerPrefs.GetString(SaveKey, "");
        if (!string.IsNullOrEmpty(json))
        {
            try
            {
                var loaded = JsonUtility.FromJson<SaveState>(json);
                if (loaded != null && (loaded.version == 1 || loaded.version == 2) && loaded.insights != null && loaded.events != null)
                {
                    state = loaded;
                    state.version = 2; // Earlier calendar dates remain on their original records.
                }
            }
            catch (ArgumentException ex)
            {
                Debug.LogWarning($"[霜雪宗] 历法存档无法读取，以初始纪年进入场景。{ex.Message}", this);
            }
        }

        state.hour = Mathf.Max(0, state.hour);
        if (state.secondsIntoHour < 0 || state.secondsIntoHour >= SecondsPerHour || double.IsNaN(state.secondsIntoHour))
            state.secondsIntoHour = 0;
        if (state.nextEventHour <= state.hour)
            state.nextEventHour = state.hour + RandomEventInterval();
    }

    private void Start()
    {
        if (flightController == null)
            flightController = FindFirstObjectByType<SwordFlightController>();
        ApplyFlightProgression();
    }

    private void Update()
    {
        Advance(Time.unscaledDeltaTime);
        flushIn -= Time.unscaledDeltaTime;
        if (dirty && flushIn <= 0f)
            Save();
    }

    private void Advance(float seconds)
    {
        if (IsInSpecialEvent || timeScaleMultiplier <= 0f || seconds <= 0f)
            return;

        double remaining = (double)seconds * timeScaleMultiplier;
        if (double.IsInfinity(remaining) || double.IsNaN(remaining))
            return;
        int eventCount = state.events.Count;
        while (remaining > 0 && !IsInSpecialEvent)
        {
            double step = Math.Min(remaining, SecondsPerHour - state.secondsIntoHour);
            state.secondsIntoHour += step;
            remaining -= step;
            if (state.secondsIntoHour < SecondsPerHour)
                break;
            state.secondsIntoHour = 0;
            state.hour++;
            if (state.hour % (HoursPerDay * 365) == 0)
                state.age = Mathf.Min(state.age + 1, Lifespan);
            if (state.hour >= state.nextEventHour)
                RecordWorldEvent();
        }
        dirty = true;
        if (state.events.Count != eventCount)
            Save();
    }

    public void EnterSpecialEvent() => specialEventDepth++;

    public void ExitSpecialEvent() => specialEventDepth = Mathf.Max(0, specialEventDepth - 1);

    public bool HasInsight(string id)
    {
        return state != null && state.insights.Exists(entry => entry.id == id);
    }

    public bool TryRecordInsight(SpiritOpportunityNode node)
    {
        if (node == null || string.IsNullOrEmpty(node.Id) || HasInsight(node.Id))
            return false;

        int previousRealm = RealmIndex;
        var record = new InsightRecord
        {
            id = node.Id,
            title = node.Title,
            reflection = node.Reflection,
            englishTitle = node.EnglishTitle,
            englishReflection = node.EnglishReflection,
            hour = state.hour,
            historicHour = true,
            cultivation = node.CultivationReward
        };
        state.insights.Add(record);
        state.cultivation += record.cultivation;
        ApplyFlightProgression();
        Save();
        InsightRecorded?.Invoke(record, RealmIndex > previousRealm);
        return true;
    }

    public string RealmName(bool chinese) => (chinese ? Realms : EnglishRealms)[RealmIndex];
    public string Date(bool chinese) => FormatHour(state.hour, chinese);

    public static string FormatHour(int index, bool chinese)
    {
        int day = index / HoursPerDay + 1;
        int hour = index % HoursPerDay;
        if (!chinese)
            return $"Day {day} · {RomanizedHours[hour]}";
        const string digits = "〇一二三四五六七八九";
        string dayText = day < 10 ? digits[day].ToString() : day < 100
            ? (day < 20 ? "" : digits[day / 10].ToString()) + "十" + (day % 10 == 0 ? "" : digits[day % 10].ToString())
            : day.ToString();
        return $"第{dayText}日 · {Hours[hour]}时";
    }

    public static string FormatDate(int season, bool chinese)
    {
        int year = 1000 + season / 4;
        return chinese ? $"霜历 {year} 年 {Seasons[season % 4]}" : $"Frost Era {year} · {EnglishSeasons[season % 4]}";
    }

    public static string EventText(WorldRecord record, bool chinese) =>
        EventTexts[Mathf.Clamp(record.eventIndex, 0, EventTexts.GetLength(0) - 1), chinese ? 0 : 1];

    public static string ChineseFontSample
    {
        get
        {
            var sample = new System.Text.StringBuilder(string.Concat(Seasons) + string.Concat(Realms) + string.Concat(Hours));
            for (int i = 0; i < EventTexts.GetLength(0); i++)
                sample.Append(EventTexts[i, 0]);
            return sample.ToString();
        }
    }

    private int RandomEventInterval()
    {
        int first = Mathf.Clamp(earliestEventDays, 1, 1000) * HoursPerDay;
        int last = Mathf.Clamp(latestEventDays, first / HoursPerDay, 1000) * HoursPerDay;
        return UnityEngine.Random.Range(first, last + 1);
    }

    private void RecordWorldEvent()
    {
        int count = EventTexts.GetLength(0);
        int previous = state.events.Count == 0 ? -1 : state.events[state.events.Count - 1].eventIndex;
        int index = UnityEngine.Random.Range(0, previous >= 0 && previous < count ? count - 1 : count);
        if (previous >= 0 && previous < count && index >= previous)
            index++;

        var record = new WorldRecord { eventIndex = index, hour = state.hour, historicHour = true };
        state.events.Add(record);
        state.nextEventHour = state.hour + RandomEventInterval();
        WorldEventOccurred?.Invoke(record);
    }

    private void ApplyFlightProgression()
    {
        if (flightController != null)
            flightController.SetCultivationBonuses(RealmIndex * spiritPerRealm + state.insights.Count * spiritPerInsight,
                1f + RealmIndex * speedBonusPerRealm);
    }

    private void Save()
    {
        PlayerPrefs.SetString(SaveKey, JsonUtility.ToJson(state));
        PlayerPrefs.Save();
        dirty = false;
        flushIn = 5f;
    }

    private void OnApplicationPause(bool paused)
    {
        if (paused && dirty)
            Save();
    }

    private void OnApplicationQuit()
    {
        if (dirty)
            Save();
    }

    private void OnDestroy()
    {
        if (dirty)
            Save();
    }
}
