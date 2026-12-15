using System;
using System.IO;
using System.Linq;
using PongalRush.Characters;
using PongalRush.Gameplay;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace PongalRush.EditorTools
{
    /// <summary>Batch builds and art screenshots. See Tools/unity.sh.</summary>
    public static class BuildScript
    {
        [MenuItem("Pongal Village Rush/Build Android APK")]
        public static void BuildAndroidApk()
        {
            ProjectSetup.Apply();
            string output = $"Builds/Android/PongalRush-{PlayerSettings.bundleVersion}.apk";
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output)));
            EditorUserBuildSettings.buildAppBundle = false;
            PlayerSettings.Android.useCustomKeystore = false; // debug key: sideload/testing only
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
                locationPathName = output,
                target = BuildTarget.Android,
                targetGroup = BuildTargetGroup.Android,
                options = BuildOptions.None
            });
            var s = report.summary;
            Debug.Log($"[PV] Build {s.result}: {s.outputPath} ({s.totalSize / (1024f * 1024f):0.0} MB, {s.totalErrors} errors, {s.totalTime})");
            if (Application.isBatchMode) EditorApplication.Exit(s.result == BuildResult.Succeeded ? 0 : 1);
        }

        /// <summary>macOS build used as a headless host for two-player tests: run with -batchmode -nographics -kkHost &lt;session&gt;.</summary>
        public static void BuildMacHost()
        {
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
                locationPathName = "Builds/MacHost/PongalHost.app",
                target = BuildTarget.StandaloneOSX,
                targetGroup = BuildTargetGroup.Standalone,
                options = BuildOptions.None
            });
            Debug.Log($"[PV] Mac host build {report.summary.result}");
            if (Application.isBatchMode) EditorApplication.Exit(report.summary.result == BuildResult.Succeeded ? 0 : 1);
        }

        /// <summary>Diagnostics: strip components of the types named in -wbStrip a,b,c from the arena scene, then build the Mac host.</summary>
        public static void BuildMacHostStripped()
        {
            var args = System.Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-wbStrip");
            var names = i >= 0 ? args[i + 1].Split(',') : new string[0];
            var scene = EditorSceneManager.OpenScene(ProjectSetup.ArenaScene);
            int n = 0;
            foreach (var c in Object.FindObjectsByType<Component>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (c != null && names.Contains(c.GetType().Name)) { Object.DestroyImmediate(c); n++; }
            int g = Array.IndexOf(args, "-wbStripGo");
            var gos = g >= 0 ? args[g + 1].Split(',') : new string[0];
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (t != null && gos.Contains(t.name)) { Object.DestroyImmediate(t.gameObject); n++; }
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"[PV] Stripped {n} component(s)/object(s): {string.Join(",", names)} {string.Join(",", gos)}");
            BuildMacHost();
        }

        /// <summary>Renders the arena with placeholder fighters from three angles into Documentation/Screenshots.</summary>
        [MenuItem("Pongal Village Rush/Capture Screenshots")]
        public static void CaptureScreenshots()
        {
            try
            {
                EditorSceneManager.OpenScene(ProjectSetup.ArenaScene);
                var match = Object.FindAnyObjectByType<MatchManager>();
                // six carts on the grid
                for (int i = 0; i < 6; i++)
                {
                    var p = PongalRush.Gameplay.TrackLayout.GridPosition(i, out var rot);
                    var f = (Component)PrefabUtility.InstantiatePrefab(match.SeatPrefabs[i]);
                    f.transform.SetPositionAndRotation(p - Vector3.up * 0.15f, rot);
                }
                var cam = Camera.main;
                Directory.CreateDirectory("Documentation/Screenshots");
                var g = PongalRush.Gameplay.TrackLayout.GridPosition(4, out var gr); Vector3 fwd = gr * Vector3.forward;
                Shot(cam, g - fwd * 7.5f + Vector3.up * 4.2f, g + fwd * 5f + Vector3.up, "village_grid.png"); // warm-up
                Shot(cam, g - fwd * 7.5f + Vector3.up * 4.2f, g + fwd * 5f + Vector3.up, "village_grid.png");
                Shot(cam, new Vector3(0, 95, -105), new Vector3(0, 0, -5), "village_overview.png");
                Shot(cam, new Vector3(-6, 7, -42), new Vector3(2, 1.5f, -60), "village_square.png");
                var b = PongalRush.Gameplay.TrackLayout.Point(PongalRush.Gameplay.TrackLayout.BridgeU);
                Shot(cam, b + new Vector3(14, 8, -10), b, "village_bridge.png");
                var mk = PongalRush.Gameplay.TrackLayout.Point(0.57f); var mt = PongalRush.Gameplay.TrackLayout.Tangent(0.57f);
                Shot(cam, mk - mt * 14 + Vector3.up * 5, mk + mt * 6 + Vector3.up, "village_market.png");
                var st = PongalRush.Gameplay.TrackLayout.Point(0.8f); var stt = PongalRush.Gameplay.TrackLayout.Tangent(0.8f);
                Shot(cam, st - stt * 14 + Vector3.up * 5, st + stt * 6 + Vector3.up, "village_street.png");
                Shot(cam, new Vector3(28, 9, 5), new Vector3(28, -1, 25), "village_pond.png");
                Debug.Log("[PV] Screenshots written.");
                if (Application.isBatchMode) EditorApplication.Exit(0);
            }
            catch (Exception e) { Debug.LogException(e); if (Application.isBatchMode) EditorApplication.Exit(1); }
        }

        static void Shot(Camera cam, Vector3 pos, Vector3 look, string file)
        {
            cam.transform.position = pos;
            cam.transform.rotation = Quaternion.LookRotation(look - pos);
            var rt = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0); tex.Apply();
            File.WriteAllBytes(Path.Combine("Documentation/Screenshots", file), tex.EncodeToPNG());
            cam.targetTexture = null; RenderTexture.active = null;
            Object.DestroyImmediate(rt); Object.DestroyImmediate(tex);
        }
    }
}
