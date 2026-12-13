using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

public static class FrostSoulBuilder
{
    private const string MenuPath = "工具/霜雪宗/一键装配修仙UI与自由视角";
    private const string LegacyMenuPath = "工具/霜雪宗/一键装配修仙UI与秘境机缘";
    private const string UndoName = "装配修仙界面与机缘";
    private const string SectName = "=== 霜雪宗_场景总节点 ===";
    private const string GameplayName = "=== 霜雪宗_玩法交互 ===";
    private const string SoulName = "03_修仙历法与机缘";
    private const string FxFolder = "Assets/FX/ShuangXueZongSoul";

    private static readonly (string model, string id, string title, string reflection, string enTitle, string enReflection, int reward)[] Sites =
    {
        ("07_IceJadeAltar", "ice-jade-altar", "冰笺玉台",
            "冰笺无字，唯映一息。息静之后，方知万雪皆从心上过。",
            "Ice Jade Altar", "The tablet held no words, only a breath. In stillness, every snowflake passed through the heart.", 25),
        ("08_LibraryPavilion", "cold-ink-library", "寒墨书楼",
            "旧墨凝作霜痕，留白处却仍有余温。纸尽而意未尽。",
            "Cold Ink Library", "Old ink froze into frost, yet a blank margin held warmth. The page ended before its meaning did.", 35),
        ("09_MoonFrostPlatform", "moon-frost-platform", "月霜台",
            "冷月照雪，雪不留月。照见万物，亦可不为万物所留。",
            "Moon Frost Terrace", "Moonlight fell on snow, and the snow held none of it. One can see all things without clinging to them.", 40),
        ("10_FloatingRuins", "high-ice-ruins", "浮空冰晶残阁",
            "残阁悬于云外，弦断多年。余音未绝，原是风替故人抚琴。",
            "Floating Crystal Ruins", "The strings broke long ago. The sound lingered, for the wind still played in the keeper's place.", 50)
    };

    [MenuItem(MenuPath, true)]
    [MenuItem(LegacyMenuPath, true)]
    private static bool CanBuild()
    {
        return !EditorApplication.isPlayingOrWillChangePlaymode &&
               PrefabStageUtility.GetCurrentPrefabStage() == null && SceneManager.GetActiveScene().isLoaded;
    }

    [MenuItem(MenuPath)]
    [MenuItem(LegacyMenuPath)]
    public static void Build()
    {
        if (!CanBuild())
            return;

        Scene scene = SceneManager.GetActiveScene();
        var roots = scene.GetRootGameObjects();
        var sect = roots.FirstOrDefault(root => root.name == SectName);
        var player = roots.SelectMany(root => root.GetComponentsInChildren<SwordFlightController>())
            .FirstOrDefault(controller => controller.name == "PlayerRoot");
        if (sect == null)
        {
            Debug.LogWarning("[霜雪宗] 请先在当前场景拼装宗门。");
            return;
        }

        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName(UndoName);
        GameObject soul = null;
        bool registered = false;
        try
        {
            var menu = FindInScene<MainMenuAndCreationUI>(scene);
            if (menu == null || player == null || player.GetComponent<PlayerMovementController>() == null)
            {
                FrostMenuBuilder.Build();
                roots = scene.GetRootGameObjects();
                menu = FindInScene<MainMenuAndCreationUI>(scene);
                player = roots.SelectMany(root => root.GetComponentsInChildren<SwordFlightController>())
                    .FirstOrDefault(controller => controller.name == "PlayerRoot");
            }
            var movement = player != null ? player.GetComponent<PlayerMovementController>() : null;
            var camera = roots.SelectMany(root => root.GetComponentsInChildren<Camera>())
                .FirstOrDefault(cameraCandidate => cameraCandidate.CompareTag("MainCamera"));
            if (menu == null || movement == null || camera == null)
                throw new InvalidOperationException("请先完成双形态主角和启动建角菜单装配。");

            if (camera.transform.parent != null)
                Undo.SetTransformParent(camera.transform, null, UndoName);
            var orbit = camera.GetComponent<FrostFreeCamera>();
            if (orbit is ThirdPersonOrbitCamera)
            {
                Undo.DestroyObjectImmediate(orbit);
                orbit = null;
            }
            if (orbit == null)
                orbit = Undo.AddComponent<FrostFreeCamera>(camera.gameObject);
            SetReferences(orbit, ("target", player.transform));
            SetReferences(movement, ("viewCamera", camera));
            SetReferences(player, ("flightCamera", camera));

            Material material = GetRuneMaterial();
            var gameplay = roots.FirstOrDefault(root => root.name == GameplayName);
            if (gameplay == null)
            {
                gameplay = new GameObject(GameplayName);
                SceneManager.MoveGameObjectToScene(gameplay, scene);
                Undo.RegisterCreatedObjectUndo(gameplay, UndoName);
            }

            var previous = gameplay.transform.Cast<Transform>().Where(child => child.name == SoulName).ToArray();
            var oldChronicle = previous.Select(child => child.GetComponent<FrostWorldChronicle>()).FirstOrDefault(item => item != null);
            string settings = oldChronicle != null ? EditorJsonUtility.ToJson(oldChronicle) : null;
            foreach (Transform child in previous)
                Undo.DestroyObjectImmediate(child.gameObject);

            soul = Child(gameplay.transform, SoulName).gameObject;
            var chronicle = soul.AddComponent<FrostWorldChronicle>();
            if (settings != null)
                EditorJsonUtility.FromJsonOverwrite(settings, chronicle);
            var time = new SerializedObject(chronicle);
            time.FindProperty("flightController").objectReferenceValue = player;
            time.ApplyModifiedPropertiesWithoutUndo();

            var modules = sect.GetComponentsInChildren<Transform>();
            var nodes = new List<SpiritOpportunityNode>();
            for (int i = 0; i < Sites.Length; i++)
            {
                var site = Sites[i];
                Transform landmark = modules.FirstOrDefault(module => module.name == site.model ||
                    module.name.StartsWith(site.model + "_", StringComparison.Ordinal));
                if (landmark == null)
                {
                    Debug.LogWarning($"[霜雪宗] 尚未找到 {site.title} 的模型，暂跳过此处机缘。");
                    continue;
                }

                var node = CreateNode(soul.transform, landmark, i, material);
                var properties = new SerializedObject(node);
                properties.FindProperty("opportunityId").stringValue = site.id;
                properties.FindProperty("displayName").stringValue = site.title;
                properties.FindProperty("reflection").stringValue = site.reflection;
                properties.FindProperty("englishName").stringValue = site.enTitle;
                properties.FindProperty("englishReflection").stringValue = site.enReflection;
                properties.FindProperty("cultivationReward").intValue = site.reward;
                properties.FindProperty("chronicle").objectReferenceValue = chronicle;
                properties.FindProperty("visual").objectReferenceValue = node.transform.Find("浮玉符");
                properties.ApplyModifiedPropertiesWithoutUndo();
                nodes.Add(node);
            }

            var hud = soul.AddComponent<FrostHUDManager>();
            var bindings = new SerializedObject(hud);
            bindings.FindProperty("chronicle").objectReferenceValue = chronicle;
            bindings.FindProperty("flightController").objectReferenceValue = player;
            bindings.FindProperty("playerMovement").objectReferenceValue = movement;
            bindings.FindProperty("startupMenu").objectReferenceValue = menu;
            var locations = bindings.FindProperty("opportunities");
            locations.arraySize = nodes.Count;
            for (int i = 0; i < nodes.Count; i++)
                locations.GetArrayElementAtIndex(i).objectReferenceValue = nodes[i];
            bindings.ApplyModifiedPropertiesWithoutUndo();

            Undo.RegisterCreatedObjectUndo(soul, UndoName);
            registered = true;
            SetReferences(menu, ("player", movement), ("mainCamera", camera), ("orbit", orbit),
                ("views", FindInScene<CameraViewManager>(scene)), ("chronicle", chronicle), ("hud", hud));
            Undo.CollapseUndoOperations(group);
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            bool saved = EditorSceneManager.SaveOpenScenes();
            Selection.activeGameObject = soul;
            if (saved)
                Debug.Log($"[霜雪宗] 时辰、HUD、自由视角和 {nodes.Count} 处机缘已装配并保存。", soul);
            else
                Debug.LogWarning("[霜雪宗] 装配已完成，Unity 未能自动保存场景。", soul);
        }
        catch (Exception error)
        {
            if (!registered && soul != null)
                Object.DestroyImmediate(soul);
            Undo.RevertAllDownToGroup(group);
            Debug.LogError($"[霜雪宗] 修仙装配失败。{error}");
        }
    }

    private static T FindInScene<T>(Scene scene) where T : Component =>
        scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<T>(true)).FirstOrDefault();

    private static void SetReferences(Object component, params (string name, Object value)[] references)
    {
        var bindings = new SerializedObject(component);
        foreach (var reference in references)
            bindings.FindProperty(reference.name).objectReferenceValue = reference.value;
        bindings.ApplyModifiedProperties();
    }

    private static SpiritOpportunityNode CreateNode(Transform parent, Transform landmark, int index, Material material)
    {
        Bounds bounds = GetBounds(landmark);
        var point = Child(parent, Sites[index].title + "·机缘");
        Vector3 position = bounds.center;
        if (index == 1)
        {
            position.y = bounds.min.y + 1.8f;
            position.z = bounds.min.z - 1.5f;
        }
        else
        {
            position.y = bounds.max.y + (index == 0 ? 0.9f : 1.3f);
        }
        point.position = position;
        var trigger = point.gameObject.AddComponent<SphereCollider>();
        trigger.radius = 8f;
        trigger.isTrigger = true;
        var visual = Child(point, "浮玉符");
        Color color = index % 2 == 0 ? new Color32(130, 225, 255, 233) : new Color32(134, 240, 214, 229);

        DrawLine(visual, "符心", material, color, 0.07f, true,
            new[] { Vector3.up * 0.76f, Vector3.right * 0.46f, Vector3.down * 0.76f, Vector3.left * 0.46f });
        DrawLine(visual, "符影", material, new Color(color.r, color.g, color.b, 0.36f), 0.20f, true,
            new[] { Vector3.up * 0.91f, Vector3.right * 0.57f, Vector3.down * 0.91f, Vector3.left * 0.57f });
        var circle = new Vector3[36];
        for (int i = 0; i < circle.Length; i++)
        {
            float angle = i * 2f * Mathf.PI / circle.Length;
            circle[i] = new Vector3(Mathf.Cos(angle) * 0.83f, -0.93f, Mathf.Sin(angle) * 0.83f);
        }

        DrawLine(visual, "光轮", material, new Color(color.r, color.g, color.b, 0.67f), 0.048f, true, circle);
        var beam = DrawLine(visual, "引光", material, color, 0.3f, false,
            new[] { Vector3.up * 0.37f, Vector3.up * 2.0f, Vector3.up * 3.2f });
        beam.endWidth = 0f;
        beam.startColor = new Color(color.r, color.g, color.b, 0.42f);
        beam.endColor = new Color(color.r, color.g, color.b, 0f);
        return point.gameObject.AddComponent<SpiritOpportunityNode>();
    }

    private static LineRenderer DrawLine(Transform parent, string name, Material material, Color tint,
        float width, bool loop, Vector3[] points)
    {
        var line = Child(parent, name).gameObject.AddComponent<LineRenderer>();
        line.sharedMaterial = material;
        line.useWorldSpace = false;
        line.positionCount = points.Length;
        line.SetPositions(points);
        line.loop = loop;
        line.startWidth = line.endWidth = width;
        line.startColor = line.endColor = tint;
        line.numCornerVertices = 2;
        line.alignment = LineAlignment.View;
        line.shadowCastingMode = ShadowCastingMode.Off;
        line.receiveShadows = false;
        return line;
    }

    private static Bounds GetBounds(Transform landmark)
    {
        var renderers = landmark.GetComponentsInChildren<MeshRenderer>();
        if (renderers.Length == 0)
            return new Bounds(landmark.position, Vector3.one);

        Bounds bounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++)
            bounds.Encapsulate(renderers[i].bounds);
        return bounds;
    }

    private static Transform Child(Transform parent, string name)
    {
        var child = new GameObject(name);
        child.transform.SetParent(parent, false);
        return child.transform;
    }

    private static Material GetRuneMaterial()
    {
        if (!AssetDatabase.IsValidFolder("Assets/FX"))
            AssetDatabase.CreateFolder("Assets", "FX");
        if (!AssetDatabase.IsValidFolder(FxFolder))
            AssetDatabase.CreateFolder("Assets/FX", "ShuangXueZongSoul");

        string path = $"{FxFolder}/浮玉符.mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material != null)
            return material;

        var shader = Shader.Find("Sprites/Default");
        if (shader == null)
            throw new InvalidOperationException("找不到符文标记所需的 Sprites/Default 着色器。");
        material = new Material(shader) { name = "浮玉符", color = Color.white };
        AssetDatabase.CreateAsset(material, path);
        return material;
    }
}
