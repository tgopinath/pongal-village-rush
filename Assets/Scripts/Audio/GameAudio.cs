using PongalRush.Characters;
using PongalRush.Gameplay;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PongalRush.Audio
{
    /// <summary>
    /// One persistent audio player: music per scene (menu / battle, cross-faded) and pooled 2D sound effects.
    /// Fighter sounds come from replicated fighter events, so every phone hears the same fight.
    /// Sounds far from the camera's focus get quieter; your own fighter is always full volume.
    /// Mute is remembered (PlayerPrefs "kk_sound").
    /// </summary>
    public class GameAudio : MonoBehaviour
    {
        public static GameAudio Instance { get; private set; }
        public static bool Muted
        {
            get => PlayerPrefs.GetInt("kk_sound", 1) == 0;
            set { PlayerPrefs.SetInt("kk_sound", value ? 0 : 1); AudioListener.volume = value ? 0 : 1; }
        }

        AudioBank _bank;
        AudioSource _musicA, _musicB;
        AudioSource[] _pool;
        int _next;
        AudioClip _wantMusic;
        int _lastCount = -1;
        MatchManager.Phase _lastPhase = (MatchManager.Phase)(-1);
        MatchManager _hooked;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Boot()
        {
            if (Application.isBatchMode && System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-kkHost") >= 0) return; // headless host: silent
            var go = new GameObject("GameAudio");
            DontDestroyOnLoad(go);
            go.AddComponent<GameAudio>();
        }

        void Awake()
        {
            Instance = this;
            _bank = Resources.Load<AudioBank>("PV_AudioBank");
            _musicA = MakeSource(true); _musicB = MakeSource(true);
            _pool = new AudioSource[12];
            for (int i = 0; i < _pool.Length; i++) _pool[i] = MakeSource(false);
            AudioListener.volume = Muted ? 0 : 1;
            SceneManager.sceneLoaded += OnScene;
            BullockCartView.Started += OnBullock;

        }

        void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnScene;
            BullockCartView.Started -= OnBullock;

            if (Instance == this) Instance = null;
        }

        AudioSource MakeSource(bool music)
        {
            var s = gameObject.AddComponent<AudioSource>();
            s.playOnAwake = false; s.loop = music; s.spatialBlend = 0; s.priority = music ? 0 : 128;
            return s;
        }

        void OnScene(Scene scene, LoadSceneMode mode)
        {
            if (_bank == null) return;
            _wantMusic = scene.name == PongalRush.Net.NetSession.MenuSceneName ? _bank.MenuMusic : _bank.BattleMusic;
            _lastCount = -1; _lastPhase = (MatchManager.Phase)(-1); _hooked = null;
        }

        // ------------------------------------------------------------ public API
        /// <summary>Names of clips played since start (tests and debugging).</summary>
        public static readonly System.Collections.Generic.HashSet<string> Played = new();
        public static AudioClip CurrentMusic => Instance != null ? Instance._musicA.clip : null;

        public static void Play(AudioClip clip, float volume = 1f, float pitch = 1f)
        {
            var a = Instance;
            if (a == null || clip == null) return;
            Played.Add(clip.name);
            var s = a._pool[a._next]; a._next = (a._next + 1) % a._pool.Length;
            s.pitch = pitch; s.PlayOneShot(clip, volume);
        }

        public static void Click() { if (Instance != null) Play(Instance._bank.Click, 0.8f); }

        /// <summary>Volume by distance from what the camera follows (your fighter, or the action).</summary>
        static float Near(Fighter f, float baseVol)
        {
            if (f.IsLocalPlayer) return baseVol;
            var cam = Camera.main;
            if (cam == null) return baseVol;
            Vector3 focus = cam.transform.position + cam.transform.forward * 15f;
            float d = Vector3.Distance(focus, f.transform.position);
            return baseVol * Mathf.Clamp01(1.15f - d / 30f);
        }

        static float Vary(float amount = 0.08f) => 1f + Random.Range(-amount, amount);

        // ------------------------------------------------------------ hooks
        void Hook(Fighter f)
        {
            var b = _bank;
            f.Boosted += x => Play(b.Boost, Near(x, 0.6f), Vary(0.06f));
            f.Hopped += x => Play(b.Hop, Near(x, 0.45f), Vary(0.1f));
            f.Picked += x => Play(b.Pickup, x.IsLocalPlayer ? 0.75f : Near(x, 0.3f), Vary(0.05f));
            f.Bumped += x => Play(b.Bump, Near(x, 0.6f), Vary(0.15f));
            f.Checkpoint += x => { if (x.IsLocalPlayer) Play(b.Checkpoint, 0.5f, Vary(0.03f)); };
            f.LapDone += x => { if (x.IsLocalPlayer) Play(b.Lap, 0.65f); };
            f.Fell += x => Play(b.Splash, x.IsLocalPlayer ? 0.85f : Near(x, 0.6f), Vary(0.08f));
            f.Finished += x => { if (x.IsLocalPlayer || MatchManager.Instance.FinishCount <= 1) Play(b.Cheer, x.IsLocalPlayer ? 0.8f : 0.5f); };
        }

        static float NearPoint(Vector3 p, float baseVol)
        {
            var cam = Camera.main;
            if (cam == null) return baseVol;
            return baseVol * Mathf.Clamp01(1.15f - Vector3.Distance(cam.transform.position, p) / 40f);
        }

        void OnBullock(BullockCartView v) { float vol = NearPoint(v.transform.position, 0.6f); if (vol > 0.05f) Play(_bank.CartBells, vol, Vary(0.05f)); }

        // village morning bed + your own cart's rumble (pitch and volume follow your speed)
        AudioSource _bed, _rumble;
        void Ambience(bool on)
        {
            if (_bed == null) { _bed = MakeSource(true); _bed.clip = _bank.Ambience; }
            if (_rumble == null) { _rumble = MakeSource(true); _rumble.clip = _bank.Rumble; }
            float target = on && !Muted ? 0.3f : 0f;
            if (target > 0 && !_bed.isPlaying && _bed.clip != null) _bed.Play();
            _bed.volume = Mathf.MoveTowards(_bed.volume, target, Time.unscaledDeltaTime * 0.5f);
            var me = MatchManager.Instance != null ? MatchManager.Instance.Player : null;
            float sp = me != null && on && !me.IsRespawning ? Mathf.Clamp01(me.PlanarSpeed / 15f) : 0f;
            if (sp > 0.02f && !_rumble.isPlaying && _rumble.clip != null && !Muted) _rumble.Play();
            _rumble.volume = Mathf.MoveTowards(_rumble.volume, sp * 0.45f * (me != null && me.IsGrounded ? 1f : 0.3f), Time.unscaledDeltaTime * 2f);
            _rumble.pitch = 0.75f + sp * 0.6f + (me != null && me.IsBoosting ? 0.25f : 0f);
        }

        void Update()
        {
            if (_bank == null) return;
            UpdateMusic();

            var m = MatchManager.Instance;
            if (m == null || !m.IsReady) return;
            if (_hooked != m)
            {
                _hooked = m;
                foreach (var f in m.Fighters) Hook(f);
                m.FighterSpawned += Hook;
                m.RaceOver += () => Play(m.LocalPodium ? _bank.Victory : _bank.Defeat, 0.85f);
            }

            Ambience(m.State != MatchManager.Phase.Waiting);

            if (m.State == MatchManager.Phase.Countdown)
            {
                int c = Mathf.CeilToInt(m.CountdownLeft);
                if (c != _lastCount && c > 0 && c <= 3) Play(_bank.Count, 0.7f);
                _lastCount = c;
            }
            if (m.State != _lastPhase)
            {
                if (m.State == MatchManager.Phase.Playing && _lastPhase == MatchManager.Phase.Countdown) Play(_bank.Go, 0.8f);
                _lastPhase = m.State;
            }
        }

        void UpdateMusic()
        {
            float target = _bank.MusicVolume;
            if (_lastPhase == MatchManager.Phase.Results) target *= 0.35f;
            if (_wantMusic != null && _musicA.clip != _wantMusic)
            {
                // swap: B fades out the old track, A starts the new one
                (_musicA, _musicB) = (_musicB, _musicA);
                _musicA.clip = _wantMusic; _musicA.volume = 0; _musicA.Play();
            }
            _musicA.volume = Mathf.MoveTowards(_musicA.volume, target, Time.unscaledDeltaTime * 0.6f);
            _musicB.volume = Mathf.MoveTowards(_musicB.volume, 0, Time.unscaledDeltaTime * 0.8f);
            if (_musicB.volume <= 0 && _musicB.isPlaying) _musicB.Stop();
        }
    }
}
