using UnityEngine;

namespace PongalRush.Gameplay
{
    /// <summary>
    /// The village race course as pure functions, shared by the scene builder (editor) and the race rules (every phone):
    /// a closed spline road (start/finish on the village square, east past the sugarcane fields and the pond, west along the
    /// market street, over the canal bridge, down the village street and home). Everything that must agree between
    /// phones — progress, checkpoints, grid, pickups, mud, the bridge, the bullock cart's crossing — comes from here.
    /// u is the fraction of the lap (0 = start/finish line), measured by arc length.
    /// </summary>
    public static class TrackLayout
    {
        public const int Laps = 3;
        public const float RoadHalfWidth = 4.5f;

        // control points (x, z), in driving order; the start/finish line is on the first segment
        static readonly Vector2[] Ctrl =
        {
            new(-14f, -45.5f), new(4f, -46f), new(22f, -43.5f), new(37f, -35f), new(46f, -19f), new(48.5f, 1f), new(46f, 21f),
            new(37f, 37f), new(19f, 46f), new(0f, 48f), new(-18f, 46.5f), new(-33f, 39.5f), new(-45f, 27.5f), new(-51.5f, 8f),
            new(-50.5f, -14f), new(-42f, -33f), new(-30f, -43.5f),
        };

        const int Samples = 1600;
        static Vector3[] _pts;      // flat samples (y = road height)
        static float[] _len;        // cumulative arc length per sample
        static float _length;
        public static float Length { get { Ensure(); return _length; } private set => _length = value; }

        static void Ensure()
        {
            if (_pts != null) return;
            var raw = new Vector3[Samples + 1];
            int n = Ctrl.Length;
            for (int i = 0; i <= Samples; i++)
            {
                float f = i / (float)Samples * n;
                int k = Mathf.FloorToInt(f) % n; float t = f - Mathf.Floor(f);
                Vector2 p0 = Ctrl[(k - 1 + n) % n], p1 = Ctrl[k], p2 = Ctrl[(k + 1) % n], p3 = Ctrl[(k + 2) % n];
                Vector2 p = 0.5f * (2f * p1 + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * (t * t) + (-p0 + 3f * p1 - 3f * p2 + p3) * (t * t * t));
                raw[i] = new Vector3(p.x, 0, p.y);
            }
            // re-sample by arc length so u is uniform in metres
            var cum = new float[Samples + 1];
            for (int i = 1; i <= Samples; i++) cum[i] = cum[i - 1] + Vector3.Distance(raw[i - 1], raw[i]);
            _length = cum[Samples];
            _pts = new Vector3[Samples + 1]; _len = new float[Samples + 1];
            int j = 0;
            for (int i = 0; i <= Samples; i++)
            {
                float s = _length * i / Samples;
                while (j < Samples - 1 && cum[j + 1] < s) j++;
                float a = Mathf.InverseLerp(cum[j], cum[j + 1], s);
                _pts[i] = Vector3.Lerp(raw[j], raw[j + 1], a);
                _len[i] = s;
            }
            // the bridge sits where the road crosses the canal; the mud where the road passes closest to the pond
            float bestC = float.MaxValue, bestP = float.MaxValue;
            for (int i = 0; i < Samples; i++)
            {
                float c = CanalDistance(_pts[i].x, _pts[i].z), pd = Vector2.Distance(new Vector2(_pts[i].x, _pts[i].z), PondCentre);
                if (c < bestC) { bestC = c; BridgeU = i / (float)Samples; }
                if (pd < bestP) { bestP = pd; MudU = i / (float)Samples; }
            }
            for (int i = 0; i <= Samples; i++) _pts[i].y = RoadHeightAtU(i / (float)Samples);
        }

        public static float Wrap(float u) => u - Mathf.Floor(u);

        public static Vector3 Point(float u)
        {
            Ensure();
            float f = Wrap(u) * Samples; int i = Mathf.Min((int)f, Samples - 1);
            return Vector3.Lerp(_pts[i], _pts[i + 1], f - i);
        }

        public static Vector3 Tangent(float u)
        {
            var d = Point(u + 0.002f) - Point(u - 0.002f); d.y = 0;
            return d.normalized;
        }

        public static Vector3 Right(float u) { var t = Tangent(u); return new Vector3(t.z, 0, -t.x); }

        /// <summary>Signed curvature-ish: how much the road bends over the next 'ahead' metres (0 = straight).</summary>
        public static float Bend(float u, float ahead) => Vector3.Angle(Tangent(u), Tangent(u + ahead / Length));

        /// <summary>Closest point on the road near a previous u (searches ±window): returns u and the signed sideways offset.</summary>
        public static float Nearest(Vector3 p, float hintU, out float lateral, float window = 0.06f)
        {
            Ensure();
            float best = float.MaxValue, bu = hintU;
            int center = Mathf.RoundToInt(Wrap(hintU) * Samples), span = Mathf.CeilToInt(window * Samples);
            for (int k = -span; k <= span; k += 2)
            {
                int i = ((center + k) % Samples + Samples) % Samples;
                var q = _pts[i]; float d = (q.x - p.x) * (q.x - p.x) + (q.z - p.z) * (q.z - p.z);
                if (d < best) { best = d; bu = i / (float)Samples; }
            }
            var c = Point(bu); var r = Right(bu);
            lateral = Vector3.Dot(new Vector3(p.x - c.x, 0, p.z - c.z), r);
            return bu;
        }

        /// <summary>Full search (spawn, respawn, first tick).</summary>
        public static float NearestGlobal(Vector3 p, out float lateral) => Nearest(p, 0.5f, out lateral, 0.5f);

        // ---- the canal bridge: the road rises over the canal
        public static readonly Vector2 CanalA = new(-72f, 60f), CanalB = new(-12f, 4f);
        public const float CanalHalfWidth = 3.2f, CanalWaterY = -1.1f;
        public static float BridgeU { get; private set; }
        public const float BridgeHalfLength = 0.028f, BridgeHeight = 1.1f;
        static float RoadHeightAtU(float u)
        {
            float d = Mathf.Abs(Mathf.DeltaAngle(u * 360f, BridgeU * 360f)) / 360f;
            if (d > BridgeHalfLength) return 0f;
            float x = d / BridgeHalfLength;
            return BridgeHeight * (0.5f + 0.5f * Mathf.Cos(x * Mathf.PI));
        }
        public static bool OnBridge(float u) { Ensure(); return Mathf.Abs(Mathf.DeltaAngle(u * 360f, BridgeU * 360f)) / 360f < BridgeHalfLength; }

        /// <summary>Distance from a point to the canal centre line (xz).</summary>
        public static float CanalDistance(float x, float z)
        {
            Vector2 p = new(x, z), ab = CanalB - CanalA;
            float t = Mathf.Clamp01(Vector2.Dot(p - CanalA, ab) / ab.sqrMagnitude);
            return Vector2.Distance(p, CanalA + ab * t);
        }

        // ---- the village pond (kulam): inside the north-east bend
        public static readonly Vector2 PondCentre = new(28f, 25f);
        public const float PondRadius = 9.5f, PondWaterY = -0.9f;
        public static bool InPond(Vector3 p) => Vector2.Distance(new Vector2(p.x, p.z), PondCentre) < PondRadius - 0.5f;

        /// <summary>Terrain height (outside the road): pond basin and canal channel.</summary>
        public static float GroundHeight(float x, float z)
        {
            float h = 0f;
            float pd = Vector2.Distance(new Vector2(x, z), PondCentre);
            if (pd < PondRadius + 1.5f) h = Mathf.Min(h, -1.8f * Mathf.Clamp01((PondRadius + 1.5f - pd) / 2.5f));
            float cd = CanalDistance(x, z);
            if (cd < CanalHalfWidth + 1.5f) h = Mathf.Min(h, -2.0f * Mathf.Clamp01((CanalHalfWidth + 1.5f - cd) / 1.8f));
            return h;
        }

        // ---- mud by the pond: slows you down
        public static float MudU { get; private set; }
        public const float MudHalfU = 0.02f;
        /// <summary>The inner half of the road along the pond bend (the pond is on the left when driving).</summary>
        public static bool InMud(float u, float lateral) { Ensure(); return Mathf.Abs(Mathf.DeltaAngle(u * 360f, MudU * 360f)) / 360f < MudHalfU && lateral < 0.5f; }

        // ---- checkpoints (thoranam arches); index 0 is the start/finish line (festival entrance)
        public const int Checkpoints = 6;
        public static float CheckpointU(int i) => i == 0 ? 0f : (i + 0.08f) / Checkpoints;

        // ---- starting grid: two columns, three rows, behind the line
        public static Vector3 GridPosition(int slot, out Quaternion rot)
        {
            float back = 7f + (slot / 2) * 5.5f + (slot % 2) * 1.5f;
            float u = Wrap(-back / Length);
            var p = Point(u) + Right(u) * (slot % 2 == 0 ? -2.3f : 2.3f) + Vector3.up * 0.15f;
            rot = Quaternion.LookRotation(Tangent(u));
            return p;
        }

        public static Vector3 RespawnPoint(float u, out Quaternion rot)
        {
            rot = Quaternion.LookRotation(Tangent(u));
            return Point(u) + Vector3.up * 0.4f;
        }

        // ---- sugarcane pickups: rows of three across the road
        static readonly float[] PickupRows = { 0.12f, 0.24f, 0.43f, 0.55f, 0.74f, 0.86f };
        public const int PickupCount = 18;
        public const float PickupRespawn = 7f, PickupRadius = 1.6f;
        public static Vector3 Pickup(int i)
        {
            float u = PickupRows[i / 3];
            return Point(u) + Right(u) * ((i % 3) - 1) * 2.6f + Vector3.up * 0.6f;
        }

        // ---- the decorated bullock cart: crosses the market street, there and back, on a fixed timetable
        public static readonly Vector3 BullockA = new(-3f, 0f, 60f), BullockB = new(-3f, 0f, 35f);
        public const float BullockPeriod = 24f, BullockMove = 9f;
        /// <summary>Position and facing of the bullock cart (front) at network time t.</summary>
        public static Vector3 BullockPose(float t, out Vector3 facing)
        {
            float k = Mathf.Repeat(t, BullockPeriod), half = BullockPeriod / 2;
            bool back = k >= half; float m = back ? k - half : k;
            float a = Mathf.SmoothStep(0, 1, Mathf.Clamp01((m - 1.5f) / BullockMove));
            Vector3 from = back ? BullockB : BullockA, to = back ? BullockA : BullockB;
            facing = (to - from).normalized;
            return Vector3.Lerp(from, to, a);
        }
        public const float BullockRadius = 1.4f, BullockLength = 4.6f;
    }
}
