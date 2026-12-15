using UnityEngine;

namespace PongalRush.Characters
{
    /// <summary>
    /// Brings a racer to life: spins the cart wheels with speed, rolls the cart into turns and bounces it on bumps and hops,
    /// a squash on landing, dust from the wheels (more off-road), a sparkly trail while boosting; drives the villager's
    /// Animator (Drive while racing, Victory on the podium, Defeat otherwise, a jolt on bumps).
    /// </summary>
    public class FighterAnimator : MonoBehaviour
    {
        public Fighter Fighter;
        public Animator Animator;
        public Transform VisualRoot;      // cart + driver (rolled / bounced)
        public Transform[] Wheels;
        public ParticleSystem Dust;
        public ParticleSystem BoostTrail;
        public float WheelRadius = 0.3f;

        static readonly int SpeedId = Animator.StringToHash("Speed");
        static readonly int GroundedId = Animator.StringToHash("Grounded");
        static readonly int PunchId = Animator.StringToHash("Punch");
        static readonly int ScaredId = Animator.StringToHash("Scared");
        static readonly int VictoryId = Animator.StringToHash("Victory");
        static readonly int DefeatId = Animator.StringToHash("Defeat");

        float _roll, _lastYaw, _spin, _bounce, _bounceVel, _squash;
        bool _wasGrounded = true;

        void Awake()
        {
            if (Fighter == null) Fighter = GetComponentInParent<Fighter>();
            if (Animator == null && VisualRoot != null) Animator = VisualRoot.GetComponentInChildren<Animator>(true);
            Fighter.Bumped += _ => { Trigger(ScaredId); _bounceVel += 2.5f; };
            Fighter.Boosted += _ => Trigger(PunchId);
            Fighter.Respawned += _ => { _roll = 0; _bounce = 0; };
        }

        public void PlayVictory() => Trigger(VictoryId);
        public void PlayDefeat() => Trigger(DefeatId);

        void Trigger(int id)
        {
            if (Animator != null && Animator.isActiveAndEnabled && Animator.runtimeAnimatorController != null && Has(id)) Animator.SetTrigger(id);
        }

        bool Has(int id)
        {
            foreach (var p in Animator.parameters) if (p.nameHash == id) return true;
            return false;
        }

        void LateUpdate()
        {
            var s = Fighter.S;
            float dt = Mathf.Max(Time.deltaTime, 1e-4f);
            if (Animator != null && Animator.isActiveAndEnabled && Animator.runtimeAnimatorController != null)
            {
                if (Has(SpeedId)) Animator.SetFloat(SpeedId, Fighter.PlanarSpeed / Mathf.Max(1f, Fighter.TopSpeed));
                if (Has(GroundedId)) Animator.SetBool(GroundedId, true);
            }
            // wheels
            _spin += s.Speed / (2 * Mathf.PI * WheelRadius) * 360f * dt;
            if (Wheels != null) foreach (var w in Wheels) if (w != null) w.localRotation = Quaternion.Euler(_spin, 0, 0);
            // lean into turns, bounce on landing and bumps
            float yawRate = Mathf.DeltaAngle(_lastYaw, transform.eulerAngles.y) / dt; _lastYaw = transform.eulerAngles.y;
            _roll = Mathf.Lerp(_roll, Mathf.Clamp(-yawRate * 0.06f * Mathf.Clamp01(s.Speed / 10f), -12f, 12f), dt * 6f);
            bool grounded = Fighter.IsGrounded;
            if (grounded && !_wasGrounded) { _bounceVel -= 2f; _squash = 1f; }
            _wasGrounded = grounded;
            float rough = Fighter.OnRoad ? 0.01f : 0.04f;
            _bounceVel += (-_bounce * 120f - _bounceVel * 10f) * dt;
            _bounce += _bounceVel * dt;
            _squash = Mathf.MoveTowards(_squash, 0, dt * 4f);
            if (VisualRoot != null)
            {
                float jiggle = Mathf.Sin(Time.time * 37f) * rough * Mathf.Clamp01(s.Speed / 8f);
                VisualRoot.localPosition = new Vector3(0, _bounce * 0.15f + jiggle, 0);
                float pitch = s.BoostTimer > 0 ? -5f : 0f;
                VisualRoot.localRotation = Quaternion.Euler(pitch + (grounded ? 0 : -6f), 0, _roll);
                VisualRoot.localScale = new Vector3(1 + _squash * 0.08f, 1 - _squash * 0.1f, 1 + _squash * 0.08f);
            }
            // dust from the wheels, sparkles when boosting
            if (Dust != null)
            {
                var em = Dust.emission;
                em.rateOverTime = grounded && !Fighter.IsRespawning ? Mathf.Clamp01(s.Speed / 15f) * (Fighter.OnRoad ? 14f : 30f) : 0f;
            }
            if (BoostTrail != null)
            {
                var em = BoostTrail.emission; em.rateOverTime = s.BoostTimer > 0 ? 45f : 0f;
            }
        }
    }
}
