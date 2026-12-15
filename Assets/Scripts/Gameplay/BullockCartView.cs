using UnityEngine;

namespace PongalRush.Gameplay
{
    /// <summary>The decorated bullock cart crossing the market street, posed from network time (same on every phone).
    /// The bullocks' legs swing while it moves; the cart bell chimes as it starts.</summary>
    public class BullockCartView : MonoBehaviour, ITimePosed
    {
        Vector3 _last;
        public static event System.Action<BullockCartView> Started;
        bool _moving;

        public void Pose(float time)
        {
            var p = TrackLayout.BullockPose(time, out var f);
            float sway = (p - _last).sqrMagnitude > 1e-6f ? Mathf.Sin(time * 6f) * 1.5f : 0f;
            bool moving = (p - _last).sqrMagnitude > 1e-6f;
            if (moving && !_moving) Started?.Invoke(this);
            _moving = moving; _last = p;
            // the model's front faces -z: turn it to face its direction of travel
            transform.SetPositionAndRotation(p + Vector3.up * Mathf.Abs(sway) * 0.02f, Quaternion.LookRotation(-f) * Quaternion.Euler(0, 0, sway));
        }
    }
}
