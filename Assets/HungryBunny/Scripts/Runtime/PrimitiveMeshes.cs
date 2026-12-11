using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace HungryBunny
{
    /// <summary>
    /// Procedural meshes for every primitive named in the design package
    /// (cube, sphere, capsule, cylinder, cone, icosphere, torus, wedge).
    /// All meshes follow the dimensions in manifest.json "primitives".
    /// Own meshes (not the Unity built-ins) so they are always readable for baking.
    /// </summary>
    public static class PrimitiveMeshes
    {
        static readonly Dictionary<string, Mesh> cache = new Dictionary<string, Mesh>();

        public static Mesh Get(string primitive, int detail = 1, bool flat = false)
        {
            string key = primitive + "|" + detail + "|" + flat;
            Mesh m;
            if (cache.TryGetValue(key, out m) && m != null) return m;
            switch (primitive)
            {
                case "cube": m = Cube(); break;
                case "sphere": m = Sphere(); break;
                case "capsule": m = Capsule(); break;
                case "cylinder": m = Cylinder(); break;
                case "cone": m = Cone(); break;
                case "icosphere": m = Icosphere(detail, flat); break;
                case "torus": m = Torus(); break;
                case "wedge": m = Wedge(); break;
                default: m = Cube(); break;
            }
            m.name = "HB_" + key;
            cache[key] = m;
            return m;
        }

        sealed class MB
        {
            public readonly List<Vector3> v = new List<Vector3>();
            public readonly List<Vector3> n = new List<Vector3>();
            public readonly List<int> t = new List<int>();

            public int Add(Vector3 p, Vector3 nrm)
            {
                v.Add(p);
                n.Add(nrm);
                return v.Count - 1;
            }

            // Adds a triangle whose winding is corrected so it faces the given outward direction.
            public void Tri(int a, int b, int c, Vector3 outward)
            {
                Vector3 cr = Vector3.Cross(v[b] - v[a], v[c] - v[a]);
                if (Vector3.Dot(cr, outward) < 0f) { int tmp = b; b = c; c = tmp; }
                t.Add(a); t.Add(b); t.Add(c);
            }

            public void TriAuto(int a, int b, int c)
            {
                Tri(a, b, c, n[a] + n[b] + n[c]);
            }

            public Mesh ToMesh()
            {
                var m = new Mesh();
                m.indexFormat = IndexFormat.UInt32;
                m.SetVertices(v);
                m.SetNormals(n);
                m.SetTriangles(t, 0);
                m.RecalculateBounds();
                return m;
            }
        }

        static void FlatQuad(MB mb, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 nrm)
        {
            int ia = mb.Add(a, nrm), ib = mb.Add(b, nrm), ic = mb.Add(c, nrm), id = mb.Add(d, nrm);
            mb.Tri(ia, ib, ic, nrm);
            mb.Tri(ia, ic, id, nrm);
        }

        static void FlatTri(MB mb, Vector3 a, Vector3 b, Vector3 c, Vector3 nrm)
        {
            int ia = mb.Add(a, nrm), ib = mb.Add(b, nrm), ic = mb.Add(c, nrm);
            mb.Tri(ia, ib, ic, nrm);
        }

        static Mesh Cube()
        {
            var mb = new MB();
            const float h = 0.5f;
            FlatQuad(mb, new Vector3(h, -h, -h), new Vector3(h, h, -h), new Vector3(h, h, h), new Vector3(h, -h, h), Vector3.right);
            FlatQuad(mb, new Vector3(-h, -h, h), new Vector3(-h, h, h), new Vector3(-h, h, -h), new Vector3(-h, -h, -h), Vector3.left);
            FlatQuad(mb, new Vector3(-h, h, -h), new Vector3(-h, h, h), new Vector3(h, h, h), new Vector3(h, h, -h), Vector3.up);
            FlatQuad(mb, new Vector3(-h, -h, h), new Vector3(-h, -h, -h), new Vector3(h, -h, -h), new Vector3(h, -h, h), Vector3.down);
            FlatQuad(mb, new Vector3(-h, -h, h), new Vector3(h, -h, h), new Vector3(h, h, h), new Vector3(-h, h, h), Vector3.forward);
            FlatQuad(mb, new Vector3(h, -h, -h), new Vector3(-h, -h, -h), new Vector3(-h, h, -h), new Vector3(h, h, -h), Vector3.back);
            return mb.ToMesh();
        }

        struct Ring { public float r, y, nr, ny; public Ring(float r, float y, float nr, float ny) { this.r = r; this.y = y; this.nr = nr; this.ny = ny; } }

        static Mesh Revolve(List<Ring> profile, int seg)
        {
            var mb = new MB();
            int cols = seg + 1;
            for (int i = 0; i < profile.Count; i++)
            {
                var p = profile[i];
                for (int j = 0; j < cols; j++)
                {
                    float th = 2f * Mathf.PI * j / seg;
                    float cx = Mathf.Cos(th), sz = Mathf.Sin(th);
                    mb.Add(new Vector3(p.r * cx, p.y, p.r * sz), new Vector3(p.nr * cx, p.ny, p.nr * sz).normalized);
                }
            }
            for (int i = 0; i < profile.Count - 1; i++)
            {
                for (int j = 0; j < seg; j++)
                {
                    int a = i * cols + j, b = i * cols + j + 1, c = (i + 1) * cols + j, d = (i + 1) * cols + j + 1;
                    mb.TriAuto(a, c, b);
                    mb.TriAuto(b, c, d);
                }
            }
            return mb.ToMesh();
        }

        static Mesh Sphere()
        {
            var prof = new List<Ring>();
            const int rings = 14;
            for (int i = 0; i <= rings; i++)
            {
                float a = Mathf.PI * 0.5f - Mathf.PI * i / rings;
                prof.Add(new Ring(0.5f * Mathf.Cos(a), 0.5f * Mathf.Sin(a), Mathf.Cos(a), Mathf.Sin(a)));
            }
            return Revolve(prof, 24);
        }

        static Mesh Capsule()
        {
            var prof = new List<Ring>();
            const int half = 7;
            for (int i = 0; i <= half; i++)
            {
                float a = Mathf.PI * 0.5f * (1f - (float)i / half);
                prof.Add(new Ring(0.5f * Mathf.Cos(a), 0.5f + 0.5f * Mathf.Sin(a), Mathf.Cos(a), Mathf.Sin(a)));
            }
            for (int i = 0; i <= half; i++)
            {
                float a = -Mathf.PI * 0.5f * i / half;
                prof.Add(new Ring(0.5f * Mathf.Cos(a), -0.5f + 0.5f * Mathf.Sin(a), Mathf.Cos(a), Mathf.Sin(a)));
            }
            return Revolve(prof, 20);
        }

        static Mesh Cylinder()
        {
            var prof = new List<Ring>
            {
                new Ring(0f, 1f, 0f, 1f),
                new Ring(0.5f, 1f, 0f, 1f),
                new Ring(0.5f, 1f, 1f, 0f),
                new Ring(0.5f, -1f, 1f, 0f),
                new Ring(0.5f, -1f, 0f, -1f),
                new Ring(0f, -1f, 0f, -1f)
            };
            return Revolve(prof, 24);
        }

        static Mesh Cone()
        {
            // apex y=+1, base radius 0.5 at y=-1
            Vector2 sn = new Vector2(2f, 0.5f).normalized;
            var prof = new List<Ring>
            {
                new Ring(0f, 1f, sn.x, sn.y),
                new Ring(0.5f, -1f, sn.x, sn.y),
                new Ring(0.5f, -1f, 0f, -1f),
                new Ring(0f, -1f, 0f, -1f)
            };
            return Revolve(prof, 16);
        }

        static Mesh Torus()
        {
            var mb = new MB();
            const int ringSeg = 32, tubeSeg = 12;
            const float R = 0.45f, r = 0.05f;
            for (int i = 0; i <= ringSeg; i++)
            {
                float th = 2f * Mathf.PI * i / ringSeg;
                float ct = Mathf.Cos(th), st = Mathf.Sin(th);
                for (int j = 0; j <= tubeSeg; j++)
                {
                    float ph = 2f * Mathf.PI * j / tubeSeg;
                    float cp = Mathf.Cos(ph), sp = Mathf.Sin(ph);
                    mb.Add(new Vector3((R + r * cp) * ct, r * sp, (R + r * cp) * st), new Vector3(cp * ct, sp, cp * st));
                }
            }
            int cols = tubeSeg + 1;
            for (int i = 0; i < ringSeg; i++)
            {
                for (int j = 0; j < tubeSeg; j++)
                {
                    int a = i * cols + j, b = i * cols + j + 1, c = (i + 1) * cols + j, d = (i + 1) * cols + j + 1;
                    mb.TriAuto(a, c, b);
                    mb.TriAuto(b, c, d);
                }
            }
            return mb.ToMesh();
        }

        static Mesh Wedge()
        {
            var mb = new MB();
            const float h = 0.5f;
            // cross-section (y,z): (-h,-h) (-h,h) (h,h); width along X
            Vector3 a0 = new Vector3(-h, -h, -h), a1 = new Vector3(-h, -h, h), a2 = new Vector3(-h, h, h);
            Vector3 b0 = new Vector3(h, -h, -h), b1 = new Vector3(h, -h, h), b2 = new Vector3(h, h, h);
            FlatTri(mb, a0, a1, a2, Vector3.left);
            FlatTri(mb, b0, b1, b2, Vector3.right);
            FlatQuad(mb, a0, b0, b1, a1, Vector3.down);
            FlatQuad(mb, a1, b1, b2, a2, Vector3.forward);
            Vector3 slope = new Vector3(0f, 1f, -1f).normalized;
            FlatQuad(mb, a0, b0, b2, a2, slope);
            return mb.ToMesh();
        }

        static Mesh Icosphere(int detail, bool flat)
        {
            float t = (1f + Mathf.Sqrt(5f)) / 2f;
            var verts = new List<Vector3>
            {
                new Vector3(-1, t, 0), new Vector3(1, t, 0), new Vector3(-1, -t, 0), new Vector3(1, -t, 0),
                new Vector3(0, -1, t), new Vector3(0, 1, t), new Vector3(0, -1, -t), new Vector3(0, 1, -t),
                new Vector3(t, 0, -1), new Vector3(t, 0, 1), new Vector3(-t, 0, -1), new Vector3(-t, 0, 1)
            };
            for (int i = 0; i < verts.Count; i++) verts[i] = verts[i].normalized * 0.5f;
            var faces = new List<int[]>
            {
                new[] {0,11,5}, new[] {0,5,1}, new[] {0,1,7}, new[] {0,7,10}, new[] {0,10,11},
                new[] {1,5,9}, new[] {5,11,4}, new[] {11,10,2}, new[] {10,7,6}, new[] {7,1,8},
                new[] {3,9,4}, new[] {3,4,2}, new[] {3,2,6}, new[] {3,6,8}, new[] {3,8,9},
                new[] {4,9,5}, new[] {2,4,11}, new[] {6,2,10}, new[] {8,6,7}, new[] {9,8,1}
            };
            for (int d = 0; d < detail; d++)
            {
                var mid = new Dictionary<long, int>();
                var nf = new List<int[]>();
                foreach (var f in faces)
                {
                    int a = Mid(verts, mid, f[0], f[1]);
                    int b = Mid(verts, mid, f[1], f[2]);
                    int c = Mid(verts, mid, f[2], f[0]);
                    nf.Add(new[] { f[0], a, c });
                    nf.Add(new[] { f[1], b, a });
                    nf.Add(new[] { f[2], c, b });
                    nf.Add(new[] { a, b, c });
                }
                faces = nf;
            }
            var mb = new MB();
            if (flat)
            {
                foreach (var f in faces)
                {
                    Vector3 p0 = verts[f[0]], p1 = verts[f[1]], p2 = verts[f[2]];
                    Vector3 nrm = ((p0 + p1 + p2) / 3f).normalized;
                    FlatTri(mb, p0, p1, p2, nrm);
                }
            }
            else
            {
                foreach (var p in verts) mb.Add(p, p.normalized);
                foreach (var f in faces) mb.TriAuto(f[0], f[1], f[2]);
            }
            return mb.ToMesh();
        }

        static int Mid(List<Vector3> verts, Dictionary<long, int> cacheMid, int a, int b)
        {
            long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
            int idx;
            if (cacheMid.TryGetValue(key, out idx)) return idx;
            Vector3 m = ((verts[a] + verts[b]) * 0.5f).normalized * 0.5f;
            verts.Add(m);
            idx = verts.Count - 1;
            cacheMid[key] = idx;
            return idx;
        }
    }
}
