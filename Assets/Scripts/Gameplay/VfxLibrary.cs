using System.Collections.Generic;
using PongalRush.Characters;
using UnityEngine;

namespace PongalRush.Gameplay
{
    public enum Vfx { Sparkle, Petals, Stars, Splash, Confetti, Firework, Mist, Dust }

    /// <summary>
    /// Pooled particle effects, built from code so they stay tiny and mobile-friendly (unlit particles, small bursts, no
    /// lights): sugarcane sparkles, marigold petals at the arches, bump stars, pond splashes, festival confetti and
    /// fireworks-style bursts over the stage at the finish. Hooks itself to racer events.
    /// </summary>
    public class VfxLibrary : MonoBehaviour
    {
        public Material StarMaterial;   // Kenney Particle Pack star
        public Material SmokeMaterial;  // Kenney Particle Pack smoke
        public Material SparkMaterial;  // Kenney Particle Pack circle
        public Material RingMaterial;   // soft ring
        public Vector3 StagePoint;      // fireworks go up over the stage
        public int PoolSize = 8;

        readonly Dictionary<Vfx, List<ParticleSystem>> _pools = new();
        readonly Dictionary<Vfx, int> _next = new();

        public static VfxLibrary Instance { get; private set; }
        static readonly Color Marigold = new(0.98f, 0.55f, 0.1f), CaneGreen = new(0.6f, 0.85f, 0.3f), Water = new(0.75f, 0.93f, 1f);
        static readonly Color[] Festive = { new(0.85f, 0.23f, 0.18f), new(0.96f, 0.75f, 0.16f), new(0.31f, 0.64f, 0.29f), new(0.91f, 0.33f, 0.6f), new(0.18f, 0.5f, 0.85f), new(0.5f, 0.3f, 0.8f) };

        void Awake()
        {
            Instance = this;
            foreach (Vfx v in System.Enum.GetValues(typeof(Vfx)))
            {
                var list = new List<ParticleSystem>();
                int n = v == Vfx.Confetti ? 3 : PoolSize;
                for (int i = 0; i < n; i++) list.Add(Build(v));
                _pools[v] = list; _next[v] = 0;
            }
        }

        void OnDestroy() { if (Instance == this) Instance = null; }

        void Start()
        {
            var m = MatchManager.Instance;
            if (m == null) return;
            m.FighterSpawned += Hook;
            foreach (var f in m.Fighters) Hook(f);
            m.RaceOver += () => StartCoroutine(Celebrate());
        }

        System.Collections.IEnumerator Celebrate()
        {
            var m = MatchManager.Instance;
            var st = m.Standings;
            if (st.Count > 0) Play(Vfx.Confetti, st[0].transform.position + Vector3.up * 3f);
            for (int i = 0; i < 9; i++)
            {
                var p = StagePoint + new Vector3(Random.Range(-7f, 7f), Random.Range(9f, 14f), Random.Range(-3f, 3f));
                Play(Vfx.Firework, p, Festive[i % Festive.Length]);
                yield return new WaitForSeconds(Random.Range(0.25f, 0.6f));
            }
        }

        void Hook(Fighter f)
        {
            f.Picked += x => Play(Vfx.Sparkle, x.transform.position + Vector3.up * 1.2f, CaneGreen);
            f.Checkpoint += x => Play(Vfx.Petals, x.transform.position + Vector3.up * 3.5f, Marigold);
            f.LapDone += x => Play(Vfx.Petals, x.transform.position + Vector3.up * 3.5f, Marigold);
            f.Bumped += x => Play(Vfx.Stars, x.transform.position + Vector3.up * 1.6f);
            f.Fell += x => { Play(Vfx.Splash, x.transform.position + Vector3.up * 0.3f, Water); Play(Vfx.Mist, x.transform.position + Vector3.up * 0.5f, Water); };
            f.Respawned += x => Play(Vfx.Sparkle, x.transform.position + Vector3.up * 1f, new Color(1f, 0.95f, 0.6f));
            f.Hopped += x => Play(Vfx.Dust, x.transform.position);
            f.Finished += x => { Play(Vfx.Confetti, x.transform.position + Vector3.up * 3f); Play(Vfx.Petals, x.transform.position + Vector3.up * 4f, Marigold); };
        }

        public void Play(Vfx v, Vector3 pos, Color? tint = null)
        {
            var list = _pools[v];
            var ps = list[_next[v]];
            _next[v] = (_next[v] + 1) % list.Count;
            ps.transform.position = pos;
            if (tint.HasValue) { var main = ps.main; main.startColor = tint.Value; }
            ps.Clear(true);
            ps.Play(true);
        }

        ParticleSystem Build(Vfx v)
        {
            var go = new GameObject("VFX_" + v);
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main; var em = ps.emission; var sh = ps.shape; var col = ps.colorOverLifetime; var size = ps.sizeOverLifetime;
            var r = go.GetComponent<ParticleSystemRenderer>();
            main.playOnAwake = false; main.loop = false; main.simulationSpace = ParticleSystemSimulationSpace.World;
            em.rateOverTime = 0; col.enabled = true; size.enabled = true;
            r.renderMode = ParticleSystemRenderMode.Billboard;
            Gradient fade = Fade(Color.white);

            switch (v)
            {
                case Vfx.Sparkle:
                    r.sharedMaterial = StarMaterial;
                    main.duration = 0.6f; main.startLifetime = new ParticleSystem.MinMaxCurve(0.4f, 0.7f);
                    main.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 3.5f); main.startSize = new ParticleSystem.MinMaxCurve(0.25f, 0.5f);
                    main.startRotation = new ParticleSystem.MinMaxCurve(0, Mathf.PI * 2); main.gravityModifier = -0.2f;
                    em.SetBursts(new[] { new ParticleSystem.Burst(0, 14) });
                    sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = 0.4f;
                    size.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.EaseInOut(0, 1, 1, 0));
                    col.color = fade;
                    break;
                case Vfx.Petals:   // marigold petals drifting down from the arch
                    r.sharedMaterial = SparkMaterial;
                    main.duration = 1.2f; main.startLifetime = new ParticleSystem.MinMaxCurve(1.2f, 2f);
                    main.startSpeed = new ParticleSystem.MinMaxCurve(1f, 3.5f); main.startSize = new ParticleSystem.MinMaxCurve(0.12f, 0.22f);
                    main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.98f, 0.55f, 0.1f), new Color(0.98f, 0.8f, 0.15f));
                    main.gravityModifier = 0.25f; main.startRotation = new ParticleSystem.MinMaxCurve(0, Mathf.PI * 2);
                    em.SetBursts(new[] { new ParticleSystem.Burst(0, 40) });
                    sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(8f, 0.5f, 1f);
                    size.enabled = false; col.color = fade;
                    break;
                case Vfx.Stars:
                    r.sharedMaterial = StarMaterial;
                    main.duration = 0.4f; main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.45f);
                    main.startSpeed = new ParticleSystem.MinMaxCurve(3f, 6f); main.startSize = new ParticleSystem.MinMaxCurve(0.3f, 0.6f);
                    main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.9f, 0.3f), Color.white);
                    main.startRotation = new ParticleSystem.MinMaxCurve(0, Mathf.PI * 2);
                    em.SetBursts(new[] { new ParticleSystem.Burst(0, 8) });
                    sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = 0.2f;
                    size.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.EaseInOut(0, 1, 1, 0));
                    col.color = fade;
                    break;
                case Vfx.Splash:
                    r.sharedMaterial = SparkMaterial;
                    main.duration = 0.8f; main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 0.9f);
                    main.startSpeed = new ParticleSystem.MinMaxCurve(4f, 8f); main.startSize = new ParticleSystem.MinMaxCurve(0.2f, 0.45f);
                    main.gravityModifier = 1.7f;
                    em.SetBursts(new[] { new ParticleSystem.Burst(0, 40) });
                    sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 30; sh.radius = 0.6f; sh.rotation = new Vector3(-90, 0, 0);
                    size.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, 1, 1, 0.3f));
                    col.color = fade;
                    break;
                case Vfx.Confetti:
                    r.sharedMaterial = SparkMaterial;
                    main.duration = 2f; main.startLifetime = new ParticleSystem.MinMaxCurve(2f, 3f);
                    main.startSpeed = new ParticleSystem.MinMaxCurve(5f, 10f); main.startSize = new ParticleSystem.MinMaxCurve(0.15f, 0.3f);
                    main.gravityModifier = 0.4f;
                    var g = new Gradient();
                    g.SetKeys(new[] { new GradientColorKey(Festive[0], 0), new GradientColorKey(Festive[1], 0.33f), new GradientColorKey(Festive[2], 0.66f), new GradientColorKey(Festive[3], 1) },
                              new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(1, 1) });
                    main.startColor = new ParticleSystem.MinMaxGradient(g) { mode = ParticleSystemGradientMode.RandomColor };
                    em.SetBursts(new[] { new ParticleSystem.Burst(0, 70), new ParticleSystem.Burst(0.4f, 40) });
                    sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 40; sh.rotation = new Vector3(-90, 0, 0);
                    size.enabled = false;
                    break;
                case Vfx.Firework:   // a bright ring burst high over the stage (fireworks-style, no explosions near people)
                    r.sharedMaterial = StarMaterial;
                    main.duration = 1.5f; main.startLifetime = new ParticleSystem.MinMaxCurve(1.0f, 1.6f);
                    main.startSpeed = new ParticleSystem.MinMaxCurve(6f, 8f); main.startSize = new ParticleSystem.MinMaxCurve(0.3f, 0.5f);
                    main.gravityModifier = 0.35f; main.maxParticles = 120;
                    em.SetBursts(new[] { new ParticleSystem.Burst(0, 70) });
                    sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = 0.2f;
                    size.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, 1, 1, 0.2f));
                    var tr = ps.trails; tr.enabled = true; tr.lifetime = 0.25f; tr.widthOverTrail = 0.4f; r.trailMaterial = StarMaterial;
                    col.color = fade;
                    break;
                case Vfx.Mist:
                    r.sharedMaterial = SmokeMaterial;
                    main.duration = 0.8f; main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 0.9f);
                    main.startSpeed = new ParticleSystem.MinMaxCurve(1f, 3f); main.startSize = new ParticleSystem.MinMaxCurve(0.8f, 1.6f);
                    main.startColor = new Color(1, 1, 1, 0.5f); main.gravityModifier = -0.05f;
                    em.SetBursts(new[] { new ParticleSystem.Burst(0, 12) });
                    sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = 0.5f;
                    size.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, 0.6f, 1, 1.5f));
                    col.color = fade;
                    break;
                case Vfx.Dust:
                    r.sharedMaterial = SmokeMaterial;
                    main.duration = 0.5f; main.startLifetime = new ParticleSystem.MinMaxCurve(0.4f, 0.7f);
                    main.startSpeed = new ParticleSystem.MinMaxCurve(1f, 2.5f); main.startSize = new ParticleSystem.MinMaxCurve(0.5f, 1f);
                    main.startColor = new Color(0.85f, 0.7f, 0.5f, 0.8f); main.gravityModifier = -0.05f;
                    em.SetBursts(new[] { new ParticleSystem.Burst(0, 10) });
                    sh.shapeType = ParticleSystemShapeType.Circle; sh.radius = 0.6f; sh.rotation = new Vector3(-90, 0, 0);
                    size.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, 0.6f, 1, 1.4f));
                    col.color = fade;
                    break;
            }
            return ps;
        }

        static Gradient Fade(Color c)
        {
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(c, 0), new GradientColorKey(c, 1) },
                      new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(1, 0.6f), new GradientAlphaKey(0, 1) });
            return g;
        }
    }
}
