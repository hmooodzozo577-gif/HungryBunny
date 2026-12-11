using System;
using System.Collections.Generic;
using UnityEngine;

namespace HungryBunny
{
    /// <summary>Easing curves named in the design package (linear, easeIn, easeOut, easeInOut, back, bounce).</summary>
    public static class Easing
    {
        public static float Apply(string name, float t)
        {
            t = Mathf.Clamp01(t);
            switch (name)
            {
                case "easeIn": return t * t;
                case "easeOut": return 1f - (1f - t) * (1f - t);
                case "easeInOut": return t < 0.5f ? 2f * t * t : 1f - 2f * (1f - t) * (1f - t);
                case "back":
                    {
                        const float s = 1.70158f;
                        float u = t - 1f;
                        return 1f + (s + 1f) * u * u * u + s * u * u;
                    }
                case "bounce": return OutBounce(t);
                default: return t;
            }
        }

        static float OutBounce(float t)
        {
            const float n1 = 7.5625f, d1 = 2.75f;
            if (t < 1f / d1) return n1 * t * t;
            if (t < 2f / d1) { t -= 1.5f / d1; return n1 * t * t + 0.75f; }
            if (t < 2.5f / d1) { t -= 2.25f / d1; return n1 * t * t + 0.9375f; }
            t -= 2.625f / d1;
            return n1 * t * t + 0.984375f;
        }
    }

    /// <summary>One animated property of one target: a list of keys with per-key easing.</summary>
    public sealed class KeyTrack
    {
        public string target;
        public string property;
        public float[] t;
        public float[][] v;
        public string[] ease;
        public bool step;
        float[] buf;

        public static KeyTrack Parse(Dictionary<string, object> d)
        {
            var k = new KeyTrack();
            k.target = d.Has("part") ? d.Str("part") : d.Str("target");
            k.property = d.Str("property");
            k.step = k.property == "active";
            var keys = d.Arr("keys");
            int n = keys.Count;
            k.t = new float[n];
            k.v = new float[n][];
            k.ease = new string[n];
            for (int i = 0; i < n; i++)
            {
                var kd = keys[i].D();
                k.t[i] = kd.Num("t");
                k.v[i] = ToArray(kd.Get("v"));
                k.ease[i] = kd.Str("ease", "linear");
            }
            k.buf = new float[k.v[0].Length];
            return k;
        }

        static float[] ToArray(object o)
        {
            var s = o as string;
            if (s != null)
            {
                Color c = J.Hex(s);
                return new[] { c.r, c.g, c.b, c.a };
            }
            return o.FloatArray() ?? new float[1];
        }

        /// <summary>Evaluates the track at time tm. The returned array is reused between calls.</summary>
        public float[] Eval(float tm)
        {
            int n = t.Length;
            if (tm <= t[0]) return v[0];
            if (tm >= t[n - 1]) return v[n - 1];
            int i = 0;
            while (i < n - 2 && tm >= t[i + 1]) i++;
            if (step) return v[i];
            float span = t[i + 1] - t[i];
            float u = span > 1e-6f ? (tm - t[i]) / span : 1f;
            float e = Easing.Apply(ease[i], u);
            var a = v[i];
            var b = v[i + 1];
            int len = Mathf.Min(a.Length, b.Length);
            if (buf.Length != len) buf = new float[len];
            for (int c = 0; c < len; c++) buf[c] = Mathf.LerpUnclamped(a[c], b[c], e);
            return buf;
        }
    }

    /// <summary>An animation clip as described in the JSON (tracks, events, expression track).</summary>
    public sealed class ClipDef
    {
        public string name;
        public bool loop;
        public float duration;
        public string layer = "A";
        public List<KeyTrack> tracks = new List<KeyTrack>();
        public float[] exprTimes = new float[0];
        public string[] exprNames = new string[0];
        public float[] evTimes = new float[0];
        public string[] evNames = new string[0];

        public static ClipDef Parse(Dictionary<string, object> d)
        {
            var c = new ClipDef();
            c.name = d.Str("name");
            c.loop = d.Bool("loop");
            c.duration = d.Num("duration", 1f);
            c.layer = d.Str("layer", "A");
            var tr = d.Arr("tracks");
            if (tr != null) foreach (var o in tr) c.tracks.Add(KeyTrack.Parse(o.D()));
            var ex = d.Arr("expressionTrack");
            if (ex != null)
            {
                c.exprTimes = new float[ex.Count];
                c.exprNames = new string[ex.Count];
                for (int i = 0; i < ex.Count; i++)
                {
                    c.exprTimes[i] = ex[i].D().Num("t");
                    c.exprNames[i] = ex[i].D().Str("expr", "neutral");
                }
            }
            var ev = d.Arr("events");
            if (ev != null)
            {
                c.evTimes = new float[ev.Count];
                c.evNames = new string[ev.Count];
                for (int i = 0; i < ev.Count; i++)
                {
                    c.evTimes[i] = ev[i].D().Num("t");
                    c.evNames[i] = ev[i].D().Str("name");
                }
            }
            return c;
        }

        public static List<ClipDef> ParseList(List<object> list)
        {
            var r = new List<ClipDef>();
            if (list == null) return r;
            foreach (var o in list) r.Add(Parse(o.D()));
            return r;
        }

        public string ExpressionAt(float tm, string fallback)
        {
            string r = fallback;
            for (int i = 0; i < exprTimes.Length; i++) if (exprTimes[i] <= tm) r = exprNames[i];
            return r;
        }
    }
}
