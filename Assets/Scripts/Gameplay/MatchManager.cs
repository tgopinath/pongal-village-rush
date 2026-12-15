using System;
using System.Collections.Generic;
using System.Linq;
using Fusion;
using PongalRush.Characters;
using UnityEngine;

namespace PongalRush.Gameplay
{
    /// <summary>
    /// Race flow, run by the host: (online) wait for players → grid and countdown → 3 laps round the village → podium →
    /// next race. Bots fill the grid to six. Also runs the sugarcane pickups (taken / back after a few seconds),
    /// cart-to-cart bumps and the finishing order. The race ends when every player has finished, 25 s after the winner
    /// crosses the line, or after 4 minutes. Phase, timers, pickups and the finishing order are networked; every phone
    /// keeps a local list of racers for the HUD, camera and effects. Offline play runs the same code in Fusion Single mode.
    /// </summary>
    public class MatchManager : NetworkBehaviour, IPlayerJoined, IPlayerLeft
    {
        public static MatchManager Instance { get; private set; }

        public enum Phase { Waiting, Countdown, Playing, Results }

        public NetworkFighter[] SeatPrefabs;     // six villagers, each with their own cart colour
        public int ArenaSize = 6;
        public float WaitSeconds = 8f;
        public float CountdownSeconds = 4f;
        public float ResultsSeconds = 9f;
        public float RoundSeconds = 240f;
        public float AfterWinnerSeconds = 20f;
        public Vector3 ArenaCentre;
        public GameObject[] PickupViews;         // sugarcane stalks on the road (index = pickup)

        [Networked] public Phase State { get; set; }
        [Networked] public TickTimer Timer { get; set; }
        [Networked] public int Round { get; set; }
        [Networked] public int PlayingStartTick { get; set; }
        [Networked] public int FinishCount { get; set; }
        [Networked] public int FirstFinishTick { get; set; }
        [Networked, Capacity(TrackLayout.PickupCount)] public NetworkArray<int> PickupBack => default;   // tick when a taken pickup returns (0 = ready)

        public float ElapsedAt(float time)
        {
            if (!IsReady || PlayingStartTick <= 0 || State is Phase.Waiting or Phase.Countdown) return 0f;
            return Mathf.Max(0f, time - PlayingStartTick * Runner.DeltaTime);
        }
        public float Elapsed => IsReady && Runner != null ? ElapsedAt(Runner.Tick * Runner.DeltaTime) : 0f;
        public float TimeLeft => Mathf.Max(0, RoundSeconds - Elapsed);
        public bool IsReady => Object != null && Object.IsValid;
        public float CountdownLeft => IsReady ? (Timer.RemainingTime(Runner) ?? 0f) : 0f;
        public Fighter Player => _fighters.FirstOrDefault(f => f != null && f.IsLocalPlayer);
        public bool IsPlaying => IsReady && State == Phase.Playing;
        public IReadOnlyList<Fighter> Fighters => _fighters;
        public int HumanCount => Runner != null ? Runner.ActivePlayers.Count() : 1;
        public bool IsHost => Runner != null && Runner.IsServer;
        /// <summary>Racers in race order (finished first by finishing order, then by progress).</summary>
        public List<Fighter> Standings => _fighters.Where(f => f != null).OrderByDescending(f => f.Progress).ToList();
        public int PlaceOf(Fighter f) => Standings.IndexOf(f) + 1;
        /// <summary>This phone's racer won.</summary>
        public bool LocalWon => IsReady && State == Phase.Results && Player != null && PlaceOf(Player) == 1;
        public bool LocalPodium => IsReady && State == Phase.Results && Player != null && PlaceOf(Player) <= 3;
        public float RaceTime(Fighter f) => f.S.Finished ? f.S.FinishTime - PlayingStartTick * Runner.DeltaTime : Elapsed;
        public bool PickupReady(int i) => IsReady && PickupBack[i] == 0;

        public event Action<Fighter> FighterSpawned;
        public event Action RaceOver;
        public event Action Go;

        static readonly List<Fighter> _fighters = new();
        static readonly string[] BotNames = { "Kavya", "Arun", "Meena", "Selvi", "Karthik", "Priya", "Murugan", "Divya", "Senthil", "Lakshmi" };
        Phase _lastPhase = (Phase)(-1);
        bool _restartRequested;

        void Awake() => Instance = this;

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            _fighters.Clear();
        }

        public static void Register(NetworkFighter nf)
        {
            if (!_fighters.Contains(nf.Fighter)) _fighters.Add(nf.Fighter);
            if (Instance != null) Instance.FighterSpawned?.Invoke(nf.Fighter);
        }

        public static void Unregister(NetworkFighter nf) => _fighters.Remove(nf.Fighter);

        // -------------------------------------------------------------- host
        public override void Spawned()
        {
            if (!HasStateAuthority) return;
            if (Runner.IsSinglePlayer) StartRound();
            else { State = Phase.Waiting; Timer = TickTimer.CreateFromSeconds(Runner, WaitSeconds); }
        }

        public void PlayerJoined(PlayerRef player) { if (HasStateAuthority) Debug.Log($"[PV] Player joined: {player} (humans now {HumanCount})"); }

        public void PlayerLeft(PlayerRef player)
        {
            if (!HasStateAuthority) return;
            Debug.Log($"[PV] Player left: {player}");
            foreach (var f in _fighters)
                if (f != null && f.Net != null && f.Net.Object.InputAuthority == player) { f.Net.Object.RemoveInputAuthority(); f.Net.MakeBot(0.6f); }
        }

        public void RequestRestart() { if (HasStateAuthority) _restartRequested = true; }

        /// <summary>Host: next place on the podium.</summary>
        public int TakeFinishPlace()
        {
            FinishCount++;
            if (FinishCount == 1) FirstFinishTick = Runner.Tick;
            return FinishCount;
        }

        public void TakePickup(int i) { if (HasStateAuthority) PickupBack.Set(i, Runner.Tick + Mathf.RoundToInt(TrackLayout.PickupRespawn / Runner.DeltaTime)); }

        void StartRound()
        {
            foreach (var f in _fighters.ToArray())
                if (f != null && f.Net != null) Runner.Despawn(f.Net.Object);

            var seats = new List<(PlayerRef owner, string name, bool bot)>();
            foreach (var p in Runner.ActivePlayers.OrderBy(p => p.RawEncoded))
                if (seats.Count < ArenaSize) seats.Add((p, $"Player {seats.Count + 1}", false));
            int botIndex = UnityEngine.Random.Range(0, BotNames.Length);
            while (seats.Count < ArenaSize) seats.Add((PlayerRef.None, BotNames[botIndex++ % BotNames.Length], true));
            // humans start at the back of the grid, bots in front (so there's someone to chase)
            var order = seats.Select((s, i) => (s, i)).OrderBy(x => x.s.bot ? 0 : 1).ThenBy(x => x.i).ToList();
            for (int g = 0; g < order.Count; g++)
                Spawn(SeatPrefabs[order[g].i % SeatPrefabs.Length], order[g].s.owner, order[g].s.name, order[g].s.bot, order[g].i, g);

            for (int i = 0; i < TrackLayout.PickupCount; i++) PickupBack.Set(i, 0);
            FinishCount = 0; FirstFinishTick = 0; PlayingStartTick = 0;
            Round++;
            State = Phase.Countdown;
            Timer = TickTimer.CreateFromSeconds(Runner, CountdownSeconds);
            Debug.Log($"[PV] Round {Round}: {HumanCount} player(s) + {ArenaSize - Mathf.Min(HumanCount, ArenaSize)} bot(s), lap {TrackLayout.Length:0} m");
        }

        void Spawn(NetworkFighter prefab, PlayerRef owner, string name, bool bot, int slot, int gridSlot)
        {
            var at = TrackLayout.GridPosition(gridSlot, out var rot);
            PlayerRef? input = owner == PlayerRef.None ? null : owner;
            Runner.Spawn(prefab, at, rot, input, (r, o) =>
            {
                var nf = o.GetComponent<NetworkFighter>();
                nf.Name = name; nf.IsBot = bot; nf.Slot = slot;
                var f = nf.GetComponent<Fighter>();
                f.S = default; f.InitOnGrid(gridSlot);
                nf.State = f.S;
            });
        }

        public override void FixedUpdateNetwork()
        {
            if (!HasStateAuthority) return;
            switch (State)
            {
                case Phase.Waiting:
                    if ((Timer.ExpiredOrNotRunning(Runner) && HumanCount >= PongalRush.Net.NetSession.RequiredHumans) || HumanCount >= ArenaSize) StartRound();
                    break;
                case Phase.Countdown:
                    if (Timer.Expired(Runner)) { State = Phase.Playing; PlayingStartTick = Runner.Tick; }
                    break;
                case Phase.Playing:
                    for (int i = 0; i < TrackLayout.PickupCount; i++)
                        if (PickupBack[i] != 0 && Runner.Tick >= PickupBack[i]) PickupBack.Set(i, 0);
                    BumpCarts();
                    bool allDone = _fighters.All(f => f == null || f.IsFinished);
                    bool afterWinner = FirstFinishTick > 0 && (Runner.Tick - FirstFinishTick) * Runner.DeltaTime > AfterWinnerSeconds;
                    if (allDone || afterWinner || Elapsed >= RoundSeconds)
                    {
                        State = Phase.Results;
                        Timer = TickTimer.CreateFromSeconds(Runner, ResultsSeconds);
                        var st = Standings;
                        Debug.Log($"[PV] Round {Round} over after {Elapsed:0} s: " + string.Join(", ", st.Select((f, i) => $"{i + 1}. {f.Net.Name}{(f.IsFinished ? $" {RaceTime(f):0.0}s" : $" (lap {f.DisplayLap})")}")));
                    }
                    break;
                case Phase.Results:
                    if (_restartRequested || (!Runner.IsSinglePlayer && Timer.Expired(Runner))) { _restartRequested = false; StartRound(); }
                    break;
            }
        }

        /// <summary>Host: carts that touch bounce apart.</summary>
        void BumpCarts()
        {
            for (int a = 0; a < _fighters.Count; a++)
                for (int b = a + 1; b < _fighters.Count; b++)
                {
                    var fa = _fighters[a]; var fb = _fighters[b];
                    if (fa == null || fb == null || fa.IsRespawning || fb.IsRespawning) continue;
                    Vector3 d = fb.transform.position - fa.transform.position; d.y = 0;
                    if (d.sqrMagnitude > 1.9f * 1.9f || Mathf.Abs(fa.transform.position.y - fb.transform.position.y) > 1.2f) continue;
                    Vector3 n = d.sqrMagnitude > 0.001f ? d.normalized : fa.transform.right;
                    Vector3 va = fa.Forward * fa.S.Speed + fa.S.KnockVel, vb = fb.Forward * fb.S.Speed + fb.S.KnockVel;
                    if (Vector3.Dot(vb - va, n) > -0.5f) continue;   // only when actually closing in on each other
                    fa.Bump(-n, 3.5f); fb.Bump(n, 3.5f);
                }
        }

        // -------------------------------------------------------------- every peer
        public override void Render()
        {
            if (PickupViews != null)
            {
                float t = Time.time;
                for (int i = 0; i < PickupViews.Length && i < TrackLayout.PickupCount; i++)
                {
                    var v = PickupViews[i]; if (v == null) continue;
                    bool show = PickupReady(i) && State != Phase.Results;
                    if (v.activeSelf != show) v.SetActive(show);
                    if (show) v.transform.SetPositionAndRotation(TrackLayout.Pickup(i) + Vector3.up * (Mathf.Sin(t * 3f + i) * 0.12f - 0.5f), Quaternion.Euler(0, t * 120f + i * 40f, 0));
                }
            }
            if (State == _lastPhase) return;
            var prev = _lastPhase; _lastPhase = State;
            if (State == Phase.Playing && prev == Phase.Countdown) Go?.Invoke();
            if (State != Phase.Results) return;
            var st = Standings;
            for (int i = 0; i < st.Count; i++)
            {
                var anim = st[i].GetComponentInChildren<FighterAnimator>();
                if (anim == null) continue;
                if (i < 3) anim.PlayVictory(); else anim.PlayDefeat();
            }
            RaceOver?.Invoke();
        }
    }
}
