using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class FrostMenuBuilder
{
    private const string MenuPath = "工具/霜雪宗/一键装配主菜单与建角界面";
    private const string UndoName = "装配主菜单与建角界面";
    private const string MenuRoot = "=== 霜雪宗_启动与建角 ===";
    private const string SectRoot = "=== 霜雪宗_场景总节点 ===";

    [MenuItem(MenuPath, true)]
    private static bool CanBuild() => !EditorApplication.isPlayingOrWillChangePlaymode &&
        PrefabStageUtility.GetCurrentPrefabStage() == null && SceneManager.GetActiveScene().isLoaded;

    [MenuItem(MenuPath)]
    public static void Build()
    {
        if (!CanBuild())
            return;

        Scene scene = SceneManager.GetActiveScene();
        var sect = scene.GetRootGameObjects().FirstOrDefault(root => root.name == SectRoot);
        if (sect == null)
        {
            Debug.LogWarning("[霜雪宗] 请先在当前场景拼装宗门，再装配主菜单。");
            return;
        }

        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName(UndoName);
        GameObject root = null;
        bool registered = false;
        try
        {
            if (!GetPlayer(scene, out var player, out var camera, out var orbit, out var male, out var female))
            {
                FrostPlayerRefactorBuilder.Build();
                if (!GetPlayer(scene, out player, out camera, out orbit, out male, out female))
                    throw new InvalidOperationException("无法绑定双形态主角、男女模型与独立主摄像机。");
            }

            var priorMenus = scene.GetRootGameObjects().Where(item => item.name == MenuRoot).ToArray();
            root = new GameObject(MenuRoot);
            SceneManager.MoveGameObjectToScene(root, scene);
            var panorama = new GameObject("启动俯瞰机位").transform;
            panorama.SetParent(root.transform, false);
            SetPanorama(scene, sect, panorama);
            var manager = root.AddComponent<MainMenuAndCreationUI>();
            var bindings = new SerializedObject(manager);
            Bind(bindings, "player", player);
            Bind(bindings, "mainCamera", camera);
            Bind(bindings, "orbit", orbit);
            Bind(bindings, "panorama", panorama);
            Bind(bindings, "maleModel", male);
            Bind(bindings, "femaleModel", female);
            Bind(bindings, "views", FindInScene<CameraViewManager>(scene));
            Bind(bindings, "hud", FindInScene<FrostHUDManager>(scene));
            Bind(bindings, "chronicle", FindInScene<FrostWorldChronicle>(scene));
            bindings.ApplyModifiedPropertiesWithoutUndo();
            Undo.RegisterCreatedObjectUndo(root, UndoName);
            registered = true;
            foreach (var old in priorMenus)
                Undo.DestroyObjectImmediate(old);
            Undo.CollapseUndoOperations(group);
            EditorSceneManager.MarkSceneDirty(scene);
            RegisterBuildSceneIfEmpty(scene);
            Selection.activeGameObject = root;
            Debug.Log("[霜雪宗] 主菜单与建角已装配。保存当前场景后进入播放模式。", root);
        }
        catch (Exception error)
        {
            if (!registered && root != null)
                UnityEngine.Object.DestroyImmediate(root);
            Undo.RevertAllDownToGroup(group);
            Debug.LogError($"[霜雪宗] 主菜单装配失败。{error}");
        }
    }

    private static bool GetPlayer(Scene scene, out PlayerMovementController player, out Camera camera,
        out FrostFreeCamera orbit, out GameObject male, out GameObject female)
    {
        player = FindInScene<PlayerMovementController>(scene);
        camera = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<Camera>())
            .FirstOrDefault(item => item.CompareTag("MainCamera"));
        orbit = camera != null ? camera.GetComponent<FrostFreeCamera>() : null;
        var models = player != null ? player.transform.Find("VisualContainer/CharacterModels") : null;
        male = models != null ? models.Find("male protagonist")?.gameObject : null;
        female = models != null ? models.Find("female protagonist")?.gameObject : null;
        return player != null && camera != null && orbit != null && male != null && female != null;
    }

    private static void SetPanorama(Scene scene, GameObject sect, Transform destination)
    {
        var composed = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<Transform>())
            .FirstOrDefault(item => item.name == "01_宗门全景");
        if (composed != null)
        {
            destination.SetPositionAndRotation(composed.position, composed.rotation);
            return;
        }

        var core = sect.transform.Find("01_核心地形") ?? sect.transform;
        var renderers = core.GetComponentsInChildren<Renderer>();
        var bounds = new Bounds(core.position + Vector3.up * 10f, new Vector3(70f, 30f, 70f));
        if (renderers.Length > 0)
        {
            bounds = renderers[0].bounds;
            foreach (var renderer in renderers.Skip(1))
                bounds.Encapsulate(renderer.bounds);
        }

        Vector3 direction = new Vector3(0.95f, 0.67f, -1.15f).normalized;
        Vector3 position = bounds.center + direction * Mathf.Max(55f, bounds.extents.magnitude * 2.4f);
        destination.SetPositionAndRotation(position, Quaternion.LookRotation(bounds.center - position));
    }

    private static T FindInScene<T>(Scene scene) where T : Component =>
        scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<T>(true)).FirstOrDefault();

    private static void Bind(SerializedObject target, string name, UnityEngine.Object value)
    {
        target.FindProperty(name).objectReferenceValue = value;
    }

    private static void RegisterBuildSceneIfEmpty(Scene scene)
    {
        var configured = EditorBuildSettings.scenes;
        if (string.IsNullOrEmpty(scene.path) || configured.Any(item => item.enabled))
            return;

        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(scene.path, true) }
            .Concat(configured.Where(item => item.path != scene.path)).ToArray();
    }
}
