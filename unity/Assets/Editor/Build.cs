using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

/// Scène unique du jeu et version PC, lancées en ligne de commande :
/// Unity -batchmode -projectPath unity -executeMethod Build.Windows -quit
public static class Build
{
    public const string ScenePath = "Assets/Scenes/FricFrac.unity";

    [MenuItem("FricFrac/Préparer (assets, réglages, scène)")]
    public static void Prepare()
    {
        Sync.Run();
        Setup.Run();
        Scene();
        if (Application.isBatchMode) EditorApplication.Exit(0);
    }

    [MenuItem("FricFrac/Construire la scène")]
    public static void Scene()
    {
        Directory.CreateDirectory("Assets/Scenes");
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        new GameObject("Jeu").AddComponent<FricFrac.Ui.Main>();
        EditorSceneManager.SaveScene(scene, ScenePath);
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        AssetDatabase.SaveAssets();
        Debug.Log("FRICFRAC scène construite");
    }

    [MenuItem("FricFrac/Version PC")]
    public static void Windows()
    {
        Sync.Run();
        Setup.Run();
        Scene();
        var icon = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Resources/Ui/icone.png");
        if (icon != null) PlayerSettings.SetIcons(UnityEditor.Build.NamedBuildTarget.Unknown, new[] { icon }, IconKind.Any);
        var r = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = new[] { ScenePath }, locationPathName = "Builds/Windows/FricFrac.exe", target = BuildTarget.StandaloneWindows64 });
        Debug.Log($"FRICFRAC version PC : {r.summary.result}, {r.summary.totalErrors} erreurs, {r.summary.totalSize / 1048576} Mo, {r.summary.totalTime.TotalSeconds:F0} s");
        if (Application.isBatchMode) EditorApplication.Exit(r.summary.result == BuildResult.Succeeded ? 0 : 3);
    }

    /// Version navigateur (WebGL) dans Builds/Web : ouvrir index.html par un petit serveur web
    /// (les navigateurs refusent de lancer WebGL depuis un fichier local).
    [MenuItem("FricFrac/Version navigateur")]
    public static void Web()
    {
        Sync.Run();
        Setup.Run();
        Scene();
        PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
        PlayerSettings.WebGL.decompressionFallback = true;
        PlayerSettings.WebGL.dataCaching = true;
        PlayerSettings.WebGL.template = "PROJECT:FricFrac";
        PlayerSettings.WebGL.memorySize = 512;
        PlayerSettings.stripUnusedMeshComponents = false;
        PlayerSettings.defaultWebScreenWidth = 1280;
        PlayerSettings.defaultWebScreenHeight = 720;
        PlayerSettings.runInBackground = true;
        var r = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = new[] { ScenePath }, locationPathName = "Builds/Web", target = BuildTarget.WebGL });
        Debug.Log($"FRICFRAC version navigateur : {r.summary.result}, {r.summary.totalErrors} erreurs, {r.summary.totalSize / 1048576} Mo, {r.summary.totalTime.TotalSeconds:F0} s");
        if (Application.isBatchMode) EditorApplication.Exit(r.summary.result == BuildResult.Succeeded ? 0 : 3);
    }
}

/// Réglages d'import : normales et rugosité des matières de la villa, taille des textures.
public sealed class FricFracImport : AssetPostprocessor
{
    void OnPreprocessTexture()
    {
        var ti = (TextureImporter)assetImporter;
        if (!assetPath.Contains("/Resources/")) return;
        if (assetPath.Contains("_normales")) ti.textureType = TextureImporterType.NormalMap;
        if (assetPath.Contains("_rugosite")) ti.sRGBTexture = false;
        if (assetPath.Contains("/Ui/")) { ti.textureType = TextureImporterType.Default; ti.mipmapEnabled = false; ti.alphaIsTransparency = true; ti.npotScale = TextureImporterNPOTScale.None; }
        ti.maxTextureSize = 2048;
        ti.anisoLevel = 8;
        ti.textureCompression = TextureImporterCompression.CompressedHQ;
    }
}
