using UnityEngine;

namespace PongalRush.Audio
{
    /// <summary>All game sounds in one asset (Resources/PV_AudioBank), so any scene can play them.</summary>
    [CreateAssetMenu(menuName = "Pongal Village Rush/Audio Bank")]
    public class AudioBank : ScriptableObject
    {
        public AudioClip Rumble, Boost, Pickup, Bump, Hop, Checkpoint, Lap, Splash, CartBells, Cheer, Ambience;
        public AudioClip Count, Go, Victory, Defeat, Click;
        public AudioClip MenuMusic, BattleMusic;
        [Range(0, 1)] public float MusicVolume = 0.45f;
    }
}
