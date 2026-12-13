using UnityEngine;
using UnityEngine.Rendering;

[DisallowMultipleComponent]
[RequireComponent(typeof(Rigidbody))]
public sealed class SpiritRing : MonoBehaviour
{
    [SerializeField] private Transform ringVisual;
    [SerializeField] private Material burstMaterial;
    [SerializeField, Min(0f)] private float boostSpeed = 25f;
    [SerializeField, Min(0f)] private float boostDuration = 2.5f;
    [SerializeField, Min(0f)] private float recoverSpirit = 40f;
    [SerializeField, Min(0f)] private float cooldown = 5f;
    [SerializeField] private float spinSpeed = 24f;
    [SerializeField, Range(0f, 0.3f)] private float breathAmount = 0.055f;
    [SerializeField, Min(0f)] private float breathFrequency = 0.68f;
    [SerializeField, Range(0.1f, 1f)] private float cooldownScale = 0.68f;

    private Quaternion restRotation;
    private Vector3 restScale;
    private float readyAt;
    private float visualAvailability = 1f;
    private float visualAngle;
    private float phase;
    private static Material fallbackBurstMaterial;

    public bool IsReady => Time.time >= readyAt;

    private void Awake()
    {
        EnsureTrigger();
        if (ringVisual == null)
            ringVisual = transform.Find("RingVisual");
        if (ringVisual != null)
        {
            restRotation = ringVisual.localRotation;
            restScale = ringVisual.localScale;
        }
        phase = Mathf.Repeat(transform.position.x * 0.31f + transform.position.z * 0.17f, 2f * Mathf.PI);
    }

    private void Reset()
    {
        EnsureTrigger();
        ringVisual = transform.Find("RingVisual");
    }

    private void EnsureTrigger()
    {
        Collider trigger = GetComponent<SphereCollider>();
        if (trigger == null)
            trigger = GetComponent<CapsuleCollider>();
        if (trigger == null)
        {
            var sphere = gameObject.AddComponent<SphereCollider>();
            sphere.radius = 2.45f;
            trigger = sphere;
        }
        trigger.isTrigger = true;

        var body = GetComponent<Rigidbody>();
        body.isKinematic = true;
        body.useGravity = false;
    }

    private void Update()
    {
        if (ringVisual == null)
            return;

        visualAngle = Mathf.Repeat(visualAngle + spinSpeed * Time.deltaTime, 360f);
        phase = Mathf.Repeat(phase + breathFrequency * 2f * Mathf.PI * Time.deltaTime, 2f * Mathf.PI);
        visualAvailability = Mathf.Lerp(visualAvailability, IsReady ? 1f : cooldownScale,
            1f - Mathf.Exp(-10f * Time.deltaTime));
        ringVisual.localRotation = restRotation * Quaternion.AngleAxis(visualAngle, Vector3.forward);
        ringVisual.localScale = restScale * (visualAvailability * (1f + Mathf.Sin(phase) * breathAmount));
    }

    private void OnTriggerEnter(Collider other)
    {
        if (!isActiveAndEnabled || !IsReady)
            return;

        var flight = other.GetComponentInParent<SwordFlightController>();
        if (flight == null || !flight.isActiveAndEnabled)
            return;

        readyAt = Time.time + cooldown;
        flight.AddBoost(boostSpeed, boostDuration, recoverSpirit);
        PlayBurst();
    }

    private void PlayBurst()
    {
        var burst = new GameObject("FX_SpiritRingBurst");
        burst.transform.SetPositionAndRotation(transform.position, transform.rotation);
        var particles = burst.AddComponent<ParticleSystem>();
        particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = particles.main;
        main.duration = 0.85f;
        main.loop = false;
        main.playOnAwake = false;
        main.stopAction = ParticleSystemStopAction.Destroy;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.3f, 0.76f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(3f, 8f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.07f, 0.27f);
        main.startColor = new ParticleSystem.MinMaxGradient(
            new Color32(117, 207, 255, 224), new Color32(227, 249, 255, 255));
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 64;
        main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;

        var emission = particles.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)48) });
        var shape = particles.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.55f;

        var fade = new Gradient();
        fade.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.65f, 0.42f), new GradientAlphaKey(0f, 1f) });
        var color = particles.colorOverLifetime;
        color.enabled = true;
        color.color = fade;

        var renderer = particles.GetComponent<ParticleSystemRenderer>();
        renderer.renderMode = ParticleSystemRenderMode.Billboard;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        var material = burstMaterial != null ? burstMaterial : GetFallbackBurstMaterial();
        if (material != null)
            renderer.sharedMaterial = material;

        particles.Play();
        Destroy(burst, 1.5f);
    }

    private static Material GetFallbackBurstMaterial()
    {
        if (fallbackBurstMaterial == null)
        {
            var shader = Shader.Find("Sprites/Default");
            if (shader != null)
                fallbackBurstMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
        }
        return fallbackBurstMaterial;
    }
}
