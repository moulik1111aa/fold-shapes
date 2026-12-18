using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FoldShapes.EditorTools
{
    /// <summary>Shapes > Play opens (or makes) the game scene and starts it.
    /// Shapes > Build Android APK and the CI entry point BuildAndroid make an APK.</summary>
    public static class FoldShapesBuild
    {
        const string SceneName = "FoldShapes.unity";

        /// <summary>The folder this package was copied to, e.g. Assets/FoldShapes.</summary>
        static string PackageFolder()
        {
            foreach (var guid in AssetDatabase.FindAssets("FoldShapesMenu t:MonoScript"))
            {
                var p = AssetDatabase.GUIDToAssetPath(guid).Replace('\\', '/');
                if (!p.EndsWith("/Editor/FoldShapesMenu.cs")) continue;
                return p.Substring(0, p.Length - "/Editor/FoldShapesMenu.cs".Length);
            }
            return "Assets/FoldShapes";
        }

        static string ScenePath() { return PackageFolder() + "/Scenes/" + SceneName; }

        /// <summary>Makes the scene if it is missing. Returns its path.</summary>
        static string EnsureScene(bool openIt)
        {
            string path = ScenePath();
            if (!File.Exists(path))
            {
                EnsureFolder(Path.GetDirectoryName(path).Replace('\\', '/'));
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
                var cam = camGo.AddComponent<Camera>();
                cam.orthographic = true;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = FoldArt.Paper;
                camGo.AddComponent<AudioListener>();
                new GameObject("Fold Shapes").AddComponent<FoldGame>();
                EditorSceneManager.SaveScene(scene, path);
                AssetDatabase.Refresh();
                return path;
            }
            if (openIt) EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            return path;
        }

        static void EnsureFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder)) return;
            string parent = Path.GetDirectoryName(folder).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(folder));
        }

        [MenuItem("Shapes/Play", false, 0)]
        public static void Play()
        {
            if (EditorApplication.isPlaying) return;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EnsureScene(true);
            EditorApplication.EnterPlaymode();
        }

        [MenuItem("Shapes/Open Scene", false, 1)]
        public static void OpenScene()
        {
            if (EditorApplication.isPlaying) return;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EnsureScene(true);
        }

        [MenuItem("Shapes/Reset Progress", false, 20)]
        public static void ResetProgress()
        {
            for (int i = 0; i < 200; i++) PlayerPrefs.DeleteKey("FoldShapes.solved." + i);
            PlayerPrefs.DeleteKey("FoldShapes.tip");
            PlayerPrefs.Save();
            Debug.Log("Fold Shapes: progress cleared.");
        }

        [MenuItem("Shapes/Build Android APK", false, 40)]
        public static void BuildAndroidFromMenu()
        {
            if (EditorApplication.isPlaying) return;
            bool go = EditorUtility.DisplayDialog("Build Fold Shapes APK",
                "This switches the project to Android if needed, sets the app to landscape and named Fold Shapes " +
                "(com.foldshapes.game), and builds Builds/Android/FoldShapes.apk.\n\nThe Android module must be installed in Unity Hub.",
                "Build", "Cancel");
            if (!go) return;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var report = Build("Builds/Android/FoldShapes.apk");
            if (report != null && report.summary.result == BuildResult.Succeeded)
                EditorUtility.RevealInFinder("Builds/Android/FoldShapes.apk");
        }

        /// <summary>Entry point for command-line and GitHub Actions builds (-executeMethod FoldShapes.EditorTools.FoldShapesBuild.BuildAndroid).</summary>
        public static void BuildAndroid()
        {
            string output = "Builds/Android/FoldShapes.apk";
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == "-customBuildPath") output = args[i + 1];
            if (!output.EndsWith(".apk", StringComparison.OrdinalIgnoreCase)) output = Path.Combine(output, "FoldShapes.apk");
            BuildReport report = null;
            try { report = Build(output); }
            catch (Exception e) { Debug.LogException(e); }
            bool ok = report != null && report.summary.result == BuildResult.Succeeded;
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
        }

        static BuildReport Build(string output)
        {
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
                EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);

            var android = NamedBuildTarget.Android;
            PlayerSettings.productName = "Fold Shapes";
            PlayerSettings.SetApplicationIdentifier(android, "com.foldshapes.game");
            PlayerSettings.SetScriptingBackend(android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            PlayerSettings.allowedAutorotateToPortrait = false;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;
            // Keep the picture clear of a camera notch, so no button sits under it.
            PlayerSettings.Android.renderOutsideSafeArea = false;
            EditorUserBuildSettings.buildAppBundle = false;

            string scene = EnsureScene(false);
            var dir = Path.GetDirectoryName(output);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var options = new BuildPlayerOptions
            {
                scenes = new[] { scene },
                locationPathName = output,
                target = BuildTarget.Android,
                targetGroup = BuildTargetGroup.Android,
                options = BuildOptions.None
            };
            var report = BuildPipeline.BuildPlayer(options);
            Debug.Log("Fold Shapes build: " + report.summary.result + ", " + report.summary.totalErrors + " errors, output " + output);
            return report;
        }
    }
}
