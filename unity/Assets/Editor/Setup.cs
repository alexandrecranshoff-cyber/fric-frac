using System;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// Réglages du projet et du rendu URP, refaits à l'identique à chaque lancement (sans risque).
public static class Setup
{
    public const string PipePath = "Assets/Settings/FricFracURP.asset";
    public const string RendPath = "Assets/Settings/FricFracRenderer.asset";

    public static void Ping() { Debug.Log("FRICFRAC projet ouvert : " + Application.unityVersion); }

    [MenuItem("FricFrac/Réglages du projet")]
    public static void Run()
    {
        System.IO.Directory.CreateDirectory("Assets/Settings");
        PlayerSettings.companyName = "iomino";
        PlayerSettings.productName = "Fric-Frac";
        PlayerSettings.colorSpace = ColorSpace.Linear;
        PlayerSettings.defaultScreenWidth = 1920; PlayerSettings.defaultScreenHeight = 1080;
        PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
        PlayerSettings.resizableWindow = true;
        PlayerSettings.enableFrameTimingStats = true; // mesure du temps processeur et carte graphique de chaque image (argument fps)
        PlayerSettings.runInBackground = true; // la musique et les animations continuent quand la fenêtre perd la main
        PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64, new[] { GraphicsDeviceType.Direct3D11, GraphicsDeviceType.Direct3D12 });
        PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Brotli;
        PlayerSettings.WebGL.decompressionFallback = true;
        PlayerSettings.WebGL.dataCaching = true;
        
        PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.WebGL, ManagedStrippingLevel.Medium);
        PlayerSettings.insecureHttpOption = InsecureHttpOption.NotAllowed;
        PlayerSettings.SplashScreen.show = false; // le jeu ouvre directement sur son écran titre

        var rd = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RendPath);
        if (rd == null)
        {
            rd = ScriptableObject.CreateInstance<UniversalRendererData>();
            AssetDatabase.CreateAsset(rd, RendPath);
            ResourceReloader.TryReloadAllNullIn(rd, "Packages/com.unity.render-pipelines.universal");
        }
        // Sans ce fichier, URP saute tous les effets d'image : lissage, tons, éclat.
        rd.postProcessData = AssetDatabase.LoadAssetAtPath<PostProcessData>("Packages/com.unity.render-pipelines.universal/Runtime/Data/PostProcessData.asset");
        rd.renderingMode = RenderingMode.ForwardPlus;
        EditorUtility.SetDirty(rd);

        var pipe = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PipePath);
        if (pipe == null) { pipe = UniversalRenderPipelineAsset.Create(rd); AssetDatabase.CreateAsset(pipe, PipePath); }
        var so = new SerializedObject(pipe);
        Set(so, "m_RequireDepthTexture", true);
        Set(so, "m_SupportsHDR", true);
        Set(so, "m_MainLightShadowmapResolution", 4096);
        Set(so, "m_ShadowCascadeCount", 1);
        Set(so, "m_SoftShadowsSupported", true);
        Set(so, "m_ShadowDistance", 70f);
        Set(so, "m_ShadowNormalBias", 0.6f); Set(so, "m_ShadowDepthBias", 0.6f);
        Set(so, "m_MSAA", 4);
        Set(so, "m_AdditionalLightsRenderingMode", 1);
        so.ApplyModifiedPropertiesWithoutUndo();

        var ao = AddFeature<ScreenSpaceAmbientOcclusion>(rd, "SSAO");
        var aos = new SerializedObject(ao);
        Set(aos, "m_Settings.Radius", 0.4f); Set(aos, "m_Settings.Intensity", 0.9f); Set(aos, "m_Settings.DirectLightingStrength", 0.2f);
        aos.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(rd); EditorUtility.SetDirty(pipe);

        GraphicsSettings.defaultRenderPipeline = pipe;
        for (int i = 0; i < QualitySettings.names.Length; i++) { QualitySettings.SetQualityLevel(i, false); QualitySettings.renderPipeline = pipe; QualitySettings.vSyncCount = 1; }
        // Les shaders du jeu doivent suivre dans les versions construites, même chargés par leur nom.
        AlwaysInclude("FricFrac/Overlay", "FricFrac/Fog");
        Templates();
        AssetDatabase.SaveAssets();
        Debug.Log("FRICFRAC réglages faits");
    }

    /// Matières modèles (Resources/Mats) que le jeu copie : sans elles, la version PC n'aurait pas le
    /// shader Lit d'URP, ni ses variantes à normales, à émission ou transparentes.
    static void Templates()
    {
        System.IO.Directory.CreateDirectory("Assets/Resources/Mats");
        var lit = Shader.Find("Universal Render Pipeline/Lit");
        void Make(string name, System.Action<Material> tune)
        {
            var path = "Assets/Resources/Mats/" + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(lit); AssetDatabase.CreateAsset(m, path); }
            m.shader = lit;
            tune(m);
            EditorUtility.SetDirty(m);
        }
        void Transparent(Material m)
        {
            m.SetFloat("_Surface", 1); m.SetFloat("_Blend", 0);
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha); m.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha); m.SetInt("_ZWrite", 0);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)RenderQueue.Transparent;
        }
        Make("lit", m => { });
        Make("lit_normal", m => { m.EnableKeyword("_NORMALMAP"); });
        Make("lit_emission", m => { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", Color.white); });
        Make("lit_transparent", Transparent);
        Make("lit_cutout", m => { m.SetFloat("_AlphaClip", 1); m.SetFloat("_Cutoff", 0.5f); m.EnableKeyword("_ALPHATEST_ON"); m.SetFloat("_Cull", 0); m.renderQueue = (int)RenderQueue.AlphaTest; });
        Make("lit_transparent_emission", m => { Transparent(m); m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", Color.white); });
        var unlit = Shader.Find("Universal Render Pipeline/Unlit");
        var up = "Assets/Resources/Mats/unlit.mat";
        if (AssetDatabase.LoadAssetAtPath<Material>(up) == null) AssetDatabase.CreateAsset(new Material(unlit), up);
    }

    static void AlwaysInclude(params string[] names)
    {
        var gs = AssetDatabase.LoadAssetAtPath<GraphicsSettings>("ProjectSettings/GraphicsSettings.asset");
        var so = new SerializedObject(gs);
        var arr = so.FindProperty("m_AlwaysIncludedShaders");
        foreach (var n in names)
        {
            var sh = Shader.Find(n);
            if (sh == null) { Debug.LogWarning("FRICFRAC shader absent : " + n); continue; }
            bool has = false;
            for (int i = 0; i < arr.arraySize; i++) if (arr.GetArrayElementAtIndex(i).objectReferenceValue == sh) has = true;
            if (has) continue;
            arr.arraySize++;
            arr.GetArrayElementAtIndex(arr.arraySize - 1).objectReferenceValue = sh;
        }
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    static void Set(SerializedObject so, string path, object v)
    {
        var p = so.FindProperty(path);
        if (p == null) { Debug.LogWarning("FRICFRAC réglage absent : " + path); return; }
        if (v is bool b) p.boolValue = b;
        else if (v is float f) p.floatValue = f;
        else p.intValue = Convert.ToInt32(v);
    }

    static T AddFeature<T>(UniversalRendererData rd, string name) where T : ScriptableRendererFeature
    {
        foreach (var f in rd.rendererFeatures) if (f is T t) return t;
        var n = ScriptableObject.CreateInstance<T>(); n.name = name;
        AssetDatabase.AddObjectToAsset(n, rd);
        AssetDatabase.TryGetGUIDAndLocalFileIdentifier(n, out _, out long id);
        rd.rendererFeatures.Add(n);
        var so = new SerializedObject(rd); so.Update();
        var map = so.FindProperty("m_RendererFeatureMap"); map.arraySize = rd.rendererFeatures.Count;
        map.GetArrayElementAtIndex(map.arraySize - 1).longValue = id;
        so.ApplyModifiedPropertiesWithoutUndo();
        return n;
    }
}
