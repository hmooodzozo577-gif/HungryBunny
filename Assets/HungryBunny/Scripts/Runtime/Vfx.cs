using System.Collections.Generic;
using UnityEngine;

namespace HungryBunny
{
    /// <summary>
    /// Builds Unity ParticleSystems from vfx.json presets (dust_puff, carrot_sparkle, crumbs, leaf_burst, confetti).
    /// Field names follow the ParticleSystem inspector, so the mapping is direct. Systems are pooled.
    /// </summary>
    public sealed class Vfx : MonoBehaviour
    {
        public static Vfx I;

        sealed class Effect
        {
            public List<Dictionary<string, object>> defs = new List<Dictionary<string, object>>();
            public List<ParticleSystem[]> pool = new List<ParticleSystem[]>();
        }

        readonly Dictionary<string, Effect> effects = new Dictionary<string, Effect>();
        readonly Dictionary<string, Mesh> meshCache = new Dictionary<string, Mesh>();

        public static Vfx Create(Transform parent)
        {
            var go = new GameObject("Vfx");
            go.transform.SetParent(parent, false);
            var v = go.AddComponent<Vfx>();
            v.Load();
            I = v;
            return v;
        }

        void Load()
        {
            var root = Design.Load("vfx");
            foreach (var o in root.Arr("effects"))
            {
                var d = o.D();
                string id = d.Str("id");
                if (d.Has("presets"))
                {
                    foreach (var kv in d.Obj("presets"))
                    {
                        var e = new Effect();
                        e.defs.Add(kv.Value.D());
                        effects[id + ":" + kv.Key] = e;
                    }
                }
                else if (d.Has("systems"))
                {
                    var e = new Effect();
                    foreach (var s in d.Arr("systems")) e.defs.Add(s.D());
                    effects[id] = e;
                }
                else
                {
                    var e = new Effect();
                    e.defs.Add(d);
                    effects[id] = e;
                }
            }
        }

        public bool Has(string key) { return effects.ContainsKey(key); }

        /// <summary>Plays an effect once at a world position. key is "id" or "id:preset" (e.g. carrot_sparkle:burst).</summary>
        public ParticleSystem[] Play(string key, Vector3 pos, Quaternion rot, float countScale = 1f)
        {
            Effect e;
            if (!effects.TryGetValue(key, out e)) return null;
            ParticleSystem[] inst = null;
            foreach (var p in e.pool)
            {
                bool busy = false;
                foreach (var ps in p) if (ps.isPlaying) busy = true;
                if (!busy) { inst = p; break; }
            }
            if (inst == null)
            {
                if (e.pool.Count >= 6) inst = e.pool[0];
                else
                {
                    inst = new ParticleSystem[e.defs.Count];
                    for (int i = 0; i < inst.Length; i++) inst[i] = Make(key + "_" + i, e.defs[i], transform, false);
                    e.pool.Add(inst);
                }
            }
            foreach (var ps in inst)
            {
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                ps.transform.SetPositionAndRotation(pos, rot);
                ps.Play(true);
            }
            return inst;
        }

        /// <summary>Creates a looping ambient system parented to something (carrot sparkle).</summary>
        public ParticleSystem Attach(string key, Transform parent)
        {
            Effect e;
            if (!effects.TryGetValue(key, out e)) return null;
            var ps = Make(key + "_attached", e.defs[0], parent, true);
            ps.transform.localPosition = Vector3.zero;
            ps.transform.localRotation = Quaternion.identity;
            return ps;
        }

        static ParticleSystem.MinMaxCurve Range(object o, float scale = 1f)
        {
            var a = o.FloatArray();
            if (a == null) return new ParticleSystem.MinMaxCurve(1f);
            if (a.Length >= 2) return new ParticleSystem.MinMaxCurve(a[0] * scale, a[1] * scale);
            return new ParticleSystem.MinMaxCurve(a[0] * scale);
        }

        static AnimationCurve Curve(List<object> keys)
        {
            var c = new AnimationCurve();
            foreach (var k in keys)
            {
                var a = k.FloatArray();
                c.AddKey(new Keyframe(a[0], a[1]));
            }
            for (int i = 0; i < c.length; i++) c.SmoothTangents(i, 0f);
            return c;
        }

        Mesh MeshFor(Dictionary<string, object> renderer)
        {
            string name = renderer.Str("mesh", "cube");
            var rot = renderer.Get("meshRotation").V3(Vector3.zero);
            var scl = renderer.Get("meshScale").V3(Vector3.one);
            string key = name + rot + scl;
            Mesh m;
            if (meshCache.TryGetValue(key, out m)) return m;
            Mesh src = name == "icosphere0" ? PrimitiveMeshes.Get("icosphere", 0, true) : PrimitiveMeshes.Get(name, 1, false);
            if (rot == Vector3.zero && scl == Vector3.one) { meshCache[key] = src; return src; }
            m = new Mesh();
            var mat = Matrix4x4.TRS(Vector3.zero, Quaternion.Euler(rot), scl);
            var v = src.vertices;
            var n = src.normals;
            for (int i = 0; i < v.Length; i++) { v[i] = mat.MultiplyPoint3x4(v[i]); n[i] = mat.MultiplyVector(n[i]).normalized; }
            m.vertices = v; m.normals = n; m.triangles = src.triangles;
            m.RecalculateBounds();
            meshCache[key] = m;
            return m;
        }

        ParticleSystem Make(string name, Dictionary<string, object> def, Transform parent, bool play)
        {
            var go = new GameObject("vfx_" + name);
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var mainJ = def.Obj("main");
            var main = ps.main;
            main.playOnAwake = false;
            main.duration = Mathf.Max(0.1f, mainJ.Num("duration", 1f));
            main.loop = mainJ.Bool("looping");
            main.startLifetime = Range(mainJ.Get("startLifetime"));
            main.startSpeed = Range(mainJ.Get("startSpeed"));
            main.maxParticles = mainJ.Int("maxParticles", 100);
            main.gravityModifier = mainJ.Num("gravityModifier");
            main.simulationSpace = mainJ.Str("simulationSpace", "World") == "Local" ? ParticleSystemSimulationSpace.Local : ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Local;

            // size (optionally non-uniform)
            var sz = mainJ.Get("startSize").FloatArray() ?? new[] { 0.1f };
            float s0 = sz[0], s1 = sz.Length > 1 ? sz[1] : sz[0];
            if (mainJ.Has("startSize3D"))
            {
                var m3 = mainJ.Get("startSize3D").V3(Vector3.one);
                main.startSize3D = true;
                main.startSizeX = new ParticleSystem.MinMaxCurve(s0 * m3.x, s1 * m3.x);
                main.startSizeY = new ParticleSystem.MinMaxCurve(s0 * m3.y, s1 * m3.y);
                main.startSizeZ = new ParticleSystem.MinMaxCurve(s0 * m3.z, s1 * m3.z);
            }
            else main.startSize = new ParticleSystem.MinMaxCurve(s0, s1);

            // rotation about the vertical axis so flat pieces read from above
            main.startRotation3D = true;
            main.startRotationY = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);

            // colour: random pick from the list
            var cols = mainJ.Arr("startColor");
            float alpha = mainJ.Num("startAlpha", 1f);
            if (cols != null && cols.Count > 0)
            {
                if (cols.Count == 1)
                {
                    var c = J.Hex((string)cols[0]); c.a = alpha;
                    main.startColor = c;
                }
                else
                {
                    var g = new Gradient();
                    g.mode = GradientMode.Fixed;
                    int n = Mathf.Min(8, cols.Count);
                    var ck = new GradientColorKey[n];
                    for (int i = 0; i < n; i++) ck[i] = new GradientColorKey(J.Hex((string)cols[i]), (i + 1f) / n);
                    g.SetKeys(ck, new[] { new GradientAlphaKey(alpha, 0f), new GradientAlphaKey(alpha, 1f) });
                    main.startColor = new ParticleSystem.MinMaxGradient(g) { mode = ParticleSystemGradientMode.RandomColor };
                }
            }

            // emission
            var em = ps.emission;
            var emJ = def.Obj("emission");
            em.rateOverTime = emJ != null ? emJ.Num("rateOverTime") : 0f;
            var bursts = new List<ParticleSystem.Burst>();
            var bl = emJ != null ? emJ.Arr("bursts") : null;
            if (bl != null)
            {
                foreach (var b in bl)
                {
                    var bd = b.D();
                    var cnt = bd.Get("count").FloatArray();
                    short lo = (short)cnt[0], hi = (short)(cnt.Length > 1 ? cnt[1] : cnt[0]);
                    bursts.Add(new ParticleSystem.Burst(bd.Num("time"), lo, hi));
                }
            }
            em.SetBursts(bursts.ToArray());

            // shape
            var sh = ps.shape;
            var shJ = def.Obj("shape");
            string type = shJ != null ? shJ.Str("type", "None") : "None";
            if (type == "None") sh.enabled = false;
            else
            {
                sh.enabled = true;
                sh.shapeType = type == "Circle" ? ParticleSystemShapeType.Circle : type == "Cone" ? ParticleSystemShapeType.Cone : ParticleSystemShapeType.Sphere;
                sh.radius = shJ.Get("radius") is double ? shJ.Num("radius") : 1f;
                sh.radiusThickness = shJ.Num("radiusThickness", 1f);
                if (shJ.Has("angle")) sh.angle = shJ.Num("angle");
                if (shJ.Has("arc")) sh.arc = shJ.Num("arc", 360f);
                sh.position = shJ.Get("position").V3(Vector3.zero);
                sh.rotation = shJ.Get("rotation").V3(Vector3.zero);
                sh.alignToDirection = shJ.Bool("alignToDirection");
            }

            // over lifetime
            if (def.Has("sizeOverLifetime"))
            {
                var so = ps.sizeOverLifetime; so.enabled = true;
                so.size = new ParticleSystem.MinMaxCurve(1f, Curve(def.Arr("sizeOverLifetime")));
            }
            if (def.Has("colorOverLifetime"))
            {
                var co = ps.colorOverLifetime; co.enabled = true;
                var ak = new List<GradientAlphaKey>();
                foreach (var k in def.Arr("colorOverLifetime")) ak.Add(new GradientAlphaKey(k.D().Num("alpha", 1f), k.D().Num("t")));
                var g = new Gradient();
                g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) }, ak.ToArray());
                co.color = g;
            }
            if (def.Has("rotationOverLifetime"))
            {
                var ro = ps.rotationOverLifetime; ro.enabled = true;
                ro.separateAxes = true;
                var r = def.Get("rotationOverLifetime").FloatArray();
                ro.y = new ParticleSystem.MinMaxCurve(r[0] * Mathf.Deg2Rad, (r.Length > 1 ? r[1] : r[0]) * Mathf.Deg2Rad);
            }
            if (def.Has("limitVelocityOverLifetime"))
            {
                var lv = ps.limitVelocityOverLifetime; lv.enabled = true;
                lv.limit = def.Obj("limitVelocityOverLifetime").Num("speed", 2f);
                lv.dampen = def.Obj("limitVelocityOverLifetime").Num("dampen", 0.2f);
            }
            if (def.Has("noise"))
            {
                var nz = ps.noise; nz.enabled = true;
                nz.strength = def.Obj("noise").Num("strength", 0.3f);
                nz.frequency = def.Obj("noise").Num("frequency", 0.5f);
                nz.scrollSpeed = def.Obj("noise").Num("scrollSpeed", 0f);
            }

            // renderer
            var rj = def.Obj("renderer");
            var pr = go.GetComponent<ParticleSystemRenderer>();
            pr.renderMode = ParticleSystemRenderMode.Mesh;
            pr.mesh = MeshFor(rj);
            pr.sharedMaterial = MaterialLib.Unlit(Color.white);
            pr.sortingOrder = rj.Int("sortOrder", 5);
            pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            pr.receiveShadows = false;

            if (play) ps.Play();
            return ps;
        }
    }
}
