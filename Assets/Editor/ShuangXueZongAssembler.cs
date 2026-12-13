using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

public static class ShuangXueZongAssembler
{
    private const string MenuPath = "工具/霜雪宗/一键导入并自动拼装全套宗门资产";
    private const string RootName = "=== 霜雪宗_场景总节点 ===";
    private const string UndoName = "拼装霜雪宗";
    private const string ModelsFolder = "Assets/Models/ShuangXueZong";
    private const string PrefabFolder = "Assets/Prefabs/ShuangXueZong";
    private const string PrefabPath = PrefabFolder + "/ShuangXueZong.prefab";
    private const string UrpLit = "Universal Render Pipeline/Lit";
    private const int StairCount = 4;

    private static readonly string[] ModelNames =
    {
        "01_MainPeak", "02_FloatingIceIsland", "03_MountainGate", "04_SnowStairs",
        "05_SnowCorridor", "06_MainHall", "07_IceJadeAltar", "08_LibraryPavilion",
        "09_MoonFrostPlatform", "10_FloatingRuins"
    };

    // 这批 FBX 的网格大多约为一单位。仅对这类归一化模型应用初版场景尺寸。
    private static readonly float[] LayoutDepths = { 74f, 6f, 5f, 6f, 8f, 9f, 2.2f, 7f, 7f, 9f };

    [MenuItem(MenuPath, true)]
    private static bool CanAssemble()
    {
        return !EditorApplication.isPlayingOrWillChangePlaymode &&
               PrefabStageUtility.GetCurrentPrefabStage() == null &&
               SceneManager.GetActiveScene().isLoaded;
    }

    [MenuItem(MenuPath)]
    public static void Assemble()
    {
        if (!CanAssemble())
        {
            Debug.LogWarning("[霜雪宗] 请退出播放模式和 Prefab 编辑模式，并打开要拼装的场景。");
            return;
        }

        var scene = SceneManager.GetActiveScene();
        try
        {
            AssetDatabase.Refresh();
            Shader litShader = FindUrpLit();
            var models = new GameObject[ModelNames.Length];
            for (int i = 0; i < ModelNames.Length; i++)
            {
                string name = ModelNames[i];
                string path = $"{ModelsFolder}/{name}.fbx";
                EditorUtility.DisplayProgressBar(UndoName, $"检查 {i + 1}/{ModelNames.Length}  {name}", (float)i / ModelNames.Length);
                if (!(AssetImporter.GetAtPath(path) is ModelImporter importer))
                {
                    Debug.LogWarning($"[霜雪宗] 暂未找到 {name}.fbx，本次先跳过。");
                    continue;
                }

                bool addCollider = name != "02_FloatingIceIsland" && name != "10_FloatingRuins";
                try
                {
                    PrepareModel(importer, name, addCollider, litShader);
                    Debug.Log($"[霜雪宗] {name} 导入完成，Mesh Collider {(addCollider ? "开启" : "关闭")}。");
                }
                catch (Exception exception)
                {
                    Debug.LogWarning($"[霜雪宗] {name} 的预处理未完全完成，将尝试使用可用模型。{exception.Message}");
                }

                models[i] = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (models[i] == null)
                    Debug.LogWarning($"[霜雪宗] 暂时无法加载 {name}，本次先跳过。");
            }

            if (models.All(model => model == null))
            {
                Debug.LogWarning("[霜雪宗] 暂无可用模型，放入 FBX 后即可重新运行菜单。");
                return;
            }

            EditorUtility.DisplayProgressBar(UndoName, "拼装场景并保存 Prefab", 0.95f);
            EnsureFolder(PrefabFolder);
            AssetDatabase.SaveAssets();
            ReplaceSceneAssembly(scene, models);
        }
        finally
        {
            EditorUtility.ClearProgressBar();
        }
    }

    internal static Shader FindUrpLit()
    {
        var pipeline = GraphicsSettings.currentRenderPipeline;
        if (pipeline == null || pipeline.GetType().FullName !=
            "UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset")
            return null;

        var shader = Shader.Find(UrpLit);
        if (shader == null)
            Debug.LogWarning($"[霜雪宗] 项目正在使用 URP，但未找到 {UrpLit}，请检查 URP 包。");
        return shader;
    }

    internal static void PrepareModel(ModelImporter importer, string name, bool addCollider, Shader litShader,
        string modelFolder = ModelsFolder)
    {
        string path = importer.assetPath;
        if (importer.addCollider != addCollider || importer.importCameras || importer.importLights ||
            importer.materialImportMode == ModelImporterMaterialImportMode.None ||
            importer.materialLocation != ModelImporterMaterialLocation.InPrefab)
        {
            importer.addCollider = addCollider;
            // 主峰和浮岛的 FBX 带有导出用相机，场景只需要建筑与地形。
            importer.importCameras = false;
            importer.importLights = false;
            if (importer.materialImportMode == ModelImporterMaterialImportMode.None)
                importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
            importer.SaveAndReimport();
        }

        importer = (ModelImporter)AssetImporter.GetAtPath(path);
        string textures = $"{modelFolder}/Textures/{name}";
        ExtractTextures(importer, name, textures);
        importer = (ModelImporter)AssetImporter.GetAtPath(path);

        string folder = $"{modelFolder}/Materials/{name}";
        EnsureFolder(folder);
        var materialRemaps = importer.GetExternalObjectMap()
            .Where(entry => entry.Key.type == typeof(Material) && entry.Value is Material)
            .ToDictionary(entry => entry.Key, entry => (Material)entry.Value);

        var embedded = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Material>().ToArray();
        bool remapChanged = false;
        foreach (var source in embedded)
        {
            var id = new AssetImporter.SourceAssetIdentifier(source);
            if (materialRemaps.ContainsKey(id))
                continue;

            string safeName = string.Join("_", source.name.Split(Path.GetInvalidFileNameChars())).TrimEnd(' ', '.');
            string materialPath = AssetDatabase.GenerateUniqueAssetPath($"{folder}/{safeName}.mat");
            var material = new Material(source) { name = source.name };
            AssetDatabase.CreateAsset(material, materialPath);
            importer.AddRemap(id, material);
            materialRemaps.Add(id, material);
            remapChanged = true;
        }

        var extractedTextures = AssetDatabase.FindAssets("t:Texture", new[] { textures })
            .Select(guid => AssetDatabase.LoadAssetAtPath<Texture2D>(AssetDatabase.GUIDToAssetPath(guid)))
            .Where(texture => texture != null)
            .ToArray();
        foreach (var entry in materialRemaps)
        {
            var material = entry.Value;
            if (material == null)
                continue;

            // 旧的外部材质可能还在被其他模型共用。复制到本模型目录再转换。
            if (!AssetDatabase.GetAssetPath(material).StartsWith(folder + "/", StringComparison.Ordinal))
            {
                if (litShader == null && extractedTextures.Length == 0)
                    continue;
                string sourcePath = AssetDatabase.GetAssetPath(material);
                string fileName = Path.GetFileNameWithoutExtension(sourcePath);
                string copyPath = AssetDatabase.GenerateUniqueAssetPath($"{folder}/{fileName}.mat");
                var copy = new Material(material) { name = material.name };
                AssetDatabase.CreateAsset(copy, copyPath);
                importer.AddRemap(entry.Key, copy);
                remapChanged = true;
                material = copy;
            }

            if (litShader != null && material.shader != litShader)
                ConvertToUrpLit(material, litShader);

            BindExtractedMaps(material, extractedTextures);
        }

        if (remapChanged)
            importer.SaveAndReimport();
    }

    private static void ExtractTextures(ModelImporter importer, string name, string folder)
    {
        // Native extraction writes images. Importing and remapping them links the FBX materials.
        EnsureFolder(folder);
        string staging = AssetDatabase.GenerateUniqueAssetPath(folder + "/提取临时目录");
        EnsureFolder(staging);
        try
        {
            if (!importer.ExtractTextures(staging))
                return;

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            var remaps = importer.GetExternalObjectMap();
            bool changed = false;
            foreach (string guid in AssetDatabase.FindAssets("t:Texture", new[] { staging }))
            {
                string tempPath = AssetDatabase.GUIDToAssetPath(guid);
                var texture = AssetDatabase.LoadAssetAtPath<Texture>(tempPath);
                if (texture == null)
                    continue;

                var id = new AssetImporter.SourceAssetIdentifier(texture);
                string finalPath = $"{folder}/{Path.GetFileName(tempPath)}";
                var existing = AssetDatabase.LoadAssetAtPath<Texture>(finalPath);
                if (existing != null)
                {
                    texture = existing;
                }
                else
                {
                    finalPath = AssetDatabase.GenerateUniqueAssetPath(finalPath);
                    string error = AssetDatabase.MoveAsset(tempPath, finalPath);
                    if (!string.IsNullOrEmpty(error))
                    {
                        Debug.LogWarning($"[霜雪宗] {name} 的贴图 {texture.name} 暂未能移动。{error}");
                        continue;
                    }
                }

                if (!remaps.TryGetValue(id, out var mapped) || mapped != texture)
                {
                    importer.AddRemap(id, texture);
                    changed = true;
                }
            }

            if (changed)
                importer.SaveAndReimport();
        }
        finally
        {
            AssetDatabase.DeleteAsset(staging);
        }
    }

    private static void ConvertToUrpLit(Material material, Shader shader)
    {
        // Capture legacy names before switching the shader, including texture tiling and offset.
        var baseMap = ReadTexture(material, "_BaseMap", "_MainTex");
        var normal = ReadTexture(material, "_BumpMap");
        var metallic = ReadTexture(material, "_MetallicGlossMap");
        var specular = ReadTexture(material, "_SpecGlossMap");
        var occlusion = ReadTexture(material, "_OcclusionMap");
        var emission = ReadTexture(material, "_EmissionMap");
        var height = ReadTexture(material, "_ParallaxMap");
        var baseColor = material.HasProperty("_BaseColor") ? material.GetColor("_BaseColor") : material.HasProperty("_Color") ? material.GetColor("_Color") : Color.white;
        var emissionColor = material.HasProperty("_EmissionColor") ? material.GetColor("_EmissionColor") : Color.black;
        float smoothness = ReadFloat(material, "_Smoothness", ReadFloat(material, "_Glossiness", 0.5f));
        float metal = ReadFloat(material, "_Metallic", 0f);
        float normalScale = ReadFloat(material, "_BumpScale", 1f);
        float occlusionStrength = ReadFloat(material, "_OcclusionStrength", 1f);
        float parallax = ReadFloat(material, "_Parallax", 0.02f);
        float cutoff = ReadFloat(material, "_Cutoff", 0.5f);
        float mode = ReadFloat(material, "_Mode", 0f);
        bool cutout = mode == 1f || material.IsKeywordEnabled("_ALPHATEST_ON");
        bool transparent = mode >= 2f || ReadFloat(material, "_Surface", 0f) > 0f;
        bool premultiply = mode == 3f || material.IsKeywordEnabled("_ALPHAPREMULTIPLY_ON");
        bool useSpecular = specular.texture != null || material.shader != null && material.shader.name == "Standard (Specular setup)";
        Color specColor = material.HasProperty("_SpecColor") ? material.GetColor("_SpecColor") : Color.white;

        material.shader = shader;
        material.shaderKeywords = Array.Empty<string>();
        material.SetColor("_BaseColor", baseColor);
        material.SetColor("_EmissionColor", emissionColor);
        material.SetColor("_SpecColor", specColor);
        material.SetFloat("_Metallic", metal);
        material.SetFloat("_Smoothness", smoothness);
        material.SetFloat("_BumpScale", normalScale);
        material.SetFloat("_OcclusionStrength", occlusionStrength);
        material.SetFloat("_Parallax", parallax);
        material.SetFloat("_Cutoff", cutoff);
        material.SetFloat("_WorkflowMode", useSpecular ? 0 : 1);
        if (useSpecular)
            material.EnableKeyword("_SPECULAR_SETUP");

        BindTexture(material, "_BaseMap", baseMap);
        BindTexture(material, "_BumpMap", normal, "_NORMALMAP");
        BindTexture(material, "_MetallicGlossMap", metallic, useSpecular ? null : "_METALLICSPECGLOSSMAP");
        BindTexture(material, "_SpecGlossMap", specular, useSpecular ? "_METALLICSPECGLOSSMAP" : null);
        BindTexture(material, "_OcclusionMap", occlusion, "_OCCLUSIONMAP");
        BindTexture(material, "_EmissionMap", emission);
        BindTexture(material, "_ParallaxMap", height, "_PARALLAXMAP");
        if (metallic.texture != null || specular.texture != null)
            material.SetFloat("_Smoothness", ReadFloat(material, "_GlossMapScale", 1f));
        if (emission.texture != null || emissionColor.maxColorComponent > 0f)
        {
            if (emission.texture != null && emissionColor.maxColorComponent <= 0f)
                material.SetColor("_EmissionColor", Color.white);
            material.EnableKeyword("_EMISSION");
            material.globalIlluminationFlags &= ~MaterialGlobalIlluminationFlags.EmissiveIsBlack;
        }

        material.SetFloat("_Surface", transparent ? 1f : 0f);
        material.SetFloat("_Blend", premultiply ? 1f : 0f);
        material.SetFloat("_AlphaClip", cutout ? 1f : 0f);
        material.SetInt("_ZWrite", transparent ? 0 : 1);
        material.SetInt("_SrcBlend", (int)(transparent && !premultiply ? BlendMode.SrcAlpha : BlendMode.One));
        material.SetInt("_DstBlend", (int)(transparent ? BlendMode.OneMinusSrcAlpha : BlendMode.Zero));
        material.SetInt("_SrcBlendAlpha", (int)BlendMode.One);
        material.SetInt("_DstBlendAlpha", (int)(transparent ? BlendMode.OneMinusSrcAlpha : BlendMode.Zero));
        material.SetOverrideTag("RenderType", transparent ? "Transparent" : cutout ? "TransparentCutout" : "Opaque");
        material.renderQueue = (int)(transparent ? RenderQueue.Transparent : cutout ? RenderQueue.AlphaTest : RenderQueue.Geometry);
        if (transparent)
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        if (cutout)
            material.EnableKeyword("_ALPHATEST_ON");
        if (transparent && premultiply)
            material.EnableKeyword("_ALPHAPREMULTIPLY_ON");
        material.SetShaderPassEnabled("ShadowCaster", !transparent);
        EditorUtility.SetDirty(material);
    }


    private static void BindExtractedMaps(Material material, Texture2D[] textures)
    {
        string baseProperty = material.HasProperty("_BaseMap") ? "_BaseMap" : "_MainTex";
        if (!material.HasProperty(baseProperty))
            return;

        Texture baseMap = material.GetTexture(baseProperty);
        if (baseMap == null)
        {
            // A number of FBX PBR exports include images without a Unity-compatible slot link.
            // Match a unique base image whose name has a companion PBR map.
            var candidates = textures.Where(texture => textures.Any(other =>
                other.name.Equals(texture.name + "_normal", StringComparison.OrdinalIgnoreCase) ||
                other.name.Equals(texture.name + "_roughness", StringComparison.OrdinalIgnoreCase))).ToArray();
            if (candidates.Length == 1)
            {
                baseMap = candidates[0];
                material.SetTexture(baseProperty, baseMap);
                EditorUtility.SetDirty(material);
            }
        }

        if (baseMap == null)
            return;

        var normal = CompanionTexture(textures, baseMap.name, "_normal");
        if (normal != null && material.HasProperty("_BumpMap") && material.GetTexture("_BumpMap") == null)
        {
            if (AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(normal)) is TextureImporter importer &&
                importer.textureType != TextureImporterType.NormalMap)
            {
                importer.textureType = TextureImporterType.NormalMap;
                importer.SaveAndReimport();
            }

            material.SetTexture("_BumpMap", normal);
            material.EnableKeyword("_NORMALMAP");
            EditorUtility.SetDirty(material);
        }

        if (!material.HasProperty("_MetallicGlossMap") || material.GetTexture("_MetallicGlossMap") != null ||
            material.IsKeywordEnabled("_SPECULAR_SETUP"))
            return;

        var metal = CompanionTexture(textures, baseMap.name, "_metallic");
        var rough = CompanionTexture(textures, baseMap.name, "_roughness");
        if (metal == null || rough == null)
            return;

        var packed = PackMetallicAndSmoothness(metal, rough);
        if (packed == null)
            return;

        material.SetTexture("_MetallicGlossMap", packed);
        if (material.HasProperty("_GlossMapScale"))
            material.SetFloat("_GlossMapScale", 1f);
        if (material.HasProperty("_Smoothness"))
            material.SetFloat("_Smoothness", 1f);
        material.EnableKeyword(material.shader.name == UrpLit ? "_METALLICSPECGLOSSMAP" : "_METALLICGLOSSMAP");
        EditorUtility.SetDirty(material);
    }

    private static Texture2D CompanionTexture(Texture2D[] textures, string name, string suffix)
    {
        return textures.FirstOrDefault(texture => texture.name.Equals(name + suffix, StringComparison.OrdinalIgnoreCase));
    }

    private static Texture2D PackMetallicAndSmoothness(Texture2D metal, Texture2D rough)
    {
        string metalPath = AssetDatabase.GetAssetPath(metal);
        string packedPath = $"{Path.GetDirectoryName(metalPath).Replace('\\', '/')}/{metal.name}_smoothness.png";
        var packed = AssetDatabase.LoadAssetAtPath<Texture2D>(packedPath);
        if (packed != null)
            return packed;

        var metalPixels = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
        var roughPixels = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
        Texture2D result = null;
        try
        {
            if (!metalPixels.LoadImage(File.ReadAllBytes(metalPath)) ||
                !roughPixels.LoadImage(File.ReadAllBytes(AssetDatabase.GetAssetPath(rough))))
                return null;

            var pixels = metalPixels.GetPixels32();
            var roughness = roughPixels.GetPixels32();
            for (int y = 0; y < metalPixels.height; y++)
            {
                int roughY = y * roughPixels.height / metalPixels.height;
                for (int x = 0; x < metalPixels.width; x++)
                {
                    int index = y * metalPixels.width + x;
                    int roughX = x * roughPixels.width / metalPixels.width;
                    pixels[index] = new Color32(pixels[index].r, 0, 0,
                        (byte)(255 - roughness[roughY * roughPixels.width + roughX].r));
                }
            }

            result = new Texture2D(metalPixels.width, metalPixels.height, TextureFormat.RGBA32, false, true);
            result.SetPixels32(pixels);
            File.WriteAllBytes(packedPath, result.EncodeToPNG());
            AssetDatabase.ImportAsset(packedPath, ImportAssetOptions.ForceSynchronousImport);
            if (AssetImporter.GetAtPath(packedPath) is TextureImporter importer)
            {
                importer.sRGBTexture = false;
                importer.alphaIsTransparency = false;
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Texture2D>(packedPath);
        }
        finally
        {
            Object.DestroyImmediate(metalPixels);
            Object.DestroyImmediate(roughPixels);
            if (result != null)
                Object.DestroyImmediate(result);
        }
    }

    private static float ReadFloat(Material material, string property, float fallback)
    {
        return material.HasProperty(property) ? material.GetFloat(property) : fallback;
    }

    private static (Texture texture, Vector2 scale, Vector2 offset) ReadTexture(Material material, params string[] properties)
    {
        foreach (string property in properties)
        {
            if (material.HasProperty(property) && material.GetTexture(property) is Texture texture)
                return (texture, material.GetTextureScale(property), material.GetTextureOffset(property));
        }

        return (null, Vector2.one, Vector2.zero);
    }

    private static void BindTexture(Material material, string property,
        (Texture texture, Vector2 scale, Vector2 offset) source, string keyword = null)
    {
        material.SetTexture(property, source.texture);
        material.SetTextureScale(property, source.scale);
        material.SetTextureOffset(property, source.offset);
        if (source.texture != null && keyword != null)
            material.EnableKeyword(keyword);
    }

    private static void ReplaceSceneAssembly(Scene scene, GameObject[] models)
    {
        Undo.IncrementCurrentGroup();
        int undoGroup = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName(UndoName);

        GameObject root = null;
        bool registered = false;
        try
        {
            foreach (GameObject oldRoot in scene.GetRootGameObjects())
            {
                if (oldRoot.name == RootName)
                    Undo.DestroyObjectImmediate(oldRoot);
            }

            root = new GameObject(RootName);
            SceneManager.MoveGameObjectToScene(root, scene);
            PopulateScene(root.transform, models);
            Undo.RegisterCreatedObjectUndo(root, UndoName);
            registered = true;
            Undo.RegisterFullObjectHierarchyUndo(root, UndoName);

            PrefabUtility.SaveAsPrefabAssetAndConnect(root, PrefabPath, InteractionMode.UserAction, out bool saved);
            if (!saved)
                throw new IOException($"无法保存宗门 Prefab（{PrefabPath}）。");

            Undo.CollapseUndoOperations(undoGroup);
            EditorSceneManager.MarkSceneDirty(scene);
            Selection.activeGameObject = root;
            Debug.Log($"[霜雪宗] 已完成场景拼装（{models.Count(model => model != null)}/{ModelNames.Length} 种模型），Prefab 已保存到 {PrefabPath}。请保存当前场景。");
        }
        catch (Exception exception)
        {
            if (!registered && root != null)
                Object.DestroyImmediate(root);
            Undo.RevertAllDownToGroup(undoGroup);
            Debug.LogError($"[霜雪宗] 场景拼装失败，已撤回本次场景修改。{exception}");
        }
    }

    private static void PopulateScene(Transform root, GameObject[] models)
    {
        var terrain = CreateGroup(root, "01_核心地形");
        var axis = CreateGroup(root, "02_宗门中轴线建筑");
        var wings = CreateGroup(root, "03_宗门左右侧翼建筑");
        var decoration = CreateGroup(root, "04_外围浮空装饰群");

        GameObject peak = Spawn(models[0], terrain);
        GameObject gate = Spawn(models[2], axis);
        GameObject firstStair = Spawn(models[3], axis, "04_SnowStairs_01");
        GameObject hall = Spawn(models[5], axis);
        Physics.SyncTransforms();

        Bounds peakBounds = BoundsOf(peak);
        Bounds hallBounds = BoundsOf(hall);
        Bounds gateBounds = BoundsOf(gate);
        Bounds stairBounds = BoundsOf(firstStair);
        var peakColliders = CollidersOf(peak);

        float centerX = peak == null ? 0f : peakBounds.center.x;
        float halfHallDepth = hallBounds.extents.z;
        Vector3 summit = FindSummit(peakColliders, peakBounds, centerX, hallBounds.extents);
        float hallFront = summit.z - halfHallDepth;
        float depth = stairBounds.size.z;
        float stairStart = hallFront - StairCount * depth;
        float gateCenter = stairStart - gateBounds.extents.z;
        float gateHeight = summit.y;
        bool gateOnPeak = TrySurface(peakColliders, peakBounds, centerX, gateCenter, out float ground);
        if (gateOnPeak)
            gateHeight = ground;

        if (firstStair != null)
        {
            if (depth > 0.0001f)
            {
                var stairColliders = CollidersOf(firstStair);
                float front = StairEndHeight(stairColliders, stairBounds, false);
                float back = StairEndHeight(stairColliders, stairBounds, true);
                Quaternion rotation = Quaternion.identity;
                if (back < front)
                {
                    rotation = Quaternion.Euler(0, 180, 0);
                    firstStair.transform.rotation = rotation;
                    Physics.SyncTransforms();
                    stairBounds = BoundsOf(firstStair);
                    front = StairEndHeight(stairColliders, stairBounds, false);
                    back = StairEndHeight(stairColliders, stairBounds, true);
                }

                float rise = Mathf.Max(0f, back - front);
                float heightScale = 1f;
                if (rise > 0.0001f && gateOnPeak && summit.y > gateHeight)
                    heightScale = (summit.y - gateHeight) / (StairCount * rise);
                float startHeight = peak != null
                    ? summit.y - StairCount * rise * heightScale
                    : 0f;

                for (int i = 0; i < StairCount; i++)
                {
                    GameObject section = i == 0 ? firstStair : Spawn(models[3], axis, $"04_SnowStairs_{i + 1:00}");
                    Vector3 scale = section.transform.localScale;
                    scale.y *= heightScale;
                    section.transform.localScale = scale;
                    section.transform.SetPositionAndRotation(
                        new Vector3(centerX - stairBounds.center.x,
                            startHeight + (i * rise - front) * heightScale,
                            stairStart + i * depth - stairBounds.min.z), rotation);
                }

                gateHeight = startHeight;
                if (peak != null && !gateOnPeak)
                    Debug.LogWarning("[霜雪宗] 长阶入口超出主峰的可采样表面，山门已对齐首段踏面。");
                if (peak == null)
                    summit.y = StairCount * rise * heightScale;
            }
            else
            {
                Object.DestroyImmediate(firstStair);
                Debug.LogWarning("[霜雪宗] 千雪长阶的 Z 轴包围盒过小，本次跳过长阶。");
            }
        }

        if (gate != null)
            PlaceOnSurface(gate, gateBounds, centerX, gateCenter, gateHeight);
        if (hall != null)
        {
            hall.transform.SetAsLastSibling();
            PlaceOnSurface(hall, hallBounds, centerX, summit.z, summit.y);
        }

        GameObject altar = Spawn(models[6], axis);
        if (altar != null)
        {
            Physics.SyncTransforms();
            var floor = hall != null ? BoundsOf(hall) : new Bounds(summit, Vector3.zero);
            float floorY = floor.min.y;
            if (hall != null)
            {
                var inside = floor;
                inside.max = new Vector3(floor.max.x, floor.min.y + floor.size.y * 0.30f, floor.max.z);
                if (TrySurface(CollidersOf(hall), inside, centerX, summit.z, out float interiorY))
                    floorY = interiorY;
            }

            PlaceOnSurface(altar, BoundsOf(altar), centerX, summit.z, floorY);
            if (hall != null)
                altar.transform.SetParent(hall.transform, true);
        }

        float wingOffset = peak != null ? peakBounds.extents.x * 0.55f : 18f;
        float midZ = peak != null ? peakBounds.center.z : Mathf.Lerp(stairStart, hallFront, 0.5f);
        float corridorZ = peak != null ? Mathf.Lerp(peakBounds.min.z, midZ, 0.65f) : midZ - 10f;
        var leftCorridor = Spawn(models[4], wings, "05_SnowCorridor_左");
        var rightCorridor = Spawn(models[4], wings, "05_SnowCorridor_右");
        if (rightCorridor != null)
            rightCorridor.transform.rotation = Quaternion.Euler(0, 180, 0);

        float leftX = centerX - wingOffset;
        float rightX = centerX + wingOffset;
        float fallback = peak != null ? peakBounds.min.y : 0f;
        bool leftGround = TrySurface(peakColliders, peakBounds, leftX, corridorZ, out float leftY);
        bool rightGround = TrySurface(peakColliders, peakBounds, rightX, corridorZ, out float rightY);
        float corridorY = leftGround && rightGround ? Mathf.Min(leftY, rightY)
            : leftGround ? leftY : rightGround ? rightY : fallback;
        PlaceOnSurface(leftCorridor, BoundsOf(leftCorridor), leftX, corridorZ, corridorY);
        PlaceOnSurface(rightCorridor, BoundsOf(rightCorridor), rightX, corridorZ, corridorY);
        PlaceWing(Spawn(models[7], wings), leftX, midZ, peakColliders, peakBounds, fallback);
        PlaceWing(Spawn(models[8], wings), rightX, midZ, peakColliders, peakBounds, fallback);

        var random = new System.Random(8731);
        Scatter(models[1], decoration, peakBounds, random, 25, 8f, 32f, 0.65f, 1.35f);
        Scatter(models[9], decoration, peakBounds, random, 3,
            Mathf.Max(45f, peakBounds.extents.y + 18f), Mathf.Max(70f, peakBounds.extents.y + 43f), 0.8f, 1.25f);
    }

    private static Vector3 FindSummit(MeshCollider[] colliders, Bounds bounds, float x, Vector3 hallExtents)
    {
        float startZ = Mathf.Min(bounds.center.z, bounds.min.z + hallExtents.z);
        float endZ = Mathf.Max(bounds.center.z, bounds.max.z - hallExtents.z);
        var summit = new Vector3(x, bounds.min.y, bounds.center.z);
        float best = float.NegativeInfinity;

        // Sample the centre and edges of the hall footprint for a usable high terrace.
        for (int i = 0; i <= 64; i++)
        {
            float z = Mathf.Lerp(startZ, endZ, i / 64f);
            if (!TrySurface(colliders, bounds, x, z, out float center) ||
                !TrySurface(colliders, bounds, x, z - hallExtents.z, out float front) ||
                !TrySurface(colliders, bounds, x, z + hallExtents.z, out float back) ||
                !TrySurface(colliders, bounds, x - hallExtents.x, z, out float left) ||
                !TrySurface(colliders, bounds, x + hallExtents.x, z, out float right))
                continue;

            float height = Mathf.Min(center, front, back, left, right);
            if (height > best + 0.01f)
            {
                best = height;
                summit = new Vector3(x, height, z);
            }
        }

        if (float.IsNegativeInfinity(best))
        {
            for (int i = 0; i <= 64; i++)
            {
                float z = Mathf.Lerp(bounds.min.z, bounds.max.z, i / 64f);
                if (TrySurface(colliders, bounds, x, z, out float height) && height > best)
                {
                    best = height;
                    summit = new Vector3(x, height, z);
                }
            }
        }

        if (colliders.Length > 0 && float.IsNegativeInfinity(best))
            Debug.LogWarning("[霜雪宗] 主峰中轴线上未采到台面，已用主峰包围盒作为初版定位参考。");
        return summit;
    }

    private static float StairEndHeight(MeshCollider[] colliders, Bounds bounds, bool back)
    {
        for (int i = 1; i <= 8; i++)
        {
            float inset = i * 0.025f;
            float z = Mathf.Lerp(bounds.min.z, bounds.max.z, back ? 1f - inset : inset);
            if (TrySurface(colliders, bounds, bounds.center.x, z, out float y))
                return y;
        }

        return bounds.min.y;
    }

    private static bool TrySurface(MeshCollider[] colliders, Bounds bounds, float x, float z, out float y)
    {
        float top = bounds.max.y + 0.05f;
        var ray = new Ray(new Vector3(x, top, z), Vector3.down);
        float distance = bounds.size.y + 0.10f;
        y = float.NegativeInfinity;
        foreach (var collider in colliders)
        {
            if (collider.Raycast(ray, out var hit, distance) && hit.normal.y >= 0.5f)
                y = Mathf.Max(y, hit.point.y);
        }

        return !float.IsNegativeInfinity(y);
    }

    private static MeshCollider[] CollidersOf(GameObject instance)
    {
        return instance != null ? instance.GetComponentsInChildren<MeshCollider>() : Array.Empty<MeshCollider>();
    }

    private static void PlaceWing(GameObject instance, float x, float z,
        MeshCollider[] colliders, Bounds ground, float fallback)
    {
        if (instance == null)
            return;
        float height = TrySurface(colliders, ground, x, z, out float y) ? y : fallback;
        PlaceOnSurface(instance, BoundsOf(instance), x, z, height);
    }

    private static void PlaceOnSurface(GameObject instance, Bounds bounds, float x, float z, float y)
    {
        if (instance != null)
            instance.transform.position += new Vector3(x - bounds.center.x, y - bounds.min.y, z - bounds.center.z);
    }

    private static Bounds BoundsOf(GameObject instance)
    {
        if (instance == null)
            return new Bounds();

        var bounds = new Bounds(instance.transform.position, Vector3.zero);
        var renderers = instance.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0)
            return bounds;

        bounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++)
            bounds.Encapsulate(renderers[i].bounds);
        return bounds;
    }

    private static void Scatter(GameObject model, Transform group, Bounds peakBounds, System.Random random,
        int count, float minHeight, float maxHeight, float minScale, float maxScale)
    {
        if (model == null)
            return;

        for (int i = 0; i < count; i++)
        {
            float angle = (float)random.NextDouble() * Mathf.PI * 2f;
            float radius = Mathf.Sqrt(Mathf.Lerp(40f * 40f, 130f * 130f, (float)random.NextDouble()));
            float height = Mathf.Lerp(minHeight, maxHeight, (float)random.NextDouble());
            float scale = Mathf.Lerp(minScale, maxScale, (float)random.NextDouble());
            var instance = Spawn(model, group, $"{model.name}_{i + 1:00}");
            instance.transform.localPosition = peakBounds.center +
                new Vector3(Mathf.Cos(angle) * radius, height, Mathf.Sin(angle) * radius);
            instance.transform.localRotation = Quaternion.Euler(0, (float)random.NextDouble() * 360f, 0);
            instance.transform.localScale *= scale;
        }
    }

    private static Transform CreateGroup(Transform parent, string name)
    {
        var group = new GameObject(name);
        group.transform.SetParent(parent, false);
        return group.transform;
    }

    private static GameObject Spawn(GameObject model, Transform parent, string name = null)
    {
        if (model == null)
            return null;

        var instance = (GameObject)PrefabUtility.InstantiatePrefab(model, parent);
        instance.name = name ?? model.name;
        instance.transform.localPosition = Vector3.zero;
        instance.transform.localRotation = Quaternion.identity;
        Vector3 size = BoundsOf(instance).size;
        int index = Array.IndexOf(ModelNames, model.name);
        if (index >= 0 && size.z > 0.0001f && size.z < 2f)
        {
            var scale = instance.transform.localScale * (LayoutDepths[index] / size.z);
            // Keep stairs walkable when the normalized peak is taller than its entire footprint.
            if (index == 0 && size.y > 0.0001f)
                scale.y = instance.transform.localScale.y * (42f / size.y);
            instance.transform.localScale = scale;
        }
        return instance;
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path))
            return;
        int separator = path.LastIndexOf('/');
        string parent = path.Substring(0, separator);
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, path.Substring(separator + 1));
    }
}
