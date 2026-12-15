using System.Collections;
using System.Linq;
using Fusion;
using PongalRush.Characters;
using PongalRush.Gameplay;
using PongalRush.Net;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Assert = NUnit.Framework.Assert;

namespace PongalRush.Tests
{
    /// <summary>Boots the village race through Fusion (Single mode = offline, same code as online) and drives it.</summary>
    public class ArenaPlayTests
    {
        [UnitySetUp]
        public IEnumerator Load()
        {
            Time.timeScale = 1;
            NetSession.StayOnShutdown = true;
            var start = NetSession.Begin(GameMode.Single);
            yield return new WaitUntil(() => start.IsCompleted);
            Assert.IsTrue(start.Result.Ok, "Offline session failed: " + start.Result.ShutdownReason);
            float limit = Time.realtimeSinceStartup + 20f;
            yield return new WaitUntil(() => (MatchManager.Instance != null && MatchManager.Instance.IsReady && MatchManager.Instance.Fighters.Count == 6) || Time.realtimeSinceStartup > limit);
            Assert.IsTrue(MatchManager.Instance != null && MatchManager.Instance.Fighters.Count == 6, "Race didn't start with 6 carts within 20 s");
        }

        [UnityTearDown]
        public IEnumerator Reset()
        {
            Time.timeScale = 1;
            PlayerInputSource.Clear();
            if (NetSession.Current != null) { var stop = NetSession.Current.Runner.Shutdown(); yield return new WaitUntil(() => stop.IsCompleted); }
            UnityEngine.SceneManagement.SceneManager.LoadScene(NetSession.MenuSceneName);
            yield return null; yield return null;
        }

        static IEnumerator WaitForPlaying(MatchManager m)
        {
            float limit = Time.realtimeSinceStartup + 15f;
            yield return new WaitUntil(() => m.State == MatchManager.Phase.Playing || Time.realtimeSinceStartup > limit);
            Assert.AreEqual(MatchManager.Phase.Playing, m.State, "Countdown never finished");
        }

        [UnityTest]
        public IEnumerator SixCartsOnTheGrid()
        {
            var m = MatchManager.Instance;
            Assert.AreEqual(MatchManager.Phase.Countdown, m.State);
            Assert.NotNull(m.Player, "local player's cart");
            Assert.Greater(TrackLayout.Length, 250f, "a proper village lap");
            Assert.IsTrue(m.Fighters.All(f => f.S.Lap == 0 && f.S.Cane == 0 && f.S.NextCp == TrackLayout.Checkpoints), "fresh race state");
            Assert.IsTrue(m.Fighters.All(f => f.S.TrackU > 0.9f), "everyone starts behind the line");
            Assert.AreEqual(6, m.Fighters.Select(f => Vector3.Distance(f.transform.position, Vector3.zero)).Distinct().Count(), "six different grid slots");
            yield return WaitForPlaying(m);
        }

        [UnityTest]
        public IEnumerator JoystickDrivesAndSteers()
        {
            var m = MatchManager.Instance;
            yield return WaitForPlaying(m);
            var me = m.Player; var start = me.transform.position;
            PlayerInputSource.TouchMove = new Vector2(0, 1);
            yield return new WaitForSeconds(1.5f);
            Assert.Greater(Vector3.Distance(start, me.transform.position), 6f, "the cart rolls forward");
            Assert.Greater(me.S.Speed, 6f);
            float yaw = me.S.Yaw;
            PlayerInputSource.TouchMove = new Vector2(1, 0);
            yield return new WaitForSeconds(0.5f);
            PlayerInputSource.TouchMove = Vector2.zero;
            Assert.Greater(Mathf.Abs(Mathf.DeltaAngle(yaw, me.S.Yaw)), 15f, "steering turns the cart");
        }

        /// <summary>Driving through a row of sugarcane fills the meter; BOOST spends it for a burst of speed.</summary>
        [UnityTest]
        public IEnumerator SugarcaneBoost()
        {
            var m = MatchManager.Instance;
            yield return WaitForPlaying(m);
            var me = m.Player;
            var drive = new Scripted();
            me.Net.ScriptedInput = drive;
            var pick = TrackLayout.Pickup(1);                     // middle of the first row
            float pu = TrackLayout.NearestGlobal(pick, out _);
            Teleport(me, TrackLayout.Point(pu - 14f / TrackLayout.Length) + Vector3.up * 0.3f, TrackLayout.Tangent(pu));
            var s = me.Net.State; s.TrackU = pu - 14f / TrackLayout.Length; s.Speed = 10f; me.Net.State = s;
            drive.Move = new Vector2(TrackLayout.Tangent(pu).x, TrackLayout.Tangent(pu).z);
            float limit = Time.realtimeSinceStartup + 4f;
            yield return new WaitUntil(() => me.S.Cane > 0 || Time.realtimeSinceStartup > limit);
            Assert.Greater(me.S.Cane, 0, $"picked up sugarcane (cart at {me.transform.position}, cane at {pick})");
            Assert.IsFalse(m.PickupReady(0) && m.PickupReady(1) && m.PickupReady(2), "a stalk from that row is gone for a while");
            drive.Dash = true;
            yield return new WaitForSeconds(0.1f);
            drive.Dash = false;
            yield return new WaitForSeconds(0.6f);
            Assert.Greater(me.S.Boosts, 0, "boosted");
            Assert.Greater(me.S.Speed, me.TopSpeed + 1f, "boost is faster than top speed");
        }

        /// <summary>A lap counts only after every arch: a skilled scripted driver completes lap 1.</summary>
        [UnityTest, Timeout(120000)]
        public IEnumerator LapCountsAfterAllArches()
        {
            var m = MatchManager.Instance;
            yield return WaitForPlaying(m);
            var me = m.Player;
            var brain = me.gameObject.AddComponent<BotBrain>(); brain.Skill = 1f;
            me.Net.ScriptedInput = brain;
            float limit = Time.realtimeSinceStartup + 80f;
            yield return new WaitUntil(() => me.S.Lap >= 2 || Time.realtimeSinceStartup > limit);
            Debug.Log($"[PV] Lap 1 in {m.Elapsed:0.0} s; arches {me.S.Checkpoints}, falls {me.S.Falls}, bumps {me.S.Bumps}, place {m.PlaceOf(me)}");
            Assert.GreaterOrEqual(me.S.Lap, 2, $"finished lap 1 (u {me.S.TrackU:0.00}, next arch {me.S.NextCp}, at {me.transform.position})");
            Assert.GreaterOrEqual(me.S.Checkpoints, TrackLayout.Checkpoints - 1, "passed every arch");
        }

        [UnityTest]
        public IEnumerator PondPutsYouBackOnTheRoad()
        {
            var m = MatchManager.Instance;
            yield return WaitForPlaying(m);
            var me = m.Player;
            me.Net.ScriptedInput = new Scripted();
            Teleport(me, new Vector3(TrackLayout.PondCentre.x, 1f, TrackLayout.PondCentre.y), Vector3.forward);
            float limit = Time.realtimeSinceStartup + 3f;
            yield return new WaitUntil(() => me.S.Falls > 0 || Time.realtimeSinceStartup > limit);
            Assert.Greater(me.S.Falls, 0, "splashed into the pond");
            limit = Time.realtimeSinceStartup + 3f;
            yield return new WaitUntil(() => me.S.Respawns > 0 || Time.realtimeSinceStartup > limit);
            yield return new WaitForSeconds(0.4f);
            Assert.Greater(me.S.Respawns, 0);
            Assert.IsTrue(me.OnRoad, $"back on the road (lateral {me.S.Lateral:0.0})");
            Assert.Greater(me.transform.position.y, -0.3f);
        }

        class Scripted : IFighterInput
        {
            public Vector2 Move; public bool Dash;
            public FighterCommand Read(Fighter self, float dt) => new FighterCommand { Move = Move, Dash = Dash };
        }

        static void Teleport(Fighter f, Vector3 pos, Vector3 forward)
        {
            var ncc = f.GetComponent<Fusion.NetworkCharacterController>();
            var rot = Quaternion.LookRotation(forward);
            ncc.Teleport(pos, rot);
            var s = f.Net.State; s.KnockVel = Vector3.zero; s.Yaw = rot.eulerAngles.y; s.TrackU = TrackLayout.NearestGlobal(pos, out s.Lateral); f.Net.State = s;
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator RaceEndsWithAPodium()
        {
            var m = MatchManager.Instance;
            PongalRush.Audio.GameAudio.Played.Clear();
            var brain = m.Player.gameObject.AddComponent<BotBrain>(); brain.Skill = 0.8f;
            m.Player.Net.ScriptedInput = brain;
            float limit = Time.realtimeSinceStartup + 260f;
            yield return new WaitUntil(() => m.State == MatchManager.Phase.Results || Time.realtimeSinceStartup > limit);
            Assert.AreEqual(MatchManager.Phase.Results, m.State, "No result after 260 s");
            yield return null; yield return null;
            var st = m.Standings;
            Debug.Log("[PV] Result: " + string.Join(", ", st.Select((f, i) => $"{i + 1}. {f.Net.Name}{(f.IsFinished ? $" {m.RaceTime(f):0.0}s" : $" lap {f.DisplayLap}")} (falls {f.S.Falls}, cane {f.S.Pickups}, boosts {f.S.Boosts}, bumps {f.S.Bumps})")));
            var played = PongalRush.Audio.GameAudio.Played;
            Debug.Log("[PV] Sounds played: " + string.Join(", ", played.OrderBy(x => x)) + " | music: " + PongalRush.Audio.GameAudio.CurrentMusic?.name);
            Assert.GreaterOrEqual(m.FinishCount, 3, "at least three carts finished");
            Assert.IsTrue(st[0].IsFinished && st[0].S.FinishOrder == 1, "the winner is first");
            foreach (var need in new[] { "PV_Count", "PV_Go", "PV_Pickup", "PV_Boost" }) Assert.IsTrue(played.Contains(need), "missing sound " + need);
            Assert.IsTrue(played.Contains(m.LocalPodium ? "PV_Victory" : "PV_Defeat"), "end-of-race jingle");
            Assert.AreEqual("PV_Battle", PongalRush.Audio.GameAudio.CurrentMusic?.name);
        }
    }
}
