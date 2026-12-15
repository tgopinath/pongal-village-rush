using UnityEngine;

namespace PongalRush.Gameplay
{
    /// <summary>
    /// Chase camera behind your cart (slightly high, so the road ahead and the village read well on a phone),
    /// looking ahead along your heading; swings round smoothly in turns; frames the podium after the race.
    /// </summary>
    public class FollowCamera : MonoBehaviour
    {
        public float Back = 7.5f, Height = 4.2f, LookAhead = 5f;
        public float Smooth = 5f;
        public Transform OverrideTarget;
        public Vector3 ArenaCentre;
        bool _snapped;
        Vector3 _fwd = Vector3.forward;

        void LateUpdate()
        {
            var m = MatchManager.Instance;
            Transform target = OverrideTarget;
            if (target == null && m != null)
            {
                if (m.Player != null) target = m.Player.transform;
                else foreach (var f in m.Fighters) if (f != null) { target = f.transform; break; }
            }
            if (target == null) return;
            Vector3 fwd = target.forward; fwd.y = 0; if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward; fwd.Normalize();
            float k = 1 - Mathf.Exp(-Smooth * Time.deltaTime);
            _fwd = _snapped ? Vector3.Slerp(_fwd, fwd, 1 - Mathf.Exp(-3f * Time.deltaTime)) : fwd;
            bool results = m != null && m.IsReady && m.State == MatchManager.Phase.Results;
            Vector3 want = results ? target.position + Quaternion.Euler(0, 150, 0) * _fwd * 6f + Vector3.up * 3f
                                   : target.position - _fwd * Back + Vector3.up * Height;
            Vector3 look = results ? target.position + Vector3.up * 1f : target.position + _fwd * LookAhead + Vector3.up * 1f;
            if (!_snapped) { _snapped = true; transform.position = want; transform.rotation = Quaternion.LookRotation(look - want); return; }
            transform.position = Vector3.Lerp(transform.position, want, k * 1.6f);
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(look - transform.position), k * 2f);
        }

        public void SnapTo(Vector3 focus, Vector3 forward)
        {
            forward.y = 0; forward.Normalize();
            transform.position = focus - forward * Back + Vector3.up * Height;
            transform.rotation = Quaternion.LookRotation(focus + forward * LookAhead + Vector3.up - transform.position);
        }
    }
}
