using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

public static class FrostAtmosphereBuilder
{
    private const string MenuPath = "工具/霜雪宗/一键搭建永雪清冷氛围";
    private const string UndoName = "搭建永雪清冷氛围";
    private const string SectName = "=== 霜雪宗_场景总节点 ===";
    private const string EffectsName = "=== 霜雪宗_氛围特效 ===";
    private const string AssetFolder = "Assets/FX/ShuangXueZongAtmosphere";
    private const float FogDensity = 0.0045f;

    private static readonly Color32 SunColor = new Color32(185, 215, 255, 255);
    private static readonly Color32 FogColor = new Color32(195, 218, 238, 255);

    [MenuItem(MenuPath, true)]
    private static bool CanBuild()
    {
        return !EditorApplication.isPlayingOrWillChangePlaymode &&
               PrefabStageUtility.GetCurrentPrefabStage() == null &&
               SceneManager.GetActiveScene().isLoaded;
    }

    [MenuItem(MenuPath)]
    public static void Build()
    {
        if (!CanBuild())
            return;

        Scene scene = SceneManager.GetActiveScene();
        GameObject[] sceneRoots = scene.GetRootGameObjects();
        GameObject sect = sceneRoots.FirstOrDefault(root => root.name == SectName);
        var core = sect != null ? sect.transform.Find("01_核心地形") : null;
        Bounds coreBounds = FindBounds(core != null ? core : sect != null ? sect.transform : null,
            new Bounds(new Vector3(0f, 16f, 0f), new Vector3(80f, 32f, 80f)));
        Bounds sectBounds = FindBounds(sect != null ? sect.transform : null, coreBounds);
        if (sect == null)
            Debug.LogWarning("[霜雪宗] 当前场景未找到宗门总节点，暂按原点附近的默认范围生成氛围。");

        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName(UndoName);
        GameObject effects = null;
        bool effectsRegistered = false;
        try
        {
            EnsureAssetFolder();
            var skyShader = LoadShader("FrostOvercastSky.shader", SkyShaderSource);
            var particleShader = LoadShader("FrostSoftParticle.shader", ParticleShaderSource);
            var sky = GetMaterial("FrostOvercastSky", skyShader);
            var softPoint = GetTexture("FrostSoftPoint", 64, false);
            var cloudMask = GetTexture("FrostCloudMask", 128, true);
            var snow = GetParticleMaterial("FrostSnow", particleShader, softPoint, BlendMode.OneMinusSrcAlpha);
            var spirit = GetParticleMaterial("FrostSpirit", particleShader, softPoint, BlendMode.One);
            var cloud = GetParticleMaterial("FrostCloudSea", particleShader, cloudMask, BlendMode.OneMinusSrcAlpha);

            Object settings = GetSceneRenderSettings();
            if (settings != null)
                Undo.RegisterCompleteObjectUndo(settings, UndoName);
            ConfigureLighting(sceneRoots, scene, sky);

            foreach (var old in sceneRoots.Where(root => root.name == EffectsName))
                Undo.DestroyObjectImmediate(old);

            effects = new GameObject(EffectsName);
            SceneManager.MoveGameObjectToScene(effects, scene);
            BuildSnow(effects.transform, coreBounds, sectBounds, snow);
            BuildSpirit(effects.transform, coreBounds, spirit);
            BuildCloudSea(effects.transform, coreBounds, sectBounds, cloud);
            Undo.RegisterCreatedObjectUndo(effects, UndoName);
            effectsRegistered = true;

            Undo.CollapseUndoOperations(group);
            EditorSceneManager.MarkSceneDirty(scene);
            Selection.activeGameObject = effects;
            SceneView.RepaintAll();
            Debug.Log("[霜雪宗] 已搭建冰雾天穹、永雪、灵气和云海。请保存当前场景。", effects);
        }
        catch (Exception error)
        {
            if (!effectsRegistered && effects != null)
                Object.DestroyImmediate(effects);
            Undo.RevertAllDownToGroup(group);
            Debug.LogError($"[霜雪宗] 氛围搭建失败。{error}");
        }
    }

    private static Object GetSceneRenderSettings()
    {
        // Unity 2022.3 的 Lighting 窗口也编辑这个场景序列化对象。
        MethodInfo getter = typeof(RenderSettings).GetMethod("GetRenderSettings",
            BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        return getter?.Invoke(null, null) as Object;
    }

    private static void ConfigureLighting(GameObject[] roots, Scene scene, Material sky)
    {
        Light[] directional = roots.SelectMany(root => root.GetComponentsInChildren<Light>())
            .Where(light => light.type == LightType.Directional && light.isActiveAndEnabled).ToArray();
        var sun = directional.Contains(RenderSettings.sun) ? RenderSettings.sun
            : directional.FirstOrDefault(light => light.name == "Directional Light")
              ?? directional.OrderByDescending(light => light.intensity).FirstOrDefault();
        if (sun == null)
        {
            var sunObject = new GameObject("Directional Light");
            SceneManager.MoveGameObjectToScene(sunObject, scene);
            sunObject.transform.rotation = Quaternion.Euler(40f, -32f, 0f);
            sun = sunObject.AddComponent<Light>();
            sun.type = LightType.Directional;
            ApplySun(sun);
            Undo.RegisterCreatedObjectUndo(sunObject, UndoName);
        }
        else
        {
            Undo.RecordObject(sun, UndoName);
            ApplySun(sun);
            PrefabUtility.RecordPrefabInstancePropertyModifications(sun);
        }

        RenderSettings.sun = sun;
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = FogColor;
        RenderSettings.fogDensity = FogDensity;
        RenderSettings.skybox = sky;
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color32(171, 191, 217, 255);
        RenderSettings.ambientEquatorColor = new Color32(124, 148, 175, 255);
        RenderSettings.ambientGroundColor = new Color32(82, 100, 125, 255);

        var cameras = roots.SelectMany(root => root.GetComponentsInChildren<Camera>())
            .Where(camera => camera.isActiveAndEnabled && camera.targetTexture == null).ToArray();
        var main = cameras.FirstOrDefault(camera => camera.CompareTag("MainCamera"))
                   ?? cameras.OrderBy(camera => camera.depth).FirstOrDefault();
        if (main == null)
            return;

        Undo.RecordObject(main, UndoName);
        main.clearFlags = CameraClearFlags.Skybox;
        main.backgroundColor = FogColor;
        PrefabUtility.RecordPrefabInstancePropertyModifications(main);
        if (main.TryGetComponent(out Skybox skyOverride) && skyOverride.enabled)
        {
            Undo.RecordObject(skyOverride, UndoName);
            skyOverride.material = sky;
            PrefabUtility.RecordPrefabInstancePropertyModifications(skyOverride);
        }
    }

    private static void ApplySun(Light sun)
    {
        sun.color = SunColor;
        sun.intensity = 1.1f;
        sun.shadows = LightShadows.Soft;
        sun.useColorTemperature = false;
    }

    private static Bounds FindBounds(Transform target, Bounds fallback)
    {
        if (target == null)
            return fallback;

        var renderers = target.GetComponentsInChildren<MeshRenderer>();
        if (renderers.Length == 0)
            return fallback;

        Bounds bounds = renderers[0].bounds;
        foreach (var renderer in renderers.Skip(1))
            bounds.Encapsulate(renderer.bounds);
        return bounds;
    }

    private static void BuildSnow(Transform parent, Bounds core, Bounds sect, Material material)
    {
        float top = Mathf.Max(core.max.y + 14f, sect.max.y + 5f);
        var area = new Vector3(Mathf.Max(80f, sect.size.x + 20f), 15f, Mathf.Max(80f, sect.size.z + 20f));
        float lifetime = Mathf.Clamp((top - core.min.y + 8f) / 0.8f, 50f, 150f);
        float rate = Mathf.Clamp(area.x * area.z * 0.008f, 85f, 460f);
        var snow = CreateParticles(parent, "FX_PermanentSnow",
            new Vector3(sect.center.x, top, sect.center.z), area, material, rate,
            new ParticleSystem.MinMaxCurve(lifetime * 0.78f, lifetime),
            new ParticleSystem.MinMaxCurve(0.045f, 0.14f),
            new Color(0.92f, 0.97f, 1f, 0.53f), ParticleSystemRenderMode.Billboard, 8173);
        SetDrift(snow, -0.96f, -0.64f, 0.18f);
        var noise = snow.noise;
        noise.enabled = true;
        noise.separateAxes = true;
        noise.strengthX = 0.19f;
        noise.strengthY = 0.04f;
        noise.strengthZ = 0.19f;
        noise.frequency = 0.18f;
        noise.scrollSpeed = 0.15f;
        noise.quality = ParticleSystemNoiseQuality.Low;
        SetFade(snow, 0.08f, 0.76f);
    }

    private static void BuildSpirit(Transform parent, Bounds core, Material material)
    {
        var area = new Vector3(Mathf.Max(30f, core.size.x * 0.85f), Mathf.Max(9f, core.size.y * 0.3f),
            Mathf.Max(30f, core.size.z * 0.85f));
        var spirit = CreateParticles(parent, "FX_SpiritDust",
            new Vector3(core.center.x, core.max.y + 0.8f, core.center.z), area, material, 13f,
            new ParticleSystem.MinMaxCurve(8f, 17f), new ParticleSystem.MinMaxCurve(0.055f, 0.18f),
            new Color(0.83f, 0.93f, 1f, 0.38f), ParticleSystemRenderMode.Billboard, 2753);
        SetDrift(spirit, 0.12f, 0.32f, 0.07f);
        SetFade(spirit, 0.26f, 0.66f);
    }

    private static void BuildCloudSea(Transform parent, Bounds core, Bounds sect, Material material)
    {
        var area = new Vector3(Mathf.Max(650f, sect.size.x * 2.4f), 5f, Mathf.Max(650f, sect.size.z * 2.4f));
        float rate = Mathf.Clamp(area.x * area.z / 110000f, 4f, 10f);
        var cloud = CreateParticles(parent, "FX_CloudSea",
            new Vector3(core.center.x, -25f, core.center.z), area, material, rate,
            new ParticleSystem.MinMaxCurve(65f, 95f), new ParticleSystem.MinMaxCurve(52f, 105f),
            new Color(0.96f, 0.98f, 1f, 0.58f), ParticleSystemRenderMode.HorizontalBillboard, 4057);
        var renderer = cloud.GetComponent<ParticleSystemRenderer>();
        renderer.sortMode = ParticleSystemSortMode.Distance;
        var main = cloud.main;
        main.startColor = new ParticleSystem.MinMaxGradient(
            new Color(0.67f, 0.78f, 0.89f, 0.46f), new Color(0.98f, 0.99f, 1f, 0.64f));
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, 2f * Mathf.PI);
        SetDrift(cloud, -0.004f, 0.004f, 0.30f);
        SetFade(cloud, 0.23f, 0.76f);
    }

    private static ParticleSystem CreateParticles(Transform parent, string name, Vector3 position,
        Vector3 area, Material material, float rate, ParticleSystem.MinMaxCurve lifetime,
        ParticleSystem.MinMaxCurve size, Color color, ParticleSystemRenderMode renderMode, uint seed)
    {
        var effect = new GameObject(name);
        effect.transform.SetParent(parent, false);
        effect.transform.position = position;
        var particles = effect.AddComponent<ParticleSystem>();
        particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        particles.useAutoRandomSeed = false;
        particles.randomSeed = seed;
        var main = particles.main;
        main.duration = Mathf.Ceil(lifetime.constantMax);
        main.loop = true;
        main.prewarm = true;
        main.playOnAwake = true;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
        main.startLifetime = lifetime;
        main.startSpeed = 0f;
        main.startSize = size;
        main.startColor = color;
        main.maxParticles = Mathf.CeilToInt(rate * lifetime.constantMax * 1.05f);
        var emission = particles.emission;
        emission.rateOverTime = rate;
        var shape = particles.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = area;
        var renderer = particles.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = material;
        renderer.renderMode = renderMode;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.lightProbeUsage = LightProbeUsage.Off;
        renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        return particles;
    }

    private static void SetDrift(ParticleSystem particles, float minY, float maxY, float horizontal)
    {
        var velocity = particles.velocityOverLifetime;
        velocity.enabled = true;
        velocity.space = ParticleSystemSimulationSpace.World;
        velocity.x = new ParticleSystem.MinMaxCurve(-horizontal, horizontal);
        velocity.y = new ParticleSystem.MinMaxCurve(minY, maxY);
        velocity.z = new ParticleSystem.MinMaxCurve(-horizontal, horizontal);
    }

    private static void SetFade(ParticleSystem particles, float fadeInEnd, float fadeOutStart)
    {
        var gradient = new Gradient();
        gradient.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, fadeInEnd),
                    new GradientAlphaKey(1f, fadeOutStart), new GradientAlphaKey(0f, 1f) });
        var color = particles.colorOverLifetime;
        color.enabled = true;
        color.color = new ParticleSystem.MinMaxGradient(gradient);
    }

    private static void EnsureAssetFolder()
    {
        if (!AssetDatabase.IsValidFolder("Assets/FX"))
            AssetDatabase.CreateFolder("Assets", "FX");
        if (!AssetDatabase.IsValidFolder(AssetFolder))
            AssetDatabase.CreateFolder("Assets/FX", "ShuangXueZongAtmosphere");
    }

    private static Shader LoadShader(string fileName, string source)
    {
        string path = $"{AssetFolder}/{fileName}";
        if (!File.Exists(path))
        {
            File.WriteAllText(path, source);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
        }

        var shader = AssetDatabase.LoadAssetAtPath<Shader>(path);
        if (shader == null || ShaderUtil.ShaderHasError(shader))
            throw new InvalidOperationException($"无法加载着色器 {path}。");
        return shader;
    }

    private static Material GetMaterial(string name, Shader shader)
    {
        string path = $"{AssetFolder}/{name}.mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            material = new Material(shader) { name = name };
            AssetDatabase.CreateAsset(material, path);
        }
        return material;
    }

    private static Material GetParticleMaterial(string name, Shader shader, Texture texture, BlendMode destination)
    {
        var material = GetMaterial(name, shader);
        material.SetTexture("_MainTex", texture);
        material.SetFloat("_DstBlend", (float)destination);
        material.SetFloat("_FogDensity", FogDensity);
        EditorUtility.SetDirty(material);
        AssetDatabase.SaveAssetIfDirty(material);
        return material;
    }

    private static Texture2D GetTexture(string name, int resolution, bool cloud)
    {
        string path = $"{AssetFolder}/{name}.asset";
        var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        if (texture != null)
            return texture;

        texture = new Texture2D(resolution, resolution, TextureFormat.RGBA32, true, true)
        {
            name = name,
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Trilinear
        };
        var pixels = new Color32[resolution * resolution];
        for (int y = 0; y < resolution; y++)
        for (int x = 0; x < resolution; x++)
        {
            float u = (x + 0.5f) / resolution;
            float v = (y + 0.5f) / resolution;
            float distance = new Vector2(2f * u - 1f, 2f * v - 1f).magnitude;
            float edge = Mathf.Clamp01(1f - distance);
            float alpha = edge * edge;
            if (cloud)
            {
                float detail = 0.67f * Mathf.PerlinNoise(11f + u * 4f, 7f + v * 4f)
                               + 0.33f * Mathf.PerlinNoise(3f + u * 11f, 21f + v * 11f);
                float billows = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.18f, 0.70f, detail));
                alpha = Mathf.SmoothStep(0f, 1f, edge * 2.1f) * Mathf.Lerp(0.13f, 1f, billows);
            }
            pixels[y * resolution + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(alpha * 255f));
        }

        texture.SetPixels32(pixels);
        texture.Apply(true, false);
        AssetDatabase.CreateAsset(texture, path);
        return texture;
    }

    private const string SkyShaderSource = @"
Shader ""ShuangXueZong/Overcast Sky""
{
    Properties
    {
        _Zenith (""Zenith"", Color) = (0.58, 0.68, 0.79, 1)
        _Horizon (""Horizon"", Color) = (0.87, 0.92, 0.96, 1)
        _Below (""Below Horizon"", Color) = (0.76, 0.85, 0.93, 1)
    }

    SubShader
    {
        Tags { ""Queue""=""Background"" ""RenderType""=""Background"" ""PreviewType""=""Skybox"" }
        Cull Off
        ZWrite Off

        Pass
        {
            CGPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include ""UnityCG.cginc""

            half4 _Zenith, _Horizon, _Below;

            struct Varyings
            {
                float4 position : SV_POSITION;
                float3 direction : TEXCOORD0;
            };

            Varyings Vert(float4 vertex : POSITION)
            {
                Varyings output;
                output.position = UnityObjectToClipPos(vertex);
                output.direction = vertex.xyz;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half y = normalize(input.direction).y;
                half4 sky = lerp(_Horizon, _Zenith, smoothstep(0.0, 0.92, y));
                return lerp(sky, _Below, smoothstep(0.0, 0.72, -y));
            }
            ENDCG
        }
    }
    Fallback Off
}";

    private const string ParticleShaderSource = @"
Shader ""ShuangXueZong/Soft Atmosphere Particle""
{
    Properties
    {
        _MainTex (""Soft Mask"", 2D) = ""white"" {}
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend (""Destination Blend"", Float) = 10
        _FogDensity (""Fog Density"", Float) = 0.0045
    }

    SubShader
    {
        Tags { ""Queue""=""Transparent"" ""RenderType""=""Transparent"" ""IgnoreProjector""=""True"" }
        Blend SrcAlpha [_DstBlend]
        Cull Off
        ZWrite Off
        ColorMask RGB

        Pass
        {
            CGPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include ""UnityCG.cginc""

            sampler2D _MainTex;
            float _FogDensity;

            struct Attributes
            {
                float4 position : POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 position : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                float3 world : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.position = UnityObjectToClipPos(input.position);
                output.world = mul(unity_ObjectToWorld, input.position).xyz;
                output.color = input.color;
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float distanceInFog = distance(input.world, _WorldSpaceCameraPos) * _FogDensity;
                half transmission = exp(-distanceInFog * distanceInFog);
                half opacity = tex2D(_MainTex, input.uv).a * input.color.a * transmission;
                return half4(input.color.rgb, opacity);
            }
            ENDCG
        }
    }
    Fallback Off
}";
}
