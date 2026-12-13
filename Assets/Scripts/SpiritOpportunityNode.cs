using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(SphereCollider))]
public sealed class SpiritOpportunityNode : MonoBehaviour
{
    [SerializeField] private string opportunityId;
    [SerializeField] private string displayName;
    [SerializeField, TextArea] private string reflection;
    [SerializeField] private string englishName;
    [SerializeField, TextArea] private string englishReflection;
    [SerializeField, Min(1)] private int cultivationReward = 25;
    [SerializeField, Min(0.5f)] private float interactionRadius = 8f;
    [SerializeField] private Transform visual;
    [SerializeField] private FrostWorldChronicle chronicle;

    private Vector3 restPosition;
    private Quaternion restRotation;

    public string Id => opportunityId;
    public string Title => displayName;
    public string Reflection => reflection;
    public string EnglishTitle => englishName;
    public string EnglishReflection => englishReflection;
    public int CultivationReward => cultivationReward;

    private void Reset()
    {
        GetComponent<SphereCollider>().isTrigger = true;
    }

    private void Awake()
    {
        var trigger = GetComponent<SphereCollider>();
        trigger.isTrigger = true;
        trigger.radius = interactionRadius;
        if (visual != null)
        {
            restPosition = visual.localPosition;
            restRotation = visual.localRotation;
        }
    }

    private void Update()
    {
        if (visual == null)
            return;

        if (chronicle != null && chronicle.HasInsight(opportunityId))
        {
            if (visual.gameObject.activeSelf)
                visual.gameObject.SetActive(false);
            return;
        }

        float t = Time.unscaledTime;
        visual.localPosition = restPosition + Vector3.up * (Mathf.Sin(t * 1.65f) * 0.16f);
        visual.localRotation = restRotation * Quaternion.AngleAxis(t * 23f, Vector3.up);
    }

    public bool IsInReach(SwordFlightController player)
    {
        return player != null && player.IsPlayerControlActive && isActiveAndEnabled &&
               (player.transform.position - transform.position).sqrMagnitude <= interactionRadius * interactionRadius;
    }

    public bool TryContemplate(SwordFlightController player)
    {
        return chronicle != null && IsInReach(player) && chronicle.TryRecordInsight(this);
    }
}
