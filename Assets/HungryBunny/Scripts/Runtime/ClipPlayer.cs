using System;
using System.Collections.Generic;
using UnityEngine;

namespace HungryBunny
{
    /// <summary>
    /// Plays the keyframe clips of the design package directly (no Animator needed).
    /// Frame order follows animations_mochi.json: reset to base pose, apply the active expression,
    /// then apply clip tracks on top. One "main" channel with 0.1 s crossfades, plus looping overlays
    /// (used by the carrot, which plays idle_bob and idle_spin together).
    /// </summary>
    public sealed class ClipPlayer : MonoBehaviour
    {
        public Action<string, string> OnEvent;   // (clip, event)
        public Action<string> OnClipEnd;
        public float speed = 1f;
        public string baseExpression = "neutral";

        sealed class Pose
        {
            public Vector3[] pos, rot, scl;
            public bool[] act;
            public float[] emi;
            public string[] col;
            public Pose(int n)
            {
                pos = new Vector3[n]; rot = new Vector3[n]; scl = new Vector3[n];
                act = new bool[n]; emi = new float[n]; col = new string[n];
            }
        }

        sealed class State
        {
            public ClipDef clip;
            public float time, last = -1f, fade = 1f, fadeDur;
            public bool done;
            public Pose pose;
            public HashSet<int> skip;
        }

        Transform[] tr;
        Renderer[] rend;
        PartDef[] defs;
        Dictionary<string, int> idx = new Dictionary<string, int>();
        bool[] touched;
        float[] emiBase;
        Color[] emiColor;
        float[] lastEmi;
        string[] curColor;
        Dictionary<string, ClipDef> clips = new Dictionary<string, ClipDef>();
        Dictionary<ClipDef, int[]> trackIdx = new Dictionary<ClipDef, int[]>();
        Dictionary<string, Dictionary<string, object>> expr = new Dictionary<string, Dictionary<string, object>>();
        readonly List<State> main = new List<State>();
        readonly List<State> overlays = new List<State>();
        readonly List<string[]> pending = new List<string[]>();
        MaterialPropertyBlock mpb;
        Pose scratch, blended;
        int n;

        public void Init(Rig rig, IEnumerable<ClipDef> clipList, Dictionary<string, object> expressionsRoot)
        {
            n = rig.parts.Count;
            tr = new Transform[n]; rend = new Renderer[n]; defs = new PartDef[n];
            touched = new bool[n]; emiBase = new float[n]; emiColor = new Color[n]; lastEmi = new float[n]; curColor = new string[n];
            int i = 0;
            foreach (var kv in rig.parts)
            {
                idx[kv.Key] = i;
                tr[i] = kv.Value;
                defs[i] = rig.defs[kv.Key];
                Renderer r;
                rig.renderers.TryGetValue(kv.Key, out r);
                rend[i] = r;
                Color ec; float ei;
                emiBase[i] = MaterialLib.HasEmission(defs[i].material, out ec, out ei) ? ei : -1f;
                emiColor[i] = ec;
                lastEmi[i] = -2f;
                i++;
            }
            if (clipList != null)
            {
                foreach (var c in clipList)
                {
                    clips[c.name] = c;
                    var ti = new int[c.tracks.Count];
                    for (int k = 0; k < ti.Length; k++)
                    {
                        int p;
                        ti[k] = idx.TryGetValue(c.tracks[k].target, out p) ? p : -1;
                        if (ti[k] >= 0) touched[ti[k]] = true;
                    }
                    trackIdx[c] = ti;
                }
            }
            if (expressionsRoot != null)
            {
                foreach (var kv in expressionsRoot)
                {
                    var ov = kv.Value.D().Obj("overrides");
                    expr[kv.Key] = ov ?? new Dictionary<string, object>();
                    foreach (var pk in expr[kv.Key].Keys)
                    {
                        int p;
                        if (idx.TryGetValue(pk, out p)) touched[p] = true;
                    }
                }
            }
            mpb = new MaterialPropertyBlock();
            scratch = new Pose(n);
            blended = new Pose(n);
        }

        public bool Has(string clip) { return clips.ContainsKey(clip); }
        public float ClipDuration(string clip) { ClipDef c; return clips.TryGetValue(clip, out c) ? c.duration : 0f; }
        public string CurrentClip { get { return main.Count > 0 ? main[main.Count - 1].clip.name : null; } }
        public float CurrentTime { get { return main.Count > 0 ? main[main.Count - 1].time : 0f; } }
        public bool CurrentDone { get { return main.Count == 0 || main[main.Count - 1].done; } }

        public bool IsPlaying(string clip)
        {
            return main.Count > 0 && main[main.Count - 1].clip.name == clip && !main[main.Count - 1].done;
        }

        public void SetExpression(string e) { baseExpression = e; }

        public void Play(string clip, float fade = 0.1f, bool restart = false)
        {
            ClipDef c;
            if (!clips.TryGetValue(clip, out c))
            {
                Debug.LogWarning("[HungryBunny] Clip not found: " + clip);
                return;
            }
            if (!restart && main.Count > 0)
            {
                var top = main[main.Count - 1];
                if (top.clip == c && !top.done) return;
            }
            var s = new State { clip = c, pose = new Pose(n) };
            if (main.Count == 0 || fade <= 0f) { s.fade = 1f; main.Clear(); }
            else { s.fade = 0f; s.fadeDur = fade; }
            main.Add(s);
        }

        /// <summary>Plays a looping overlay on top of the main channel. skipParts are left to the main clip.</summary>
        public void PlayOverlay(string clip, params string[] skipParts)
        {
            ClipDef c;
            if (!clips.TryGetValue(clip, out c)) return;
            foreach (var o in overlays) if (o.clip == c) return;
            var s = new State { clip = c };
            if (skipParts != null && skipParts.Length > 0)
            {
                s.skip = new HashSet<int>();
                foreach (var p in skipParts) { int i; if (idx.TryGetValue(p, out i)) s.skip.Add(i); }
            }
            overlays.Add(s);
        }

        public void StopOverlay(string clip)
        {
            overlays.RemoveAll(o => o.clip.name == clip);
        }

        public void StopOverlays() { overlays.Clear(); }

        /// <summary>Stops every clip and returns the rig to its base pose.</summary>
        public void StopAll()
        {
            main.Clear();
            overlays.Clear();
            speed = 1f;
        }

        void Update()
        {
            if (n == 0) return;
            float dt = Time.deltaTime * speed;
            foreach (var s in main) Advance(s, dt);
            foreach (var s in overlays) Advance(s, dt);
            if (main.Count > 1 && main[main.Count - 1].fade >= 1f)
                main.RemoveRange(0, main.Count - 1);
            Compose();
            if (pending.Count > 0)
            {
                var copy = pending.ToArray();
                pending.Clear();
                foreach (var p in copy)
                {
                    if (p[0] == "event") { if (OnEvent != null) OnEvent(p[1], p[2]); }
                    else if (p[0] == "end") { if (OnClipEnd != null) OnClipEnd(p[1]); }
                }
            }
        }

        void Advance(State s, float dt)
        {
            if (s.fadeDur > 0f && s.fade < 1f) s.fade = Mathf.Min(1f, s.fade + Time.deltaTime / s.fadeDur);
            if (s.done) return;
            float dur = s.clip.duration;
            float t1 = s.time + dt;
            if (s.clip.loop)
            {
                int guard = 0;
                while (t1 >= dur && guard++ < 8)
                {
                    Fire(s, s.last, dur);
                    t1 -= dur;
                    s.last = -1f;
                }
                Fire(s, s.last, t1);
                s.last = t1;
                s.time = t1;
            }
            else if (t1 >= dur)
            {
                Fire(s, s.last, dur);
                s.time = dur;
                s.last = dur;
                s.done = true;
                pending.Add(new[] { "end", s.clip.name, null });
            }
            else
            {
                Fire(s, s.last, t1);
                s.time = t1;
                s.last = t1;
            }
        }

        void Fire(State s, float a, float b)
        {
            var c = s.clip;
            for (int i = 0; i < c.evTimes.Length; i++)
                if (c.evTimes[i] > a && c.evTimes[i] <= b) pending.Add(new[] { "event", c.name, c.evNames[i] });
        }

        void FillBase(Pose p, string expression)
        {
            for (int i = 0; i < n; i++)
            {
                if (!touched[i]) continue;
                var d = defs[i];
                p.pos[i] = d.pos; p.rot[i] = d.rot; p.scl[i] = d.scale; p.act[i] = d.active;
                p.emi[i] = -1f; p.col[i] = null;
            }
            Dictionary<string, object> ov;
            if (!string.IsNullOrEmpty(expression) && expr.TryGetValue(expression, out ov))
            {
                foreach (var kv in ov)
                {
                    int i;
                    if (!idx.TryGetValue(kv.Key, out i)) continue;
                    var o = kv.Value.D();
                    if (o.Has("pos")) p.pos[i] = o.Get("pos").V3(p.pos[i]);
                    if (o.Has("rot")) p.rot[i] = o.Get("rot").V3(p.rot[i]);
                    if (o.Has("scale")) p.scl[i] = o.Get("scale").V3(p.scl[i]);
                    if (o.Has("active")) p.act[i] = o.Bool("active", p.act[i]);
                    if (o.Has("color")) p.col[i] = o.Str("color");
                }
            }
        }

        void ApplyTracks(Pose p, State s)
        {
            var c = s.clip;
            var ti = trackIdx[c];
            for (int k = 0; k < c.tracks.Count; k++)
            {
                int i = ti[k];
                if (i < 0) continue;
                if (s.skip != null && s.skip.Contains(i)) continue;
                var tk = c.tracks[k];
                var v = tk.Eval(s.time);
                switch (tk.property)
                {
                    case "localPosition": p.pos[i] = new Vector3(v[0], v[1], v[2]); break;
                    case "localEulerAngles": p.rot[i] = new Vector3(v[0], v[1], v[2]); break;
                    case "localScale": p.scl[i] = new Vector3(v[0], v[1], v[2]); break;
                    case "active": p.act[i] = v[0] > 0.5f; break;
                    case "emissionIntensity": p.emi[i] = v[0]; break;
                }
            }
        }

        string ExpressionFor(State s)
        {
            if (s.clip.loop && baseExpression != "neutral") return baseExpression;
            return s.clip.exprTimes.Length > 0 ? s.clip.ExpressionAt(s.time, baseExpression) : baseExpression;
        }

        void Compose()
        {
            Pose final;
            if (main.Count == 0)
            {
                FillBase(scratch, baseExpression);
                final = scratch;
            }
            else
            {
                for (int m = 0; m < main.Count; m++)
                {
                    var s = main[m];
                    FillBase(s.pose, ExpressionFor(s));
                    ApplyTracks(s.pose, s);
                }
                final = main[0].pose;
                for (int m = 1; m < main.Count; m++)
                {
                    float w = Mathf.SmoothStep(0f, 1f, main[m].fade);
                    Blend(final, main[m].pose, w, blended);
                    final = blended;
                }
            }
            foreach (var o in overlays)
            {
                if (main.Count == 0) { }
                ApplyTracks(final, o);
            }
            Write(final);
        }

        void Blend(Pose a, Pose b, float w, Pose o)
        {
            for (int i = 0; i < n; i++)
            {
                if (!touched[i]) continue;
                o.pos[i] = Vector3.Lerp(a.pos[i], b.pos[i], w);
                o.rot[i] = Vector3.Lerp(a.rot[i], b.rot[i], w);
                o.scl[i] = Vector3.Lerp(a.scl[i], b.scl[i], w);
                o.act[i] = w < 0.5f ? a.act[i] : b.act[i];
                o.emi[i] = b.emi[i] >= 0f ? b.emi[i] : a.emi[i];
                o.col[i] = b.col[i] ?? (w < 0.5f ? a.col[i] : null);
            }
        }

        void Write(Pose p)
        {
            for (int i = 0; i < n; i++)
            {
                if (!touched[i]) continue;
                var t = tr[i];
                t.localPosition = p.pos[i];
                t.localRotation = Quaternion.Euler(p.rot[i]);
                t.localScale = p.scl[i];
                if (t.gameObject.activeSelf != p.act[i]) t.gameObject.SetActive(p.act[i]);
                var r = rend[i];
                if (r == null) continue;
                if (p.emi[i] >= 0f && emiBase[i] >= 0f && Mathf.Abs(p.emi[i] - lastEmi[i]) > 0.002f)
                {
                    lastEmi[i] = p.emi[i];
                    r.GetPropertyBlock(mpb);
                    mpb.SetColor("_EmissionColor", emiColor[i].linear * p.emi[i]);
                    r.SetPropertyBlock(mpb);
                }
                if (p.col[i] != curColor[i])
                {
                    curColor[i] = p.col[i];
                    r.sharedMaterial = MaterialLib.Get(defs[i].material, p.col[i] != null ? J.Hex(p.col[i]) : defs[i].Color);
                }
            }
        }
    }
}
