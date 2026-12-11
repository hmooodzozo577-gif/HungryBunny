using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace HungryBunny
{
    /// <summary>One primitive "part" of an asset, exactly as written in the design JSON.</summary>
    public sealed class PartDef
    {
        public string name, primitive, parent, material = "matte", colorHex = "#FFFFFF";
        public Vector3 pos, rot, scale = Vector3.one;
        public int detail = 1;
        public bool active = true;

        public PartDef Clone() { return (PartDef)MemberwiseClone(); }
        public Color Color { get { return J.Hex(colorHex); } }
        public Matrix4x4 Local { get { return Matrix4x4.TRS(pos, Quaternion.Euler(rot), scale); } }
    }

    public static class AssetDefs
    {
        public static PartDef ParsePart(Dictionary<string, object> d)
        {
            var p = new PartDef();
            p.name = d.Str("name");
            p.primitive = d.Str("primitive", "pivot");
            p.parent = d.Str("parent", null);
            p.pos = d.Get("pos").V3(Vector3.zero);
            p.rot = d.Get("rot").V3(Vector3.zero);
            p.scale = d.Get("scale").V3(Vector3.one);
            p.colorHex = d.Str("color", "#FFFFFF");
            p.material = d.Str("material", "matte");
            p.detail = d.Int("detail", 1);
            p.active = d.Bool("active", true);
            return p;
        }

        public static List<PartDef> ParseParts(List<object> list)
        {
            var r = new List<PartDef>();
            if (list == null) return r;
            foreach (var o in list) r.Add(ParsePart(o.D()));
            return r;
        }

        public static void ApplyOverride(PartDef p, Dictionary<string, object> o)
        {
            if (o == null) return;
            if (o.Has("pos")) p.pos = o.Get("pos").V3(p.pos);
            if (o.Has("rot")) p.rot = o.Get("rot").V3(p.rot);
            if (o.Has("scale")) p.scale = o.Get("scale").V3(p.scale);
            if (o.Has("color")) p.colorHex = o.Str("color", p.colorHex);
            if (o.Has("active")) p.active = o.Bool("active", p.active);
        }

        /// <summary>
        /// Resolves the part list of an asset file for a given variant.
        /// Variants are either a full "parts" list or an "overrides" patch on the base parts.
        /// </summary>
        public static List<PartDef> Resolve(Dictionary<string, object> asset, string variant)
        {
            List<PartDef> basis = asset.Has("parts") ? ParseParts(asset.Arr("parts")) : null;
            var variants = asset.Obj("variants");
            if (string.IsNullOrEmpty(variant) || variants == null)
            {
                if (basis != null) return basis;
                if (variants != null)
                {
                    foreach (var kv in variants) { variant = kv.Key; break; }
                }
            }
            if (variants == null || !variants.ContainsKey(variant)) return basis ?? new List<PartDef>();
            var v = variants[variant].D();
            if (v.Has("parts")) return ParseParts(v.Arr("parts"));
            if (basis == null)
            {
                foreach (var kv in variants)
                {
                    if (kv.Value.D().Has("parts")) { basis = ParseParts(kv.Value.D().Arr("parts")); break; }
                }
                if (basis == null) basis = new List<PartDef>();
            }
            var result = new List<PartDef>();
            foreach (var p in basis) result.Add(p.Clone());
            var ov = v.Obj("overrides");
            if (ov != null)
            {
                foreach (var p in result)
                {
                    if (ov.ContainsKey(p.name)) ApplyOverride(p, ov[p.name].D());
                }
            }
            return result;
        }
    }

    /// <summary>A live (non baked) instance of an asset: every part is its own GameObject.</summary>
    public sealed class Rig
    {
        public GameObject root;
        public Dictionary<string, Transform> parts = new Dictionary<string, Transform>();
        public Dictionary<string, PartDef> defs = new Dictionary<string, PartDef>();
        public Dictionary<string, Renderer> renderers = new Dictionary<string, Renderer>();
        public ClipPlayer player;
    }

    public static class PartBuilder
    {
        public static Rig BuildLive(string name, List<PartDef> defs, Transform parent)
        {
            var rig = new Rig();
            rig.root = new GameObject(name);
            if (parent != null) rig.root.transform.SetParent(parent, false);
            foreach (var d in defs)
            {
                var go = new GameObject(d.name);
                rig.parts[d.name] = go.transform;
                rig.defs[d.name] = d;
            }
            foreach (var d in defs)
            {
                var tr = rig.parts[d.name];
                Transform par = rig.root.transform;
                if (!string.IsNullOrEmpty(d.parent) && rig.parts.ContainsKey(d.parent)) par = rig.parts[d.parent];
                tr.SetParent(par, false);
                tr.localPosition = d.pos;
                tr.localRotation = Quaternion.Euler(d.rot);
                tr.localScale = d.scale;
                if (d.primitive != "pivot")
                {
                    var mf = tr.gameObject.AddComponent<MeshFilter>();
                    var mr = tr.gameObject.AddComponent<MeshRenderer>();
                    mf.sharedMesh = PrimitiveMeshes.Get(d.primitive, d.detail, MaterialLib.IsFlat(d.material));
                    mr.sharedMaterial = MaterialLib.Get(d.material, d.Color);
                    bool transparent = MaterialLib.IsTransparent(d.material);
                    mr.shadowCastingMode = transparent ? ShadowCastingMode.Off : ShadowCastingMode.On;
                    mr.receiveShadows = !transparent;
                    rig.renderers[d.name] = mr;
                }
                if (!d.active) tr.gameObject.SetActive(false);
            }
            return rig;
        }

        /// <summary>Creates a single standalone part object (used for transparent skirts of baked pieces).</summary>
        public static GameObject CreatePartObject(PartDef d, Transform parent, Matrix4x4 asset)
        {
            var go = new GameObject(d.name);
            go.transform.SetParent(parent, false);
            var m = asset * d.Local;
            go.transform.localPosition = m.GetColumn(3);
            go.transform.localRotation = Quaternion.Euler(d.rot);
            go.transform.localScale = d.scale;
            var mf = go.AddComponent<MeshFilter>();
            var mr = go.AddComponent<MeshRenderer>();
            mf.sharedMesh = PrimitiveMeshes.Get(d.primitive, d.detail, MaterialLib.IsFlat(d.material));
            mr.sharedMaterial = MaterialLib.Get(d.material, d.Color);
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return go;
        }
    }

    /// <summary>
    /// Bakes the opaque parts of one or more assets into a single vertex coloured mesh.
    /// Used for static kit pieces (hedges, floor tiles, flowers...) so hundreds of them stay cheap.
    /// </summary>
    public static class MeshBaker
    {
        public sealed class Entry
        {
            public List<PartDef> parts;
            public Matrix4x4 matrix = Matrix4x4.identity;
            public Func<Color, Color> tint;
        }

        sealed class MeshData { public Vector3[] v, n; public int[] t; }
        static readonly Dictionary<Mesh, MeshData> dataCache = new Dictionary<Mesh, MeshData>();

        public static Mesh Bake(IList<Entry> entries, string name, List<PartDef> transparentOut)
        {
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var cols = new List<Color>();
            var tris = new List<int>();
            foreach (var e in entries)
            {
                var byName = new Dictionary<string, PartDef>();
                foreach (var p in e.parts) byName[p.name] = p;
                foreach (var p in e.parts)
                {
                    if (!p.active || p.primitive == "pivot") continue;
                    if (MaterialLib.IsTransparent(p.material))
                    {
                        if (transparentOut != null) transparentOut.Add(p);
                        continue;
                    }
                    Matrix4x4 m = ChainMatrix(p, byName);
                    m = e.matrix * m;
                    Matrix4x4 nm = m.inverse.transpose;
                    Mesh src = PrimitiveMeshes.Get(p.primitive, p.detail, MaterialLib.IsFlat(p.material));
                    MeshData md;
                    if (!dataCache.TryGetValue(src, out md))
                    {
                        md = new MeshData { v = src.vertices, n = src.normals, t = src.triangles };
                        dataCache[src] = md;
                    }
                    var sv = md.v;
                    var sn = md.n;
                    var st = md.t;
                    Color c = p.Color;
                    if (e.tint != null) c = e.tint(c);
                    c = c.linear;
                    int baseIdx = verts.Count;
                    for (int i = 0; i < sv.Length; i++)
                    {
                        verts.Add(m.MultiplyPoint3x4(sv[i]));
                        norms.Add(nm.MultiplyVector(sn[i]).normalized);
                        cols.Add(c);
                    }
                    bool flip = m.determinant < 0f;
                    for (int i = 0; i < st.Length; i += 3)
                    {
                        if (flip) { tris.Add(baseIdx + st[i]); tris.Add(baseIdx + st[i + 2]); tris.Add(baseIdx + st[i + 1]); }
                        else { tris.Add(baseIdx + st[i]); tris.Add(baseIdx + st[i + 1]); tris.Add(baseIdx + st[i + 2]); }
                    }
                }
            }
            var mesh = new Mesh();
            mesh.name = name;
            mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetColors(cols);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        static Matrix4x4 ChainMatrix(PartDef p, Dictionary<string, PartDef> byName)
        {
            Matrix4x4 m = p.Local;
            string par = p.parent;
            int guard = 0;
            while (!string.IsNullOrEmpty(par) && byName.ContainsKey(par) && guard++ < 16)
            {
                var pp = byName[par];
                m = pp.Local * m;
                par = pp.parent;
            }
            return m;
        }
    }
}
