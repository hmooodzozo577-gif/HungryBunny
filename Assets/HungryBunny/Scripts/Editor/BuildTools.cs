using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace HungryBunny.EditorTools
{
    /// <summary>
    /// Builds the Windows player. Menu: Hungry Bunny > Build Windows (exe).
    /// Batch: -executeMethod HungryBunny.EditorTools.BuildTools.BuildWindowsBatch -hbout "C:\path\HungryBunny.exe"
    /// </summary>
    public static class BuildTools
    {
        const string ShaderRefPath = "Assets/Resources/HungryBunny/ShaderRefs/StandardRef.mat";

        [MenuItem("Hungry Bunny/Build Windows (exe)")]
        public static void BuildMenu()
        {
            string dir = EditorUtility.SaveFolderPanel("Choose the folder for the game", "", "");
            if (string.IsNullOrEmpty(dir)) return;
            Build(Path.Combine(dir, "HungryBunny.exe"));
        }

        public static void BuildWindowsBatch()
        {
            string output = null;
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++) if (args[i] == "-hbout") output = args[i + 1];
            if (string.IsNullOrEmpty(output)) output = Path.GetFullPath("Build/HungryBunny.exe");
            bool ok = Build(output);
            EditorApplication.Exit(ok ? 0 : 1);
        }

        // The game finds the Standard shader with Shader.Find, so a material that uses it must live in a
        // Resources folder; otherwise the shader would be stripped from the player.
        static void EnsureShaderRef()
        {
            if (File.Exists(ShaderRefPath)) return;
            Directory.CreateDirectory(Path.GetDirectoryName(ShaderRefPath));
            var m = new Material(Shader.Find("Standard"));
            AssetDatabase.CreateAsset(m, ShaderRefPath);
            AssetDatabase.SaveAssets();
        }

        public static bool Build(string exePath)
        {
            ProjectSetup.Setup();
            EnsureShaderRef();
            Directory.CreateDirectory(Path.GetDirectoryName(exePath));
            PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.defaultScreenWidth = 1600;
            PlayerSettings.defaultScreenHeight = 900;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.defaultIsNativeResolution = false;
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64, true);
            var opts = new BuildPlayerOptions
            {
                scenes = System.Array.ConvertAll(HungryBunny.Scenes.All, HungryBunny.Scenes.AssetPath),
                locationPathName = exePath,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            };
            BuildReport report = BuildPipeline.BuildPlayer(opts);
            Debug.Log("[HungryBunny] Build " + report.summary.result + " -> " + exePath + " (" + (report.summary.totalSize / (1024 * 1024)) + " MB)");
            return report.summary.result == BuildResult.Succeeded;
        }
    }
}
