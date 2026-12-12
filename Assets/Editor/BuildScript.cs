using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class BuildScript
{
    public static void Setup()
    {
        Directory.CreateDirectory("Assets/Scenes");
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var go = new GameObject("Game");
        go.AddComponent<Game>();
        EditorSceneManager.SaveScene(scene, "Assets/Scenes/Main.unity");
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene("Assets/Scenes/Main.unity", true) };

        PlayerSettings.companyName = "YehorSasha";
        PlayerSettings.productName = "Arena";
        PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, "com.yehorsasha.arena");
        PlayerSettings.bundleVersion = "1.0";
        PlayerSettings.Android.bundleVersionCode = 2;
        PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel24;
        PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevel35;
        PlayerSettings.SetScriptingBackend(BuildTargetGroup.Android, ScriptingImplementation.IL2CPP);
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
        PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
        // PC: start windowed 1280x720 (resizable) instead of forced fullscreen
        // 1920x1080, which used the wrong screen/resolution on Sasha's PC.
        PlayerSettings.defaultScreenWidth = 1280;
        PlayerSettings.defaultScreenHeight = 720;
        PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
        PlayerSettings.resizableWindow = true;
        PlayerSettings.allowFullscreenSwitch = true;
        PlayerSettings.allowedAutorotateToPortrait = false;
        PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
        PlayerSettings.allowedAutorotateToLandscapeLeft = true;
        PlayerSettings.allowedAutorotateToLandscapeRight = true;
        string androidPlayer = Path.Combine(EditorApplication.applicationContentsPath, "PlaybackEngines/AndroidPlayer");
        EditorPrefs.SetString("AndroidSdkRoot", Path.Combine(androidPlayer, "SDK"));
        EditorPrefs.SetString("AndroidNdkRoot", Path.Combine(androidPlayer, "NDK"));
        EditorPrefs.SetString("JdkRoot", Path.Combine(androidPlayer, "OpenJDK"));
        EnsureAlwaysIncludedShaders();
        ConfigurePbrTextures();
        BuildSkyCubemaps();
        CompressSkyCubemaps();
        BuildModelPrefabs();
        AssetDatabase.SaveAssets();
        Debug.Log("SETUP_OK");
    }

    // Game.cs creates materials via Shader.Find at runtime; nothing in the
    // scene references Standard, so shader stripping removed it from player
    // builds -> ArgumentNullException in Game.Mat -> black screen on Sasha's
    // PC (Player.log 2026-12-11). Force-include every runtime shader.
    static void EnsureAlwaysIncludedShaders()
    {
        var names = new[]
        {
            "Standard", "Skybox/Procedural", "Skybox/Cubemap",
            "Legacy Shaders/Diffuse", "Unlit/Color", "UI/Default",
            "Sprites/Default",
            // sign labels: depth-tested custom alpha-mask shader (Game.Sign)
            "Unlit/Transparent", "Legacy Shaders/Transparent/Diffuse",
            "Custom/SignText",
        };
        var gs = AssetDatabase.LoadAssetAtPath<Object>("ProjectSettings/GraphicsSettings.asset");
        // GUI/Text Shader in always-included breaks unity_builtin_extra write; font material pulls it in.
        {
            var so0 = new SerializedObject(gs);
            var list0 = so0.FindProperty("m_AlwaysIncludedShaders");
            var bad = Shader.Find("GUI/Text Shader");
            for (int i = list0.arraySize - 1; i >= 0; i--)
                if (list0.GetArrayElementAtIndex(i).objectReferenceValue == bad)
                { list0.DeleteArrayElementAtIndex(i); Debug.Log("ALWAYS_SHADER_REMOVED GUI/Text Shader"); }
            so0.ApplyModifiedProperties();
        }
        var so = new SerializedObject(gs);
        var list = so.FindProperty("m_AlwaysIncludedShaders");
        foreach (var name in names)
        {
            var shader = Shader.Find(name);
            if (shader == null) { Debug.LogWarning("ALWAYS_SHADER_NOT_FOUND " + name); continue; }
            bool present = false;
            for (int i = 0; i < list.arraySize; i++)
                if (list.GetArrayElementAtIndex(i).objectReferenceValue == shader) { present = true; break; }
            if (!present)
            {
                list.InsertArrayElementAtIndex(list.arraySize);
                list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = shader;
                Debug.Log("ALWAYS_SHADER_ADDED " + name);
            }
        }
        so.ApplyModifiedProperties();
        EditorUtility.SetDirty(gs);
    }

    // PBR texture import: normals as NormalMap, readable (roughness ->
    // smoothness conversion at runtime), aniso 16, no compression artifacts
    // on normals.
    static void ConfigurePbrTextures()
    {
        foreach (var guid in AssetDatabase.FindAssets("t:Texture2D",
                     new[] { "Assets/Resources/Textures", "Assets/Resources/TexturesPH" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var imp = AssetImporter.GetAtPath(path) as TextureImporter;
            if (imp == null) continue;
            bool changed = false;
            if (path.Contains("_normal") && imp.textureType != TextureImporterType.NormalMap)
            { imp.textureType = TextureImporterType.NormalMap; changed = true; }
            if ((path.Contains("_rough") || path.Contains("_metalgloss")) && imp.sRGBTexture)
            { imp.sRGBTexture = false; changed = true; }
            // Build size: 4K only for hero ground/wall albedo+normal,
            // 2K everything else, 1K roughness/cards. BC7 (HQ) albedo/
            // normal, plain compressed roughness.
            bool hero = path.Contains("TexturesPH") &&
                (path.Contains("grass_") || path.Contains("asphalt_") ||
                 path.Contains("brick_") || path.Contains("plaster_") ||
                 path.Contains("roof_") || path.Contains("wood_") ||
                 path.Contains("concrete_")) &&
                !path.Contains("_rough") && !path.Contains("_card") && !path.Contains("_normal");
            bool barrel4k = path.Contains("phbarrel_albedo") || path.Contains("phbarrel_normal");
            int wantSize = (hero || barrel4k) ? 4096 :
                path.Contains("radial") ? 1024 :
                path.Contains("_rough") ? (path.Contains("phbarrel") ? 2048 : 1024) :
                2048; // cards now 2048 sources, normals/props 2048
            if (imp.maxTextureSize != wantSize) { imp.maxTextureSize = wantSize; changed = true; }
            var wantComp = path.Contains("_rough")
                ? TextureImporterCompression.Compressed
                : TextureImporterCompression.CompressedHQ;
            if (imp.textureCompression != wantComp)
            { imp.textureCompression = wantComp; changed = true; }
            foreach (var plat in new[] { "Standalone", "Android" })
            {
                var ps = imp.GetPlatformTextureSettings(plat);
                if (!ps.overridden || ps.maxTextureSize != wantSize || ps.textureCompression != wantComp)
                {
                    ps.overridden = true; ps.maxTextureSize = wantSize;
                    ps.textureCompression = wantComp; ps.compressionQuality = 70;
                    imp.SetPlatformTextureSettings(ps); changed = true;
                }
            }
            if (imp.wrapMode != TextureWrapMode.Repeat && !path.Contains("_card") && !path.Contains("radial"))
            { imp.wrapMode = TextureWrapMode.Repeat; changed = true; }
            // readable only where runtime reads pixels (roughness ->
            // smoothness); readable copies roughly double build size
            bool wantReadable = path.Contains("_rough");
            if (imp.isReadable != wantReadable) { imp.isReadable = wantReadable; changed = true; }
            if (imp.anisoLevel != 16) { imp.anisoLevel = 16; changed = true; }
            float wantBias = (hero || barrel4k) ? -0.5f : -0.25f;
            if (Mathf.Abs(imp.mipMapBias - wantBias) > 0.01f) { imp.mipMapBias = wantBias; changed = true; }
            if (imp.mipmapEnabled == false) { imp.mipmapEnabled = true; changed = true; }
            if (changed) { imp.SaveAndReimport(); Debug.Log("PBR_IMPORT " + path); }
        }
    }

    // Poly Haven CC0 HDRI equirect -> Cubemap assets for Skybox/Cubemap +
    // ambient/reflections (Resources/Sky/sky_day|sky_dusk).
    static void BuildSkyCubemaps()
    {
        Directory.CreateDirectory("Assets/Resources/Sky");
        foreach (var name in new[] { "sky_day", "sky_dusk" })
        {
            string hdrPath = "Assets/Resources/TexturesPH/" + name + ".hdr";
            var imp = AssetImporter.GetAtPath(hdrPath) as TextureImporter;
            if (imp == null) { Debug.LogWarning("SKY_HDR_MISSING " + hdrPath); continue; }
            if (!imp.isReadable) { imp.isReadable = true; imp.SaveAndReimport(); }
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(hdrPath);
            if (tex == null) { Debug.LogWarning("SKY_HDR_LOAD_FAIL " + hdrPath); continue; }
            int size = 512;
            var cube = new Cubemap(size, TextureFormat.RGBAHalf, true);
            var src = tex.GetPixels();
            int sw = tex.width, sh = tex.height;
            for (int face = 0; face < 6; face++)
            {
                var px = new Color[size * size];
                for (int y = 0; y < size; y++) for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size * 2f - 1f;
                    float v = (y + 0.5f) / size * 2f - 1f;
                    Vector3 d;
                    switch ((CubemapFace)face)
                    {
                        case CubemapFace.PositiveX: d = new Vector3(1, v, -u); break;
                        case CubemapFace.NegativeX: d = new Vector3(-1, v, u); break;
                        case CubemapFace.PositiveY: d = new Vector3(u, 1, -v); break;
                        case CubemapFace.NegativeY: d = new Vector3(u, -1, v); break;
                        case CubemapFace.PositiveZ: d = new Vector3(u, v, 1); break;
                        default: d = new Vector3(-u, v, -1); break;
                    }
                    d.Normalize();
                    float lon = Mathf.Atan2(d.z, d.x) / (2f * Mathf.PI) + 0.5f;
                    float lat = Mathf.Acos(Mathf.Clamp(d.y, -1f, 1f)) / Mathf.PI;
                    int sx = Mathf.Clamp((int)(lon * sw), 0, sw - 1);
                    int sy = Mathf.Clamp((int)((1f - lat) * sh), 0, sh - 1);
                    px[y * size + x] = src[sy * sw + sx];
                }
                cube.SetPixels(px, (CubemapFace)face);
            }
            cube.Apply(true);
            string outPath = "Assets/Resources/Sky/" + name + ".cubemap";
            if (AssetDatabase.LoadAssetAtPath<Cubemap>(outPath) != null) AssetDatabase.DeleteAsset(outPath);
            AssetDatabase.CreateAsset(cube, outPath);
            Debug.Log("SKY_CUBEMAP_OK " + outPath + " src=" + sw + "x" + sh);
        }
    }

    static void CompressSkyCubemaps()
    {
        foreach (var name in new[] { "sky_day", "sky_dusk" })
        {
            string path = "Assets/Resources/Sky/" + name + ".cubemap";
            var cube = AssetDatabase.LoadAssetAtPath<Cubemap>(path);
            if (cube == null || cube.width <= 256) continue;
            try
            {
                // reflection/ambient only: 512 RGBAHalf = 33MB each in build;
                // 256 is plenty and ~8x smaller
                int size = 256, src = cube.width;
                var small = new Cubemap(size, TextureFormat.RGBAHalf, true);
                for (int face = 0; face < 6; face++)
                {
                    var sp = cube.GetPixels((CubemapFace)face);
                    var px = new Color[size * size];
                    for (int y = 0; y < size; y++) for (int x = 0; x < size; x++)
                        px[y * size + x] = sp[(y * src / size) * src + (x * src / size)];
                    small.SetPixels(px, (CubemapFace)face);
                }
                small.Apply(true);
                AssetDatabase.DeleteAsset(path);
                AssetDatabase.CreateAsset(small, path);
                AssetDatabase.SaveAssets();
                Debug.Log("SKY_CUBEMAP_DOWNSIZED " + path + " " + src + "->" + size);
            }
            catch (System.Exception e) { Debug.LogWarning("SKY_COMPRESS_SKIP " + e.Message); }
        }
    }

    // Blender FBX models -> Resources prefabs with PBR materials assigned
    // by material name, so Game.cs can Resources.Load them at runtime.
    static void BuildModelPrefabs()
    {
        refreshedMats.Clear();
        string[] names = { "HouseA", "HouseB", "PineTree", "BroadTree", "Rifle", "Crate", "Barrel", "LampPost",
            "Pistol", "Smg", "Shotgun", "Sniper", "Mg", "Knife", "Car",
            "Bench", "Fence", "Barrier", "Fountain", "StreetSign", "DoorUnit", "WindowUnit",
            "Medkit", "ShieldCell", "Awning", "CapBase",
            "PHBarrel", "PHCrate", "PHRock", "PHShrub" };
        Directory.CreateDirectory("Assets/Resources/Prefabs");
        Directory.CreateDirectory("Assets/Materials");
        foreach (var name in names)
        {
            string fbx = "Assets/Models/" + name + ".fbx";
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
            if (model == null) { Debug.LogWarning("MODEL_MISSING " + fbx); continue; }
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(model);
            foreach (var r in instance.GetComponentsInChildren<Renderer>())
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                    mats[i] = MaterialForModelPart(mats[i] != null ? mats[i].name : "", name);
                r.sharedMaterials = mats;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                r.receiveShadows = true;
            }
            string prefabPath = "Assets/Resources/Prefabs/" + name + ".prefab";
            PrefabUtility.SaveAsPrefabAsset(instance, prefabPath);
            Object.DestroyImmediate(instance);
            Debug.Log("PREFAB_OK " + prefabPath);
        }
    }
    static readonly System.Collections.Generic.HashSet<string> refreshedMats =
        new System.Collections.Generic.HashSet<string>();
    static Material MaterialForModelPart(string part, string model = "")
    {
        string p = (part ?? "").ToLowerInvariant();
        string key = "ModelMat_" + (model.StartsWith("PH") ? model + "_" : "") + (p.Length == 0 ? "default" : p.Replace(" ", "_").Replace(".", "_"));
        if ((model=="Rifle"||model=="Pistol"||model=="Smg"||model=="Shotgun"||model=="Sniper"||model=="Mg"||model=="Knife") && p.Contains("wood")) key = "ModelMat_weaponwood";
        string path = "Assets/Materials/" + key + ".mat";
        var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
        // Refresh mapping once per Setup run only: deleting a shared material
        // again would break prefabs already saved referencing it (magenta).
        if (existing != null && refreshedMats.Contains(key)) return existing;
        if (existing != null) AssetDatabase.DeleteAsset(path);
        refreshedMats.Add(key);
        var m = new Material(Shader.Find("Standard"));
        Texture2D Tex(string set, string kind) =>
            AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Resources/TexturesPH/" + set + "_" + kind + ".jpg")
            ?? AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Resources/Textures/" + set + "_" + kind + ".png");
        void Pbr(string set, Color tint, float gloss, float metallic = 0f)
        {
            var alb = Tex(set, "albedo");
            if (alb) { m.mainTexture = alb; m.mainTextureScale = new Vector2(2f, 2f); }
            var nor = Tex(set, "normal");
            if (nor) { m.SetTexture("_BumpMap", nor); m.SetFloat("_BumpScale", 0.8f); m.EnableKeyword("_NORMALMAP"); }
            m.color = tint; m.SetFloat("_Glossiness", gloss); m.SetFloat("_Metallic", metallic);
        }
        if (model.StartsWith("PH"))
        {
            string set = model.ToLowerInvariant();
            var alb = AssetDatabase.LoadAssetAtPath<Texture2D>(
                "Assets/Resources/TexturesPH/" + set + "_albedo.jpg");
            var nor = AssetDatabase.LoadAssetAtPath<Texture2D>(
                "Assets/Resources/TexturesPH/" + set + "_normal.jpg");
            if (alb) m.mainTexture = alb;
            if (nor) { m.SetTexture("_BumpMap", nor);
                m.SetFloat("_BumpScale", model == "PHBarrel" ? 1.15f : 0.9f);
                m.EnableKeyword("_NORMALMAP"); }
            var mg = AssetDatabase.LoadAssetAtPath<Texture2D>(
                "Assets/Resources/TexturesPH/" + set + "_metalgloss.png");
            m.color = Color.white;
            if (mg != null)
            {
                m.SetTexture("_MetallicGlossMap", mg);
                m.EnableKeyword("_METALLICGLOSSMAP");
                m.SetFloat("_Metallic", 1f); m.SetFloat("_Glossiness", 1f);
                m.SetFloat("_GlossMapScale", model == "PHShrub" ? 0.55f : 0.9f);
            }
            else m.SetFloat("_Glossiness", 0.35f);
            if (model == "PHBarrel")
            {
                var detN = AssetDatabase.LoadAssetAtPath<Texture2D>(
                    "Assets/Resources/TexturesPH/metal_normal.jpg");
                if (detN != null)
                {
                    m.SetTexture("_DetailNormalMap", detN);
                    m.SetTextureScale("_DetailNormalMap", new Vector2(6f, 6f));
                    m.SetFloat("_DetailNormalMapScale", 0.4f);
                    m.EnableKeyword("_DETAIL_MULX2");
                }
            }
            if (model == "PHShrub") { m.SetFloat("_Mode", 1f); m.SetFloat("_Cutoff", 0.4f);
                m.EnableKeyword("_ALPHATEST_ON"); m.SetInt("_Cull", 0); }
        }
        // Blender car (blender_car.py): glossy paint (white base, re-tinted
        // per car at runtime), see-through glass so the interior seats show,
        // emissive lights, dark tires/interior. "CarGlass" is a unique
        // material name on purpose: generic "glass" is shared + opaque.
        else if (model == "Car")
        {
            if (p.Contains("glass"))
            {
                m.color = new Color(0.45f, 0.62f, 0.72f, 0.38f);
                m.SetFloat("_Glossiness", 0.95f); m.SetFloat("_Metallic", 0.4f);
                m.SetFloat("_Mode", 3f);
                m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                m.SetInt("_ZWrite", 0); m.EnableKeyword("_ALPHABLEND_ON");
                m.renderQueue = 3000;
            }
            else if (p.Contains("paint"))
            {
                m.color = Color.white; // runtime TintCar sets the car colour
                m.SetFloat("_Glossiness", 0.9f); m.SetFloat("_Metallic", 0.85f);
                var nor = Tex("metal", "normal");
                if (nor != null) { m.SetTexture("_BumpMap", nor);
                    m.SetFloat("_BumpScale", 0.4f); m.EnableKeyword("_NORMALMAP"); }
            }
            else if (p.Contains("headlight"))
            {
                m.color = new Color(1f, 0.95f, 0.78f); m.SetFloat("_Glossiness", 0.6f);
                m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", new Color(1f, 0.88f, 0.55f) * 1.8f);
            }
            else if (p.Contains("taillight"))
            {
                m.color = new Color(0.8f, 0.08f, 0.06f); m.SetFloat("_Glossiness", 0.5f);
                m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", new Color(0.9f, 0.08f, 0.05f) * 1.4f);
            }
            else if (p.Contains("indicator"))
            {
                m.color = new Color(1f, 0.55f, 0.08f); m.SetFloat("_Glossiness", 0.5f);
                m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", new Color(1f, 0.5f, 0.05f) * 1.2f);
            }
            else if (p.Contains("tire"))
            { m.color = new Color(0.09f, 0.09f, 0.10f); m.SetFloat("_Glossiness", 0.05f); }
            else if (p.Contains("chrome"))
            { m.color = new Color(0.85f, 0.87f, 0.90f); m.SetFloat("_Glossiness", 0.9f); m.SetFloat("_Metallic", 0.95f); }
            else if (p.Contains("grille"))
            { m.color = new Color(0.08f, 0.09f, 0.10f); m.SetFloat("_Glossiness", 0.5f); m.SetFloat("_Metallic", 0.7f); }
            else if (p.Contains("bumper"))
            { m.color = new Color(0.13f, 0.14f, 0.15f); m.SetFloat("_Glossiness", 0.5f); m.SetFloat("_Metallic", 0.25f); }
            else if (p.Contains("plate"))
            { m.color = new Color(0.9f, 0.9f, 0.86f); m.SetFloat("_Glossiness", 0.5f); }
            else if (p.Contains("seat"))
            { m.color = new Color(0.18f, 0.19f, 0.23f); m.SetFloat("_Glossiness", 0.04f); }
            else if (p.Contains("dashboard"))
            { m.color = new Color(0.10f, 0.10f, 0.12f); m.SetFloat("_Glossiness", 0.08f); }
            else if (p.Contains("interior"))
            { m.color = new Color(0.12f, 0.12f, 0.14f); m.SetFloat("_Glossiness", 0.05f); }
            else { m.color = new Color(0.18f, 0.19f, 0.21f); m.SetFloat("_Glossiness", 0.5f); m.SetFloat("_Metallic", 0.8f); }
        }
        else if (p.Contains("roof")) Pbr("roof", Color.white, 0.35f);
        else if (p.Contains("wall")) Pbr("plaster", new Color(0.84f, 0.76f, 0.66f), 0.25f);
        else if (p.Contains("brick") || p.Contains("chimney")) Pbr("brick", Color.white, 0.3f);
        else if ((p.Contains("glass") || p.Contains("window")) && !p.Contains("lampglass"))
        {
            m.color = new Color(0.07f, 0.14f, 0.22f);
            m.SetFloat("_Glossiness", 0.95f); m.SetFloat("_Metallic", 0.9f);
        }
        else if (p.Contains("foliagedark")) Pbr("grass", new Color(0.42f, 0.55f, 0.42f), 0.12f);
        else if (p.Contains("foliagelight")) Pbr("grass", new Color(0.60f, 0.70f, 0.50f), 0.12f);
        else if (p.Contains("foliage") || p.Contains("leaf") || p.Contains("pine"))
            Pbr("grass", new Color(0.52f, 0.64f, 0.48f), 0.12f);
        else if ((model == "Rifle" || model == "Pistol" || model == "Smg" || model == "Shotgun" ||
                  model == "Sniper" || model == "Mg" || model == "Knife") && p.Contains("wood"))
        { m.color = new Color(0.23f, 0.25f, 0.22f); m.SetFloat("_Glossiness", 0.5f); m.SetFloat("_Metallic", 0.3f); }
        else if (p.Contains("trunk") || p.Contains("bark") || p.Contains("wood") || p.Contains("door"))
            Pbr("wood", new Color(0.88f, 0.78f, 0.67f), 0.3f);
        else if ((model == "Rifle" || model == "Pistol" || model == "Smg" || model == "Shotgun" ||
                  model == "Sniper" || model == "Mg" || model == "Knife") &&
                 (p.Contains("metal") || p.Contains("polymer") || p.Contains("olive") || p.Contains("accent")))
        {
            // sharp weapon finish: plain dark metal/polymer, no rusty texture
            if (p.Contains("metallight")) { m.color = new Color(0.42f, 0.45f, 0.48f); m.SetFloat("_Metallic", 0.9f); m.SetFloat("_Glossiness", 0.72f); }
            else if (p.Contains("metal")) { m.color = new Color(0.16f, 0.17f, 0.19f); m.SetFloat("_Metallic", 0.88f); m.SetFloat("_Glossiness", 0.66f); }
            else if (p.Contains("olive") || p.Contains("accent")) { m.color = new Color(0.17f, 0.21f, 0.14f); m.SetFloat("_Metallic", 0.1f); m.SetFloat("_Glossiness", 0.42f); }
            else { m.color = new Color(0.07f, 0.075f, 0.085f); m.SetFloat("_Metallic", 0.25f); m.SetFloat("_Glossiness", 0.48f); }
        }
        else if (p.Contains("metal") || p.Contains("barrel") || p.Contains("steel"))
            Pbr("metal", new Color(0.82f, 0.85f, 0.88f), 0.8f, 0.85f);
        else if (p.Contains("polymer") || p.Contains("grip") || p.Contains("stock"))
        { m.color = new Color(0.14f, 0.15f, 0.18f); m.SetFloat("_Glossiness", 0.45f); m.SetFloat("_Metallic", 0.2f); }
        else if (p.Contains("olive"))
        { m.color = new Color(0.30f, 0.34f, 0.20f); m.SetFloat("_Glossiness", 0.45f); m.SetFloat("_Metallic", 0.15f); }
        else if (p.Contains("accent"))
        { m.color = new Color(0.32f, 0.36f, 0.24f); m.SetFloat("_Glossiness", 0.5f); }
        else if (p.Contains("trim"))
        { m.color = new Color(0.62f, 0.60f, 0.56f); m.SetFloat("_Glossiness", 0.4f); }
        else if (p.Contains("lampglass"))
        {
            m.color = new Color(1f, 0.85f, 0.55f); m.SetFloat("_Glossiness", 0.7f);
            m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", new Color(1f, 0.72f, 0.32f) * 1.8f);
        }
        else if (p.Contains("rust"))
            Pbr("metal", new Color(0.68f, 0.52f, 0.42f), 0.35f, 0.5f);
        else if (p.Contains("reddot"))
        {
            m.color = new Color(0.7f, 0.08f, 0.05f); m.SetFloat("_Glossiness", 0.6f);
            m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", new Color(1f, 0.1f, 0.05f) * 2.2f);
        }
        else if (p.Contains("shellred"))
        { m.color = new Color(0.76f, 0.24f, 0.20f); m.SetFloat("_Glossiness", 0.55f); }
        // detail-pass props (blender_props.py): strong reds, emissive cell/cap
        // glow, translucent water, coloured flower blooms.
        else if (p.Contains("medred"))
        { m.color = new Color(0.82f, 0.26f, 0.23f); m.SetFloat("_Glossiness", 0.5f); }
        else if (p.Contains("awningred"))
        { m.color = new Color(0.72f, 0.30f, 0.27f); m.SetFloat("_Glossiness", 0.85f); }
        else if (p.Contains("cellglow"))
        {
            m.color = new Color(0.15f, 0.45f, 0.95f); m.SetFloat("_Glossiness", 0.3f);
            m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", new Color(0.10f, 0.42f, 1f) * 2.2f);
        }
        else if (p.Contains("capglow"))
        {
            m.color = new Color(0.95f, 0.95f, 0.9f); m.SetFloat("_Glossiness", 0.4f);
            m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", Color.white * 1.6f);
        }
        else if (p.Contains("water"))
        {
            m.color = new Color(0.14f, 0.38f, 0.62f, 0.92f); m.SetFloat("_Glossiness", 0.9f);
            m.SetFloat("_Metallic", 0.1f);
            m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", new Color(0.05f, 0.18f, 0.35f) * 0.8f);
            m.SetFloat("_Mode", 3f);
            m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetInt("_ZWrite", 0); m.EnableKeyword("_ALPHABLEND_ON");
            m.renderQueue = 3000;
        }
        else if (p.StartsWith("bloom"))
        {
            var cols = new[] { new Color(0.88f, 0.38f, 0.40f), new Color(0.95f, 0.80f, 0.35f),
                new Color(0.84f, 0.42f, 0.78f) };
            int bi = p.Length > 5 && p[5] >= '0' && p[5] <= '2' ? p[5] - '0' : 0;
            m.color = cols[bi]; m.SetFloat("_Glossiness", 0.6f);
        }
        else if (p.Contains("edgebright"))
            Pbr("metal", new Color(0.95f, 0.97f, 1f), 0.9f, 0.95f);
        else if (p.Contains("wear"))
            Pbr("metal", new Color(0.85f, 0.87f, 0.9f), 0.75f, 0.9f); // edge wear
        else if (p.Contains("concrete") || p.Contains("stone")) Pbr("concrete", new Color(0.96f, 0.95f, 0.93f), 0.3f);
        else { m.color = new Color(0.8f, 0.8f, 0.8f); m.SetFloat("_Glossiness", 0.35f); }
        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    public static void Screenshot()
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var go = new GameObject("Game");
        var game = go.AddComponent<Game>();
        var start = typeof(Game).GetMethod("Start", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        start.Invoke(game, null);
        // place camera for a nice arena view
        var cam = Object.FindFirstObjectByType<Camera>();
        var player = GameObject.Find("Player");
        player.transform.position = new Vector3(-25, 0.2f, -10);
        player.transform.rotation = Quaternion.Euler(0, 68, 0);
        cam.transform.localRotation = Quaternion.Euler(4, 0, 0);
        var bot = GameObject.Find("Bot0");
        if (bot) { bot.transform.position = new Vector3(-9, 0, -3.5f); bot.transform.rotation = Quaternion.Euler(0, 248, 0); }
        var rt = new RenderTexture(1280, 720, 24);
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
        tex.Apply();
        string outPath = System.Environment.GetEnvironmentVariable("SHOT_OUT");
        if (string.IsNullOrEmpty(outPath)) outPath = "../shots/unity-arena.png";
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPath)));
        File.WriteAllBytes(outPath, tex.EncodeToPNG());
        Debug.Log("SHOT_OK " + outPath);
    }

    // Render the uGUI menu at several resolutions to verify layout/no clipping.
    public static void MenuShots()
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var go = new GameObject("Game");
        var game = go.AddComponent<Game>();
        var start = typeof(Game).GetMethod("Start", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        start.Invoke(game, null);
        var cam = Object.FindFirstObjectByType<Camera>();
        QualitySettings.shadows = ShadowQuality.Disable;
        var sun = GameObject.Find("Sun");
        if (sun) sun.GetComponent<Light>().shadows = LightShadows.None;
        var canvasGo = GameObject.Find("MenuCanvas");
        var canvas = canvasGo.GetComponent<Canvas>();
        var scaler = canvasGo.GetComponent<UnityEngine.UI.CanvasScaler>();
        canvas.renderMode = RenderMode.ScreenSpaceCamera;
        canvas.worldCamera = cam;
        canvas.planeDistance = 0.11f; // in front of viewmodel gun for shots
        string dir = System.Environment.GetEnvironmentVariable("SHOT_DIR");
        if (string.IsNullOrEmpty(dir)) dir = "../shots";
        Directory.CreateDirectory(Path.GetFullPath(dir));
        foreach (var res in new[] { new Vector2Int(1280, 720), new Vector2Int(1920, 1080), new Vector2Int(2560, 1080), new Vector2Int(1440, 900) })
        {
            // emulate CanvasScaler match=0.5 scale factor for this resolution
            float scale = Mathf.Exp(0.5f * Mathf.Log(res.x / 1920f) + 0.5f * Mathf.Log(res.y / 1080f));
            scaler.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ConstantPixelSize;
            scaler.scaleFactor = scale;
            var rt = new RenderTexture(res.x, res.y, 24);
            cam.targetTexture = rt;
            Canvas.ForceUpdateCanvases();
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(res.x, res.y, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, res.x, res.y), 0, 0);
            tex.Apply();
            string outPath = Path.Combine(dir, $"menu-{res.x}x{res.y}.png");
            File.WriteAllBytes(outPath, tex.EncodeToPNG());
            Debug.Log("MENUSHOT_OK " + outPath + " scale=" + scale);
            cam.targetTexture = null;
            Object.DestroyImmediate(rt); Object.DestroyImmediate(tex);
        }
    }


    static void RenderShot(Camera cam, string outPath, int w = 1600, int h = 900)
    {
        var rt = new RenderTexture(w, h, 24);
        cam.targetTexture = rt;
        Canvas.ForceUpdateCanvases();
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
        tex.Apply();
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPath)));
        File.WriteAllBytes(outPath, tex.EncodeToPNG());
        Debug.Log("SHOT_OK " + outPath);
        cam.targetTexture = null;
        Object.DestroyImmediate(rt); Object.DestroyImmediate(tex);
    }

    // Menu + both maps gameplay views (xvfb-run, shadows on).
    public static void FullShots()
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var go = new GameObject("Game");
        var game = go.AddComponent<Game>();
        var start = typeof(Game).GetMethod("Start", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        start.Invoke(game, null);
        var cam = Object.FindFirstObjectByType<Camera>();
        string dir = System.Environment.GetEnvironmentVariable("SHOT_DIR");
        if (string.IsNullOrEmpty(dir)) dir = "../shots";
        // menu over sandy village
        var canvasGo = GameObject.Find("MenuCanvas");
        var canvas = canvasGo.GetComponent<Canvas>();
        var scaler = canvasGo.GetComponent<UnityEngine.UI.CanvasScaler>();
        canvas.renderMode = RenderMode.ScreenSpaceCamera;
        canvas.worldCamera = cam; canvas.planeDistance = 0.11f;
        scaler.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ConstantPixelSize;
        scaler.scaleFactor = Mathf.Exp(0.5f * Mathf.Log(1600f / 1920f) + 0.5f * Mathf.Log(900f / 1080f));
        var player = GameObject.Find("Player");
        player.transform.position = new Vector3(-34, 13, -34);
        player.transform.rotation = Quaternion.Euler(0, 45, 0);
        cam.transform.localRotation = Quaternion.Euler(14, 0, 0);
        RenderShot(cam, Path.Combine(dir, "menu-full.png"));
        canvasGo.SetActive(false);
        // sandy gameplay: village street view with rifle + bots
        game.DebugStart(0, 0, 9, 0);
        player.transform.position = new Vector3(-2.5f, 0.2f, -30);
        player.transform.rotation = Quaternion.Euler(0, 8, 0);
        cam.transform.localRotation = Quaternion.Euler(2, 0, 0);
        for (int i = 3; i < 9; i++) { var bb = GameObject.Find("Bot" + i); if (bb) bb.SetActive(false); }
        PlaceBot(0, new Vector3(2.5f, 0, -17), 185);
        PlaceBot(1, new Vector3(-6, 0, -9), 140);
        PlaceBot(2, new Vector3(7, 0, -4), 220);
        RenderShot(cam, Path.Combine(dir, "sandy-gameplay.png"));
        // sandy elevated village/hills view
        player.transform.position = new Vector3(-30, 9, -30);
        player.transform.rotation = Quaternion.Euler(0, 45, 0);
        cam.transform.localRotation = Quaternion.Euler(13, 0, 0);
        RenderShot(cam, Path.Combine(dir, "sandy-village.png"));
        // neon rooftops gameplay
        game.DebugStart(1, 0, 9, 0);
        player.transform.position = new Vector3(-27, 22.6f, -27);
        player.transform.rotation = Quaternion.Euler(0, 45, 0);
        cam.transform.localRotation = Quaternion.Euler(-1, 0, 0);
        for (int i = 3; i < 9; i++) { var bb = GameObject.Find("Bot" + i); if (bb) bb.SetActive(false); }
        PlaceBot(0, new Vector3(-13.5f, 28.0f, -13.5f), 225);
        PlaceBot(1, new Vector3(0, 33.6f, -6), 200);
        PlaceBot(2, new Vector3(-27, 28.4f, 0), 160);
        RenderShot(cam, Path.Combine(dir, "neon-gameplay.png"));
        // neon wide view
        player.transform.position = new Vector3(-52, 44, -52);
        player.transform.rotation = Quaternion.Euler(0, 45, 0);
        cam.transform.localRotation = Quaternion.Euler(16, 0, 0);
        RenderShot(cam, Path.Combine(dir, "neon-wide.png"));
        Debug.Log("FULLSHOTS_OK");
    }
    static void PlaceBot(int i, Vector3 pos, float yawDeg)
    {
        var bot = GameObject.Find("Bot" + i);
        if (bot) { bot.transform.position = pos; bot.transform.rotation = Quaternion.Euler(0, yawDeg, 0); }
    }


    // ================= marathon verification =================
    static System.Reflection.FieldInfo F(Game g, string n) =>
        typeof(Game).GetField(n, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
    static void Call(Game g, string n, params object[] args) =>
        typeof(Game).GetMethod(n, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
            .Invoke(g, args);

    public static void MarathonShots()
    {
        Setup(); // refresh prefabs/materials from latest FBX
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var go = new GameObject("Game");
        var game = go.AddComponent<Game>();
        Call(game, "Start");
        var cam = Object.FindFirstObjectByType<Camera>();
        var player = GameObject.Find("Player");
        string dir = System.Environment.GetEnvironmentVariable("SHOT_DIR");
        if (string.IsNullOrEmpty(dir)) dir = "../shots/marathon";
        Directory.CreateDirectory(Path.GetFullPath(dir));
        // hub at 3 resolutions
        var canvasGo = GameObject.Find("MenuCanvas");
        var canvas = canvasGo.GetComponent<Canvas>();
        var scaler = canvasGo.GetComponent<UnityEngine.UI.CanvasScaler>();
        canvas.renderMode = RenderMode.ScreenSpaceCamera;
        canvas.worldCamera = cam; canvas.planeDistance = 0.11f;
        player.transform.position = new Vector3(-34, 13, -34);
        player.transform.rotation = Quaternion.Euler(0, 45, 0);
        cam.transform.localRotation = Quaternion.Euler(15, 0, 0);
        cam.fieldOfView = 62f;
        foreach (var res in new[] { new Vector2Int(1280, 720), new Vector2Int(1920, 1080), new Vector2Int(2560, 1080) })
        {
            scaler.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ConstantPixelSize;
            scaler.scaleFactor = Mathf.Exp(0.5f * Mathf.Log(res.x / 1920f) + 0.5f * Mathf.Log(res.y / 1080f));
            cam.aspect = (float)res.x / res.y;
            RenderShot(cam, Path.Combine(dir, $"hub-{res.x}x{res.y}.png"), res.x, res.y);
        }
        // settings panel open
        var settings = GameObject.Find("MenuCanvas").transform.Find("UI");
        foreach (var t in canvasGo.GetComponentsInChildren<Transform>(true))
            if (t.GetComponentInChildren<UnityEngine.UI.Text>() != null &&
                t.parent == canvasGo.transform && t.childCount > 8) t.gameObject.SetActive(true);
        scaler.scaleFactor = Mathf.Exp(0.5f * Mathf.Log(1600f / 1920f) + 0.5f * Mathf.Log(900f / 1080f));
        cam.aspect = 1600f / 900f;
        RenderShot(cam, Path.Combine(dir, "hub-settings.png"), 1600, 900);
        canvasGo.SetActive(false);
        // sandy gameplay hip + ADS
        game.DebugStart(0, 0, 9, 0);
        player.transform.position = new Vector3(-2.5f, 0.2f, -30);
        player.transform.rotation = Quaternion.Euler(0, 8, 0);
        cam.transform.localRotation = Quaternion.Euler(2, 0, 0);
        cam.fieldOfView = 74f; cam.aspect = 1600f / 900f;
        for (int i = 3; i < 9; i++) { var bb = GameObject.Find("Bot" + i); if (bb) bb.SetActive(false); }
        PlaceBot(0, new Vector3(2.5f, 0, -17), 185);
        PlaceBot(1, new Vector3(-6, 0, -9), 140);
        PlaceBot(2, new Vector3(7, 0, -4), 220);
        SetGunPose(game, 1, 0f);
        RenderShot(cam, Path.Combine(dir, "sandy-hip.png"));
        // ADS: bot dead ahead
        player.transform.position = new Vector3(0, 0.2f, -24);
        player.transform.rotation = Quaternion.Euler(0, 0, 0);
        cam.transform.localRotation = Quaternion.Euler(1, 0, 0);
        PlaceBot(0, new Vector3(0.4f, 0, -12), 180);
        SetGunPose(game, 1, 1f);
        cam.fieldOfView = 52f;
        RenderShot(cam, Path.Combine(dir, "sandy-ads-rifle.png"));
        // all 7 viewmodels at hip
        player.transform.position = new Vector3(-2.5f, 0.2f, -30);
        player.transform.rotation = Quaternion.Euler(0, 8, 0);
        cam.fieldOfView = 74f;
        string[] wnames = { "pistol", "rifle", "shotgun", "smg", "sniper", "mg", "knife" };
        for (int w = 0; w < 7; w++)
        {
            SetGunPose(game, w, 0f);
            RenderShot(cam, Path.Combine(dir, $"weapon-{w}-{wnames[w]}.png"), 1280, 720);
        }
        // bot close-up
        player.transform.position = new Vector3(0, 0.2f, -14.5f);
        player.transform.rotation = Quaternion.Euler(0, 0, 0);
        cam.transform.localRotation = Quaternion.Euler(4, 0, 0);
        PlaceBot(0, new Vector3(0, 0, -11), 180);
        SetGunPose(game, 1, 0f);
        RenderShot(cam, Path.Combine(dir, "bot-closeup.png"), 1280, 720);
        // grass close-up (Sasha: high-detail dense grass proof)
        player.transform.position = new Vector3(-9f, 0.35f, -25f);
        player.transform.rotation = Quaternion.Euler(0, -18, 0);
        cam.transform.localRotation = Quaternion.Euler(16, 0, 0);
        cam.fieldOfView = 62f;
        SetGunPose(game, 1, 0f);
        RenderShot(cam, Path.Combine(dir, "grass-closeup.png"), 1920, 1080);
        player.transform.position = new Vector3(-8f, 1.1f, -26f);
        player.transform.rotation = Quaternion.Euler(0, 10, 0);
        cam.transform.localRotation = Quaternion.Euler(9, 0, 0);
        RenderShot(cam, Path.Combine(dir, "sandy-close.png"), 1920, 1080);
        // hands close-up (rifle hip, camera low near hands)
        player.transform.position = new Vector3(-2.5f, 0.2f, -30);
        player.transform.rotation = Quaternion.Euler(0, 8, 0);
        cam.transform.localRotation = Quaternion.Euler(10, 0, 0);
        cam.fieldOfView = 46f;
        SetGunPose(game, 1, 0f);
        RenderShot(cam, Path.Combine(dir, "hands-closeup.png"), 1920, 1080);
        cam.fieldOfView = 74f;
        // neon gameplay + ADS
        game.DebugStart(1, 0, 9, 0);
        player.transform.position = new Vector3(-27, 22.6f, -27);
        player.transform.rotation = Quaternion.Euler(0, 45, 0);
        cam.transform.localRotation = Quaternion.Euler(-1, 0, 0);
        cam.fieldOfView = 74f;
        for (int i = 3; i < 9; i++) { var bb = GameObject.Find("Bot" + i); if (bb) bb.SetActive(false); }
        PlaceBot(0, new Vector3(-13.5f, 24.6f, -13.5f), 225);
        PlaceBot(1, new Vector3(0, 33.6f, -6), 200);
        PlaceBot(2, new Vector3(-27, 28.4f, 0), 160);
        SetGunPose(game, 1, 0f);
        RenderShot(cam, Path.Combine(dir, "neon-hip.png"));
        player.transform.position = new Vector3(-52, 44, -52);
        player.transform.rotation = Quaternion.Euler(0, 45, 0);
        cam.transform.localRotation = Quaternion.Euler(16, 0, 0);
        RenderShot(cam, Path.Combine(dir, "neon-wide.png"));
        // BR map
        game.DebugStart(2, 4, 19, 0);
        player.transform.position = new Vector3(-58, 26, -58);
        player.transform.rotation = Quaternion.Euler(0, 45, 0);
        cam.transform.localRotation = Quaternion.Euler(17, 0, 0);
        cam.fieldOfView = 66f;
        SetGunPose(game, 0, 0f);
        RenderShot(cam, Path.Combine(dir, "br-wide.png"));
        player.transform.position = new Vector3(2.5f, 1.6f, -36f);
        player.transform.rotation = Quaternion.Euler(0, -6, 0);
        cam.transform.localRotation = Quaternion.Euler(-2, 0, 0);
        cam.fieldOfView = 74f;
        RenderShot(cam, Path.Combine(dir, "br-gameplay.png"));
        // bomb city (CS-style enclosed map, quality reference)
        game.DebugStart(3, 5, 9, 0);
        player.transform.position = new Vector3(-30, 0.2f, -20);
        player.transform.rotation = Quaternion.Euler(0, 90, 0);
        cam.transform.localRotation = Quaternion.Euler(-2, 0, 0);
        cam.fieldOfView = 74f; cam.aspect = 1600f / 900f;
        SetGunPose(game, 1, 0f);
        RenderShot(cam, Path.Combine(dir, "bomb-street-a.png"), 1920, 1080);
        player.transform.position = new Vector3(8, 0.2f, -20);
        player.transform.rotation = Quaternion.Euler(0, 90, 0);
        cam.transform.localRotation = Quaternion.Euler(-6, 0, 0);
        RenderShot(cam, Path.Combine(dir, "bomb-site-a.png"), 1920, 1080);
        player.transform.position = new Vector3(-8, 0.2f, 0);
        player.transform.rotation = Quaternion.Euler(0, 90, 0);
        cam.transform.localRotation = Quaternion.Euler(-9, 0, 0);
        RenderShot(cam, Path.Combine(dir, "bomb-mid-sky.png"), 1920, 1080);
        player.transform.position = new Vector3(0, 34, -44);
        player.transform.rotation = Quaternion.Euler(0, 0, 0);
        cam.transform.localRotation = Quaternion.Euler(38, 0, 0);
        cam.fieldOfView = 62f;
        RenderShot(cam, Path.Combine(dir, "bomb-overview.png"), 1920, 1080);
        Debug.Log("MARATHON_SHOTS_OK");
    }
    public static void BombShots()
    {
        Setup();
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var go = new GameObject("Game"); var game = go.AddComponent<Game>();
        Call(game, "Start");
        var cam = Object.FindFirstObjectByType<Camera>();
        var player = GameObject.Find("Player");
        string dir = System.Environment.GetEnvironmentVariable("SHOT_DIR");
        if (string.IsNullOrEmpty(dir)) dir = "../shots/reset";
        Directory.CreateDirectory(Path.GetFullPath(dir));
        game.DebugStart(3, 5, 9, 0);
        cam.fieldOfView = 74f; cam.aspect = 16f / 9f;
        SetGunPose(game, 1, 0f);
        player.transform.position = new Vector3(-30, 0.2f, -20);
        player.transform.rotation = Quaternion.Euler(0, 90, 0);
        cam.transform.localRotation = Quaternion.Euler(3, 0, 0);
        RenderShot(cam, Path.Combine(dir, "bomb-street-a.png"), 1920, 1080);
        player.transform.position = new Vector3(8, 0.2f, -20);
        cam.transform.localRotation = Quaternion.Euler(-6, 0, 0);
        RenderShot(cam, Path.Combine(dir, "bomb-site-a.png"), 1920, 1080);
        player.transform.position = new Vector3(-8, 0.2f, 0);
        cam.transform.localRotation = Quaternion.Euler(-9, 0, 0);
        RenderShot(cam, Path.Combine(dir, "bomb-mid-sky.png"), 1920, 1080);
        Debug.Log("BOMB_SHOTS_OK");
    }
    // ================= lighting pass verification =================
    public static void LightingTests()
    {
        Setup();
        testPass = 0; testFail = 0;
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var go = new GameObject("Game");
        var game = go.AddComponent<Game>();
        Call(game, "Start");
        var cam = Object.FindFirstObjectByType<Camera>();
        Physics.SyncTransforms();

        // --- sandy day (map 0): soft sun, lifted ambient, room-hugging interiors ---
        game.DebugStart(0, 0, 3, 0);
        Physics.SyncTransforms();
        var sun = GameObject.Find("Sun")?.GetComponent<Light>();
        Check(sun != null && sun.type == LightType.Directional, "light-sun-directional");
        Check(sun != null && sun.shadows == LightShadows.Soft, "light-sun-soft-shadows");
        Check(sun != null && Mathf.Abs(sun.shadowStrength - 0.55f) < 0.01f, "light-sun-shadow-strength",
            sun ? sun.shadowStrength.ToString("F2") : "null");
        Check(sun != null && sun.intensity > 1.1f && sun.intensity < 1.4f, "light-sun-day-intensity",
            sun ? sun.intensity.ToString("F2") : "null");
        var fill = GameObject.Find("Fill")?.GetComponent<Light>();
        Check(fill != null && fill.shadows == LightShadows.None && fill.intensity > 0.3f, "light-fill-day",
            fill ? fill.intensity.ToString("F2") : "null");
        Check(Mathf.Abs(RenderSettings.ambientIntensity - 0.70f) < 0.01f, "light-ambient-day",
            RenderSettings.ambientIntensity.ToString("F2"));
        Check(RenderSettings.ambientMode == UnityEngine.Rendering.AmbientMode.Skybox, "light-ambient-skybox");
        Check(RenderSettings.fog, "light-fog-on");
        // fix pass: sky shader has a per-time-of-day cloud tint (no more
        // bright-white streaky clouds) — day clouds stay white
        var skyDay = RenderSettings.skybox;
        Check(skyDay != null && skyDay.HasProperty("_CloudTint") &&
              skyDay.GetColor("_CloudTint").r > 0.9f, "light-sky-cloudtint-day",
            skyDay ? skyDay.GetColor("_CloudTint").ToString() : "null");
        var interiors = new System.Collections.Generic.List<Light>();
        foreach (var l in Object.FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (l.gameObject.name == "InteriorLight") interiors.Add(l);
        Check(interiors.Count == 8, "light-interior-count-sandy", interiors.Count.ToString());
        int leakFree = 0; float maxRange = 0f;
        foreach (var l in interiors) { if (l.range <= 8.5f) leakFree++; maxRange = Mathf.Max(maxRange, l.range); }
        Check(leakFree == interiors.Count, "light-interior-no-leak", $"maxRange={maxRange:F1}");
        var probe = Object.FindFirstObjectByType<ReflectionProbe>();
        Check(probe != null && probe.mode == UnityEngine.Rendering.ReflectionProbeMode.Realtime, "light-probe-realtime");
        Check(probe != null && probe.resolution >= 256, "light-probe-res",
            probe ? probe.resolution.ToString() : "null");
        int allLights = Object.FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
        Check(allLights <= 24, "light-budget-sandy", allLights.ToString());
        var post = cam.GetComponent<PostFx>();
        Check(post != null && post.bloom > 0.4f && post.threshold < 1.0f, "light-bloom-on",
            post ? $"bloom={post.bloom:F2} thr={post.threshold:F2}" : "no PostFx");

        // --- neon night (map 1): dim moon, darker ambient, neon stays the accent ---
        game.DebugStart(1, 0, 3, 0);
        Physics.SyncTransforms();
        Check(sun != null && sun.intensity > 0.3f && sun.intensity < 0.6f, "light-moon-night-intensity",
            sun.intensity.ToString("F2"));
        Check(Mathf.Abs(RenderSettings.ambientIntensity - 0.50f) < 0.01f, "light-ambient-night",
            RenderSettings.ambientIntensity.ToString("F2"));
        // dusk clouds are dark mauve, never bright white streaks
        var skyDusk = RenderSettings.skybox;
        Check(skyDusk != null && skyDusk.HasProperty("_CloudTint") &&
              skyDusk.GetColor("_CloudTint").r < 0.6f && skyDusk.GetColor("_CloudTint").b > 0.45f,
            "light-sky-cloudtint-dusk",
            skyDusk ? skyDusk.GetColor("_CloudTint").ToString() : "null");
        Check(RenderSettings.reflectionIntensity > 1.2f, "light-reflection-night",
            RenderSettings.reflectionIntensity.ToString("F2"));
        Check(fill != null && fill.intensity < 0.2f, "light-fill-night-dim",
            fill ? fill.intensity.ToString("F2") : "null");
        var neons = new System.Collections.Generic.List<Light>();
        foreach (var l in Object.FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (l.gameObject.name == "NeonLight") neons.Add(l);
        Check(neons.Count == 4, "light-neon-count", neons.Count.ToString());
        int neonOk = 0;
        foreach (var l in neons) if (Mathf.Abs(l.intensity - 10f) < 0.01f && Mathf.Abs(l.range - 30f) < 0.01f) neonOk++;
        Check(neonOk == 4, "light-neon-accent", $"{neonOk}/4");
        var probeN = Object.FindFirstObjectByType<ReflectionProbe>();
        Check(probeN != null && probeN.intensity > 1.2f, "light-probe-neon",
            probeN ? probeN.intensity.ToString("F2") : "null");
        int allLightsN = Object.FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
        Check(allLightsN <= 24, "light-budget-neon", allLightsN.ToString());

        // --- bomb day (map 3): day sun returns, 10 enterable-house interiors ---
        game.DebugStart(3, 5, 3, 0);
        Physics.SyncTransforms();
        Check(sun != null && sun.intensity > 1.1f && sun.intensity < 1.4f, "light-sun-bomb-day",
            sun.intensity.ToString("F2"));
        Check(Mathf.Abs(RenderSettings.ambientIntensity - 0.70f) < 0.01f, "light-ambient-bomb-day",
            RenderSettings.ambientIntensity.ToString("F2"));
        int interiorsB = 0;
        foreach (var l in Object.FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (l.gameObject.name == "InteriorLight") interiorsB++;
        Check(interiorsB == 10, "light-interior-count-bomb", interiorsB.ToString());
        int allLightsB = Object.FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
        Check(allLightsB <= 24, "light-budget-bomb", allLightsB.ToString());

        Debug.Log($"LIGHT_TEST_RESULT pass={testPass} fail={testFail}");
        if (testFail > 0) EditorApplication.Exit(3);
    }
    public static void LightingShots()
    {
        Setup();
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var go = new GameObject("Game"); var game = go.AddComponent<Game>();
        Call(game, "Start");
        var cam = Object.FindFirstObjectByType<Camera>();
        var player = GameObject.Find("Player");
        string dir = System.Environment.GetEnvironmentVariable("SHOT_DIR");
        if (string.IsNullOrEmpty(dir)) dir = "../shots/lighting";
        Directory.CreateDirectory(Path.GetFullPath(dir));
        cam.fieldOfView = 74f; cam.aspect = 16f / 9f;
        var canvasGo = GameObject.Find("MenuCanvas");
        if (canvasGo) canvasGo.SetActive(false);
        // bomb street — same spot as BombShots
        game.DebugStart(3, 5, 9, 0);
        SetGunPose(game, 1, 0f);
        player.transform.position = new Vector3(-30, 0.2f, -20);
        player.transform.rotation = Quaternion.Euler(0, 90, 0);
        cam.transform.localRotation = Quaternion.Euler(3, 0, 0);
        RenderShot(cam, Path.Combine(dir, "lighting-bomb-street.png"), 1920, 1080);
        // bomb interior: inside the enterable house at (-24,-10), lamp overhead
        player.transform.position = new Vector3(-24, 1.6f, -10);
        player.transform.rotation = Quaternion.Euler(0, 90, 0);
        cam.transform.localRotation = Quaternion.Euler(0, 0, 0);
        RenderShot(cam, Path.Combine(dir, "lighting-bomb-interior.png"), 1920, 1080);
        // sandy village fountain — dedicated close view of the fountain
        game.DebugStart(0, 0, 9, 0);
        SetGunPose(game, 1, 0f);
        player.transform.position = new Vector3(11, 0.2f, -8);
        player.transform.rotation = Quaternion.Euler(0, 0, 0);
        cam.transform.localRotation = Quaternion.Euler(2, 0, 0);
        RenderShot(cam, Path.Combine(dir, "lighting-sandy-fountain.png"), 1920, 1080);
        // sandy village — same elevated spot as FullShots
        player.transform.position = new Vector3(-30, 9, -30);
        player.transform.rotation = Quaternion.Euler(0, 45, 0);
        cam.transform.localRotation = Quaternion.Euler(13, 0, 0);
        RenderShot(cam, Path.Combine(dir, "lighting-sandy-village.png"), 1920, 1080);
        // neon roofs gameplay + wide — same spots as FullShots
        game.DebugStart(1, 0, 9, 0);
        SetGunPose(game, 1, 0f);
        player.transform.position = new Vector3(-27, 22.6f, -27);
        player.transform.rotation = Quaternion.Euler(0, 45, 0);
        cam.transform.localRotation = Quaternion.Euler(-1, 0, 0);
        RenderShot(cam, Path.Combine(dir, "lighting-neon-roofs.png"), 1920, 1080);
        player.transform.position = new Vector3(-52, 44, -52);
        player.transform.rotation = Quaternion.Euler(0, 45, 0);
        cam.transform.localRotation = Quaternion.Euler(16, 0, 0);
        RenderShot(cam, Path.Combine(dir, "lighting-neon-wide.png"), 1920, 1080);
        Debug.Log("LIGHTING_SHOTS_OK");
    }
    // Blender car: prefab + material + in-map checks (no rendering needed).
    public static void CarTests()
    {
        Setup();
        testPass = 0; testFail = 0;
        var prefab = Resources.Load<GameObject>("Prefabs/Car");
        Check(prefab != null, "car-prefab-exists", prefab != null ? "Prefabs/Car" : "null");
        if (prefab == null) { Debug.Log($"CAR_TEST_RESULT pass={testPass} fail={testFail}"); EditorApplication.Exit(3); return; }
        var go = Object.Instantiate(prefab);
        var rends = go.GetComponentsInChildren<Renderer>();
        int tires = 0, heads = 0, tails = 0, mirrors = 0, seats = 0, grilles = 0, bumpers = 0;
        float glassAlpha = 1f; bool glassFound = false, paintFound = false;
        foreach (var tr in go.GetComponentsInChildren<Transform>(true))
        {
            if (tr.name.StartsWith("Tire")) tires++;
            if (tr.name.StartsWith("Headlight") && !tr.name.Contains("Projector") && !tr.name.Contains("Housing")) heads++;
            if (tr.name.StartsWith("Taillight") && !tr.name.Contains("Housing")) tails++;
            if (tr.name.StartsWith("Mirror") && !tr.name.Contains("Glass") && !tr.name.Contains("Indicator") && !tr.name.Contains("Stalk")) mirrors++;
            if (tr.name.StartsWith("Seat")) seats++;
            if (tr.name.StartsWith("Grille") && !tr.name.Contains("Slat") && !tr.name.Contains("Logo")) grilles++;
            if (tr.name.StartsWith("Bumper")) bumpers++;
        }
        foreach (var r in rends)
        {
            var sm = r.sharedMaterial;
            if (sm == null) continue;
            if (sm.name.ToLowerInvariant().Contains("carglass")) { glassFound = true; glassAlpha = sm.color.a; }
            if (sm.name.ToLowerInvariant().Contains("paint")) paintFound = true;
        }
        Check(tires == 4, "car-wheels-4", tires.ToString());
        Check(heads >= 2, "car-headlights", heads.ToString());
        Check(tails >= 2, "car-taillights", tails.ToString());
        Check(mirrors >= 2, "car-mirrors", mirrors.ToString());
        Check(seats >= 6, "car-seats", seats.ToString());
        Check(grilles >= 1, "car-grille", grilles.ToString());
        Check(bumpers >= 2, "car-bumpers", bumpers.ToString());
        Check(glassFound && glassAlpha < 0.5f, "car-glass-see-through",
            $"found={glassFound} alpha={glassAlpha:F2}");
        Check(paintFound, "car-paint-material");
        var b = new Bounds();
        bool first = true;
        foreach (var r in rends)
        {
            if (first) { b = r.bounds; first = false; }
            else b.Encapsulate(r.bounds);
        }
        Check(b.size.z > 4.2f && b.size.z < 4.9f && b.size.y > 1.3f && b.size.y < 1.7f,
            "car-dims", $"size={b.size}");
        // runtime tint: paint material clones per car and takes the colour
        var paintRend = System.Array.Find(rends, r =>
            r.sharedMaterial != null && r.sharedMaterial.name.ToLowerInvariant().Contains("paint"));
        if (paintRend != null)
        {
            var m = paintRend.material; m.color = new Color(0.2f, 0.5f, 0.85f);
            Check(Mathf.Abs(m.color.b - 0.85f) < 0.01f, "car-paint-tint", m.color.ToString());
        }
        else Check(false, "car-paint-tint", "no paint renderer");
        // bomb map actually spawns the prefab cars (4 parked, tinted)
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var g2 = new GameObject("Game"); var game = g2.AddComponent<Game>();
        Call(game, "Start");
        game.DebugStart(3, 5, 9, 0);
        var mapCars = GameObject.FindObjectsByType<Transform>(FindObjectsSortMode.None);
        int spawned = 0;
        foreach (var tr in mapCars) if (tr.name == "Car" && tr.parent != null && tr.parent.name != "Car") spawned++;
        Check(spawned >= 4, "car-bomb-spawned", spawned.ToString());
        Debug.Log($"CAR_TEST_RESULT pass={testPass} fail={testFail}");
        if (testFail > 0) EditorApplication.Exit(3);
    }
    // Blender car close-ups on the bomb map -> shots/polish/
    public static void CarShot()
    {
        Setup();
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var go = new GameObject("Game"); var game = go.AddComponent<Game>();
        Call(game, "Start");
        var cam = Object.FindFirstObjectByType<Camera>();
        var player = GameObject.Find("Player");
        string dir = System.Environment.GetEnvironmentVariable("SHOT_DIR");
        if (string.IsNullOrEmpty(dir)) dir = "../shots/polish";
        Directory.CreateDirectory(Path.GetFullPath(dir));
        game.DebugStart(3, 5, 9, 0);
        for (int i = 0; i < 9; i++) { var bb = GameObject.Find("Bot" + i); if (bb) bb.SetActive(false); }
        var gunRoot = (Transform)F(game, "gunRoot").GetValue(game);
        gunRoot.gameObject.SetActive(false);
        cam.aspect = 16f / 9f;
        // red car parked at (-20,-22.8), ry 90 -> front (+Z local) faces +X (east)
        Vector3 carPos = new Vector3(-20f, 0.8f, -22.8f);
        // NOTE: the camera sits 1.62m above the player origin, and a NEGATIVE
        // Euler X pitch looks UP in Unity, so the old LookAt aimed above the
        // car (roof cut off at the frame bottom, interior shot missed the car
        // entirely). Aim the camera itself with LookRotation instead.
        void LookAt(Vector3 eye, Vector3 target, float fov)
        {
            player.transform.position = eye - new Vector3(0, 1.62f, 0);
            player.transform.rotation = Quaternion.identity;
            cam.transform.position = eye;
            cam.transform.rotation = Quaternion.LookRotation(target - eye, Vector3.up);
            cam.fieldOfView = fov;
        }
        // front three-quarter close-up: the red car's front is barricaded by
        // the cover crate at (-18,-23), so shoot the yellow car (-2,-3.2) —
        // same Blender model, different tint. Eye on the street east of it.
        LookAt(new Vector3(5.0f, 2.0f, -1.0f), new Vector3(-2f, 0.8f, -3.2f), 50f);
        RenderShot(cam, Path.Combine(dir, "car-closeup.png"), 1920, 1080);
        // side window close-up from the north side of the street: seats visible through the glass
        LookAt(new Vector3(-20.6f, 1.7f, -19.4f), new Vector3(-20f, 1.0f, -22.8f), 46f);
        RenderShot(cam, Path.Combine(dir, "car-interior.png"), 1920, 1080);
        // rear three-quarter (taillights / bumper / exhaust), from NW
        LookAt(new Vector3(-25.8f, 2.0f, -19.6f), carPos, 55f);
        RenderShot(cam, Path.Combine(dir, "car-rear.png"), 1920, 1080);
        Debug.Log("CAR_SHOTS_OK");
    }
    public static void PushShots()
    {
        Setup();
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var go = new GameObject("Game"); var game = go.AddComponent<Game>();
        Call(game, "Start");
        var cam = Object.FindFirstObjectByType<Camera>();
        var player = GameObject.Find("Player");
        string dir = System.Environment.GetEnvironmentVariable("SHOT_DIR");
        if (string.IsNullOrEmpty(dir)) dir = "../shots/push/after";
        Directory.CreateDirectory(Path.GetFullPath(dir));
        cam.aspect = 16f / 9f;
        // village tree close-up
        game.DebugStart(0, 0, 9, 0);
        SetGunPose(game, 1, 0f);
        player.transform.position = new Vector3(-4.5f, 0.2f, -22.5f);
        player.transform.rotation = Quaternion.Euler(0, -30, 0);
        cam.transform.localRotation = Quaternion.Euler(-10, 0, 0);
        cam.fieldOfView = 58f;
        RenderShot(cam, Path.Combine(dir, "tree-closeup.png"), 1920, 1080);
        // grass close-up (same spot as marathon)
        player.transform.position = new Vector3(-9f, 0.35f, -25f);
        player.transform.rotation = Quaternion.Euler(0, -18, 0);
        cam.transform.localRotation = Quaternion.Euler(16, 0, 0);
        cam.fieldOfView = 62f;
        RenderShot(cam, Path.Combine(dir, "grass-closeup.png"), 1920, 1080);
        // hands close-up
        player.transform.position = new Vector3(-2.5f, 0.2f, -30);
        player.transform.rotation = Quaternion.Euler(0, 8, 0);
        cam.transform.localRotation = Quaternion.Euler(6, 0, 0);
        cam.fieldOfView = 40f;
        RenderShot(cam, Path.Combine(dir, "hands-closeup.png"), 1920, 1080);
        cam.fieldOfView = 74f;
        RenderShot(cam, Path.Combine(dir, "sandy-hip.png"), 1920, 1080);
        // bomb street/site/stairs
        game.DebugStart(3, 5, 9, 0);
        SetGunPose(game, 1, 0f);
        player.transform.position = new Vector3(-30, 0.2f, -20);
        player.transform.rotation = Quaternion.Euler(0, 90, 0);
        cam.transform.localRotation = Quaternion.Euler(3, 0, 0);
        RenderShot(cam, Path.Combine(dir, "bomb-street-a.png"), 1920, 1080);
        player.transform.position = new Vector3(8, 0.2f, -20);
        cam.transform.localRotation = Quaternion.Euler(-6, 0, 0);
        RenderShot(cam, Path.Combine(dir, "bomb-site-a.png"), 1920, 1080);
        player.transform.position = new Vector3(-24f, 0.2f, -18.6f);
        player.transform.rotation = Quaternion.Euler(0, 0, 0);
        cam.transform.localRotation = Quaternion.Euler(10, 0, 0);
        cam.fieldOfView = 58f;
        RenderShot(cam, Path.Combine(dir, "stairs-closeup.png"), 1920, 1080);
        Debug.Log("PUSH_SHOTS_OK");
    }

    // Sasha add-list verification shots -> shots/push/after
    public static void AddListShots()
    {
        Setup();
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var go = new GameObject("Game"); var game = go.AddComponent<Game>();
        Call(game, "Start");
        var cam = Object.FindFirstObjectByType<Camera>();
        var player = GameObject.Find("Player");
        string dir = System.Environment.GetEnvironmentVariable("SHOT_DIR");
        if (string.IsNullOrEmpty(dir)) dir = "../shots/push/after";
        Directory.CreateDirectory(Path.GetFullPath(dir));
        cam.aspect = 16f / 9f;
        // keybinds + settings panels (uGUI over menu)
        var canvasGo = GameObject.Find("MenuCanvas");
        var canvas = canvasGo.GetComponent<Canvas>();
        var scaler = canvasGo.GetComponent<UnityEngine.UI.CanvasScaler>();
        canvas.renderMode = RenderMode.ScreenSpaceCamera;
        canvas.worldCamera = cam; canvas.planeDistance = 0.11f;
        scaler.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ConstantPixelSize;
        scaler.scaleFactor = Mathf.Exp(0.5f * Mathf.Log(1920f / 1920f) +
                                       0.5f * Mathf.Log(1080f / 1080f));
        player.transform.position = new Vector3(-34, 13, -34);
        player.transform.rotation = Quaternion.Euler(0, 45, 0);
        cam.transform.localRotation = Quaternion.Euler(15, 0, 0);
        cam.fieldOfView = 62f;
        GameObject FindInactive(string n)
        {
            foreach (var tr in Object.FindObjectsByType<Transform>(
                         FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (tr.name == n) return tr.gameObject;
            return null;
        }
        var settings = FindInactive("SettingsPanel");
        if (settings) settings.SetActive(true);
        RenderShot(cam, Path.Combine(dir, "hub-settings.png"), 1920, 1080);
        var keybinds = FindInactive("KeybindPanel");
        if (keybinds) keybinds.SetActive(true);
        RenderShot(cam, Path.Combine(dir, "keybinds-panel.png"), 1920, 1080);
        if (keybinds) keybinds.SetActive(false);
        if (settings) settings.SetActive(false);
        canvasGo.SetActive(false);
        // bomb map: optic ADS + hip, house doors/interior, HUD, barrel
        game.DebugStart(3, 5, 9, 0);
        player.transform.position = new Vector3(-30, 0.2f, -20);
        player.transform.rotation = Quaternion.Euler(0, 90, 0);
        cam.transform.localRotation = Quaternion.Euler(2, 0, 0);
        cam.fieldOfView = 74f;
        SetGunPose(game, 1, 0f);
        RenderShot(cam, Path.Combine(dir, "optic-hip.png"), 1920, 1080);
        PlaceBot(0, new Vector3(-16, 0, -20), 270);
        SetGunPose(game, 1, 1f);
        cam.fieldOfView = 52f;
        RenderShot(cam, Path.Combine(dir, "optic-ads.png"), 1920, 1080);
        cam.fieldOfView = 74f;
        SetGunPose(game, 1, 0f);
        // HUD inventory bar (uGUI canvas in front of camera)
        var hudGo = GameObject.Find("HudCanvas");
        if (hudGo)
        {
            hudGo.SetActive(true);
            var hudCanvas = hudGo.GetComponent<Canvas>();
            var hudScaler = hudGo.GetComponent<UnityEngine.UI.CanvasScaler>();
            hudCanvas.renderMode = RenderMode.ScreenSpaceCamera;
            hudCanvas.worldCamera = cam; hudCanvas.planeDistance = 0.11f;
            hudScaler.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ConstantPixelSize;
            hudScaler.scaleFactor = 1f;
            Call(game, "RefreshInventoryHud");
            RenderShot(cam, Path.Combine(dir, "hud-inventory.png"), 1920, 1080);
            hudGo.SetActive(false);
        }
        // enterable building (-24,-10): doors from A street, then interior
        player.transform.position = new Vector3(-24, 0.2f, -19.5f);
        player.transform.rotation = Quaternion.Euler(0, 0, 0);
        cam.transform.localRotation = Quaternion.Euler(4, 0, 0);
        cam.fieldOfView = 68f;
        RenderShot(cam, Path.Combine(dir, "house-doors.png"), 1920, 1080);
        player.transform.position = new Vector3(-25.5f, 0.2f, -13.6f);
        player.transform.rotation = Quaternion.Euler(0, 18, 0);
        cam.transform.localRotation = Quaternion.Euler(-2, 0, 0);
        cam.fieldOfView = 74f;
        RenderShot(cam, Path.Combine(dir, "house-interior.png"), 1920, 1080);
        // barrel close-up at site A (28.4,-23.6)
        player.transform.position = new Vector3(25.9f, 0.2f, -21.4f);
        player.transform.rotation = Quaternion.Euler(0, 130, 0);
        cam.transform.localRotation = Quaternion.Euler(10, 0, 0);
        cam.fieldOfView = 46f;
        var gunRoot = (Transform)F(game, "gunRoot").GetValue(game);
        gunRoot.gameObject.SetActive(false);
        RenderShot(cam, Path.Combine(dir, "barrel-closeup.png"), 1920, 1080);
        gunRoot.gameObject.SetActive(true);
        // sandy: grass/tree refresh + house interior
        game.DebugStart(0, 0, 9, 0);
        SetGunPose(game, 1, 0f);
        if (hudGo) hudGo.SetActive(false);
        player.transform.position = new Vector3(-9f, 0.35f, -25f);
        player.transform.rotation = Quaternion.Euler(0, -18, 0);
        cam.transform.localRotation = Quaternion.Euler(16, 0, 0);
        cam.fieldOfView = 62f;
        RenderShot(cam, Path.Combine(dir, "grass-closeup.png"), 1920, 1080);
        player.transform.position = new Vector3(-4.5f, 0.2f, -22.5f);
        player.transform.rotation = Quaternion.Euler(0, -30, 0);
        cam.transform.localRotation = Quaternion.Euler(-10, 0, 0);
        cam.fieldOfView = 58f;
        RenderShot(cam, Path.Combine(dir, "tree-closeup.png"), 1920, 1080);
        if (hudGo) hudGo.SetActive(true);
        player.transform.position = new Vector3(-16, 0.2f, -18.4f);
        player.transform.rotation = Quaternion.Euler(0, 16, 0);
        cam.transform.localRotation = Quaternion.Euler(-2, 0, 0);
        cam.fieldOfView = 74f;
        RenderShot(cam, Path.Combine(dir, "house-interior-sandy.png"), 1920, 1080);
        Debug.Log("ADDLIST_SHOTS_OK");
    }
    static void SetGunPose(Game game, int weapon, float ads)
    {
        F(game, "weapon").SetValue(game, weapon);
        F(game, "adsAmt").SetValue(game, ads);
        Call(game, "UpdateGunVisibility");
        var gunRoot = (Transform)F(game, "gunRoot").GetValue(game);
        var sightY = (float[])F(game, "sightY").GetValue(game);
        gunRoot.gameObject.SetActive(true);
        gunRoot.localRotation = Quaternion.identity;
        gunRoot.localPosition = ads > 0.5f
            ? new Vector3(0f, -sightY[weapon] * 0.58f, 0.64f)
            : new Vector3(0.20f, -0.20f, 0.62f);
    }

    static int testPass, testFail;
    static void Check(bool ok, string name, string detail = "")
    {
        if (ok) { testPass++; Debug.Log("TEST_PASS " + name + " " + detail); }
        else { testFail++; Debug.LogError("TEST_FAIL " + name + " " + detail); }
    }
    static void CastCheck(string name, Vector3 from, Vector3 dir, float dist)
    {
        bool hit = Physics.CapsuleCast(from + Vector3.up * 0.55f, from + Vector3.up * 1.25f,
            0.4f, dir.normalized, out RaycastHit h, dist);
        Check(hit, "collide-" + name,
            hit ? $"hit {h.collider.name} at {h.distance:F2}m" : "NO HIT (would clip through)");
    }
    public static void MarathonTests()
    {
        Setup();
        testPass = 0; testFail = 0;
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var go = new GameObject("Game");
        var game = go.AddComponent<Game>();
        Call(game, "Start");
        var cam = Object.FindFirstObjectByType<Camera>();
        var player = GameObject.Find("Player");
        Physics.SyncTransforms();

        // ---- sandy collisions ----
        game.DebugStart(0, 0, 3, 0);
        Physics.SyncTransforms();
        CastCheck("house", new Vector3(-13, 0, -5), Vector3.back, 12);
        CastCheck("house-side", new Vector3(-5, 0, -13), Vector3.left, 12);
        CastCheck("crate", new Vector3(-7, 0, -9), Vector3.back, 8);
        CastCheck("barrel", new Vector3(-5.5f, 0, -9), Vector3.back, 8);
        CastCheck("lamp", new Vector3(-5.2f, 0, -9), Vector3.back, 8);
        CastCheck("fountain", new Vector3(11, 0, 5), Vector3.forward, 8);
        CastCheck("bench", new Vector3(-8, 0, -7), Vector3.back, 7);
        CastCheck("stall", new Vector3(-11, 0, -7), Vector3.back, 7);
        CastCheck("fence", new Vector3(-20, 0, -33), Vector3.back, 8);
        CastCheck("arch-post", new Vector3(-4.6f, 0, -25), Vector3.back, 8);
        var treeCol = GameObject.Find("TreeCol");
        if (treeCol) CastCheck("tree", treeCol.transform.position + new Vector3(4, -1.4f, 0), Vector3.left, 7);
        else Check(false, "collide-tree", "no TreeCol found");
        // bot resolve: point inside house must be pushed out of footprint
        var resolve = typeof(Game).GetMethod("ResolveObstacles",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        var inside = new Vector3(-13, 0, -19.6f); // inside the house wall segment
        var resolved = (Vector3)resolve.Invoke(game, new object[] { inside, 0.44f });
        Check(Vector3.Distance(resolved, inside) > 0.3f, "bot-resolve-house",
            $"inside {inside} -> {resolved}");
        var lampInside = new Vector3(-5.2f, 0, -14);
        var lampResolved = (Vector3)resolve.Invoke(game, new object[] { lampInside, 0.44f });
        Check(Vector3.Distance(lampResolved, lampInside) > 0.5f, "bot-resolve-lamp",
            $"-> {lampResolved}");

        // ---- aim: centre ray + ADS sight alignment for all weapons ----
        player.transform.position = new Vector3(0, 0.2f, -24);
        player.transform.rotation = Quaternion.identity;
        cam.transform.localRotation = Quaternion.identity;
        PlaceBot(0, new Vector3(0, 0, -12), 180);
        Physics.SyncTransforms();
        bool centreHit = Physics.Raycast(cam.transform.position, cam.transform.forward,
            out RaycastHit ch, 60f);
        Check(centreHit && ch.transform.root.name == "Bot0", "aim-centre-ray",
            centreHit ? $"hit {ch.transform.root.name} at {ch.distance:F1}m" : "no hit");
        cam.aspect = 1600f / 900f;
        var rt = new RenderTexture(1600, 900, 24);
        cam.targetTexture = rt;
        var gunRoot = (Transform)F(game, "gunRoot").GetValue(game);
        var sightY = (float[])F(game, "sightY").GetValue(game);
        for (int w = 0; w < 7; w++)
        {
            SetGunPose(game, w, 1f);
            Physics.SyncTransforms();
            Vector3 sightWorld = gunRoot.TransformPoint(new Vector3(0, sightY[w], 0.25f));
            Vector3 sp = cam.WorldToScreenPoint(sightWorld);
            float dx = Mathf.Abs(sp.x - 800f), dy = Mathf.Abs(sp.y - 450f);
            Check(dx < 6f && dy < 6f, $"ads-centred-weapon{w}", $"offset px dx={dx:F1} dy={dy:F1}");
        }
        cam.targetTexture = null;

        // ---- neon collisions ----
        game.DebugStart(1, 0, 3, 0);
        Physics.SyncTransforms();
        CastCheck("neon-parapet", new Vector3(-27, 22.36f, -27), Vector3.left, 14);
        CastCheck("neon-parapet2", new Vector3(5, 33.36f, 0), Vector3.forward, 14);
        CastCheck("neon-tower-wall", new Vector3(-13.5f, 15f, -27), Vector3.left, 10);
        var antCol = GameObject.Find("AntennaCol");
        if (antCol) CastCheck("neon-antenna",
            antCol.transform.position + new Vector3(4, -1.4f, 0), Vector3.left, 7);
        else Check(false, "collide-neon-antenna", "no AntennaCol");
        // bridge rail: cast sideways across a bridge midpoint
        var nodes = (System.Collections.Generic.List<Vector3>)F(game, "nodes").GetValue(game);
        var bridgeMid = nodes[9]; // first bridge midpoint node
        CastCheck("neon-bridge-rail", bridgeMid + new Vector3(0, 0, 3.2f), Vector3.back, 5);
        var railResolved = (Vector3)resolve.Invoke(game,
            new object[] { bridgeMid + new Vector3(0, 0, 1.47f), 0.44f });
        Check(Mathf.Abs(railResolved.z - bridgeMid.z) < 1.47f, "bot-resolve-rail",
            $"rail z offset -> {railResolved.z - bridgeMid.z:F2}");
        // ---- Sasha fix pass: neon signs are depth-tested boards on walls
        int neonSigns = 0, neonDepthOk = 0, neonPlaque = 0, neonMounted = 0;
        foreach (var tr in Object.FindObjectsByType<Transform>(
                     FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (tr.name != "Sign") continue;
            var tm = tr.GetComponent<TextMesh>();
            if (tm == null || tm.text == "H") continue; // helipad board stands on the roof
            // capture-point letters are open-air markers, not wall signs
            if (tr.parent != null && tr.parent.name.StartsWith("CapPoint")) continue;
            neonSigns++;
            var mr = tr.GetComponent<MeshRenderer>();
            if (mr && mr.sharedMaterial && mr.sharedMaterial.shader.name != "GUI/Text Shader")
                neonDepthOk++;
            if (tr.Find("SignPlaque") != null) neonPlaque++;
            // board must sit on a tower face: wall collider within 0.6 m
            // behind it (the text faces local -Z, so local +Z is the wall)
            if (Physics.Raycast(tr.position, tr.forward, out RaycastHit sh, 0.6f))
                neonMounted++;
        }
        Check(neonSigns >= 8 && neonDepthOk == neonSigns, "sign-depth-tested",
            $"{neonDepthOk}/{neonSigns} depth-tested");
        Check(neonPlaque == neonSigns, "sign-has-plaque", $"{neonPlaque}/{neonSigns}");
        Check(neonMounted == neonSigns, "sign-mounted-on-wall", $"{neonMounted}/{neonSigns}");

        // ---- BR map + modes ----
        game.DebugStart(2, 4, 19, 0);
        Physics.SyncTransforms();
        var spawns = (System.Collections.Generic.List<Vector3>)F(game, "spawns").GetValue(game);
        var pickups = (System.Collections.IList)F(game, "pickups").GetValue(game);
        Check(spawns.Count >= 20, "br-spawns", spawns.Count.ToString());
        int weaponLoot = 0, medLoot = 0, shieldLoot = 0;
        foreach (var p in pickups)
        {
            int kind = (int)p.GetType().GetField("kind").GetValue(p);
            if (kind >= 10) weaponLoot++; else if (kind == 0) medLoot++; else shieldLoot++;
        }
        Check(weaponLoot >= 12, "br-weapon-loot", weaponLoot.ToString());
        Check(medLoot >= 6 && shieldLoot >= 6, "br-med-shield-loot", $"{medLoot}/{shieldLoot}");
        var brHouse = GameObject.Find("HouseCol");
        if (brHouse) CastCheck("br-house",
            new Vector3(brHouse.transform.position.x, brHouse.transform.position.y - 2f,
                brHouse.transform.position.z + 12f), Vector3.back, 16);
        else Check(false, "collide-br-house", "no HouseCol");
        var brTree = GameObject.Find("TreeCol");
        if (brTree) CastCheck("br-tree", brTree.transform.position + new Vector3(4, -1.4f, 0), Vector3.left, 7);
        else Check(false, "collide-br-tree", "no TreeCol");
        // all 6 modes start (BR forced to map 2, Bomb forced to map 3)
        for (int m = 0; m < 6; m++)
        {
            game.DebugStart(m == 4 ? 2 : m == 5 ? 3 : m % 2, m, m == 4 ? 19 : 9, 0);
            Physics.SyncTransforms();
            int mapId = (int)F(game, "mapId").GetValue(game);
            var bots = (System.Collections.IList)F(game, "bots").GetValue(game);
            Check(bots.Count == (m == 4 ? 19 : 9) && (m != 4 || mapId == 2) && (m != 5 || mapId == 3),
                $"mode-{m}-starts", $"map={mapId} bots={bots.Count}");
        }
        // ---- bomb mode specifics ----
        game.DebugStart(3, 5, 9, 0);
        Physics.SyncTransforms();
        CastCheck("bomb-perimeter-north", new Vector3(0, 0, -24), Vector3.back, 12);
        CastCheck("bomb-perimeter-west", new Vector3(-34, 0, 0), Vector3.left, 12);
        CastCheck("bomb-building", new Vector3(-20, 0, -20), Vector3.forward, 12);
        var bombSpawns = (System.Collections.IList)F(game, "spawns").GetValue(game);
        Check(bombSpawns.Count >= 16, "bomb-spawns", bombSpawns.Count.ToString());
        // plant -> timer 35 -> defuse round end path via reflection
        var plant = typeof(Game).GetMethod("PlantBomb",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        plant.Invoke(game, new object[] { new Vector3(25f, 0.05f, -20f), 0, "Test" });
        bool planted = (bool)F(game, "bombPlanted").GetValue(game);
        float btimer = (float)F(game, "timer").GetValue(game);
        Check(planted && btimer > 30f && btimer <= 35f, "bomb-plant", $"timer={btimer:F0}");
        var endRound = typeof(Game).GetMethod("EndBombRound",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        endRound.Invoke(game, new object[] { 1, "test defuse" });
        var rs = (int[])F(game, "roundScore").GetValue(game);
        Check(rs[1] == 1, "bomb-round-score", $"{rs[0]}:{rs[1]}");
        var startRound = typeof(Game).GetMethod("StartBombRound",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        startRound.Invoke(game, new object[] { false });
        Check(!(bool)F(game, "bombPlanted").GetValue(game), "bomb-round-reset");
        var clipShots = (AudioClip[])F(game, "clipShots").GetValue(game);
        int okClips = 0; foreach (var c in clipShots) if (c != null && c.length > 0.05f) okClips++;
        Check(okClips == 7, "audio-weapon-clips", okClips + "/7");
        foreach (var fn in new[] { "clipReload", "clipStep", "clipDeath", "clipClick", "clipZone", "clipAmbient" })
        {
            var c = (AudioClip)F(game, fn).GetValue(game);
            Check(c != null && c.length > 0.03f, "audio-" + fn, c != null ? c.length.ToString("F2") + "s" : "null");
        }
        Check(cam.GetComponent<AudioListener>() != null, "audio-listener");
        var pool = (AudioSource[])F(game, "audioPool").GetValue(game);
        Check(pool != null && pool.Length >= 8, "audio-sources", pool != null ? pool.Length.ToString() : "null");
        Call(game, "PlaySound", clipShots[1], 0.5f, 0.06f, 0f);
        bool anyClip = false; foreach (var src in pool) if (src.clip != null) anyClip = true;
        Check(anyClip, "audio-play-assigns-clip");
        // ---- Sasha add-list ----
        // optic glass transparent + solid tube hidden
        int glassCount = 0; float glassAlpha = 1f; bool tubeHidden = true;
        foreach (var tr in Object.FindObjectsByType<Transform>(
                     FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (tr.name == "OpticGlass" && tr.gameObject.activeSelf)
            {
                glassCount++;
                var mr = tr.GetComponent<MeshRenderer>();
                if (mr && mr.sharedMaterial) glassAlpha = mr.sharedMaterial.color.a;
            }
            if (tr.name.StartsWith("OpticTube") && tr.gameObject.activeSelf) tubeHidden = false;
        }
        Check(glassCount >= 8 && glassAlpha < 0.4f, "optic-glass-transparent",
            $"glass={glassCount} alpha={glassAlpha:F2}");
        Check(tubeHidden, "optic-solid-tube-hidden");
        // keybinds: set / clear / reset + PlayerPrefs
        Call(game, "SetBind", 6, KeyCode.T);
        var binds = (KeyCode[])F(game, "binds").GetValue(game);
        Check(binds[6] == KeyCode.T && PlayerPrefs.GetInt("bind_6") == (int)KeyCode.T,
            "keybind-set-saved", binds[6].ToString());
        Call(game, "SetBind", 6, KeyCode.None);
        Check(binds[6] == KeyCode.None, "keybind-clear");
        Call(game, "ResetBinds");
        Check(binds[0] == KeyCode.W && binds[6] == KeyCode.R && binds[7] == KeyCode.F,
            "keybind-reset-defaults");
        // mouse-wheel cycle logic (CycleWeapon is what scroll calls)
        F(game, "weapon").SetValue(game, 1);
        Call(game, "CycleWeapon", 1);
        int wAfter = (int)F(game, "weapon").GetValue(game);
        Call(game, "CycleWeapon", -1);
        int wBack = (int)F(game, "weapon").GetValue(game);
        Check(wAfter == 2 && wBack == 1, "weapon-wheel-cycle", $"{wAfter}->{wBack}");
        // inventory HUD slots + highlight
        Call(game, "RefreshInventoryHud");
        var invImgs = (UnityEngine.UI.Image[])F(game, "invSlotImgs").GetValue(game);
        Check(invImgs != null && invImgs.Length == 7 &&
              invImgs[1].color.g > 0.5f, "hud-inventory-highlight",
            invImgs != null ? invImgs[1].color.ToString() : "null");
        // bomb perimeter all sides + corner
        CastCheck("bomb-perimeter-south", new Vector3(0, 0, 24), Vector3.forward, 12);
        CastCheck("bomb-perimeter-east", new Vector3(34, 0, 0), Vector3.right, 12);
        CastCheck("bomb-perimeter-corner", new Vector3(-36, 0, -26),
            new Vector3(-1, 0, -1), 14);
        // enterable bomb building: door corridor passable, interior light
        bool doorHit = Physics.CapsuleCast(new Vector3(-24, 0.55f, -18),
            new Vector3(-24, 1.25f, -18), 0.4f, Vector3.forward,
            out RaycastHit dh, 13f);
        Check(!doorHit, "bomb-house-door-through",
            doorHit ? $"blocked by {dh.collider.name} at {dh.distance:F2}m" : "clear through both doors");
        Check(GameObject.Find("InteriorLight") != null, "house-interior-light");
        // upgraded textures
        var barrelTex = Resources.Load<Texture2D>("TexturesPH/phbarrel_albedo");
        var grassCardTex = Resources.Load<Texture2D>("TexturesPH/grass_card");
        var foliageTex = Resources.Load<Texture2D>("TexturesPH/foliage_card");
        Check(barrelTex != null && barrelTex.width >= 4096, "texture-barrel-4k",
            barrelTex != null ? barrelTex.width.ToString() : "null");
        Check(grassCardTex != null && grassCardTex.width >= 2048 &&
              foliageTex != null && foliageTex.width >= 2048, "texture-cards-2k",
            $"{(grassCardTex ? grassCardTex.width : 0)}/{(foliageTex ? foliageTex.width : 0)}");
        // sandy house door corridor
        game.DebugStart(0, 0, 3, 0);
        Physics.SyncTransforms();
        bool sDoorHit = Physics.CapsuleCast(new Vector3(-16, 0.55f, -9),
            new Vector3(-16, 1.25f, -9), 0.4f, Vector3.back,
            out RaycastHit sdh, 9f);
        Check(!sDoorHit, "sandy-house-door-through",
            sDoorHit ? $"blocked by {sdh.collider.name} at {sdh.distance:F2}m" : "clear");
        // ---- Sasha fix pass: palms / windows / arch signs (sandy map) ----
        // palms: crown reach ~2.4 m; every palm must stay >= 3 m from every
        // house footprint incl. roof overhang (was: palm at (12,12) put its
        // crown straight through the (16,16) house roof)
        var houseRects = new (Vector2 c, float hx, float hz)[]
        {
            (new Vector2(-16,-16), 5.05f, 4.3f), (new Vector2(16,-16), 5.05f, 4.3f),
            (new Vector2(-16,16), 5.05f, 4.3f), (new Vector2(16,16), 5.05f, 4.3f),
            (new Vector2(-27,-27), 5.3f, 5.3f), (new Vector2(27,-27), 5.3f, 5.3f),
            (new Vector2(-27,27), 5.3f, 5.3f), (new Vector2(27,27), 5.3f, 5.3f),
        };
        int palmCount = 0, palmBad = 0; float palmMin = 99f;
        foreach (var tr in Object.FindObjectsByType<Transform>(
                     FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (tr.name != "PalmCol") continue;
            palmCount++;
            var pp = new Vector2(tr.position.x, tr.position.z);
            foreach (var hr in houseRects)
            {
                float dx = Mathf.Max(0f, Mathf.Abs(pp.x - hr.c.x) - hr.hx);
                float dz = Mathf.Max(0f, Mathf.Abs(pp.y - hr.c.y) - hr.hz);
                float d = Mathf.Sqrt(dx * dx + dz * dz);
                palmMin = Mathf.Min(palmMin, d);
                if (d < 3f) palmBad++;
            }
        }
        Check(palmCount >= 4 && palmBad == 0, "palm-roof-clearance",
            $"palms={palmCount} bad={palmBad} minDist={palmMin:F1}m");
        // windows: dark backing material must exist in the scene (glass no
        // longer sits on a near-white slab), and arch signs sit on the beam
        bool darkBacking = false;
        foreach (var r in Object.FindObjectsByType<MeshRenderer>(
                     FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            var m = r.sharedMaterial;
            if (m != null && Mathf.Abs(m.color.r - 0.05f) < 0.01f &&
                Mathf.Abs(m.color.g - 0.09f) < 0.01f && Mathf.Abs(m.color.b - 0.14f) < 0.01f)
            { darkBacking = true; break; }
        }
        Check(darkBacking, "window-dark-backing");
        int archSigns = 0;
        foreach (var tr in Object.FindObjectsByType<Transform>(
                     FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            var tm = tr.GetComponent<TextMesh>();
            if (tr.name == "Sign" && tm != null && tm.text == "АРЕНА") archSigns++;
        }
        Check(archSigns == 2, "arch-signs-on-beam", archSigns.ToString());
        Debug.Log($"TEST_RESULT pass={testPass} fail={testFail}");
        if (testFail > 0) EditorApplication.Exit(3);
    }

    // Detail-pass props (blender_props.py): prefab structure + in-map
    // integration checks. Fails the run (exit 3) on any failure.
    public static void PropTests()
    {
        Setup();
        testPass = 0; testFail = 0;
        string[] props = { "Bench", "Fence", "Barrier", "Fountain", "StreetSign", "DoorUnit",
            "WindowUnit", "Medkit", "ShieldCell", "Awning", "CapBase" };
        var needParts = new System.Collections.Generic.Dictionary<string, string[]>
        {
            { "Bench", new[] { "SeatSlat", "BackSlat", "Armrest" } },
            { "Fence", new[] { "Picket", "Rail", "Post" } },
            { "Barrier", new[] { "Stripe", "LegF", "Foot" } },
            { "Fountain", new[] { "Water", "BowlLow", "Spout", "RimStone" } },
            { "StreetSign", new[] { "SignPlate", "Post" } },
            { "DoorUnit", new[] { "DoorKnob", "Panel", "Hinge" } },
            { "WindowUnit", new[] { "WinGlass", "Shutter", "FlowerBox" } },
            { "Medkit", new[] { "CrossV", "HandleBar", "Latch" } },
            { "ShieldCell", new[] { "CellGlowCore", "CageBar", "Terminal" } },
            { "Awning", new[] { "Stripe", "Valance", "Rod" } },
            { "CapBase", new[] { "GlowPost", "GlowOrb", "Medallion" } },
        };
        foreach (var name in props)
        {
            var prefab = Resources.Load<GameObject>("Prefabs/" + name);
            Check(prefab != null, "prop-prefab-" + name.ToLowerInvariant(),
                prefab != null ? "Prefabs/" + name : "null");
            if (prefab == null) continue;
            var go = Object.Instantiate(prefab);
            var rends = go.GetComponentsInChildren<Renderer>();
            Check(rends.Length >= 4, "prop-parts-" + name.ToLowerInvariant(),
                $"renderers={rends.Length}");
            long tris = 0;
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>())
                if (mf.sharedMesh) tris += mf.sharedMesh.triangles.Length / 3;
            Check(tris >= 400, "prop-tris-" + name.ToLowerInvariant(), $"tris={tris}");
            foreach (var part in needParts[name])
            {
                int n = 0;
                foreach (var tr in go.GetComponentsInChildren<Transform>(true))
                    if (tr.name.StartsWith(part)) n++;
                Check(n >= 1, "prop-has-" + name.ToLowerInvariant() + "-" + part.ToLowerInvariant(),
                    $"count={n}");
            }
            bool magenta = false;
            foreach (var r in rends)
                foreach (var m in r.sharedMaterials)
                    if (m == null || m.name.Contains("Default")) magenta = true;
            Check(!magenta, "prop-mats-" + name.ToLowerInvariant(),
                magenta ? "null/default material found" : "all mapped");
            Object.DestroyImmediate(go);
        }
        // ---- in-map integration ----
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var go2 = new GameObject("Game"); var game = go2.AddComponent<Game>();
        Call(game, "Start");
        Physics.SyncTransforms();
        int CountNamed(string n)
        {
            int c = 0;
            foreach (var tr in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include,
                         FindObjectsSortMode.None))
                if (tr.name == n || tr.name == n + "(Clone)") c++;
            return c;
        }
        // sandy: pickups are Medkit/ShieldCell prefabs, no old primitives
        game.DebugStart(0, 0, 3, 0);
        Physics.SyncTransforms();
        Check(CountNamed("Medkit") >= 4, "sandy-medkit-prefabs", $"count={CountNamed("Medkit")}");
        Check(CountNamed("ShieldCell") >= 2, "sandy-shield-prefabs", $"count={CountNamed("ShieldCell")}");
        Check(GameObject.Find("MedBox") == null && GameObject.Find("Cell") == null,
            "sandy-no-old-pickup-prims", "MedBox/Cell gone");
        Check(CountNamed("Fountain") >= 1, "sandy-fountain-prefab", $"count={CountNamed("Fountain")}");
        Check(CountNamed("Bench") >= 3, "sandy-bench-prefabs", $"count={CountNamed("Bench")}");
        Check(CountNamed("Fence") >= 40, "sandy-fence-sections", $"count={CountNamed("Fence")}");
        Check(CountNamed("Awning") >= 2, "sandy-stall-awnings", $"count={CountNamed("Awning")}");
        Check(CountNamed("StreetSign") >= 2, "sandy-street-signs", $"count={CountNamed("StreetSign")}");
        CastCheck("bench", new Vector3(-8, 0, -7), Vector3.back, 7);
        CastCheck("fountain", new Vector3(11, 0, 5), Vector3.forward, 8);
        CastCheck("fence", new Vector3(-20, 0, -33), Vector3.back, 8);
        // fix pass: every village house has an inset gable prism closing
        // the eave slit (roof used to read as a floating slab); palms are
        // clear of every house so no crown/frond can reach a roof/wall
        Check(CountNamed("RoofGable") == 8, "sandy-roof-gables", $"count={CountNamed("RoofGable")}");
        var houseCenters = new[] { new Vector2(-16, -16), new Vector2(16, -16), new Vector2(-16, 16),
            new Vector2(16, 16), new Vector2(-27, -27), new Vector2(27, -27), new Vector2(-27, 27),
            new Vector2(27, 27) };
        int palmsOk = 0, palmsTotal = 0; float minPalmClear = 999f;
        foreach (var tr in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include,
                     FindObjectsSortMode.None))
        {
            if (tr.name != "PalmCol") continue;
            palmsTotal++;
            float dMin = 999f;
            foreach (var hc in houseCenters)
                dMin = Mathf.Min(dMin, Vector2.Distance(new Vector2(tr.position.x, tr.position.z), hc));
            minPalmClear = Mathf.Min(minPalmClear, dMin);
            if (dMin > 9f) palmsOk++;
        }
        Check(palmsTotal == 4 && palmsOk == palmsTotal, "sandy-palm-clearance",
            $"palms={palmsTotal} clear={palmsOk} minDist={minPalmClear:F1}");
        // capture mode: CapBase platform replaces the plain white disc
        game.DebugStart(0, 3, 0, 0);
        Physics.SyncTransforms();
        Check(CountNamed("CapBase") >= 3, "capture-capbase", $"count={CountNamed("CapBase")}");
        // bomb: awnings / doors / windows are prefabs, barriers + signs placed
        game.DebugStart(3, 5, 9, 0);
        Physics.SyncTransforms();
        Check(CountNamed("Awning") >= 10, "bomb-awnings", $"count={CountNamed("Awning")}");
        Check(CountNamed("DoorUnit") >= 10, "bomb-doorunits", $"count={CountNamed("DoorUnit")}");
        Check(CountNamed("WindowUnit") >= 20, "bomb-windowunits", $"count={CountNamed("WindowUnit")}");
        Check(CountNamed("Barrier") >= 3, "bomb-barriers", $"count={CountNamed("Barrier")}");
        Check(CountNamed("Bench") >= 2, "bomb-benches", $"count={CountNamed("Bench")}");
        Check(CountNamed("StreetSign") >= 2, "bomb-street-signs", $"count={CountNamed("StreetSign")}");
        Check(CountNamed("Medkit") >= 2, "bomb-medkit-prefabs", $"count={CountNamed("Medkit")}");
        CastCheck("barrier", new Vector3(-13, 0, 5), Vector3.forward, 5);
        CastCheck("bomb-bench", new Vector3(-2, 0, -22), Vector3.back, 5);
        Debug.Log($"PROP_TEST_RESULT pass={testPass} fail={testFail}");
        if (testFail > 0) EditorApplication.Exit(3);
    }

    // Closeups of every new prop + bomb-map detail views.
    public static void PropShots()
    {
        Setup();
        string dir = System.Environment.GetEnvironmentVariable("SHOT_DIR");
        if (string.IsNullOrEmpty(dir)) dir = "../shots/props";
        Directory.CreateDirectory(Path.GetFullPath(dir));
        // --- prop closeups in a lit empty scene ---
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
        ground.transform.localScale = new Vector3(6, 1, 6);
        var gm = new Material(Shader.Find("Standard"));
        gm.color = new Color(0.45f, 0.55f, 0.42f); ground.GetComponent<Renderer>().sharedMaterial = gm;
        var sunGo = new GameObject("Sun");
        var sun = sunGo.AddComponent<Light>();
        sun.type = LightType.Directional; sun.intensity = 1.4f;
        sunGo.transform.rotation = Quaternion.Euler(50, 30, 0);
        sun.shadows = LightShadows.Soft;
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Skybox;
        var camGo = new GameObject("ShotCam");
        var cam = camGo.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.Skybox;
        cam.backgroundColor = new Color(0.55f, 0.7f, 0.9f);
        cam.fieldOfView = 55f;
        string[] props = { "Bench", "Fence", "Barrier", "Fountain", "StreetSign", "DoorUnit",
            "WindowUnit", "Medkit", "ShieldCell", "Awning", "CapBase" };
        foreach (var name in props)
        {
            var prefab = Resources.Load<GameObject>("Prefabs/" + name);
            if (prefab == null) { Debug.LogWarning("PROP_SHOT_MISSING " + name); continue; }
            var go = Object.Instantiate(prefab);
            var rends = go.GetComponentsInChildren<Renderer>();
            var b = rends[0].bounds;
            for (int i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);
            // ground the prop: awnings hang below their mount-line origin
            if (b.min.y < -0.01f) go.transform.position -= new Vector3(0, b.min.y, 0);
            b = rends[0].bounds;
            for (int i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);
            float size = Mathf.Max(b.size.x, b.size.y, b.size.z);
            Vector3 center = b.center;
            // view from the front (+Z: Blender -Y faces +Z after FBX export)
            Vector3 eye = center + new Vector3(size * 0.9f, size * 0.55f, size * 1.15f);
            cam.transform.position = eye;
            cam.transform.LookAt(center + Vector3.up * size * 0.05f);
            RenderShot(cam, Path.Combine(dir, "prop-" + name.ToLowerInvariant() + ".png"), 1600, 900);
            Object.DestroyImmediate(go);
        }
        Object.DestroyImmediate(camGo); Object.DestroyImmediate(sunGo); Object.DestroyImmediate(ground);
        // --- bomb-map detail views ---
        var go2 = new GameObject("Game"); var game = go2.AddComponent<Game>();
        Call(game, "Start");
        var cam2 = Object.FindFirstObjectByType<Camera>();
        var player = GameObject.Find("Player");
        game.DebugStart(3, 5, 9, 0);
        cam2.fieldOfView = 74f; cam2.aspect = 16f / 9f;
        SetGunPose(game, 1, 0f);
        player.transform.position = new Vector3(-24, 0.2f, -18.5f);
        player.transform.rotation = Quaternion.Euler(0, 0, 0);
        cam2.transform.localRotation = Quaternion.Euler(-2, 0, 0);
        RenderShot(cam2, Path.Combine(dir, "prop-bomb-door-awning.png"), 1920, 1080);
        player.transform.position = new Vector3(-13, 0.2f, 11.5f);
        player.transform.rotation = Quaternion.Euler(0, 180, 0);
        RenderShot(cam2, Path.Combine(dir, "prop-bomb-barrier.png"), 1920, 1080);
        player.transform.position = new Vector3(8, 0.2f, -20);
        player.transform.rotation = Quaternion.Euler(0, 90, 0);
        cam2.transform.localRotation = Quaternion.Euler(-6, 0, 0);
        RenderShot(cam2, Path.Combine(dir, "prop-bomb-site-a.png"), 1920, 1080);
        // sandy plaza: fountain + benches + fence
        game.DebugStart(0, 0, 3, 0);
        player.transform.position = new Vector3(11, 0.2f, 4);
        player.transform.rotation = Quaternion.Euler(0, 0, 0);
        cam2.transform.localRotation = Quaternion.Euler(-4, 0, 0);
        RenderShot(cam2, Path.Combine(dir, "prop-sandy-fountain.png"), 1920, 1080);
        Debug.Log("PROP_SHOTS_OK");
        EditorApplication.Exit(0);
    }

    // 3 review zones for Sasha (soft style): bomb street, sandy village, neon roofs.
    // TEMP diagnostic (fix pass): raycast through the white streaks in the
    // bomb-street shot to identify what object they are.
    // Verification shot: neon tower signs seen from outside, facing the
    // outer face of tower (0,-27) — proves the boards are readable and
    // mounted on the wall (depth-tested, no text through geometry).
    public static void SignCheckShot()
    {
        Setup();
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var go = new GameObject("Game"); var game = go.AddComponent<Game>();
        Call(game, "Start");
        var cam = Object.FindFirstObjectByType<Camera>();
        var player = GameObject.Find("Player");
        string dir = System.Environment.GetEnvironmentVariable("SHOT_DIR");
        if (string.IsNullOrEmpty(dir)) dir = "../shots/zones";
        Directory.CreateDirectory(Path.GetFullPath(dir));
        game.DebugStart(1, 0, 9, 0);
        SetGunPose(game, 1, 0f);
        player.transform.position = new Vector3(0, 14f, -58f);
        player.transform.rotation = Quaternion.Euler(0, 0, 0);
        cam.transform.localRotation = Quaternion.Euler(6, 0, 0);
        cam.fieldOfView = 74f; cam.aspect = 16f / 9f;
        RenderShot(cam, Path.Combine(dir, "zone-neon-sign.png"), 1920, 1080);
        Debug.Log("SIGN_SHOT_OK");
        EditorApplication.Exit(0);
    }

    // Diagnostic: same sandy-village view but every cloud puff rendered
    // opaque red, so a sky streak's source puff and orientation are visible.
    public static void CloudDebugShot()
    {
        Setup();
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var go = new GameObject("Game"); var game = go.AddComponent<Game>();
        Call(game, "Start");
        var cam = Object.FindFirstObjectByType<Camera>();
        var player = GameObject.Find("Player");
        string dir = System.Environment.GetEnvironmentVariable("SHOT_DIR");
        if (string.IsNullOrEmpty(dir)) dir = "../shots/zones";
        Directory.CreateDirectory(Path.GetFullPath(dir));
        game.DebugStart(0, 0, 9, 0);
        SetGunPose(game, 1, 0f);
        var red = new Material(Shader.Find("Standard"));
        red.color = Color.red;
        foreach (var r in GameObject.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            if (r.gameObject.name == "CloudCard") r.sharedMaterial = red;
        // log every puff's world yaw + distance, so a near-edge-on sliver
        // can be traced to its exact orientation vs the camera yaw (0)
        foreach (var t in GameObject.FindObjectsByType<Transform>(FindObjectsSortMode.None))
        {
            if (t.name != "CloudCard") continue;
            float d = Vector3.Distance(t.position, cam.transform.position);
            if (d < 220f) Debug.Log($"CLOUD_PUFF yaw={t.eulerAngles.y:F1} pos={t.position} dist={d:F0}");
        }
        player.transform.position = new Vector3(11, 0.2f, 4);
        player.transform.rotation = Quaternion.Euler(0, 0, 0);
        cam.transform.localRotation = Quaternion.Euler(0, 0, 0);
        cam.fieldOfView = 74f; cam.aspect = 16f / 9f;
        RenderShot(cam, Path.Combine(dir, "zone-cloud-debug.png"), 1920, 1080);
        Debug.Log("CLOUD_DEBUG_OK");
        EditorApplication.Exit(0);
    }

    // Diagnostic: same sandy-village view as ZoneShots but with every
    // cloud card destroyed, so a sky artifact can be blamed on the sky
    // shader (still there) or on a cloud card (gone).
    public static void SkyCheckShot()
    {
        Setup();
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var go = new GameObject("Game"); var game = go.AddComponent<Game>();
        Call(game, "Start");
        var cam = Object.FindFirstObjectByType<Camera>();
        var player = GameObject.Find("Player");
        string dir = System.Environment.GetEnvironmentVariable("SHOT_DIR");
        if (string.IsNullOrEmpty(dir)) dir = "../shots/zones";
        Directory.CreateDirectory(Path.GetFullPath(dir));
        game.DebugStart(0, 0, 9, 0);
        SetGunPose(game, 1, 0f);
        var clouds = new System.Collections.Generic.List<GameObject>();
        foreach (var c in GameObject.FindObjectsByType<GameObject>(FindObjectsSortMode.None))
            if (c.name == "Cloud") clouds.Add(c);
        foreach (var c in clouds) Object.DestroyImmediate(c);
        player.transform.position = new Vector3(11, 0.2f, 4);
        player.transform.rotation = Quaternion.Euler(0, 0, 0);
        cam.transform.localRotation = Quaternion.Euler(0, 0, 0);
        cam.fieldOfView = 74f; cam.aspect = 16f / 9f;
        RenderShot(cam, Path.Combine(dir, "zone-sky-noclouds.png"), 1920, 1080);
        Debug.Log("SKY_CHECK_OK");
        EditorApplication.Exit(0);
    }

    public static void ZoneShots()
    {
        Setup();
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var go = new GameObject("Game"); var game = go.AddComponent<Game>();
        Call(game, "Start");
        var cam = Object.FindFirstObjectByType<Camera>();
        var player = GameObject.Find("Player");
        string dir = System.Environment.GetEnvironmentVariable("SHOT_DIR");
        if (string.IsNullOrEmpty(dir)) dir = "../shots/zones";
        Directory.CreateDirectory(Path.GetFullPath(dir));
        cam.fieldOfView = 74f; cam.aspect = 16f / 9f;
        // 1) bomb street: barrier front, awning + door + medkit across the street
        game.DebugStart(3, 5, 9, 0);
        SetGunPose(game, 1, 0f);
        player.transform.position = new Vector3(-13, 0.2f, 11.5f);
        player.transform.rotation = Quaternion.Euler(0, 180, 0);
        cam.transform.localRotation = Quaternion.Euler(2, 0, 0);
        RenderShot(cam, Path.Combine(dir, "zone-bomb-street.png"), 1920, 1080);
        // 2) sandy village: fountain plaza with bench, sign, lamp, medkit
        game.DebugStart(0, 0, 9, 0);
        SetGunPose(game, 1, 0f);
        player.transform.position = new Vector3(11, 0.2f, 4);
        player.transform.rotation = Quaternion.Euler(0, 0, 0);
        cam.transform.localRotation = Quaternion.Euler(0, 0, 0);
        RenderShot(cam, Path.Combine(dir, "zone-sandy-village.png"), 1920, 1080);
        // 3) neon roofs: glowing towers, neon strips, bots on roofs
        game.DebugStart(1, 0, 9, 0);
        SetGunPose(game, 1, 0f);
        player.transform.position = new Vector3(-27, 22.6f, -27);
        player.transform.rotation = Quaternion.Euler(0, 45, 0);
        cam.transform.localRotation = Quaternion.Euler(-1, 0, 0);
        for (int i = 3; i < 9; i++) { var bb = GameObject.Find("Bot" + i); if (bb) bb.SetActive(false); }
        PlaceBot(0, new Vector3(-13.5f, 28.0f, -13.5f), 225);
        PlaceBot(1, new Vector3(0, 33.6f, -6), 200);
        PlaceBot(2, new Vector3(-27, 28.4f, 0), 160);
        RenderShot(cam, Path.Combine(dir, "zone-neon-roofs.png"), 1920, 1080);
        Debug.Log("ZONE_SHOTS_OK");
        EditorApplication.Exit(0);
    }

    public static void BuildAndroid()
    {
        Setup();
        EditorUserBuildSettings.exportAsGoogleAndroidProject =
            System.Environment.GetEnvironmentVariable("EXPORT_GRADLE") == "1";
        string outPath = System.Environment.GetEnvironmentVariable("APK_OUT");
        if (string.IsNullOrEmpty(outPath)) outPath = "../build/arena-unity-v01.apk";
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPath)));
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = new[] { "Assets/Scenes/Main.unity" },
            locationPathName = outPath,
            target = BuildTarget.Android,
            options = BuildOptions.None,
        });
        Debug.Log("BUILD_RESULT " + report.summary.result + " size=" + report.summary.totalSize +
                  " errors=" + report.summary.totalErrors);
        if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
            EditorApplication.Exit(2);
    }

    public static void BuildWindows()
    {
        Setup();
        PlayerSettings.SetScriptingBackend(BuildTargetGroup.Standalone, ScriptingImplementation.Mono2x);
        string outPath = System.Environment.GetEnvironmentVariable("WIN_OUT");
        if (string.IsNullOrEmpty(outPath)) outPath = "../build/pc/Arena.exe";
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPath)));
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = new[] { "Assets/Scenes/Main.unity" },
            locationPathName = outPath,
            target = BuildTarget.StandaloneWindows64,
            options = BuildOptions.None,
        });
        Debug.Log("BUILD_RESULT " + report.summary.result + " size=" + report.summary.totalSize +
                  " errors=" + report.summary.totalErrors);
        if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
            EditorApplication.Exit(2);
    }
}
