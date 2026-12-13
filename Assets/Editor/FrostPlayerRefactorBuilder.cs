using System;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class FrostPlayerRefactorBuilder
{
    private const string MenuPath = "工具/霜雪宗/一键更新男女主与双形态控制";
    private const string UndoName = "更新男女主与双形态控制";
    private const string ModelFolder = "Assets/Models/character";
    private const string SectName = "=== 霜雪宗_场景总节点 ===";

    [MenuItem(MenuPath, true)]
    private static bool CanBuild() => !EditorApplication.isPlayingOrWillChangePlaymode &&
        PrefabStageUtility.GetCurrentPrefabStage() == null && SceneManager.GetActiveScene().isLoaded;

    [MenuItem(MenuPath)]
    public static void Build()
    {
        if (!CanBuild())
            return;
        Scene scene = SceneManager.GetActiveScene();
        var roots = scene.GetRootGameObjects();
        var sect = roots.FirstOrDefault(root => root.name == SectName);
        var peak = sect != null ? sect.GetComponentsInChildren<Transform>()
            .FirstOrDefault(t => t.name == "01_MainPeak") : null;
        var player = roots.FirstOrDefault(root => root.name == "PlayerRoot");
        if (peak == null || !FindSpawn(peak, player, out Vector3 spawn))
        {
            Debug.LogWarning("[霜雪宗] 未找到有碰撞体且空间足够的主峰雪台。请先拼装宗门并检查主峰碰撞设置。");
            return;
        }

        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName(UndoName);
        try
        {
            var male = ImportModel("male protagonist");
            var female = ImportModel("female protagonist");
            if (player == null)
            {
                FrostPlayerBuilder.Build();
                player = scene.GetRootGameObjects().FirstOrDefault(root => root.name == "PlayerRoot");
                if (player == null)
                    throw new InvalidOperationException("无法创建 PlayerRoot。");
            }
            var camera = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<Camera>())
                .FirstOrDefault(candidate => candidate.CompareTag("MainCamera"));
            var visual = player.transform.Find("VisualContainer");
            var sword = visual != null ? visual.Find("SwordModel") : null;
            var trail = visual != null ? visual.GetComponentInChildren<TrailRenderer>(true) : null;
            if (camera == null || visual == null || sword == null || trail == null)
                throw new InvalidOperationException("请先运行御剑主角生成工具，补齐主摄像机、VisualContainer、飞剑与拖尾。");

            foreach (Transform child in visual.Cast<Transform>().Where(t =>
                t.name == "CharacterModel" || t.name == "CharacterModels").ToArray())
                Undo.DestroyObjectImmediate(child.gameObject);

            var characters = new GameObject("CharacterModels");
            characters.transform.SetParent(visual, false);
            Undo.RegisterCreatedObjectUndo(characters, UndoName);
            AddCharacter(male, characters.transform, true);
            AddCharacter(female, characters.transform, false);

            Undo.RecordObjects(new UnityEngine.Object[] { player.transform, sword.gameObject, trail.gameObject }, UndoName);
            player.transform.SetPositionAndRotation(spawn, Quaternion.identity);
            sword.gameObject.SetActive(false);
            trail.gameObject.SetActive(false);

            if (camera.transform.parent != null)
                Undo.SetTransformParent(camera.transform, null, UndoName);
            Undo.RecordObject(camera.transform, UndoName);
            camera.transform.SetPositionAndRotation(spawn + new Vector3(0, 2.8f, -6.5f), Quaternion.Euler(12f, 0, 0));
            var orbit = camera.GetComponent<FrostFreeCamera>() ?? Undo.AddComponent<FrostFreeCamera>(camera.gameObject);
            Bind(orbit, ("target", player.transform));
            var move = player.GetComponent<PlayerMovementController>() ?? Undo.AddComponent<PlayerMovementController>(player);
            Bind(move, ("viewCamera", camera), ("characters", characters.transform),
                ("swordModel", sword.gameObject), ("swordTrail", trail.gameObject));
            Bind(player.GetComponent<SwordFlightController>(),
                ("visualContainer", visual), ("flightCamera", camera), ("swordTrail", trail));

            var rings = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<SpiritRing>(true))
                .Select(ring => ring.gameObject).Distinct().ToArray();
            foreach (var ring in rings)
                if (ring != null)
                    Undo.DestroyObjectImmediate(ring);

            Undo.CollapseUndoOperations(group);
            EditorSceneManager.MarkSceneDirty(scene);
            Selection.activeGameObject = player;
            Debug.Log($"[霜雪宗] 男女主与双形态控制已装配，雪台出生点 {spawn}，已清理 {rings.Length} 个飞行光环。请保存场景。", player);
        }
        catch (Exception error)
        {
            Undo.RevertAllDownToGroup(group);
            Debug.LogError($"[霜雪宗] 主角更新失败。{error}");
        }
    }

    private static GameObject ImportModel(string name)
    {
        string path = $"{ModelFolder}/{name}.fbx";
        if (!(AssetImporter.GetAtPath(path) is ModelImporter importer))
            throw new InvalidOperationException($"找不到 {path}。");

        ShuangXueZongAssembler.PrepareModel(importer, name, false, ShuangXueZongAssembler.FindUrpLit(), ModelFolder);
        AssetDatabase.SaveAssets();
        return AssetDatabase.LoadAssetAtPath<GameObject>(path)
            ?? throw new InvalidOperationException($"加载模型失败 {path}。");
    }

    private static void AddCharacter(GameObject asset, Transform parent, bool active)
    {
        var instance = (GameObject)PrefabUtility.InstantiatePrefab(asset, parent);
        Undo.RegisterCreatedObjectUndo(instance, UndoName);
        Undo.RegisterFullObjectHierarchyUndo(instance, UndoName);
        instance.name = asset.name;
        instance.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
        if (!GetBounds(instance.transform, out Bounds bounds) || bounds.size.y < 0.001f)
            throw new InvalidOperationException($"{asset.name} 没有可用的角色网格。");

        instance.transform.localScale *= 1.76f / bounds.size.y;
        GetBounds(instance.transform, out bounds);
        Vector3 feet = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
        instance.transform.position += parent.position - feet;
        ConfigureAnimation(asset, instance);
        instance.SetActive(active);
    }

    private static void ConfigureAnimation(GameObject asset, GameObject instance)
    {
        Animator animator = instance.GetComponentInChildren<Animator>();
        if (animator != null && animator.runtimeAnimatorController != null)
        {
            animator.applyRootMotion = false;
            return;
        }

        var clips = AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GetAssetPath(asset)).OfType<AnimationClip>()
            .Where(clip => !clip.name.StartsWith("__", StringComparison.Ordinal) && !clip.legacy).ToArray();
        var idle = clips.FirstOrDefault(clip => HasName(clip, "idle", "stand", "待机"));
        var walk = clips.FirstOrDefault(clip => HasName(clip, "walk", "locomotion", "run", "行走", "跑"));
        if (idle == null && walk == null)
        {
            Debug.Log($"[霜雪宗] {asset.name} 没有可识别的待机或行走剪辑，使用模型站姿。");
            return;
        }

        string path = $"{ModelFolder}/Materials/{asset.name}/Locomotion.controller";
        var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
        if (controller == null)
        {
            controller = AnimatorController.CreateAnimatorControllerAtPath(path);
            controller.AddParameter("Speed", AnimatorControllerParameterType.Float);
            var machine = controller.layers[0].stateMachine;
            // 只有行走剪辑时，空待机状态保留模型初始姿态。
            var standing = machine.AddState("Idle");
            standing.motion = idle;
            machine.defaultState = standing;
            if (walk != null)
            {
                var walking = machine.AddState("Walk");
                walking.motion = walk;
                var start = standing.AddTransition(walking);
                start.hasExitTime = false;
                start.duration = 0.12f;
                start.AddCondition(AnimatorConditionMode.Greater, 0.1f, "Speed");
                var stop = walking.AddTransition(standing);
                stop.hasExitTime = false;
                stop.duration = 0.12f;
                stop.AddCondition(AnimatorConditionMode.Less, 0.1f, "Speed");
            }
            AssetDatabase.SaveAssetIfDirty(controller);
        }

        if (animator == null)
            animator = Undo.AddComponent<Animator>(instance);
        animator.runtimeAnimatorController = controller;
        animator.applyRootMotion = false;
    }

    private static bool HasName(AnimationClip clip, params string[] names) =>
        names.Any(name => clip.name.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0);

    private static bool FindSpawn(Transform peak, GameObject player, out Vector3 spawn)
    {
        spawn = Vector3.zero;
        if (!GetBounds(peak, out Bounds bounds))
            return false;
        Physics.SyncTransforms();
        float best = float.PositiveInfinity;
        var motor = player != null ? player.GetComponent<CharacterController>() : null;
        float radius = motor != null ? motor.radius : 0.37f;
        float height = motor != null ? motor.height : 1.95f;
        Vector3 center = motor != null ? motor.center : new Vector3(0, 0.92f, 0);
        float capsuleHalf = Mathf.Max(0f, height * 0.5f - radius);
        Vector3 desired = new Vector3(bounds.center.x, Mathf.Lerp(bounds.min.y, bounds.max.y, 0.6f),
            Mathf.Lerp(bounds.min.z, bounds.center.z, 0.38f));

        for (int z = 0; z <= 15; z++)
        for (int x = -9; x <= 9; x++)
        {
            Vector3 ray = new Vector3(desired.x + bounds.extents.x * x / 11f, bounds.max.y + 2f,
                Mathf.Lerp(bounds.min.z + bounds.size.z * 0.05f, bounds.center.z + bounds.extents.z * 0.35f, z / 15f));
            foreach (var hit in Physics.RaycastAll(ray, Vector3.down, bounds.size.y + 4f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (!hit.collider.transform.IsChildOf(peak) || hit.normal.y < 0.90f)
                    continue;
                float score = (hit.point - desired).sqrMagnitude;
                if (score >= best || !HasFlatSupport(peak, hit.point))
                    continue;
                Vector3 candidate = hit.point + Vector3.up * (height * 0.5f - center.y + 0.12f);
                if (Physics.OverlapCapsule(candidate + center - Vector3.up * capsuleHalf,
                    candidate + center + Vector3.up * (capsuleHalf + 1.3f), radius, ~0, QueryTriggerInteraction.Ignore)
                    .Any(collider => player == null || !collider.transform.IsChildOf(player.transform)))
                    continue;
                best = score;
                spawn = candidate;
            }
        }

        return !float.IsPositiveInfinity(best);
    }

    private static bool HasFlatSupport(Transform peak, Vector3 ground)
    {
        foreach (var offset in new[] { Vector3.right, Vector3.left, Vector3.forward, Vector3.back })
        {
            Vector3 origin = ground + offset * 0.75f + Vector3.up * 0.26f;
            if (!Physics.Raycast(origin, Vector3.down, out var sample, 0.52f, ~0, QueryTriggerInteraction.Ignore) ||
                !sample.collider.transform.IsChildOf(peak) || sample.normal.y < 0.89f)
                return false;
        }
        return true;
    }

    private static bool GetBounds(Transform root, out Bounds bounds)
    {
        var renderers = root.GetComponentsInChildren<Renderer>();
        bounds = renderers.Length > 0 ? renderers[0].bounds : default;
        for (int i = 1; i < renderers.Length; i++)
            bounds.Encapsulate(renderers[i].bounds);
        return renderers.Length > 0;
    }

    private static void Bind(UnityEngine.Object target, params (string name, UnityEngine.Object value)[] values)
    {
        var serialized = new SerializedObject(target);
        foreach (var entry in values)
            serialized.FindProperty(entry.name).objectReferenceValue = entry.value;
        serialized.ApplyModifiedProperties();
    }
}
