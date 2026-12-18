using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace VelocityX
{
    /// <summary>Collects vertices and triangles, then turns them into a Mesh.</summary>
    public class MeshBuilder
    {
        public readonly List<Vector3> v = new List<Vector3>();
        public readonly List<Vector3> n = new List<Vector3>();
        public readonly List<Vector2> uv = new List<Vector2>();
        public readonly List<int> tris = new List<int>();

        public bool IsEmpty => v.Count == 0;

        public Mesh ToMesh(string name)
        {
            var m = new Mesh { name = name };
            if (v.Count > 65000) m.indexFormat = IndexFormat.UInt32;
            m.SetVertices(v);
            m.SetNormals(n);
            m.SetUVs(0, uv);
            m.SetTriangles(tris, 0);
            m.RecalculateBounds();
            return m;
        }

        /// <summary>
        /// Adds a parametric surface patch. <paramref name="surf"/> maps (s, t) in the given ranges
        /// to a point. Normals come from finite differences and are flipped to face away from
        /// <paramref name="inside"/>(s). The patch is pushed outward by <paramref name="offset"/>.
        /// </summary>
        public void AddSurface(Func<float, float, Vector3> surf, Func<float, Vector3> inside,
            float s0, float s1, float t0, float t1, int ns, int nt, float offset = 0f,
            Func<int, int, float> sSpacing = null, bool closedT = false)
        {
            int start = v.Count;
            const float e = 0.0005f;
            for (int i = 0; i <= ns; i++)
            {
                float fs = sSpacing != null ? sSpacing(i, ns) : i / (float)ns;
                float s = Mathf.Lerp(s0, s1, fs);
                Vector3 c = inside(s);
                for (int j = 0; j <= nt; j++)
                {
                    float t = Mathf.Lerp(t0, t1, j / (float)nt);
                    Vector3 p = surf(s, t);
                    Vector3 ds = surf(Mathf.Min(s + e, 1f), t) - surf(Mathf.Max(s - e, 0f), t);
                    Vector3 dt = surf(s, t + e) - surf(s, t - e);
                    Vector3 nor = Vector3.Cross(ds, dt);
                    // Normalise by hand: the finite-difference cross product is tiny (~1e-6) and
                    // Vector3.Normalize() returns zero below 1e-5, which renders the surface black.
                    float mag = nor.magnitude;
                    if (mag < 1e-12f || float.IsNaN(mag)) { nor = p - c; mag = nor.magnitude; }
                    nor = mag > 1e-12f ? nor / mag : Vector3.up;
                    Vector3 outward = p - c;
                    if (Vector3.Dot(nor, outward) < 0) nor = -nor;
                    v.Add(p + nor * offset);
                    n.Add(nor);
                    uv.Add(new Vector2(fs, j / (float)nt));
                }
            }
            int row = nt + 1;
            for (int i = 0; i < ns; i++)
                for (int j = 0; j < nt; j++)
                {
                    int a = start + i * row + j, b = a + 1, c = a + row, d = c + 1;
                    AddQuadOriented(a, b, d, c);
                }
            if (closedT)
            {
                // Average normals on the seam so it does not show.
                for (int i = 0; i <= ns; i++)
                {
                    int a = start + i * row, b = start + i * row + nt;
                    Vector3 avg = (n[a] + n[b]).normalized;
                    n[a] = avg; n[b] = avg;
                }
            }
        }

        /// <summary>Adds a quad and picks the winding that faces along the vertex normals.</summary>
        void AddQuadOriented(int a, int b, int c, int d)
        {
            Vector3 face = Vector3.Cross(v[b] - v[a], v[c] - v[a]);
            Vector3 avg = n[a] + n[b] + n[c] + n[d];
            if (face.sqrMagnitude < 1e-14f) face = Vector3.Cross(v[c] - v[a], v[d] - v[a]);
            if (Vector3.Dot(face, avg) >= 0)
            {
                tris.Add(a); tris.Add(b); tris.Add(c);
                tris.Add(a); tris.Add(c); tris.Add(d);
            }
            else
            {
                tris.Add(a); tris.Add(c); tris.Add(b);
                tris.Add(a); tris.Add(d); tris.Add(c);
            }
        }

        /// <summary>Unit cube transformed by a matrix, with flat normals.</summary>
        public void AddBox(Matrix4x4 m)
        {
            Vector3[] dirs = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
            foreach (var d in dirs)
            {
                Vector3 u = d.x != 0 ? Vector3.up : Vector3.right;
                Vector3 w = Vector3.Cross(d, u);
                int s = v.Count;
                Vector3 c = d * 0.5f;
                Vector3[] corners = { c - u * 0.5f - w * 0.5f, c + u * 0.5f - w * 0.5f, c + u * 0.5f + w * 0.5f, c - u * 0.5f + w * 0.5f };
                Vector3 nor = m.MultiplyVector(d).normalized;
                for (int k = 0; k < 4; k++)
                {
                    v.Add(m.MultiplyPoint3x4(corners[k]));
                    n.Add(nor);
                    uv.Add(new Vector2(k == 1 || k == 2 ? 1 : 0, k >= 2 ? 1 : 0));
                }
                AddQuadOriented(s, s + 1, s + 2, s + 3);
            }
        }

        public void AddBox(Vector3 center, Vector3 size, Quaternion rot) => AddBox(Matrix4x4.TRS(center, rot, size));

        /// <summary>
        /// Lathe (surface of revolution) around the local X axis. Profile points are (x, radius).
        /// </summary>
        public void AddLathe(IList<Vector2> profile, int segments, Matrix4x4 m, bool smooth = true, float startAngle = 0, float endAngle = 360)
        {
            bool full = Mathf.Approximately(endAngle - startAngle, 360f);
            int ring = segments + 1;
            if (smooth)
            {
                int start = v.Count;
                for (int i = 0; i < profile.Count; i++)
                {
                    Vector2 prev = profile[Mathf.Max(i - 1, 0)], next = profile[Mathf.Min(i + 1, profile.Count - 1)];
                    Vector2 tan = (next - prev).normalized;
                    Vector2 pn = new Vector2(-tan.y, tan.x); // (dx, dr)
                    for (int s = 0; s <= segments; s++)
                    {
                        float a = Mathf.Lerp(startAngle, endAngle, s / (float)segments) * Mathf.Deg2Rad;
                        float cy = Mathf.Cos(a), sz = Mathf.Sin(a);
                        Vector3 p = new Vector3(profile[i].x, profile[i].y * cy, profile[i].y * sz);
                        Vector3 nor = new Vector3(pn.x, pn.y * cy, pn.y * sz);
                        v.Add(m.MultiplyPoint3x4(p));
                        n.Add(m.MultiplyVector(nor).normalized);
                        uv.Add(new Vector2(s / (float)segments, i / (float)(profile.Count - 1)));
                    }
                }
                for (int i = 0; i < profile.Count - 1; i++)
                    for (int s = 0; s < segments; s++)
                    {
                        int a = start + i * ring + s, b = a + 1, c = a + ring, d = c + 1;
                        AddQuadOriented(a, b, d, c);
                    }
                if (full)
                    for (int i = 0; i < profile.Count; i++)
                    {
                        int a = start + i * ring, b = a + segments;
                        Vector3 avg = (n[a] + n[b]).normalized; n[a] = avg; n[b] = avg;
                    }
            }
            else
            {
                // Flat-shaded: every profile segment gets its own vertices (hard edges).
                for (int i = 0; i < profile.Count - 1; i++)
                {
                    Vector2 p0 = profile[i], p1 = profile[i + 1];
                    Vector2 tan = (p1 - p0).normalized;
                    Vector2 pn = new Vector2(-tan.y, tan.x);
                    int start = v.Count;
                    for (int k = 0; k < 2; k++)
                    {
                        Vector2 pp = k == 0 ? p0 : p1;
                        for (int s = 0; s <= segments; s++)
                        {
                            float a = Mathf.Lerp(startAngle, endAngle, s / (float)segments) * Mathf.Deg2Rad;
                            float cy = Mathf.Cos(a), sz = Mathf.Sin(a);
                            v.Add(m.MultiplyPoint3x4(new Vector3(pp.x, pp.y * cy, pp.y * sz)));
                            n.Add(m.MultiplyVector(new Vector3(pn.x, pn.y * cy, pn.y * sz)).normalized);
                            uv.Add(new Vector2(s / (float)segments, k));
                        }
                    }
                    for (int s = 0; s < segments; s++)
                    {
                        int a = start + s, b = a + 1, c = a + ring, d = c + 1;
                        AddQuadOriented(a, b, d, c);
                    }
                }
            }
        }

        /// <summary>Flat disc facing +X (or -X) at the given x, radius r.</summary>
        public void AddDisc(float x, float r, int segments, Matrix4x4 m, bool facePositive)
        {
            int c = v.Count;
            Vector3 nor = m.MultiplyVector(facePositive ? Vector3.right : Vector3.left).normalized;
            v.Add(m.MultiplyPoint3x4(new Vector3(x, 0, 0))); n.Add(nor); uv.Add(new Vector2(0.5f, 0.5f));
            for (int s = 0; s <= segments; s++)
            {
                float a = s / (float)segments * Mathf.PI * 2;
                v.Add(m.MultiplyPoint3x4(new Vector3(x, Mathf.Cos(a) * r, Mathf.Sin(a) * r)));
                n.Add(nor);
                uv.Add(new Vector2(0.5f + Mathf.Cos(a) * 0.5f, 0.5f + Mathf.Sin(a) * 0.5f));
            }
            for (int s = 0; s < segments; s++)
            {
                int a = c + 1 + s, b = a + 1;
                Vector3 face = Vector3.Cross(v[a] - v[c], v[b] - v[c]);
                if (Vector3.Dot(face, nor) >= 0) { tris.Add(c); tris.Add(a); tris.Add(b); }
                else { tris.Add(c); tris.Add(b); tris.Add(a); }
            }
        }

        public void AddMesh(Mesh mesh, Matrix4x4 m)
        {
            int s = v.Count;
            var mv = mesh.vertices; var mn = mesh.normals; var mu = mesh.uv;
            for (int i = 0; i < mv.Length; i++)
            {
                v.Add(m.MultiplyPoint3x4(mv[i]));
                n.Add(m.MultiplyVector(mn[i]).normalized);
                uv.Add(mu.Length > i ? mu[i] : Vector2.zero);
            }
            bool flip = m.determinant < 0;
            var mt = mesh.triangles;
            for (int i = 0; i < mt.Length; i += 3)
            {
                if (flip) { tris.Add(s + mt[i]); tris.Add(s + mt[i + 2]); tris.Add(s + mt[i + 1]); }
                else { tris.Add(s + mt[i]); tris.Add(s + mt[i + 1]); tris.Add(s + mt[i + 2]); }
            }
        }
    }
}
