using System;
using UnityEngine;

namespace VelocityX
{
    /// <summary>
    /// A closed racing line made of evenly spaced points (about every 2 m).
    /// The editor builder creates it from a few control points; at runtime the
    /// race manager uses it to measure progress and the AI uses it to drive.
    /// </summary>
    [Serializable]
    public class TrackPath
    {
        public Vector3[] points;        // world-space centre line, closed loop
        public float[] distances;       // distance from the start line to each point
        public float[] safeSpeed;       // speed (m/s) a good driver can carry here
        public float length;
        public float halfWidth = 7f;

        public int Count => points == null ? 0 : points.Length;

        /// <summary>Builds the path from control points with a centripetal Catmull-Rom spline.</summary>
        public static TrackPath FromControlPoints(Vector3[] control, float spacing, float halfWidth)
        {
            // 1. Dense spline samples.
            var dense = new System.Collections.Generic.List<Vector3>();
            int n = control.Length;
            for (int i = 0; i < n; i++)
            {
                Vector3 p0 = control[(i - 1 + n) % n], p1 = control[i], p2 = control[(i + 1) % n], p3 = control[(i + 2) % n];
                for (int s = 0; s < 40; s++) dense.Add(CentripetalCatmullRom(p0, p1, p2, p3, s / 40f));
            }
            // 2. Resample at even spacing.
            var even = new System.Collections.Generic.List<Vector3> { dense[0] };
            float carry = 0f;
            for (int i = 0; i < dense.Count; i++)
            {
                Vector3 a = dense[i], b = dense[(i + 1) % dense.Count];
                float seg = Vector3.Distance(a, b);
                float d = spacing - carry;
                while (d <= seg)
                {
                    even.Add(Vector3.Lerp(a, b, d / seg));
                    d += spacing;
                }
                carry = seg - (d - spacing);
            }
            if (Vector3.Distance(even[even.Count - 1], even[0]) < spacing * 0.5f) even.RemoveAt(even.Count - 1);

            // 3. Smooth heights so the road has no bumps.
            var pts = even.ToArray();
            for (int pass = 0; pass < 6; pass++)
            {
                var h = new float[pts.Length];
                for (int i = 0; i < pts.Length; i++)
                {
                    float sum = 0; int c = 0;
                    for (int k = -6; k <= 6; k++) { sum += pts[(i + k + pts.Length) % pts.Length].y; c++; }
                    h[i] = sum / c;
                }
                for (int i = 0; i < pts.Length; i++) pts[i].y = h[i];
            }

            var path = new TrackPath { points = pts, halfWidth = halfWidth };
            path.Recalculate();
            return path;
        }

        public void Recalculate()
        {
            int n = points.Length;
            distances = new float[n];
            float d = 0;
            for (int i = 0; i < n; i++)
            {
                distances[i] = d;
                d += Vector3.Distance(points[i], points[(i + 1) % n]);
            }
            length = d;

            // Safe cornering speed from the radius of each bend (v = sqrt(mu * g * r)).
            safeSpeed = new float[n];
            const float mu = 1.45f, maxV = 125f;
            for (int i = 0; i < n; i++)
            {
                Vector3 a = points[(i - 8 + n) % n], b = points[i], c = points[(i + 8) % n];
                a.y = b.y = c.y = 0;
                float r = CircleRadius(a, b, c);
                safeSpeed[i] = Mathf.Min(maxV, Mathf.Sqrt(mu * 9.81f * r));
            }
            // Braking pass: you must be able to slow down in time for the next bend.
            const float brakeDecel = 8.5f;
            for (int pass = 0; pass < 2; pass++)
                for (int i = n - 1; i >= 0; i--)
                {
                    int next = (i + 1) % n;
                    float ds = Vector3.Distance(points[i], points[next]);
                    float limit = Mathf.Sqrt(safeSpeed[next] * safeSpeed[next] + 2f * brakeDecel * ds);
                    if (limit < safeSpeed[i]) safeSpeed[i] = limit;
                }
        }

        static float CircleRadius(Vector3 a, Vector3 b, Vector3 c)
        {
            float ab = Vector3.Distance(a, b), bc = Vector3.Distance(b, c), ca = Vector3.Distance(c, a);
            float area2 = Vector3.Cross(b - a, c - a).magnitude; // twice the triangle area
            if (area2 < 1e-4f) return 10000f;
            return Mathf.Min(10000f, ab * bc * ca / (2f * area2));
        }

        public static Vector3 CentripetalCatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
        {
            float t0 = 0f;
            float t1 = t0 + Mathf.Pow(Vector3.Distance(p0, p1), 0.5f) + 1e-4f;
            float t2 = t1 + Mathf.Pow(Vector3.Distance(p1, p2), 0.5f) + 1e-4f;
            float t3 = t2 + Mathf.Pow(Vector3.Distance(p2, p3), 0.5f) + 1e-4f;
            float tt = Mathf.Lerp(t1, t2, t);
            Vector3 a1 = (t1 - tt) / (t1 - t0) * p0 + (tt - t0) / (t1 - t0) * p1;
            Vector3 a2 = (t2 - tt) / (t2 - t1) * p1 + (tt - t1) / (t2 - t1) * p2;
            Vector3 a3 = (t3 - tt) / (t3 - t2) * p2 + (tt - t2) / (t3 - t2) * p3;
            Vector3 b1 = (t2 - tt) / (t2 - t0) * a1 + (tt - t0) / (t2 - t0) * a2;
            Vector3 b2 = (t3 - tt) / (t3 - t1) * a2 + (tt - t1) / (t3 - t1) * a3;
            return (t2 - tt) / (t2 - t1) * b1 + (tt - t1) / (t2 - t1) * b2;
        }

        public float Wrap(float d) { d %= length; return d < 0 ? d + length : d; }

        public int IndexAt(float d)
        {
            d = Wrap(d);
            // Binary search on the distance table.
            int lo = 0, hi = points.Length - 1;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) >> 1;
                if (distances[mid] <= d) lo = mid; else hi = mid - 1;
            }
            return lo;
        }

        public Vector3 PointAt(float d)
        {
            d = Wrap(d);
            int i = IndexAt(d);
            int j = (i + 1) % points.Length;
            float segLen = (j == 0 ? length : distances[j]) - distances[i];
            float t = segLen > 0 ? (d - distances[i]) / segLen : 0;
            return Vector3.Lerp(points[i], points[j], t);
        }

        public Vector3 TangentAt(float d)
        {
            Vector3 a = PointAt(d - 2f), b = PointAt(d + 2f);
            return (b - a).normalized;
        }

        public Vector3 RightAt(float d)
        {
            Vector3 t = TangentAt(d); t.y = 0;
            return Vector3.Cross(Vector3.up, t.normalized).normalized;
        }

        public float SafeSpeedAt(float d) => safeSpeed[IndexAt(d)];

        /// <summary>
        /// Finds the distance along the path closest to <paramref name="pos"/>.
        /// Pass the last known index as a hint for a fast local search, or -1 for a full search.
        /// </summary>
        public float Project(Vector3 pos, ref int hint, out float lateral)
        {
            int n = points.Length;
            int best = 0; float bestSq = float.MaxValue;
            if (hint < 0)
            {
                for (int i = 0; i < n; i += 2)
                {
                    float sq = (points[i] - pos).sqrMagnitude;
                    if (sq < bestSq) { bestSq = sq; best = i; }
                }
                hint = best;
            }
            bestSq = float.MaxValue;
            for (int k = -40; k <= 40; k++)
            {
                int i = (hint + k + n) % n;
                float sq = (points[i] - pos).sqrMagnitude;
                if (sq < bestSq) { bestSq = sq; best = i; }
            }
            hint = best;
            // Refine on the segment towards the closer neighbour.
            int nb = (best + 1) % n, pb = (best - 1 + n) % n;
            int other = (points[nb] - pos).sqrMagnitude < (points[pb] - pos).sqrMagnitude ? nb : pb;
            int a = other == nb ? best : pb, b = other == nb ? nb : best;
            Vector3 seg = points[b] - points[a];
            float t = Mathf.Clamp01(Vector3.Dot(pos - points[a], seg) / Mathf.Max(seg.sqrMagnitude, 1e-4f));
            float d = distances[a] + seg.magnitude * t;
            Vector3 on = points[a] + seg * t;
            Vector3 right = Vector3.Cross(Vector3.up, new Vector3(seg.x, 0, seg.z).normalized);
            lateral = Vector3.Dot(pos - on, right);
            return Wrap(d);
        }
    }
}
