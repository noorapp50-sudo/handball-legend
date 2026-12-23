using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;

namespace Handball.EditorTools
{
    /// <summary>
    /// Build entry points. Everything the player sees is generated at runtime, so the only thing the
    /// build needs is a scene in the build settings and the right player settings.
    /// </summary>
    public static class HandballBuild
    {
        private const string ScenePath = "Assets/Scenes/Main.unity";

        [MenuItem("Handball/Configure Player Settings")]
        public static void ConfigurePlayerSettings()
        {
            PlayerSettings.companyName = "NILE";
            PlayerSettings.productName = "Handball Legend";
            PlayerSettings.bundleVersion = "1.0.0";

            PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, "com.nile.handball");
            PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Standalone, "com.nile.handball");
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;
            PlayerSettings.allowedAutorotateToPortrait = false;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel24;
            PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevelAuto;
            PlayerSettings.SetScriptingBackend(BuildTargetGroup.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64 | AndroidArchitecture.ARMv7;
            PlayerSettings.colorSpace = ColorSpace.Gamma;

            // OpenGL ES 3 only on Android: Vulkan still misbehaves on a lot of mid-range phones, and this
            // game is all simple geometry, so the older API costs nothing
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.OpenGLES3 });
            PlayerSettings.Android.bundleVersionCode = 1;
            PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;

            EnsureScene();
            AssetDatabase.SaveAssets();
            Debug.Log("[Handball] Player settings configured");
        }

        private static void EnsureScene()
        {
            if (File.Exists(ScenePath)) return;
            Directory.CreateDirectory("Assets/Scenes");
            var scene = UnityEditor.SceneManagement.EditorSceneManager.NewScene(
                UnityEditor.SceneManagement.NewSceneSetup.DefaultGameObjects,
                UnityEditor.SceneManagement.NewSceneMode.Single);
            UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene, ScenePath);
        }

        [MenuItem("Handball/Build Android APK")]
        public static void BuildAndroid()
        {
            ConfigurePlayerSettings();
            Directory.CreateDirectory("Builds");
            var options = new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = "Builds/HandballLegend.apk",
                target = BuildTarget.Android,
                options = BuildOptions.None
            };
            Report(UnityEditor.BuildPipeline.BuildPlayer(options));
        }

        [MenuItem("Handball/Build WebGL")]
        public static void BuildWebGL()
        {
            ConfigurePlayerSettings();
            Directory.CreateDirectory("Builds/WebGL");
            var options = new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = "Builds/WebGL",
                target = BuildTarget.WebGL,
                options = BuildOptions.None
            };
            Report(UnityEditor.BuildPipeline.BuildPlayer(options));
        }

        private static void Report(BuildReport report)
        {
            if (report.summary.result != BuildResult.Succeeded)
            {
                Debug.LogError("[Handball] Build failed: " + report.summary.result);
                EditorApplication.Exit(1);
                return;
            }
            Debug.Log("[Handball] Build succeeded: " + report.summary.outputPath);
            EditorApplication.Exit(0);
        }

        /// <summary>CLI entry point for CI: -executeMethod Handball.EditorTools.HandballBuild.CliBuildAndroid</summary>
        public static void CliBuildAndroid() { BuildAndroid(); }
        public static void CliBuildWebGL() { BuildWebGL(); }
    }
}
