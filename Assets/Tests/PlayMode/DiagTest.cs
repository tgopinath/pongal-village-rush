using System.Collections;
using System.Linq;
using Fusion;
using PongalRush.Gameplay;
using PongalRush.Net;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace PongalRush.Tests
{
    /// <summary>In-game screenshots of a real bot round (run by name).</summary>
    [Category("Diag"), Explicit("screenshots; run by name")]
    public class DiagTest
    {
        [UnityTest]
        public IEnumerator CaptureInGame()
        {
            NetSession.StayOnShutdown = true;
            var start = NetSession.Begin(GameMode.Single);
            yield return new WaitUntil(() => start.IsCompleted);
            yield return new WaitUntil(() => MatchManager.Instance != null && MatchManager.Instance.IsReady && MatchManager.Instance.Fighters.Count == 6);
            var m = MatchManager.Instance;
            yield return new WaitForSeconds(1.5f);
            yield return Shot("village_ingame_countdown.png");
            yield return new WaitUntil(() => m.State == MatchManager.Phase.Playing);
            var brain = m.Player.gameObject.AddComponent<PongalRush.Characters.BotBrain>(); brain.Skill = 0.85f;
            m.Player.Net.ScriptedInput = brain;   // the local cart races too, so the camera has something to follow
            float[] times = { 4f, 14f, 30f, 48f };
            for (int i = 0; i < times.Length; i++)
            {
                yield return new WaitUntil(() => m.Elapsed >= times[i] || m.State != MatchManager.Phase.Playing);
                yield return Shot($"village_ingame_{i + 1}.png");
            }
            var stop = NetSession.Current.Runner.Shutdown();
            yield return new WaitUntil(() => stop.IsCompleted);
        }

        /// <summary>A whole bot race, logged every 10 s: lap, position on the track, speed, sugarcane, falls.</summary>
        [UnityTest]
        public IEnumerator BotDiag()
        {
            NetSession.StayOnShutdown = true;
            var start = NetSession.Begin(GameMode.Single);
            yield return new WaitUntil(() => start.IsCompleted);
            yield return new WaitUntil(() => MatchManager.Instance != null && MatchManager.Instance.IsReady && MatchManager.Instance.Fighters.Count == 6);
            var m = MatchManager.Instance;
            var brain = m.Player.gameObject.AddComponent<PongalRush.Characters.BotBrain>(); brain.Skill = 0.7f;
            m.Player.Net.ScriptedInput = brain;
            yield return new WaitUntil(() => m.State == MatchManager.Phase.Playing);
            float next = 0;
            while (m.State == MatchManager.Phase.Playing && m.Elapsed < 245)
            {
                if (m.Elapsed >= next)
                {
                    next += 10;
                    var line = $"[PV] t={m.Elapsed:0} ";
                    foreach (var f in m.Standings)
                        line += $"| {f.Net.Name} L{f.S.Lap} u{f.S.TrackU:0.00} lat{f.S.Lateral:0} v{f.S.Speed:0} cane{f.S.Cane}/{f.S.Pickups} falls{f.S.Falls} bumps{f.S.Bumps}{(f.IsFinished ? " FIN" : "")} ";
                    Debug.Log(line);
                }
                yield return null;
            }
            Debug.Log($"[PV] Diag end: {m.State}");
            var stop = NetSession.Current.Runner.Shutdown();
            yield return new WaitUntil(() => stop.IsCompleted);
        }

        static IEnumerator Shot(string file)
        {
            yield return null;
            var cam = Camera.main;
            var canvases = Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None);
            foreach (var c in canvases) { c.renderMode = RenderMode.ScreenSpaceCamera; c.worldCamera = cam; c.planeDistance = 1f; }
            Canvas.ForceUpdateCanvases();
            var rt = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            cam.targetTexture = rt; cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0); tex.Apply();
            cam.targetTexture = null; RenderTexture.active = null;
            foreach (var c in canvases) c.renderMode = RenderMode.ScreenSpaceOverlay;
            System.IO.Directory.CreateDirectory("Documentation/Screenshots");
            System.IO.File.WriteAllBytes("Documentation/Screenshots/" + file, tex.EncodeToPNG());
            Debug.Log($"[PV] Captured {file}");
            Object.Destroy(tex); rt.Release();
        }
    }
}
