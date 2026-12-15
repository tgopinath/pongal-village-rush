using System;
using Fusion;
using PongalRush.Gameplay;
using UnityEngine;

namespace PongalRush.Characters
{
    /// <summary>What a driver (player or bot) wants this tick.</summary>
    public struct FighterCommand
    {
        public Vector2 Move;   // world-space wanted direction (x = right, y = forward), camera already applied; zero = keep going straight
        public bool Dash;      // BOOST: pressed this tick (spends one sugarcane)
        public bool Hop;       // HOP: pressed this tick
        public bool Brake;     // bots: slow right down (waiting for the bullock cart)
    }

    public interface IFighterInput
    {
        FighterCommand Read(Fighter self, float dt);
    }

    /// <summary>
    /// A racer's networked state (the host is the authority; your own cart is predicted on your phone).
    /// Counters drive animation, effects and sound on every phone.
    /// </summary>
    public struct FighterState : INetworkStruct
    {
        public Vector3 KnockVel;
        public float Yaw, Speed, VerticalVel, BoostTimer, Stun, Respawn, TrackU, Lateral, WrongWay, FinishTime, GroundedGrace;
        public int Cane, Lap, NextCp, FinishOrder, Slot;
        public NetworkBool Grounded, Finished;
        public int Boosts, Hops, Pickups, Bumps, Checkpoints, Laps, Falls, Respawns;
    }

    /// <summary>
    /// One Pongal Village Rush racer: a villager in a fictional wooden racing cart. The cart rolls forward by itself;
    /// the stick steers (turn rate grows with speed, pull back to slow right down), BOOST spends a sugarcane for a burst,
    /// HOP is a small jump. Grass and the pond-side mud slow you; falling into the pond or the canal puts you back at the
    /// last arch. Laps count only when every checkpoint arch was passed in order. Driven once per network tick by
    /// <see cref="NetworkFighter"/>.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class Fighter : MonoBehaviour
    {
        public const int PlayerLayer = 8;
        public const int MaxCane = 3;

        [Header("Driving")]
        public float TopSpeed = 15f;
        public float BoostSpeed = 23f;
        public float GrassSpeed = 8.5f;
        public float MudSpeed = 6f;
        public float Accel = 9f, Brake = 18f;
        public float TurnRate = 115f;
        public float Gravity = -24f;
        public float BoostSeconds = 1.6f;
        public float HopSpeed = 6.5f;

        public string DisplayName = "Player";
        public Color TeamColour = Color.white;

        public FighterState S;
        public NetworkFighter Net { get; internal set; }

        public bool IsFinished => S.Finished;
        public bool IsRespawning => S.Respawn > 0;
        public bool IsEliminated => false;
        public bool IsBoosting => S.BoostTimer > 0;
        public bool IsGrounded => S.Grounded || S.GroundedGrace > 0f;
        public bool OnRoad => Mathf.Abs(S.Lateral) < TrackLayout.RoadHalfWidth + 0.3f;
        public float PlanarSpeed => Mathf.Abs(S.Speed);
        public float MoveSpeed => TopSpeed;
        /// <summary>Race progress in laps (lap count + fraction of the current lap), for placings.</summary>
        public float Progress => S.Finished ? 100f - S.FinishOrder : S.Lap - 1 + S.TrackU;
        public int DisplayLap => Mathf.Clamp(S.Lap, 1, TrackLayout.Laps);
        public bool IsLocalPlayer => Net != null && Net.Object != null && Net.Object.HasInputAuthority;
        public Vector3 Forward => Quaternion.Euler(0, S.Yaw, 0) * Vector3.forward;

        public event Action<Fighter> Boosted, Hopped, Picked, Bumped, Checkpoint, LapDone, Fell, Respawned, Finished;

        CharacterController _cc;
        NetworkCharacterController _ncc;

        void Awake() { _cc = GetComponent<CharacterController>(); _ncc = GetComponent<NetworkCharacterController>(); }

        /// <summary>One tick. 'time' is network time (the bullock cart); 'authority' = host (pickups, bumps, finishing order).</summary>
        public void Simulate(FighterCommand cmd, float dt, bool authority, float time)
        {
            S.Stun = Mathf.Max(0, S.Stun - dt);
            S.BoostTimer = Mathf.Max(0, S.BoostTimer - dt);
            S.GroundedGrace = S.Grounded ? 0.1f : Mathf.Max(0, S.GroundedGrace - dt);

            // ---- fell in: a short pause, then back at the last arch
            if (S.Respawn > 0)
            {
                S.Respawn -= dt;
                if (S.Respawn <= 0) DoRespawn();
                return;
            }

            // ---- steering and speed
            bool finished = S.Finished;
            Vector2 stick = finished ? Vector2.zero : cmd.Move;
            float want = TopSpeed;
            if (stick.sqrMagnitude > 0.04f)
            {
                float target = Mathf.Atan2(stick.x, stick.y) * Mathf.Rad2Deg;
                float delta = Mathf.DeltaAngle(S.Yaw, target);
                if (Mathf.Abs(delta) > 125f) want = 3f;                                  // pulling back: slow right down to turn round
                float rate = TurnRate * Mathf.Lerp(0.45f, 1f, Mathf.Clamp01(Mathf.Abs(S.Speed) / 8f)) * Mathf.Clamp01(stick.magnitude * 1.4f);
                S.Yaw += Mathf.Clamp(delta, -rate * dt, rate * dt);
            }
            if (cmd.Dash && S.Cane > 0 && !finished && S.BoostTimer <= 0.2f) { S.Cane--; S.BoostTimer = BoostSeconds; S.Boosts++; }
            if (cmd.Hop && IsGrounded && !finished) { S.VerticalVel = HopSpeed; S.Grounded = false; S.GroundedGrace = 0; S.Hops++; }

            float u = TrackLayout.Nearest(transform.position, S.TrackU, out float lateral);
            S.Lateral = lateral;
            bool offRoad = Mathf.Abs(lateral) > TrackLayout.RoadHalfWidth + 0.3f && !TrackLayout.OnBridge(u);
            if (offRoad) want = Mathf.Min(want, GrassSpeed);
            if (TrackLayout.InMud(u, lateral)) want = Mathf.Min(want, MudSpeed);
            if (S.BoostTimer > 0) want = BoostSpeed;
            if (cmd.Brake) want = Mathf.Min(want, 2f);
            if (finished) want = 0f;
            if (S.Stun > 0) want = Mathf.Min(want, 2f);
            S.Speed = Mathf.MoveTowards(S.Speed, want, (S.Speed > want ? Brake : (S.BoostTimer > 0 ? Accel * 3f : Accel)) * dt);

            // ---- the bullock cart crossing the market street: carts bounce off it (the bullocks never get hurt)
            Vector3 bp = TrackLayout.BullockPose(time, out Vector3 bf);
            Vector3 rel = transform.position - bp; rel.y = 0;
            float along = Mathf.Clamp(Vector3.Dot(rel, bf), -TrackLayout.BullockLength + 1.2f, 1.2f);
            Vector3 closest = bp + bf * along; Vector3 off = transform.position - closest; off.y = 0;
            if (off.magnitude < TrackLayout.BullockRadius + 0.6f)
            {
                Vector3 away = off.sqrMagnitude > 0.01f ? off.normalized : -Forward;
                if (Vector3.Dot(S.KnockVel, away) < 4f) { S.KnockVel = away * 7f; S.Speed *= 0.3f; S.Stun = 0.5f; S.Bumps++; }
            }

            // ---- move
            S.KnockVel = Vector3.MoveTowards(S.KnockVel, Vector3.zero, (3f * S.KnockVel.magnitude + 1f) * dt);
            if (IsGrounded && S.VerticalVel < 0) S.VerticalVel = -2f;
            S.VerticalVel += Gravity * dt;
            transform.rotation = Quaternion.Euler(0, S.Yaw, 0);
            var flags = _cc.Move((Forward * S.Speed + S.KnockVel + Vector3.up * S.VerticalVel) * dt);
            S.Grounded = _cc.isGrounded;
            if ((flags & CollisionFlags.Sides) != 0 && S.Speed > 6f) { S.Speed *= 0.7f; }

            // ---- laps and checkpoints (in order)
            float prev = S.TrackU;
            S.TrackU = u;
            int n = TrackLayout.Checkpoints;
            if (S.NextCp < n)
            {
                float cu = TrackLayout.CheckpointU(S.NextCp);
                if (prev < cu && u >= cu && u - prev < 0.2f) { S.NextCp++; S.Checkpoints++; }
            }
            else if (prev > 0.85f && u < 0.15f)
            {
                // crossed the start/finish line
                S.Lap++; S.NextCp = 1; S.Laps++;
                if (S.Lap > TrackLayout.Laps && !S.Finished)
                {
                    S.Finished = true; S.FinishTime = time;
                    if (authority) S.FinishOrder = MatchManager.Instance != null ? MatchManager.Instance.TakeFinishPlace() : 1;
                }
            }

            // wrong way: driving against the road for a while
            float dir = Vector3.Dot(Forward, TrackLayout.Tangent(u));
            S.WrongWay = dir < -0.3f && S.Speed > 2f ? S.WrongWay + dt : Mathf.Max(0, S.WrongWay - dt * 2f);

            // ---- fell into the pond or the canal (or out of the world)
            if (transform.position.y < -0.7f && (TrackLayout.InPond(transform.position) || TrackLayout.CanalDistance(transform.position.x, transform.position.z) < TrackLayout.CanalHalfWidth + 0.5f)
                || transform.position.y < -4f)
            {
                S.Respawn = 1.1f; S.Falls++; S.Speed = 0; S.KnockVel = Vector3.zero; S.BoostTimer = 0;
            }

            // ---- sugarcane (host decides who got it)
            if (authority && S.Cane < MaxCane && !finished)
            {
                var m = MatchManager.Instance;
                if (m != null)
                    for (int i = 0; i < TrackLayout.PickupCount; i++)
                    {
                        if (!m.PickupReady(i)) continue;
                        Vector3 d = TrackLayout.Pickup(i) - (transform.position + Vector3.up * 0.6f);
                        if (d.sqrMagnitude < TrackLayout.PickupRadius * TrackLayout.PickupRadius) { m.TakePickup(i); S.Cane++; S.Pickups++; break; }
                    }
            }
        }

        void DoRespawn()
        {
            // back at the last arch passed (or the start line)
            int last = S.NextCp == TrackLayout.Checkpoints || S.NextCp <= 1 ? 0 : S.NextCp - 1;
            float u = TrackLayout.CheckpointU(last) + 6f / TrackLayout.Length;
            var p = TrackLayout.RespawnPoint(u, out var rot);
            p += TrackLayout.Right(u) * ((S.Slot % 3) - 1) * 2.2f;
            S.Respawn = 0; S.Respawns++; S.Speed = 4f; S.Yaw = rot.eulerAngles.y; S.VerticalVel = 0; S.TrackU = u; S.Stun = 0;
            if (_ncc != null && Net != null && Net.Object != null && Net.Object.IsValid) _ncc.Teleport(p, rot);
            else { _cc.enabled = false; transform.SetPositionAndRotation(p, rot); _cc.enabled = true; }
        }

        /// <summary>Host: two carts touching bounce apart and lose a little speed.</summary>
        public void Bump(Vector3 away, float strength)
        {
            Edit((ref FighterState s) =>
            {
                if (Vector3.Dot(s.KnockVel, away) > strength * 0.6f) return;
                s.KnockVel += away * strength; s.Speed *= 0.88f; s.Bumps++;
            });
        }

        /// <summary>Host / spawn: place on the grid.</summary>
        public void InitOnGrid(int slot)
        {
            var p = TrackLayout.GridPosition(slot, out var rot);
            S.Yaw = rot.eulerAngles.y; S.TrackU = TrackLayout.NearestGlobal(p, out S.Lateral); S.NextCp = TrackLayout.Checkpoints; S.Lap = 0; S.Slot = slot;
        }

        delegate void StateEdit(ref FighterState s);

        void Edit(StateEdit edit)
        {
            bool net = Net != null && Net.Object != null && Net.Object.IsValid;
            if (net) S = Net.State;
            edit(ref S);
            if (net) Net.State = S;
        }

        // ---- replicated events (called by NetworkFighter.Render on every peer)
        internal void RaiseBoost() => Boosted?.Invoke(this);
        internal void RaiseHop() => Hopped?.Invoke(this);
        internal void RaisePick() => Picked?.Invoke(this);
        internal void RaiseBump() => Bumped?.Invoke(this);
        internal void RaiseCheckpoint() => Checkpoint?.Invoke(this);
        internal void RaiseLap() => LapDone?.Invoke(this);
        internal void RaiseFell() => Fell?.Invoke(this);
        internal void RaiseRespawn() => Respawned?.Invoke(this);
        internal void RaiseFinished() => Finished?.Invoke(this);
    }
}
