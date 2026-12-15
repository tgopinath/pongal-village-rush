using Fusion;
using PongalRush.Gameplay;
using UnityEngine;

namespace PongalRush.Characters
{
    /// <summary>Per-tick player input sent to the host. Move is world-space (camera already applied).</summary>
    public struct KKInput : INetworkInput
    {
        public const int Boost = 0, Hop = 1;
        public Vector2 Move;
        public NetworkButtons Buttons;
    }

    /// <summary>
    /// Fusion side of a racer. The host simulates everyone (bots too); a player's own phone predicts its cart.
    /// Fires one-shot events (boost, hop, sugarcane, bump, arch, lap, fall, respawn, finish) from replicated counters on every phone.
    /// </summary>
    [RequireComponent(typeof(Fighter))]
    public class NetworkFighter : NetworkBehaviour
    {
        [Networked] public FighterState State { get; set; }
        [Networked] public NetworkButtons PrevButtons { get; set; }
        [Networked] public NetworkString<_16> Name { get; set; }
        [Networked] public NetworkBool IsBot { get; set; }
        [Networked] public int Slot { get; set; }

        public Fighter Fighter { get; private set; }
        public BotBrain Bot { get; set; }
        /// <summary>Host-side scripted controller (tests); overrides player input and the bot when set.</summary>
        public IFighterInput ScriptedInput { get; set; }

        public Transform Visual;          // cart + driver
        public GameObject TeamRing;

        FighterState _seen;
        bool _finishedSeen;

        void Awake()
        {
            Fighter = GetComponent<Fighter>();
            Fighter.Net = this;
        }

        public override void Spawned()
        {
            Fighter.S = State;
            _seen = State;
            Fighter.DisplayName = Object.HasInputAuthority ? "You" : Name.ToString();
            if (HasStateAuthority && IsBot && Bot == null) MakeBot(Random.Range(0.55f, 0.9f));
            MatchManager.Register(this);
        }

        public override void Despawned(NetworkRunner runner, bool hasState) => MatchManager.Unregister(this);

        public void MakeBot(float skill)
        {
            IsBot = true;
            Bot = GetComponent<BotBrain>();
            if (Bot == null) Bot = gameObject.AddComponent<BotBrain>();
            Bot.Skill = skill;
            Fighter.TopSpeed = 15f * Mathf.Lerp(0.9f, 1.0f, skill);   // weaker bots are a little slower
        }

        public override void FixedUpdateNetwork()
        {
            var match = MatchManager.Instance;
            ArenaSync.PoseForTick(Runner);

            var s = State;
            FighterCommand cmd = default;
            if (HasStateAuthority && ScriptedInput != null)
            {
                Fighter.S = s;
                cmd = ScriptedInput.Read(Fighter, Runner.DeltaTime);
            }
            else if (GetInput(out KKInput input))
            {
                cmd.Move = Vector2.ClampMagnitude(input.Move, 1f);
                cmd.Dash = input.Buttons.WasPressed(PrevButtons, KKInput.Boost);
                cmd.Hop = input.Buttons.WasPressed(PrevButtons, KKInput.Hop);
                PrevButtons = input.Buttons;
            }
            else if (HasStateAuthority && Bot != null)
            {
                Fighter.S = s;
                cmd = Bot.Read(Fighter, Runner.DeltaTime);
            }

            if (match == null || !match.IsPlaying) { Fighter.S = s; return; }

            Fighter.S = s;
            Fighter.Simulate(cmd, Runner.DeltaTime, HasStateAuthority, Runner.Tick * Runner.DeltaTime);
            State = Fighter.S;
        }

        public override void Render()
        {
            var s = State;
            Fighter.S = s;
            string want = Object.HasInputAuthority ? "You" : Name.ToString();
            if (Fighter.DisplayName != want) Fighter.DisplayName = want;

            if (s.Boosts > _seen.Boosts) Fighter.RaiseBoost();
            if (s.Hops > _seen.Hops) Fighter.RaiseHop();
            if (s.Pickups > _seen.Pickups) Fighter.RaisePick();
            if (s.Bumps > _seen.Bumps) Fighter.RaiseBump();
            if (s.Checkpoints > _seen.Checkpoints) Fighter.RaiseCheckpoint();
            if (s.Laps > _seen.Laps && s.Laps > 1 && !s.Finished) Fighter.RaiseLap();
            if (s.Falls > _seen.Falls) Fighter.RaiseFell();
            if (s.Respawns > _seen.Respawns) Fighter.RaiseRespawn();
            if (s.Finished && !_finishedSeen) { _finishedSeen = true; Fighter.RaiseFinished(); }
            if (!s.Finished) _finishedSeen = false;
            _seen.Boosts = Mathf.Max(_seen.Boosts, s.Boosts);
            _seen.Hops = Mathf.Max(_seen.Hops, s.Hops);
            _seen.Pickups = Mathf.Max(_seen.Pickups, s.Pickups);
            _seen.Bumps = Mathf.Max(_seen.Bumps, s.Bumps);
            _seen.Checkpoints = Mathf.Max(_seen.Checkpoints, s.Checkpoints);
            _seen.Laps = Mathf.Max(_seen.Laps, s.Laps);
            _seen.Falls = Mathf.Max(_seen.Falls, s.Falls);
            _seen.Respawns = Mathf.Max(_seen.Respawns, s.Respawns);
        }
    }
}
