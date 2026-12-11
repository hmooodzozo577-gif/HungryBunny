using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace HungryBunny
{
    public sealed class UiTarget
    {
        public RectTransform rt;
        public CanvasGroup cg;
        public Graphic g;
        public Vector2 restPos;
        public Vector3 restScale = Vector3.one;
    }

    /// <summary>
    /// Plays the UI animations of ui_styles.json (anchoredPosition offsets, localScale, rotationZ, alpha, color)
    /// on registered RectTransforms. Keys use the same easing names as the 3D clips.
    /// </summary>
    public sealed class UiAnimator : MonoBehaviour
    {
        sealed class Run
        {
            public ClipDef clip;
            public float t, speed = 1f;
            public Action done;
            public Dictionary<string, string> remap;
            public bool finished;
        }

        readonly Dictionary<string, UiTarget> targets = new Dictionary<string, UiTarget>();
        readonly Dictionary<string, ClipDef> clips = new Dictionary<string, ClipDef>();
        readonly List<Run> runs = new List<Run>();

        public void LoadClips()
        {
            var root = Design.Load("ui_styles");
            foreach (var o in root.Arr("animations"))
            {
                var c = ClipDef.Parse(o.D());
                clips[c.name] = c;
            }
        }

        public UiTarget Register(string path, RectTransform rt, Graphic g = null)
        {
            var t = new UiTarget();
            t.rt = rt;
            t.g = g;
            t.cg = rt.GetComponent<CanvasGroup>();
            if (t.cg == null) t.cg = rt.gameObject.AddComponent<CanvasGroup>();
            t.restPos = rt.anchoredPosition;
            t.restScale = rt.localScale;
            targets[path] = t;
            return t;
        }

        public UiTarget Target(string path)
        {
            UiTarget t;
            return targets.TryGetValue(path, out t) ? t : null;
        }

        public bool IsRunning(string clip)
        {
            foreach (var r in runs) if (r.clip.name == clip && !r.finished) return true;
            return false;
        }

        public void Play(string clip, float speed = 1f, Action done = null, Dictionary<string, string> remap = null)
        {
            ClipDef c;
            if (!clips.TryGetValue(clip, out c))
            {
                Debug.LogWarning("[HungryBunny] UI clip not found: " + clip);
                if (done != null) done();
                return;
            }
            runs.RemoveAll(r => r.clip == c);
            var run = new Run { clip = c, speed = speed, done = done, remap = remap };
            runs.Add(run);
            Apply(run);
        }

        public void SetSpeed(string clip, float speed)
        {
            foreach (var r in runs) if (r.clip.name == clip) r.speed = speed;
        }

        /// <summary>Restarts a looping clip from t = 0 (used on every whole-second tick).</summary>
        public void Restart(string clip)
        {
            foreach (var r in runs) if (r.clip.name == clip) { r.t = 0f; r.finished = false; }
        }

        public void Stop(string clip)
        {
            runs.RemoveAll(r => r.clip.name == clip);
        }

        public void ResetTarget(string path)
        {
            var t = Target(path);
            if (t == null) return;
            t.rt.anchoredPosition = t.restPos;
            t.rt.localScale = t.restScale;
            t.rt.localRotation = Quaternion.identity;
            t.cg.alpha = 1f;
        }

        public void SetRest(string path, Vector2 pos)
        {
            var t = Target(path);
            if (t != null) { t.restPos = pos; t.rt.anchoredPosition = pos; }
        }

        void Update()
        {
            if (runs.Count == 0) return;
            float dt = Time.unscaledDeltaTime;
            var snapshot = runs.ToArray();
            foreach (var r in snapshot)
            {
                if (r.finished) continue;
                r.t += dt * r.speed;
                float dur = r.clip.duration;
                if (r.clip.loop) { while (r.t >= dur) r.t -= dur; }
                else if (r.t >= dur) { r.t = dur; r.finished = true; }
                Apply(r);
                if (r.finished)
                {
                    runs.Remove(r);
                    if (r.done != null) r.done();
                }
            }
        }

        UiTarget Resolve(Run run, string path)
        {
            if (run.remap != null)
            {
                foreach (var kv in run.remap)
                {
                    if (path == kv.Key) { path = kv.Value; break; }
                    if (path.StartsWith(kv.Key + "/")) { path = kv.Value + path.Substring(kv.Key.Length); break; }
                }
            }
            UiTarget t;
            return targets.TryGetValue(path, out t) ? t : null;
        }

        void Apply(Run run)
        {
            foreach (var tk in run.clip.tracks)
            {
                var tg = Resolve(run, tk.target);
                if (tg == null) continue;
                var v = tk.Eval(run.t);
                switch (tk.property)
                {
                    case "anchoredPosition": tg.rt.anchoredPosition = tg.restPos + new Vector2(v[0], v[1]); break;
                    case "localScale": tg.rt.localScale = new Vector3(v[0], v[1], 1f); break;
                    case "rotationZ": tg.rt.localRotation = Quaternion.Euler(0f, 0f, v[0]); break;
                    case "alpha": tg.cg.alpha = v[0]; break;
                    case "color": if (tg.g != null && v.Length >= 3) tg.g.color = new Color(v[0], v[1], v[2], v.Length > 3 ? v[3] : 1f); break;
                }
            }
        }
    }
}
