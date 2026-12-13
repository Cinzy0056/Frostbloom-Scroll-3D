using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

public static class FrostGameplayBuilder
{
    private const string MenuPath = "工具/霜雪宗/一键生成灵气光环与观景机位";
    private const string UndoName = "生成灵气光环与观景机位";
    private const string SectName = "=== 霜雪宗_场景总节点 ===";
    private const string GameplayName = "=== 霜雪宗_玩法交互 ===";
    private const string FxFolder = "Assets/FX/ShuangXueZongGameplay";
    private const float RingRadius = 2.7f;

    [MenuItem(MenuPath, true)]
    private static bool CanBuild()
    {
        return !EditorApplication.isPlayingOrWillChangePlaymode &&
               PrefabStageUtility.GetCurrentPrefabStage() == null && SceneManager.GetActiveScene().isLoaded;
    }

    [MenuItem(MenuPath)]
    public static void Build()
    {
        if (!CanBuild())
            return;

        Scene scene = SceneManager.GetActiveScene();
        GameObject[] roots = scene.GetRootGameObjects();
        GameObject sect = roots.FirstOrDefault(root => root.name == SectName);
        SwordFlightController flight = roots.SelectMany(root => root.GetComponentsInChildren<SwordFlightController>())
            .FirstOrDefault(controller => controller.gameObject.name == "PlayerRoot");
        Camera camera = roots.SelectMany(root => root.GetComponentsInChildren<Camera>())
            .FirstOrDefault(candidate => candidate.CompareTag("MainCamera"));
        if (sect == null || flight == null || camera == null)
        {
            Debug.LogWarning("[霜雪宗] 请在同一场景中准备宗门总节点、挂载御剑控制器的 PlayerRoot 和 Main Camera，再运行玩法布阵。");
            return;
        }

        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName(UndoName);
        GameObject gameplay = null;
        bool registered = false;
        try
        {
            EnsureAssets();
            Mesh ringMesh = GetRingMesh();
            var sprite = Shader.Find("Sprites/Default");
            var bodyShader = Shader.Find("Unlit/Color");
            if (sprite == null || bodyShader == null)
                throw new InvalidOperationException("找不到光环所需的 Unity 内置着色器。");
            var ice = new[]
            {
                GetMaterial("灵气光环_冰蓝", bodyShader, new Color32(50, 178, 230, 255)),
                GetMaterial("灵气光环_冰晶", bodyShader, new Color32(167, 237, 255, 255)),
                GetMaterial("灵气光环_冰蓝光晕", sprite, new Color32(72, 188, 251, 65))
            };
            var gold = new[]
            {
                GetMaterial("灵气光环_淡金", bodyShader, new Color32(230, 175, 82, 255)),
                GetMaterial("灵气光环_银金", bodyShader, new Color32(255, 237, 176, 255)),
                GetMaterial("灵气光环_淡金光晕", sprite, new Color32(255, 205, 114, 62))
            };
            Material burst = GetMaterial("灵气光环_绽放", sprite, Color.white, GetBurstMask());

            gameplay = new GameObject(GameplayName);
            SceneManager.MoveGameObjectToScene(gameplay, scene);
            var ringGroup = CreateChild(gameplay.transform, "01_灵气光环");
            var viewGroup = CreateChild(gameplay.transform, "02_观景机位");

            Transform[] modules = sect.GetComponentsInChildren<Transform>();
            Transform peak = FindModule(modules, "01_MainPeak");
            Transform gate = FindModule(modules, "03_MountainGate");
            Transform hall = FindModule(modules, "06_MainHall");
            Transform library = FindModule(modules, "08_LibraryPavilion");
            Transform moon = FindModule(modules, "09_MoonFrostPlatform");
            var core = sect.transform.Find("01_核心地形");
            Vector3 origin = sect.transform.position;
            Bounds peakBounds = GetBounds(peak != null ? peak : core,
                new Bounds(origin + Vector3.up * 18f, new Vector3(72f, 36f, 72f)));
            Bounds gateBounds = GetBounds(gate, new Bounds(
                new Vector3(peakBounds.center.x, peakBounds.min.y + 10f, peakBounds.min.z), Vector3.one * 6f));
            Bounds hallBounds = GetBounds(hall, new Bounds(
                new Vector3(peakBounds.center.x, peakBounds.max.y, peakBounds.center.z), Vector3.one * 8f));
            Bounds libraryBounds = GetBounds(library, new Bounds(
                new Vector3(peakBounds.min.x + 10f, peakBounds.center.y, peakBounds.center.z), Vector3.one * 7f));
            Bounds moonBounds = GetBounds(moon, new Bounds(
                new Vector3(peakBounds.max.x - 10f, peakBounds.center.y, peakBounds.center.z), Vector3.one * 7f));
            Collider[] terrain = (peak != null ? peak : core) != null
                ? (peak != null ? peak : core).GetComponentsInChildren<MeshCollider>() : Array.Empty<Collider>();
            Physics.SyncTransforms();
            if (new[] { peak, gate, hall, library, moon }.Any(module => module == null))
                Debug.LogWarning("[霜雪宗] 有核心模型尚未就位，相应光环和机位暂用主峰范围估算。");

            var islands = modules.Where(module => module.name.StartsWith("02_FloatingIceIsland", StringComparison.Ordinal))
                .Select(module => GetBounds(module, new Bounds(module.position, Vector3.one * 3f))).ToArray();
            bool legacyFlight = flight.GetComponent<PlayerMovementController>() == null;
            if (legacyFlight)
                BuildRings(ringGroup, peakBounds, gateBounds, hallBounds, islands, terrain, ringMesh, ice, gold, burst);

            Bounds overview = peakBounds;
            overview.Encapsulate(gateBounds);
            overview.Encapsulate(hallBounds);
            overview.Encapsulate(libraryBounds);
            overview.Encapsulate(moonBounds);
            var views = new Transform[5];
            var distances = new float[5];
            views[0] = CreateView(viewGroup, "01_宗门全景", overview, new Vector3(0.93f, 0.66f, -1.27f),
                Mathf.Max(55f, overview.extents.magnitude * 2.1f), terrain, out distances[0]);
            views[1] = CreateView(viewGroup, "02_山门·霜照阙", gateBounds, new Vector3(0.65f, 0.54f, -1f),
                FeatureDistance(gateBounds, 16f), terrain, out distances[1]);
            views[2] = CreateView(viewGroup, "03_凝笺主殿", hallBounds, new Vector3(0.83f, 0.56f, -1f),
                FeatureDistance(hallBounds, 22f), terrain, out distances[2]);
            views[3] = CreateView(viewGroup, "04_寒墨书楼", libraryBounds, new Vector3(-1f, 0.60f, -0.7f),
                FeatureDistance(libraryBounds, 18f), terrain, out distances[3]);
            views[4] = CreateView(viewGroup, "05_月霜台", moonBounds, new Vector3(1f, 0.67f, -0.75f),
                FeatureDistance(moonBounds, 17f), terrain, out distances[4]);

            var manager = gameplay.AddComponent<CameraViewManager>();
            var state = new SerializedObject(manager);
            state.FindProperty("flightController").objectReferenceValue = flight;
            state.FindProperty("mainCamera").objectReferenceValue = camera;
            var viewProperty = state.FindProperty("viewPoints");
            var distanceProperty = state.FindProperty("focusDistances");
            viewProperty.arraySize = distanceProperty.arraySize = views.Length;
            for (int i = 0; i < views.Length; i++)
            {
                viewProperty.GetArrayElementAtIndex(i).objectReferenceValue = views[i];
                distanceProperty.GetArrayElementAtIndex(i).floatValue = distances[i];
            }
            state.ApplyModifiedPropertiesWithoutUndo();

            Undo.RegisterCreatedObjectUndo(gameplay, UndoName);
            registered = true;
            foreach (var previous in roots.Where(root => root.name == GameplayName))
            {
                var children = previous.transform.Cast<Transform>().ToArray();
                foreach (var child in children)
                    if (child.name != "01_灵气光环" && child.name != "02_观景机位")
                        Undo.SetTransformParent(child, gameplay.transform, UndoName);
                Undo.DestroyObjectImmediate(previous);
            }
            Undo.CollapseUndoOperations(group);
            EditorSceneManager.MarkSceneDirty(scene);
            Selection.activeGameObject = gameplay;
            Debug.Log(legacyFlight ? "[霜雪宗] 已生成 12 个灵气光环与 5 个观景机位。" :
                "[霜雪宗] 已更新双形态主角场景的 5 个观景机位。请保存场景。", gameplay);
        }
        catch (Exception error)
        {
            if (!registered && gameplay != null)
                Object.DestroyImmediate(gameplay);
            Undo.RevertAllDownToGroup(group);
            Debug.LogError($"[霜雪宗] 玩法布阵失败。{error}");
        }
    }

    private static void BuildRings(Transform parent, Bounds peak, Bounds gate, Bounds hall, Bounds[] islands,
        Collider[] terrain, Mesh mesh, Material[] ice, Material[] gold, Material burst)
    {
        Vector3 forward = hall.center - gate.center;
        forward.y = 0f;
        forward = forward.sqrMagnitude > 0.01f ? forward.normalized : Vector3.forward;
        Vector3 right = Vector3.Cross(Vector3.up, forward);
        Vector3 start = gate.center - forward * (gate.extents.z + 12f);
        Vector3 end = hall.center + forward * Mathf.Max(2f, hall.extents.z * 0.65f);
        start.y = gate.max.y + 3f;
        end.y = hall.max.y + 4f;
        var route = new Vector3[7];
        for (int i = 0; i < route.Length; i++)
        {
            float t = i / (route.Length - 1f);
            Vector3 position = Vector3.Lerp(start, end, t) + right * (Mathf.Sin(t * 2f * Mathf.PI) * 3.5f);
            position.y = Mathf.Max(position.y, GetTerrainY(peak, terrain, position) + 5f);
            route[i] = position;
        }

        for (int i = 0; i < route.Length; i++)
        {
            Vector3 tangent = route[Mathf.Min(i + 1, route.Length - 1)] - route[Mathf.Max(i - 1, 0)];
            CreateRing(parent, i, route[i], tangent, mesh, i % 3 == 2 ? gold : ice, burst);
        }

        var ordered = islands.OrderBy(bounds => AngleAround(peak.center, bounds.center)).ToArray();
        var candidates = new List<Vector3>();
        for (int i = 0; i < ordered.Length; i++)
        {
            Bounds a = ordered[i];
            Bounds b = ordered[(i + 1) % ordered.Length];
            Vector3 midpoint = Vector3.Lerp(a.center, b.center, 0.5f);
            if (Vector3.Distance(a.center, b.center) >= 11f &&
                islands.All(island => island.SqrDistance(midpoint) > 16f))
                candidates.Add(midpoint);
        }

        for (int i = 0; i < 5; i++)
        {
            float preferred = 22f + i * 72f;
            float angle = preferred * Mathf.Deg2Rad;
            Vector3 outward = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            float radius = Mathf.Max(52f, Mathf.Max(peak.extents.x, peak.extents.z) + 22f);
            Vector3 position = peak.center + outward * radius + Vector3.up * (10f + 3f * i);
            if (candidates.Count > 0)
            {
                Vector3 near = candidates.OrderBy(point => Mathf.Abs(Mathf.DeltaAngle(preferred, AngleAround(peak.center, point))))
                    .First();
                if (Mathf.Abs(Mathf.DeltaAngle(preferred, AngleAround(peak.center, near))) < 55f)
                {
                    position = near;
                    candidates.RemoveAll(point => Vector3.SqrMagnitude(point - near) < 81f);
                }
            }
            if (islands.Any(island => island.SqrDistance(position) < 16f))
                position.y = Mathf.Max(position.y, islands.Max(island => island.max.y) + 4f);

            Vector3 radial = position - peak.center;
            radial.y = 0f;
            Vector3 tangent = Vector3.Cross(Vector3.up, radial);
            CreateRing(parent, route.Length + i, position, tangent, mesh, i % 2 == 0 ? gold : ice, burst);
        }
    }

    private static void CreateRing(Transform parent, int index, Vector3 position, Vector3 direction,
        Mesh mesh, Material[] materials, Material burst)
    {
        var ring = CreateChild(parent, $"SpiritRing_{index + 1:00}");
        ring.SetPositionAndRotation(position,
            Quaternion.LookRotation(direction.sqrMagnitude > 0.01f ? direction.normalized : Vector3.forward, Vector3.up));
        var trigger = ring.gameObject.AddComponent<SphereCollider>();
        trigger.isTrigger = true;
        trigger.radius = 2.45f;
        var body = ring.gameObject.AddComponent<Rigidbody>();
        body.useGravity = false;
        body.isKinematic = true;

        var visual = CreateChild(ring, "RingVisual");
        visual.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = visual.gameObject.AddComponent<MeshRenderer>();
        renderer.sharedMaterials = materials;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        var behavior = ring.gameObject.AddComponent<SpiritRing>();
        var fields = new SerializedObject(behavior);
        fields.FindProperty("ringVisual").objectReferenceValue = visual;
        fields.FindProperty("burstMaterial").objectReferenceValue = burst;
        fields.ApplyModifiedPropertiesWithoutUndo();
    }

    private static float AngleAround(Vector3 center, Vector3 point)
    {
        Vector3 offset = point - center;
        return Mathf.Atan2(offset.z, offset.x) * Mathf.Rad2Deg;
    }

    private static Transform FindModule(Transform[] modules, string name)
    {
        return modules.FirstOrDefault(module => module.name == name);
    }

    private static Bounds GetBounds(Transform module, Bounds fallback)
    {
        var renderers = module != null ? module.GetComponentsInChildren<MeshRenderer>() : Array.Empty<MeshRenderer>();
        if (renderers.Length == 0)
            return fallback;
        Bounds bounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++)
            bounds.Encapsulate(renderers[i].bounds);
        return bounds;
    }

    private static float GetTerrainY(Bounds peak, Collider[] terrain, Vector3 position)
    {
        var ray = new Ray(new Vector3(position.x, peak.max.y + 20f, position.z), Vector3.down);
        float height = peak.min.y;
        foreach (var collider in terrain)
        {
            if (collider.Raycast(ray, out RaycastHit hit, peak.size.y + 25f))
                height = Mathf.Max(height, hit.point.y);
        }
        return height;
    }

    private static float FeatureDistance(Bounds feature, float minimum)
    {
        return Mathf.Max(minimum, feature.extents.magnitude * 2.4f);
    }

    private static Transform CreateView(Transform parent, string name, Bounds subject, Vector3 direction,
        float distance, Collider[] terrain, out float focusDistance)
    {
        var view = CreateChild(parent, name);
        Vector3 focus = subject.center;
        Vector3 position = focus + direction.normalized * distance;
        for (int attempt = 0; attempt < 5; attempt++)
        {
            Vector3 toward = focus - position;
            var ray = new Ray(position, toward.normalized);
            float clearLength = Mathf.Max(0f, toward.magnitude - Mathf.Max(2f, subject.extents.magnitude * 0.6f));
            if (!terrain.Any(collider => collider.Raycast(ray, out _, clearLength)))
                break;
            position.y += 4f;
        }

        focusDistance = Vector3.Distance(position, focus);
        view.SetPositionAndRotation(position, Quaternion.LookRotation(focus - position, Vector3.up));
        return view;
    }

    private static Transform CreateChild(Transform parent, string name)
    {
        var child = new GameObject(name);
        child.transform.SetParent(parent, false);
        return child.transform;
    }

    private static void EnsureAssets()
    {
        if (!AssetDatabase.IsValidFolder("Assets/FX"))
            AssetDatabase.CreateFolder("Assets", "FX");
        if (!AssetDatabase.IsValidFolder(FxFolder))
            AssetDatabase.CreateFolder("Assets/FX", "ShuangXueZongGameplay");
    }

    private static Material GetMaterial(string name, Shader shader, Color color, Texture texture = null)
    {
        string path = $"{FxFolder}/{name}.mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            material = new Material(shader) { name = name };
            AssetDatabase.CreateAsset(material, path);
        }
        material.SetColor("_Color", color);
        if (texture != null)
            material.mainTexture = texture;
        EditorUtility.SetDirty(material);
        AssetDatabase.SaveAssetIfDirty(material);
        return material;
    }

    private static Texture2D GetBurstMask()
    {
        const int size = 32;
        string path = $"{FxFolder}/灵息粒子.asset";
        var mask = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        if (mask != null)
            return mask;

        mask = new Texture2D(size, size, TextureFormat.RGBA32, true, true)
        {
            name = "灵息粒子", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear
        };
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            var uv = new Vector2((x + 0.5f) / size, (y + 0.5f) / size);
            float soft = Mathf.Clamp01(1f - (uv * 2f - Vector2.one).magnitude);
            pixels[y * size + x] = new Color32(255, 255, 255, (byte)(soft * soft * 255f));
        }
        mask.SetPixels32(pixels);
        mask.Apply(true, false);
        AssetDatabase.CreateAsset(mask, path);
        return mask;
    }

    private static Mesh GetRingMesh()
    {
        string path = $"{FxFolder}/灵气光环.asset";
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (mesh != null)
            return mesh;

        var vertices = new List<Vector3>();
        var core = new List<int>();
        var accents = new List<int>();
        var glow = new List<int>();
        AddArc(vertices, core, RingRadius, 0.092f, 0f, 360f, 80);
        AddArc(vertices, glow, RingRadius, 0.235f, 0f, 360f, 80);
        AddArc(vertices, accents, RingRadius - 0.20f, 0.033f, 0f, 360f, 80);
        for (int i = 0; i < 3; i++)
        {
            float angle = i * 120f + 16f;
            AddArc(vertices, accents, RingRadius + 0.23f, 0.045f, angle, 53f, 16);
            AddArc(vertices, accents, RingRadius + 0.31f, 0.067f, angle - 6f, 7f, 4);
        }

        mesh = new Mesh { name = "灵气光环", subMeshCount = 3 };
        mesh.SetVertices(vertices);
        mesh.colors32 = Enumerable.Repeat(new Color32(255, 255, 255, 255), vertices.Count).ToArray();
        mesh.SetTriangles(core, 0);
        mesh.SetTriangles(accents, 1);
        mesh.SetTriangles(glow, 2);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        AssetDatabase.CreateAsset(mesh, path);
        return mesh;
    }

    private static void AddArc(List<Vector3> vertices, List<int> triangles, float radius,
        float thickness, float start, float sweep, int segments)
    {
        const int sides = 8;
        int first = vertices.Count;
        for (int i = 0; i <= segments; i++)
        {
            float angle = (start + sweep * i / segments) * Mathf.Deg2Rad;
            var radial = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f);
            for (int j = 0; j < sides; j++)
            {
                float section = 2f * Mathf.PI * j / sides;
                vertices.Add(radial * (radius + thickness * Mathf.Cos(section)) +
                    Vector3.forward * (thickness * Mathf.Sin(section)));
            }
        }

        for (int i = 0; i < segments; i++)
        for (int j = 0; j < sides; j++)
        {
            int current = first + i * sides + j;
            int adjacent = first + i * sides + (j + 1) % sides;
            triangles.Add(current);
            triangles.Add(current + sides);
            triangles.Add(adjacent);
            triangles.Add(adjacent);
            triangles.Add(current + sides);
            triangles.Add(adjacent + sides);
        }
    }
}
