using PongalRush.Gameplay;
using UnityEngine;

namespace PongalRush.Characters
{
    /// <summary>
    /// Pongal Village Rush bot driver (host only). Drives its own racing line (a home lane across the road that swings
    /// towards the inside of bends), drifts towards sugarcane ahead when that lane is clear, keeps to the outer half past
    /// the pond-side mud, waits for the bullock cart at the market crossing, and boosts on straights.
    /// Traffic: every tick it looks ahead for carts in its path and moves to a free side to pass, eases off behind a cart
    /// when there's no room, and keeps a cart's width away from carts alongside instead of squeezing them.
    /// Skill (0..1) sets how close to the racing line and top speed it drives and how well it uses boosts.
    /// </summary>
    public class BotBrain : MonoBehaviour, IFighterInput
    {
        [Range(0, 1)] public float Skill = 0.6f;

        // spread of home lanes by grid slot, so six carts don't all chase the same line
        static readonly float[] HomeLanes = { -2.4f, 2.4f, -0.8f, 0.8f, -1.6f, 1.6f };
        const float RoadEdge = 3.6f;      // furthest lane a bot drives (the road is ±4.5 m)
        const float PassGap = 2.7f;       // lateral distance kept when passing / running alongside (bumps start at 1.9 m)
        const float Alongside = 2.8f;     // along-track overlap that counts as side by side

        float _lane, _laneTarget, _think, _wobble, _home, _drift;
        bool _init;

        void Awake() { _wobble = Random.value * 10f; }

        public FighterCommand Read(Fighter self, float dt)
        {
            var cmd = new FighterCommand();
            var m = MatchManager.Instance;
            if (m == null || !m.IsPlaying || self.IsFinished || self.IsRespawning) return cmd;
            if (!_init)
            {
                _init = true;
                _home = HomeLanes[((self.S.Slot % HomeLanes.Length) + HomeLanes.Length) % HomeLanes.Length] + Random.Range(-0.3f, 0.3f);
                _lane = _laneTarget = self.S.Lateral;
            }
            Vector3 pos = self.transform.position;
            float u = self.S.TrackU, L = TrackLayout.Length;
            _think -= dt;

            if (_think <= 0)
            {
                _think = Mathf.Lerp(0.6f, 0.25f, Skill);
                // racing line: home lane, pulled towards the inside of the next bend (more so for skilled bots)
                _drift = Mathf.Clamp(_drift + Random.Range(-0.3f, 0.3f), -0.6f, 0.6f);
                float turn = SignedBend(u + 4f / L, 18f);
                float line = _home + _drift + Mathf.Clamp(turn / 50f, -1f, 1f) * Mathf.Lerp(0.6f, 1.6f, Skill);
                _laneTarget = line;
                // towards sugarcane ahead if not full and nobody is in the way
                if (self.S.Cane < Fighter.MaxCane)
                    for (int i = 0; i < TrackLayout.PickupCount; i++)
                    {
                        if (!m.PickupReady(i)) continue;
                        float pu = TrackLayout.Nearest(TrackLayout.Pickup(i), u, out float plat, 0.08f);
                        float ahead = TrackLayout.Wrap(pu - u) * L;
                        if (ahead > 4f && ahead < 30f && Mathf.Abs(plat - self.S.Lateral) < 4f && LaneFree(m, self, plat, -2f, ahead + 2f)
                            && Random.value < 0.5f + Skill * 0.5f) { _laneTarget = plat; break; }
                    }
                _laneTarget = Mathf.Clamp(_laneTarget, -RoadEdge, RoadEdge);
            }

            // ---- traffic (every tick): pass carts ahead, ease off when boxed in, don't squeeze carts alongside
            float want = _laneTarget;
            float mudAhead = TrackLayout.Wrap(TrackLayout.MudU - TrackLayout.MudHalfU - u) * L;
            bool mud = mudAhead < 25f || TrackLayout.InMud(u, -1f);
            float minLane = mud ? 0.8f : -RoadEdge;
            if (mud) want = Mathf.Max(want, 0.9f + Skill * 0.8f);
            float follow = float.MaxValue;
            float mySpeed = self.S.Speed, myLat = self.S.Lateral;
            float look = 5f + Mathf.Lerp(3f, 9f, Skill);
            bool cartAhead = false;

            foreach (var f in m.Fighters)
            {
                // ---- alongside: keep a cart's width between us; steer to our own side of them
                if (f == null || f == self || f.IsRespawning) continue;
                float gap = Gap(f.S.TrackU, u, L), dl = f.S.Lateral - myLat;
                if (Mathf.Abs(gap) >= Alongside || Mathf.Abs(dl) >= PassGap + 0.4f) continue;
                if (dl > 0) want = Mathf.Min(want, f.S.Lateral - PassGap);
                else want = Mathf.Max(want, f.S.Lateral + PassGap);
                // no room on our side (road edge / mud): the cart behind lets the other one go
                bool squeezed = dl > 0 ? f.S.Lateral - PassGap < minLane : f.S.Lateral + PassGap > RoadEdge;
                if (squeezed && gap > 0.3f) follow = Mathf.Min(follow, f.S.Speed - 1f);
            }

            // ---- the nearest cart in front that is in (or in the way of) our line
            Fighter block = null; float blockGap = float.MaxValue;
            foreach (var f in m.Fighters)
            {
                if (f == null || f == self || f.IsRespawning) continue;
                float gap = Gap(f.S.TrackU, u, L);
                float reach = look + Mathf.Max(0f, mySpeed - f.S.Speed) * 1.2f;
                if (gap < Alongside * 0.5f || gap > reach || gap >= blockGap) continue;
                if (Mathf.Abs(f.S.Lateral - want) > PassGap - 0.3f && Mathf.Abs(f.S.Lateral - myLat) > PassGap - 0.6f) continue;
                block = f; blockGap = gap;
            }
            if (block != null)
            {
                cartAhead = true;
                float closing = mySpeed - block.S.Speed;
                if (closing > -0.5f || blockGap < 4f)
                {
                    // move to whichever side is free (nearer our own line), else hold station behind
                    float left = block.S.Lateral - PassGap, right = block.S.Lateral + PassGap;
                    bool okL = left >= minLane && LaneFree(m, self, left, -3f, blockGap + 6f, block);
                    bool okR = right <= RoadEdge && LaneFree(m, self, right, -3f, blockGap + 6f, block);
                    float costL = Mathf.Abs(left - myLat) + 0.5f * Mathf.Abs(left - _laneTarget);
                    float costR = Mathf.Abs(right - myLat) + 0.5f * Mathf.Abs(right - _laneTarget);
                    if (okL && (!okR || costL <= costR)) want = left;
                    else if (okR) want = right;
                    if ((!okL && !okR) || Mathf.Abs(block.S.Lateral - myLat) < PassGap - 0.6f)
                        follow = Mathf.Min(follow, block.S.Speed + Mathf.Clamp((blockGap - 3.5f) * 0.8f, -3f, 4f));
                }
            }
            want = Mathf.Clamp(want, minLane, RoadEdge);
            _lane = Mathf.MoveTowards(_lane, want, dt * Mathf.Lerp(2.5f, 4f, Skill));

            // aim at a point ahead on the lane (further ahead at speed)
            float aim = Mathf.Lerp(6f, 11f, Mathf.Clamp01(mySpeed / 15f));
            float tu = u + aim / L;
            Vector3 target = TrackLayout.Point(tu) + TrackLayout.Right(tu) * (_lane + Mathf.Sin(Time.time * 0.7f + _wobble) * (1f - Skill) * 0.5f);
            Vector3 to = target - pos; to.y = 0;
            cmd.Move = new Vector2(to.x, to.z).normalized;

            // ease off behind a cart we can't pass (brake pulses hold the speed)
            if (mySpeed > Mathf.Max(3f, follow)) cmd.Brake = true;

            // wait for the bullock cart if it's crossing just ahead
            Vector3 bp = TrackLayout.BullockPose(m.Runner.Tick * m.Runner.DeltaTime, out _);
            float bu = TrackLayout.Nearest(bp, u, out float blat, 0.1f);
            float bAhead = TrackLayout.Wrap(bu - u) * L;
            if (bAhead > 2f && bAhead < 12f && Mathf.Abs(blat) < TrackLayout.RoadHalfWidth + 2f && Mathf.Abs(blat - myLat) < 3.5f)
                cmd.Brake = true;

            // skill-based pace: weaker bots brake into sharp corners
            float bend = TrackLayout.Bend(u, 15f);
            if (bend > 45f && mySpeed > Mathf.Lerp(10f, 14f, Skill) && Random.value > Skill) cmd.Brake = true;

            // boost on straights, not straight into a cart
            if (self.S.Cane > 0 && !self.IsBoosting && !cartAhead && follow == float.MaxValue && bend < 12f && TrackLayout.Bend(u + 0.02f, 20f) < 15f
                && LaneFree(m, self, _lane, 0f, 18f) && Random.value < 0.02f + Skill * 0.05f)
                cmd.Dash = true;
            // hop over the mud edge now and then
            if (TrackLayout.InMud(u + 5f / L, myLat) && Random.value < 0.05f * Skill) cmd.Hop = true;
            return cmd;
        }

        /// <summary>Along-track distance from u to otherU in metres, wrapped to (-L/2, L/2]; positive = ahead.</summary>
        static float Gap(float otherU, float u, float L) => (TrackLayout.Wrap(otherU - u + 0.5f) - 0.5f) * L;

        /// <summary>Bend over the next 'ahead' metres, signed: positive turns right (inside = positive lateral).</summary>
        static float SignedBend(float u, float ahead)
        {
            Vector3 a = TrackLayout.Tangent(u), b = TrackLayout.Tangent(u + ahead / TrackLayout.Length);
            return Vector3.SignedAngle(a, b, Vector3.up);
        }

        /// <summary>No other cart near this lane between 'from' and 'to' metres ahead (ignoring 'except').</summary>
        static bool LaneFree(MatchManager m, Fighter self, float lane, float from, float to, Fighter except = null)
        {
            float u = self.S.TrackU, L = TrackLayout.Length;
            foreach (var f in m.Fighters)
            {
                if (f == null || f == self || f == except || f.IsRespawning) continue;
                float gap = Gap(f.S.TrackU, u, L);
                if (gap > from && gap < to && Mathf.Abs(f.S.Lateral - lane) < PassGap - 0.2f) return false;
            }
            return true;
        }
    }
}
