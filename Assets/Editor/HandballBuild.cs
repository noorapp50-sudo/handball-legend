using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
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

            // Physics must survive the WebGL build. The real fix is the preprocess hook below, which also
            // runs on the cloud; this line only matters when someone builds from the editor menu.
            try
            {
                var stripProp = typeof(PlayerSettings).GetProperty("stripEngineCode",
                    System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                if (stripProp != null && stripProp.CanWrite) stripProp.SetValue(null, false);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Handball] could not set stripEngineCode: " + e.Message);
            }

            // OpenGL ES 3 only on Android: Vulkan still misbehaves on a lot of mid-range phones, and this
            // game is all simple geometry, so the older API costs nothing
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.OpenGLES3 });
            PlayerSettings.Android.bundleVersionCode = 1;
            PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;

            // the WebGL canvas must open at a sane size; the fill-to-window css is injected after the build
            PlayerSettings.defaultWebScreenWidth = 1920;
            PlayerSettings.defaultWebScreenHeight = 1080;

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

        /// <summary>
        /// Runs on every build, including the cloud ones. Cloud Build has no custom build method set on
        /// this target, so ConfigurePlayerSettings never ran there: the player settings came from the
        /// cloud defaults and the physics module was stripped, which is why every CreatePrimitive logged
        /// "Can't add component because class 'BoxCollider' doesn't exist".
        /// </summary>
        public class PhysicsModuleKeep : IPreprocessBuildWithReport
        {
            public int callbackOrder { get { return -1000; } }

            public void OnPreprocessBuild(BuildReport report)
            {
                // set through reflection: the property has moved around between Unity versions, and a
                // compile error here would fail the whole cloud build for a setting the scene object below
                // already covers
                try
                {
                    var prop = typeof(PlayerSettings).GetProperty("stripEngineCode",
                        System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                    if (prop != null && prop.CanWrite)
                    {
                        prop.SetValue(null, false);
                        Debug.Log("[Handball] stripEngineCode set to " + prop.GetValue(null));
                    }
                    else
                    {
                        Debug.Log("[Handball] stripEngineCode not found on this Unity version, relying on the scene object");
                    }
                }
                catch (Exception e)
                {
                    Debug.LogWarning("[Handball] could not set stripEngineCode: " + e.Message);
                }

                // Belt and braces: engine module stripping is decided from what the scenes reference, and
                // this game builds every collider at runtime. Writing the three collider types into the
                // scene keeps Physics in the build even if the setting above is ignored.
                try
                {
                    var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene(
                        ScenePath, UnityEditor.SceneManagement.OpenSceneMode.Single);
                    var keep = new GameObject("PhysicsModuleKeep");
                    keep.transform.position = new Vector3(0f, -500f, 0f);
                    var box = keep.AddComponent<BoxCollider>();
                    var sphere = keep.AddComponent<SphereCollider>();
                    var capsule = keep.AddComponent<CapsuleCollider>();
                    box.enabled = false;
                    sphere.enabled = false;
                    capsule.enabled = false;
                    UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(scene);
                    UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene);
                    Debug.Log("[Handball] physics keep object written to " + ScenePath);
                }
                catch (Exception e)
                {
                    Debug.LogWarning("[Handball] physics keep object failed: " + e.Message);
                }
            }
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

        /// <summary>
        /// The stock WebGL template hard-codes the canvas at 640x480, which letterboxes the game and clips the
        /// edges of the menu on wide screens. After the build, make the canvas fill the browser window and keep
        /// its aspect (object-fit: contain) so nothing is cropped at any window shape.
        /// </summary>
        public class WebGLViewportFix : IPostprocessBuildWithReport
        {
            public int callbackOrder { get { return 0; } }

            private const string Style =
                "<style>html,body{margin:0;padding:0;width:100%;height:100%;overflow:hidden;background:#0a0c11}" +
                "canvas{width:100vw!important;height:100vh!important;max-width:none!important;object-fit:contain;display:block}" +
                "#unity-canvas{width:100vw!important;height:100vh!important;max-width:none!important}</style>";

            private const string Script =
                "<script>window.addEventListener('load',function(){var c=document.querySelector('canvas');" +
                "if(c){c.style.width='100vw';c.style.height='100vh';c.style.maxWidth='none';c.style.objectFit='contain';}" +
                "window.dispatchEvent(new Event('resize'));setTimeout(function(){window.dispatchEvent(new Event('resize'));},1500);});</script>";

            public void OnPostprocessBuild(BuildReport report)
            {
                if (report.summary.platform != BuildTarget.WebGL) return;
                string dir = report.summary.outputPath;
                if (!Directory.Exists(dir)) { Debug.LogWarning("[Handball] webgl output missing: " + dir); return; }

                string index = Path.Combine(dir, "index.html");
                if (File.Exists(index))
                {
                    string html = File.ReadAllText(index);
                    if (!html.Contains("width:100vw"))
                    {
                        int at = html.IndexOf("</head>", StringComparison.OrdinalIgnoreCase);
                        if (at < 0) at = html.IndexOf("<body", StringComparison.OrdinalIgnoreCase);
                        if (at < 0) html = Style + Script + html;
                        else html = html.Insert(at, Style);
                        int bodyEnd = html.LastIndexOf("</body>", StringComparison.OrdinalIgnoreCase);
                        if (bodyEnd >= 0) html = html.Insert(bodyEnd, Script);
                        else html = html + Script;
                        File.WriteAllText(index, html);
                        Debug.Log("[Handball] webgl viewport css injected into " + index);
                    }
                }
                else
                {
                    Debug.LogWarning("[Handball] no index.html in " + dir);
                }

                // the template may also size the canvas from its own stylesheet
                foreach (string css in new[] { Path.Combine(dir, "style.css"), Path.Combine(dir, "TemplateData", "style.css") })
                {
                    if (!File.Exists(css)) continue;
                    string body = File.ReadAllText(css);
                    if (body.Contains("width:100vw")) continue;
                    File.AppendAllText(css, "\nhtml,body{margin:0;padding:0;width:100%;height:100%;overflow:hidden}\ncanvas{width:100vw!important;height:100vh!important;object-fit:contain}\n");
                    Debug.Log("[Handball] webgl viewport css appended to " + css);
                }
            }
        }

        /// <summary>CLI entry point for CI: -executeMethod Handball.EditorTools.HandballBuild.CliBuildAndroid</summary>
        public static void CliBuildAndroid() { BuildAndroid(); }
        public static void CliBuildWebGL() { BuildWebGL(); }
    }
}
