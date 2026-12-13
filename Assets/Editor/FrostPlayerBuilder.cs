using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

public static class FrostPlayerBuilder
{
    private const string MenuPath = "工具/霜雪宗/一键生成御剑主角";
    private const string UndoName = "生成御剑主角";
    private const string PlayerName = "PlayerRoot";
    private const string MaterialFolder = "Assets/FX/ShuangXueZongPlayer";

    private static readonly Vector3 StartPosition = new Vector3(0f, 25f, -65f);
    private static readonly Vector3 CameraPosition = new Vector3(0f, 2.8f, -7.5f);
    private static readonly Color32 BladeColor = new Color32(150, 230, 255, 255);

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

        var scene = SceneManager.GetActiveScene();
        var roots = scene.GetRootGameObjects();
        var oldPlayers = roots.Where(root => root.name == PlayerName).ToArray();
        var camera = FindMainCamera(roots);
        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName(UndoName);
        GameObject player = null;
        bool playerRegistered = false;

        try
        {
            var pipeline = GraphicsSettings.currentRenderPipeline;
            bool urp = pipeline != null &&
                       pipeline.GetType().FullName == "UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset";
            var litShader = Shader.Find(urp ? "Universal Render Pipeline/Lit" : "Standard");
            var trailShader = Shader.Find("Sprites/Default");
            if (litShader == null || trailShader == null)
                throw new InvalidOperationException("未找到白模或剑气拖尾所需的着色器。");

            EnsureMaterialFolder();
            var bladeMaterial = GetMaterial("Sword_IceBlade", litShader, BladeColor, true);
            var bodyMaterial = GetMaterial("Sword_MoonWhite", litShader, new Color32(233, 240, 251, 255));
            var trailMaterial = GetMaterial("Sword_IceTrail", trailShader, Color.white);

            // 保留上次已挂到主角下的相机，也保留它现有的天空盒和其它组件。
            if (camera != null && oldPlayers.Any(old => camera.transform.IsChildOf(old.transform)))
                Undo.SetTransformParent(camera.transform, null, UndoName);
            foreach (var old in oldPlayers)
                Undo.DestroyObjectImmediate(old);

            player = new GameObject(PlayerName);
            SceneManager.MoveGameObjectToScene(player, scene);
            player.transform.SetPositionAndRotation(StartPosition, Quaternion.identity);
            var motor = player.AddComponent<CharacterController>();
            motor.radius = 0.37f;
            motor.height = 1.95f;
            motor.center = new Vector3(0f, 0.92f, 0f);
            motor.stepOffset = 0f;
            motor.skinWidth = 0.04f;
            motor.minMoveDistance = 0f;
            var flight = player.AddComponent<SwordFlightController>();

            var visual = CreateChild(player.transform, "VisualContainer").transform;
            var sword = CreatePrimitive(PrimitiveType.Cube, visual, "SwordModel",
                new Vector3(0f, 0.06f, 0.20f), new Vector3(0.31f, 0.11f, 3.10f), bladeMaterial);
            var trail = BuildTrail(visual, sword.localPosition.z - sword.localScale.z * 0.5f, trailMaterial);
            CreatePrimitive(PrimitiveType.Capsule, visual, "CharacterModel",
                new Vector3(0f, 0.975f, 0f), new Vector3(0.59f, 0.86f, 0.59f), bodyMaterial);

            Undo.RegisterCreatedObjectUndo(player, UndoName);
            playerRegistered = true;
            if (camera == null)
                camera = CreateMainCamera(scene);

            ConfigureCamera(camera, player.transform);
            Undo.RecordObject(flight, UndoName);
            var fields = new SerializedObject(flight);
            fields.FindProperty("visualContainer").objectReferenceValue = visual;
            fields.FindProperty("flightCamera").objectReferenceValue = camera;
            fields.FindProperty("swordTrail").objectReferenceValue = trail;
            fields.ApplyModifiedProperties();

            Undo.CollapseUndoOperations(group);
            EditorSceneManager.MarkSceneDirty(scene);
            Selection.activeGameObject = player;
            Debug.Log("[霜雪宗] 御剑主角已生成。保存场景后可进入播放模式试飞。", player);
        }
        catch (Exception error)
        {
            if (!playerRegistered && player != null)
                Object.DestroyImmediate(player);
            Undo.RevertAllDownToGroup(group);
            Debug.LogError($"[霜雪宗] 御剑主角生成失败。{error}");
        }
    }

    private static Camera FindMainCamera(GameObject[] roots)
    {
        var cameras = roots.SelectMany(root => root.GetComponentsInChildren<Camera>(true))
            .Where(camera => camera.targetTexture == null).ToArray();
        return cameras.FirstOrDefault(camera => camera.isActiveAndEnabled && camera.CompareTag("MainCamera"))
               ?? cameras.FirstOrDefault(camera => camera.name == "Main Camera")
               ?? cameras.FirstOrDefault(camera => camera.CompareTag("MainCamera"));
    }

    private static Camera CreateMainCamera(Scene scene)
    {
        var cameraObject = new GameObject("Main Camera");
        SceneManager.MoveGameObjectToScene(cameraObject, scene);
        var camera = cameraObject.AddComponent<Camera>();
        if (!scene.GetRootGameObjects().Any(root => root.GetComponentsInChildren<AudioListener>().Length > 0))
            cameraObject.AddComponent<AudioListener>();
        Undo.RegisterCreatedObjectUndo(cameraObject, UndoName);
        return camera;
    }

    private static void ConfigureCamera(Camera camera, Transform player)
    {
        Undo.SetTransformParent(camera.transform, player, UndoName);
        Undo.RecordObjects(new Object[] { camera, camera.transform, camera.gameObject }, UndoName);
        camera.gameObject.SetActive(true);
        camera.gameObject.tag = "MainCamera";
        camera.enabled = true;
        camera.orthographic = false;
        camera.fieldOfView = 60f;
        camera.transform.SetLocalPositionAndRotation(CameraPosition, Quaternion.Euler(12f, 0f, 0f));
        PrefabUtility.RecordPrefabInstancePropertyModifications(camera);
        PrefabUtility.RecordPrefabInstancePropertyModifications(camera.transform);
        PrefabUtility.RecordPrefabInstancePropertyModifications(camera.gameObject);
    }

    private static TrailRenderer BuildTrail(Transform parent, float bladeTail, Material material)
    {
        var trailObject = CreateChild(parent, "SwordTrail");
        trailObject.transform.localPosition = new Vector3(0f, 0.065f, bladeTail);
        var trail = trailObject.AddComponent<TrailRenderer>();
        trail.sharedMaterial = material;
        trail.time = 0.6f;
        trail.minVertexDistance = 0.06f;
        trail.widthMultiplier = 1f;
        trail.widthCurve = AnimationCurve.Linear(0f, 0.35f, 1f, 0f);
        trail.numCapVertices = 4;
        trail.numCornerVertices = 3;
        trail.alignment = LineAlignment.View;
        trail.shadowCastingMode = ShadowCastingMode.Off;
        trail.receiveShadows = false;
        trail.emitting = false;

        var colors = new Gradient();
        colors.SetKeys(
            new[]
            {
                new GradientColorKey(new Color32(207, 246, 255, 255), 0f),
                new GradientColorKey(BladeColor, 0.4f),
                new GradientColorKey(new Color32(88, 166, 255, 255), 1f)
            },
            new[]
            {
                new GradientAlphaKey(0.76f, 0f),
                new GradientAlphaKey(0.44f, 0.36f),
                new GradientAlphaKey(0f, 1f)
            });
        trail.colorGradient = colors;
        return trail;
    }

    private static Transform CreatePrimitive(PrimitiveType type, Transform parent, string name,
        Vector3 position, Vector3 scale, Material material)
    {
        var shape = GameObject.CreatePrimitive(type);
        shape.name = name;
        shape.transform.SetParent(parent, false);
        shape.transform.localPosition = position;
        shape.transform.localScale = scale;
        shape.GetComponent<Renderer>().sharedMaterial = material;
        Object.DestroyImmediate(shape.GetComponent<Collider>());
        return shape.transform;
    }

    private static GameObject CreateChild(Transform parent, string name)
    {
        var child = new GameObject(name);
        child.transform.SetParent(parent, false);
        return child;
    }

    private static void EnsureMaterialFolder()
    {
        if (!AssetDatabase.IsValidFolder("Assets/FX"))
            AssetDatabase.CreateFolder("Assets", "FX");
        if (!AssetDatabase.IsValidFolder(MaterialFolder))
            AssetDatabase.CreateFolder("Assets/FX", "ShuangXueZongPlayer");
    }

    private static Material GetMaterial(string name, Shader shader, Color color, bool emissive = false)
    {
        string path = $"{MaterialFolder}/{name}.mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            material = new Material(shader) { name = name };
            AssetDatabase.CreateAsset(material, path);
        }
        else if (material.shader != shader)
        {
            material.shader = shader;
        }

        if (material.HasProperty("_BaseColor"))
            material.SetColor("_BaseColor", color);
        else
            material.SetColor("_Color", color);
        if (emissive && material.HasProperty("_EmissionColor"))
        {
            material.SetColor("_EmissionColor", color * 1.35f);
            material.EnableKeyword("_EMISSION");
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        }

        EditorUtility.SetDirty(material);
        AssetDatabase.SaveAssetIfDirty(material);
        return material;
    }
}
