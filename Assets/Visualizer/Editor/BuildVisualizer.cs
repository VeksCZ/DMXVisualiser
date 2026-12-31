#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

// Tools → Visualizer → Build Windows EXE
// Výstup: Build/Windows/DMXVisualiser.exe (složka Build je v .gitignore)
public static class BuildVisualizer
{
    const string ScenePath = "Assets/Visualizer/Visualizer.unity";
    const string OutPath = "Build/Windows/DMXVisualiser.exe";
    // Verze aplikace – zvyšovat s každým vydáním (tag na GitHubu = "v" + Version)
    public const string Version = "0.6.2";

    [MenuItem("Tools/Visualizer/Build Windows EXE")]
    public static void Build()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        // Shadery musí být ve scéně přiřazené, jinak je build vynechá
        var scene = EditorSceneManager.OpenScene(ScenePath);
        var sb = Object.FindFirstObjectByType<SceneBuilder>();
        if (sb != null)
        {
            // Scénu ukládat jen při skutečné změně, jinak build pokaždé přepíše Visualizer.unity
            bool changed = false;
            if (sb.beamShader == null) { sb.beamShader = Shader.Find("Visualizer/Beam"); changed = true; }
            if (sb.emissiveShader == null) { sb.emissiveShader = Shader.Find("Visualizer/Emissive"); changed = true; }
            if (sb.litShader == null) { sb.litShader = Shader.Find("Universal Render Pipeline/Lit"); changed = true; }
            if (sb.GetComponent<VisualizerMenu>() == null) { sb.gameObject.AddComponent<VisualizerMenu>(); changed = true; }
            if (changed)
            {
                EditorUtility.SetDirty(sb);
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
            }
        }

        PlayerSettings.companyName = "VeksCZ";
        PlayerSettings.productName = "DMX Visualiser";
        PlayerSettings.bundleVersion = Version;
        PlayerSettings.runInBackground = true;      // přijímat Art-Net i bez fokusu
        PlayerSettings.visibleInBackground = true;
        PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
        PlayerSettings.defaultScreenWidth = 1600;
        PlayerSettings.defaultScreenHeight = 900;
        PlayerSettings.resizableWindow = true;
        // DirectX 11: Spout sdílí texturu přímo, s DX12 jde přes převodní vrstvu D3D11On12 se synchronizací každý snímek
        PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64, false);
        PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64, new[] { UnityEngine.Rendering.GraphicsDeviceType.Direct3D11 });

        var opts = new BuildPlayerOptions
        {
            scenes = new[] { ScenePath },
            locationPathName = OutPath,
            target = BuildTarget.StandaloneWindows64,
            options = BuildOptions.None
        };
        var report = BuildPipeline.BuildPlayer(opts);
        Debug.Log("Visualizer build: " + report.summary.result + " -> " + OutPath +
                  " (" + (report.summary.totalSize / (1024 * 1024)) + " MB, chyb: " + report.summary.totalErrors + ")");
    }
}
#endif
