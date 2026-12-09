using System.Collections.Generic;
using UnityEngine;

namespace Racing
{
    /// <summary>
    /// A smooth racing line through the child transforms (in hierarchy order), built with a
    /// Catmull-Rom spline and baked into an arc-length table so AI cars can move at a true
    /// speed in metres per second. Lookups use binary search on the cumulative lengths.
    /// </summary>
    public class WaypointPath : MonoBehaviour
    {
        [SerializeField] bool loop = true;
        [SerializeField, Range(2, 30)] int samplesPerSegment = 12;
        [SerializeField] Color gizmoColor = new Color(1f, 0.4f, 0.1f);

        readonly List<Vector3> points = new List<Vector3>();
        readonly List<float> cumulative = new List<float>();
        readonly List<Vector3> controls = new List<Vector3>();

        public float Length { get; private set; }
        public bool Loop => loop;

        void Awake() => Bake();

        public void Bake()
        {
            points.Clear();
            cumulative.Clear();
            controls.Clear();
            foreach (Transform child in transform) controls.Add(child.position);

            int n = controls.Count;
            Length = 0f;
            if (n < 2) return;

            int segments = loop ? n : n - 1;
            for (int i = 0; i < segments; i++)
            {
                Vector3 p0 = controls[Wrap(i - 1, n)];
                Vector3 p1 = controls[Wrap(i, n)];
                Vector3 p2 = controls[Wrap(i + 1, n)];
                Vector3 p3 = controls[Wrap(i + 2, n)];
                for (int s = 0; s < samplesPerSegment; s++)
                    points.Add(CatmullRom(p0, p1, p2, p3, s / (float)samplesPerSegment));
            }
            points.Add(loop ? points[0] : controls[n - 1]);

            cumulative.Add(0f);
            for (int i = 1; i < points.Count; i++)
                cumulative.Add(cumulative[i - 1] + Vector3.Distance(points[i - 1], points[i]));
            Length = cumulative[cumulative.Count - 1];
        }

        int Wrap(int i, int n) => loop ? ((i % n) + n) % n : Mathf.Clamp(i, 0, n - 1);

        static Vector3 CatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
        {
            float t2 = t * t, t3 = t2 * t;
            return 0.5f * (2f * p1 + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
        }

        float WrapDistance(float d) => loop ? Mathf.Repeat(d, Length) : Mathf.Clamp(d, 0f, Length);

        /// <summary>World position at a distance along the path.</summary>
        public Vector3 GetPoint(float distance)
        {
            if (points.Count == 0) return transform.position;
            distance = WrapDistance(distance);

            int i = cumulative.BinarySearch(distance);
            if (i >= 0) return points[i];
            i = ~i;   // index of the first entry greater than distance
            if (i <= 0) return points[0];
            if (i >= points.Count) return points[points.Count - 1];

            float a = cumulative[i - 1], b = cumulative[i];
            return Vector3.Lerp(points[i - 1], points[i], (distance - a) / Mathf.Max(b - a, 1e-4f));
        }

        public Vector3 GetDirection(float distance)
        {
            Vector3 d = GetPoint(distance + 1f) - GetPoint(distance);
            return d.sqrMagnitude > 1e-6f ? d.normalized : transform.forward;
        }

        /// <summary>0 = straight, 1 = a 90°+ turn within the lookahead distance.</summary>
        public float GetCurvature(float distance, float lookahead)
        {
            float angle = Vector3.Angle(GetDirection(distance), GetDirection(distance + lookahead));
            return Mathf.Clamp01(angle / 90f);
        }

        /// <summary>Distance along the path of the baked point closest to a world position.</summary>
        public float ClosestDistance(Vector3 position)
        {
            float best = float.MaxValue; int bi = 0;
            for (int i = 0; i < points.Count; i++)
            {
                float sq = (points[i] - position).sqrMagnitude;
                if (sq < best) { best = sq; bi = i; }
            }
            return Refine(bi, position);
        }

        /// <summary>
        /// Distance along the path of the point nearest <paramref name="position"/>, searching only
        /// ±<paramref name="window"/> metres around a previous answer. Much cheaper than a full search and
        /// can't jump to a neighbouring leg of a switchback. Falls back to a full search when lost.
        /// </summary>
        public float ClosestDistanceNear(Vector3 position, float around, float window = 60f)
        {
            int n = points.Count;
            if (n < 2 || Length <= 0f) return 0f;
            int centre = IndexAt(loop ? Mathf.Repeat(around, Length) : Mathf.Clamp(around, 0f, Length));
            int span = Mathf.CeilToInt(window / Mathf.Max(0.1f, Length / (n - 1)));
            float best = float.MaxValue; int bi = centre;
            for (int k = -span; k <= span; k++)
            {
                int i = centre + k;
                if (loop) i = ((i % (n - 1)) + (n - 1)) % (n - 1);
                else if (i < 0 || i >= n) continue;
                float sq = (points[i] - position).sqrMagnitude;
                if (sq < best) { best = sq; bi = i; }
            }
            if (best > 30f * 30f) return ClosestDistance(position);   // reset / respawn: search everything
            return Refine(bi, position);
        }

        int IndexAt(float d)
        {
            int lo = 0, hi = cumulative.Count - 1;
            while (lo < hi)
            {
                int mid = (lo + hi) >> 1;
                if (cumulative[mid] < d) lo = mid + 1; else hi = mid;
            }
            return lo;
        }

        /// <summary>Projects onto the two segments either side of sample i for a smooth (non-stepped) distance.</summary>
        float Refine(int i, Vector3 p)
        {
            float bestSq = (points[i] - p).sqrMagnitude, result = cumulative[i];
            for (int k = -1; k <= 0; k++)
            {
                int a = i + k, b = a + 1;
                if (a < 0 || b >= points.Count) continue;
                Vector3 ab = points[b] - points[a];
                float len2 = ab.sqrMagnitude;
                if (len2 < 1e-6f) continue;
                float t = Mathf.Clamp01(Vector3.Dot(p - points[a], ab) / len2);
                float sq = (points[a] + ab * t - p).sqrMagnitude;
                if (sq < bestSq) { bestSq = sq; result = cumulative[a] + (cumulative[b] - cumulative[a]) * t; }
            }
            return result;
        }

        // ---- the player's place on this path, shared by every rival / the HUD / the ranking (once per step)
        Transform trackedPlayer;
        float playerDist;
        int playerFrame = -1, playerStep = -1;
        bool playerKnown;

        /// <summary>Where the player is along this path; computed once per frame/physics step and shared.</summary>
        public float PlayerDistance(Transform player)
        {
            if (player == null) return 0f;
            int step = Mathf.RoundToInt(Time.fixedTime / Mathf.Max(1e-4f, Time.fixedDeltaTime));
            if (player == trackedPlayer && playerKnown && playerFrame == Time.frameCount && playerStep == step) return playerDist;
            playerDist = player == trackedPlayer && playerKnown ? ClosestDistanceNear(player.position, playerDist) : ClosestDistance(player.position);
            trackedPlayer = player; playerKnown = true;
            playerFrame = Time.frameCount; playerStep = step;
            return playerDist;
        }

        /// <summary>Signed distance from a to b along a looping path, in the range [-Length/2, Length/2].</summary>
        public float SignedGap(float from, float to)
        {
            if (!loop || Length <= 0f) return to - from;
            return Mathf.Repeat(to - from + Length * 0.5f, Length) - Length * 0.5f;
        }

        void OnDrawGizmos()
        {
            if (!Application.isPlaying) Bake();
            Gizmos.color = gizmoColor;
            for (int i = 1; i < points.Count; i++) Gizmos.DrawLine(points[i - 1], points[i]);
            foreach (Transform child in transform) Gizmos.DrawSphere(child.position, 0.6f);
        }
    }
}
