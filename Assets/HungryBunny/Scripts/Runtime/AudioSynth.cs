using System;
using System.Collections.Generic;
using UnityEngine;

namespace HungryBunny
{
    /// <summary>
    /// Renders the WebAudio-style synthesis recipes of audio.json (osc, notes with partials, noise,
    /// filters, lfo, simple reverb) into AudioClips at start-up, and builds the music loops from the
    /// chord chart and motif. No audio files are needed.
    /// </summary>
    public static class AudioSynth
    {
        public const int SampleRate = 44100;

        sealed class Biquad
        {
            float b0, b1, b2, a1, a2, z1, z2;

            public void Set(string type, float f, float q, float sr)
            {
                f = Mathf.Clamp(f, 20f, sr * 0.45f);
                q = Mathf.Max(0.1f, q);
                float w = 2f * Mathf.PI * f / sr;
                float cs = Mathf.Cos(w), sn = Mathf.Sin(w);
                float alpha = sn / (2f * q);
                float a0 = 1f + alpha;
                switch (type)
                {
                    case "highpass": b0 = (1f + cs) / 2f; b1 = -(1f + cs); b2 = (1f + cs) / 2f; break;
                    case "bandpass": b0 = alpha; b1 = 0f; b2 = -alpha; break;
                    default: b0 = (1f - cs) / 2f; b1 = 1f - cs; b2 = (1f - cs) / 2f; break;
                }
                a1 = -2f * cs; a2 = 1f - alpha;
                b0 /= a0; b1 /= a0; b2 /= a0; a1 /= a0; a2 /= a0;
            }

            public float Process(float x)
            {
                float y = b0 * x + z1;
                z1 = b1 * x - a1 * y + z2;
                z2 = b2 * x - a2 * y;
                return y;
            }
        }

        static float Env(float t, float dur, Dictionary<string, object> g)
        {
            float a = Mathf.Max(0.0005f, g.Num("a", 0.005f));
            float peak = g.Num("peak", 0.5f);
            float d = Mathf.Max(0.0005f, g.Num("d", 0.1f));
            float s = g.Num("s", 0f);
            float r = Mathf.Max(0.0005f, g.Num("r", 0.05f));
            float sus = s * peak;
            if (t < dur)
            {
                if (t < a) return peak * t / a;
                if (t < a + d) return Mathf.Lerp(peak, sus, (t - a) / d);
                return sus;
            }
            float tr = t - dur;
            if (tr >= r) return 0f;
            float start = dur < a ? peak * dur / a : (dur < a + d ? Mathf.Lerp(peak, sus, (dur - a) / d) : sus);
            return start * (1f - tr / r);
        }

        static float Wave(string w, float ph)
        {
            ph -= Mathf.Floor(ph);
            switch (w)
            {
                case "square": return ph < 0.5f ? 0.6f : -0.6f;
                case "sawtooth": return (ph * 2f - 1f) * 0.7f;
                case "triangle": return (Mathf.Abs(ph * 4f - 2f) - 1f);
                default: return Mathf.Sin(ph * 2f * Mathf.PI);
            }
        }

        static void Tone(float[] buf, float t0, float dur, string wave, float f0, float f1, bool expCurve,
            Dictionary<string, object> gain, Dictionary<string, object> filter, Dictionary<string, object> lfo,
            List<object> partials)
        {
            int sr = SampleRate;
            float rel = Mathf.Max(0.0005f, gain.Num("r", 0.05f));
            int start = Mathf.Max(0, (int)(t0 * sr));
            int count = (int)((dur + rel) * sr);
            Biquad bq = null;
            float ff0 = 0, ff1 = 0, fq = 1f;
            string ftype = null;
            if (filter != null)
            {
                bq = new Biquad();
                var fr = filter.Get("freq").FloatArray();
                ff0 = fr[0]; ff1 = fr.Length > 1 ? fr[1] : fr[0];
                fq = filter.Num("q", 0.7f);
                ftype = filter.Str("type", "lowpass");
            }
            string lfoT = lfo != null ? lfo.Str("target") : null;
            float lfoRate = lfo != null ? lfo.Num("rate") : 0f, lfoDepth = lfo != null ? lfo.Num("depth") : 0f;
            int np = partials != null && partials.Count > 0 ? partials.Count : 1;
            var ratio = new float[np]; var pg = new float[np]; var pd = new float[np]; var ph = new float[np];
            float gsum = 0f;
            for (int p = 0; p < np; p++)
            {
                if (partials != null && partials.Count > 0)
                {
                    var pp = partials[p].D();
                    ratio[p] = pp.Num("ratio", 1f); pg[p] = pp.Num("gain", 1f); pd[p] = pp.Num("decay", 1f);
                }
                else { ratio[p] = 1f; pg[p] = 1f; pd[p] = 0f; }
                gsum += pg[p];
            }
            for (int i = 0; i < count; i++)
            {
                int bi = start + i;
                if (bi >= buf.Length) break;
                float t = (float)i / sr;
                float u = dur > 0f ? Mathf.Clamp01(t / dur) : 1f;
                float f = expCurve ? f0 * Mathf.Pow(Mathf.Max(f1, 1f) / Mathf.Max(f0, 1f), u) : Mathf.Lerp(f0, f1, u);
                if (lfoT == "freq") f += lfoDepth * Mathf.Sin(2f * Mathf.PI * lfoRate * t);
                float s = 0f;
                for (int p = 0; p < np; p++)
                {
                    ph[p] += f * ratio[p] / sr;
                    float a = pg[p];
                    if (pd[p] > 0f) a *= Mathf.Exp(-3f * t / pd[p]);
                    s += Wave(wave, ph[p]) * a;
                }
                s /= gsum;
                float e = Env(t, dur, gain);
                if (lfoT == "gain") e *= 1f - lfoDepth + lfoDepth * (0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * lfoRate * t));
                s *= e;
                if (bq != null)
                {
                    if ((i & 31) == 0) bq.Set(ftype, Mathf.Lerp(ff0, ff1, u), fq, sr);
                    s = bq.Process(s);
                }
                buf[bi] += s;
            }
        }

        static void Noise(float[] buf, float t0, float dur, string color, Dictionary<string, object> gain,
            Dictionary<string, object> filter, Dictionary<string, object> lfo, System.Random rnd)
        {
            int sr = SampleRate;
            float rel = Mathf.Max(0.0005f, gain.Num("r", 0.05f));
            int start = Mathf.Max(0, (int)(t0 * sr));
            int count = (int)((dur + rel) * sr);
            Biquad bq = null;
            float ff0 = 0, ff1 = 0, fq = 1f;
            string ftype = null;
            if (filter != null)
            {
                bq = new Biquad();
                var fr = filter.Get("freq").FloatArray();
                ff0 = fr[0]; ff1 = fr.Length > 1 ? fr[1] : fr[0];
                fq = filter.Num("q", 0.7f);
                ftype = filter.Str("type", "lowpass");
            }
            string lfoT = lfo != null ? lfo.Str("target") : null;
            float lfoRate = lfo != null ? lfo.Num("rate") : 0f, lfoDepth = lfo != null ? lfo.Num("depth") : 0f;
            float b0 = 0, b1 = 0, b2 = 0, b3 = 0, b4 = 0, b5 = 0, b6 = 0, brown = 0;
            for (int i = 0; i < count; i++)
            {
                int bi = start + i;
                if (bi >= buf.Length) break;
                float t = (float)i / sr;
                float u = dur > 0f ? Mathf.Clamp01(t / dur) : 1f;
                float white = (float)(rnd.NextDouble() * 2.0 - 1.0);
                float s;
                if (color == "pink")
                {
                    b0 = 0.99886f * b0 + white * 0.0555179f; b1 = 0.99332f * b1 + white * 0.0750759f;
                    b2 = 0.96900f * b2 + white * 0.1538520f; b3 = 0.86650f * b3 + white * 0.3104856f;
                    b4 = 0.55000f * b4 + white * 0.5329522f; b5 = -0.7616f * b5 - white * 0.0168980f;
                    s = (b0 + b1 + b2 + b3 + b4 + b5 + b6 + white * 0.5362f) * 0.11f;
                    b6 = white * 0.115926f;
                }
                else if (color == "brown")
                {
                    brown = (brown + 0.02f * white) / 1.02f;
                    s = brown * 3.5f;
                }
                else s = white;
                float e = Env(t, dur, gain);
                if (lfoT == "gain") e *= 1f - lfoDepth + lfoDepth * (0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * lfoRate * t));
                s *= e;
                if (bq != null)
                {
                    if ((i & 31) == 0) bq.Set(ftype, Mathf.Lerp(ff0, ff1, u), fq, sr);
                    s = bq.Process(s);
                }
                buf[bi] += s;
            }
        }

        static void Reverb(float[] buf, float amount)
        {
            float[] delays = { 0.0297f, 0.0371f, 0.0411f, 0.0437f };
            var dry = (float[])buf.Clone();
            for (int d = 0; d < delays.Length; d++)
            {
                int dl = (int)(delays[d] * SampleRate);
                for (int i = dl; i < buf.Length; i++)
                    buf[i] += amount * 0.35f * buf[i - dl] * 0.6f;
            }
            for (int i = 0; i < buf.Length; i++) buf[i] = Mathf.Lerp(dry[i], buf[i], 1f);
        }

        public static AudioClip BuildSfx(Dictionary<string, object> sfx)
        {
            string id = sfx.Str("id");
            var synth = sfx.Obj("synth");
            var layers = synth.Arr("layers");
            var master = synth.Obj("master");
            float dur = sfx.Num("duration", 1f);
            float reverb = master != null ? master.Num("reverb") : 0f;
            float extent = dur;
            foreach (var lo in layers)
            {
                var l = lo.D();
                float rel = l.Obj("gain").Num("r", 0.05f);
                float t0 = l.Num("t0");
                if (l.Str("type") == "notes")
                {
                    foreach (var no in l.Arr("notes")) extent = Mathf.Max(extent, t0 + no.D().Num("t") + no.D().Num("dur") + rel);
                }
                else extent = Mathf.Max(extent, t0 + l.Num("dur") + rel);
            }
            extent += reverb > 0.01f ? 0.5f : 0.05f;
            var buf = new float[(int)(extent * SampleRate)];
            var rnd = new System.Random(id.GetHashCode());
            foreach (var lo in layers)
            {
                var l = lo.D();
                string type = l.Str("type");
                var gain = l.Obj("gain");
                var filter = l.Obj("filter");
                var lfo = l.Obj("lfo");
                if (type == "osc")
                {
                    var f = l.Get("freq").FloatArray();
                    Tone(buf, l.Num("t0"), l.Num("dur"), l.Str("wave", "sine"), f[0], f[1], l.Str("freqCurve", "exp") == "exp", gain, filter, lfo, null);
                }
                else if (type == "notes")
                {
                    foreach (var no in l.Arr("notes"))
                    {
                        var n = no.D();
                        float fr = n.Num("freq");
                        Tone(buf, l.Num("t0") + n.Num("t"), n.Num("dur"), l.Str("wave", "sine"), fr, fr, false, gain, filter, lfo, l.Arr("partials"));
                    }
                }
                else if (type == "noise")
                {
                    Noise(buf, l.Num("t0"), l.Num("dur"), l.Str("color", "white"), gain, filter, lfo, rnd);
                }
            }
            if (reverb > 0.01f) Reverb(buf, reverb);
            float mg = master != null ? master.Num("gain", 1f) : 1f;
            float peak = 0f;
            for (int i = 0; i < buf.Length; i++) { buf[i] *= mg; peak = Mathf.Max(peak, Mathf.Abs(buf[i])); }
            if (peak > 0.95f) { float k = 0.95f / peak; for (int i = 0; i < buf.Length; i++) buf[i] *= k; }
            var clip = AudioClip.Create("sfx_" + id, buf.Length, 1, SampleRate, false);
            clip.SetData(buf, 0);
            return clip;
        }

        // ---------------------------------------------------------------- music

        static float Midi(int note) { return 440f * Mathf.Pow(2f, (note - 69) / 12f); }

        static readonly Dictionary<string, int[]> chordTones = new Dictionary<string, int[]>
        {
            { "C", new[] { 0, 4, 7 } }, { "Am", new[] { 9, 0, 4 } }, { "F", new[] { 5, 9, 0 } }, { "G", new[] { 7, 11, 2 } },
            { "Em", new[] { 4, 7, 11 } }, { "D", new[] { 2, 6, 9 } }, { "A", new[] { 9, 1, 4 } }, { "Bm", new[] { 11, 2, 6 } }
        };

        static void Pluck(float[] buf, float t, float freq, float dur, float amp, bool marimba)
        {
            var g = new Dictionary<string, object>
            {
                { "a", 0.004 }, { "peak", (double)amp }, { "d", (double)dur }, { "s", 0.0 }, { "r", 0.04 }
            };
            List<object> partials = null;
            if (marimba)
            {
                partials = new List<object>
                {
                    new Dictionary<string, object> { { "ratio", 1.0 }, { "gain", 1.0 }, { "decay", (double)dur } },
                    new Dictionary<string, object> { { "ratio", 4.0 }, { "gain", 0.35 }, { "decay", (double)(dur * 0.3f) } }
                };
            }
            Tone(buf, t, dur * 0.5f, marimba ? "sine" : "triangle", freq, freq, false, g, null, null, partials);
        }

        static void Shaker(float[] buf, float t, float amp, System.Random rnd)
        {
            var g = new Dictionary<string, object> { { "a", 0.002 }, { "peak", (double)amp }, { "d", 0.03 }, { "s", 0.0 }, { "r", 0.01 } };
            var f = new Dictionary<string, object> { { "type", "highpass" }, { "freq", new List<object> { 5000.0, 5000.0 } }, { "q", 0.7 } };
            Noise(buf, t, 0.03f, "white", g, f, null, rnd);
        }

        static void Wood(float[] buf, float t, float amp)
        {
            var g = new Dictionary<string, object> { { "a", 0.001 }, { "peak", (double)amp }, { "d", 0.04 }, { "s", 0.0 }, { "r", 0.01 } };
            Tone(buf, t, 0.03f, "sine", 1100f, 800f, true, g, null, null, null);
        }

        public static AudioClip BuildMusic(Dictionary<string, object> music, bool final10)
        {
            var spec = music.Obj(final10 ? "final10" : "normal");
            float bpm = spec.Num("bpm", 112f);
            int bars = spec.Int("bars", 16);
            float beat = 60f / bpm;
            int transpose = final10 ? 2 : 0;
            var chords = new List<string>();
            foreach (var c in spec.Arr("chords")) chords.Add((string)c);
            float total = bars * 4 * beat;
            var buf = new float[(int)((total + 1.2f) * SampleRate)];
            var rnd = new System.Random(final10 ? 31 : 17);
            float lead = Mathf.Pow(10f, -14f / 20f), bass = Mathf.Pow(10f, -16f / 20f), uke = Mathf.Pow(10f, -20f / 20f),
                  perc = Mathf.Pow(10f, -24f / 20f), glock = Mathf.Pow(10f, -22f / 20f);
            lead *= 3.2f; bass *= 3.2f; uke *= 3.2f; perc *= 3.2f; glock *= 3.2f;

            var motif = new List<float[]>();
            var mn = music.Obj("normal").Obj("motifPhraseA").Arr("notes");
            foreach (var o in mn)
            {
                var a = o.FloatArray();
                motif.Add(a);
            }
            for (int bar = 0; bar < bars; bar++)
            {
                string chord = chords[bar % chords.Count];
                int[] tones;
                if (!chordTones.TryGetValue(chord, out tones)) tones = chordTones["C"];
                float t0 = bar * 4 * beat;
                int root = tones[0];
                // bass: root and fifth on beats 1 and 3
                Pluck(buf, t0, Midi(36 + root + transpose), 0.35f, bass, false);
                Pluck(buf, t0 + 2 * beat, Midi(36 + (root + 7) % 12 + transpose), 0.35f, bass, false);
                // ukulele strums on beats 1.5 and 3.5
                foreach (float off in new[] { 1.5f, 3.5f })
                {
                    for (int k = 0; k < 3; k++)
                        Pluck(buf, t0 + off * beat + k * 0.012f, Midi(60 + tones[k] + transpose), 0.22f, uke, false);
                }
                // percussion
                for (int e = 0; e < 8; e++) Shaker(buf, t0 + e * 0.5f * beat, e % 2 == 1 ? perc * 1.6f : perc, rnd);
                Wood(buf, t0 + 1 * beat, perc * 2f);
                Wood(buf, t0 + 3 * beat, perc * 2f);
                if (final10) for (int b = 0; b < 4; b++) Wood(buf, t0 + b * beat + 0.5f * beat, perc * 2.4f);
                // lead: motif in bars 0-3 and 4-7, countermelody arpeggio in B part
                if (bar < 8 && !final10)
                {
                    int phraseBar = bar % 4;
                    foreach (var n in motif)
                    {
                        int nb = (int)(n[0] / 4f);
                        if (nb != phraseBar) continue;
                        float st = (n[0] - nb * 4) * beat + t0;
                        float dur = n[2] * beat;
                        if (bar == 7 && n[0] >= 14f) { dur = 3f * beat; }
                        Pluck(buf, st, Midi((int)n[1]), Mathf.Max(0.3f, dur * 0.9f), lead, true);
                    }
                }
                else if (final10)
                {
                    foreach (var n in motif)
                    {
                        int nb = (int)(n[0] / 4f);
                        if (nb != bar % 4) continue;
                        float st = (n[0] - nb * 4) * beat + t0;
                        Pluck(buf, st, Midi((int)n[1] + transpose), Mathf.Max(0.25f, n[2] * beat * 0.9f), lead, true);
                        Pluck(buf, st, Midi((int)n[1] + 12 + transpose), 0.18f, lead * 0.4f, false);
                    }
                }
                else
                {
                    for (int e = 0; e < 8; e++)
                    {
                        int tone = tones[(e * 2 + (bar % 2)) % 3];
                        Pluck(buf, t0 + e * 0.5f * beat, Midi(72 + tone + (e % 4 == 3 ? 12 : 0)), 0.3f, lead * 0.8f, true);
                    }
                }
                // glockenspiel at the end of each 4 bar phrase
                if (bar % 4 == 3 && !final10) Pluck(buf, t0 + 3 * beat, Midi(96 + root), 0.8f, glock, false);
            }
            // wrap the tail so the loop is seamless
            int loopLen = (int)(total * SampleRate);
            for (int i = loopLen; i < buf.Length; i++) buf[i - loopLen] += buf[i];
            var data = new float[loopLen];
            Array.Copy(buf, data, loopLen);
            float peak = 0f;
            for (int i = 0; i < data.Length; i++) peak = Mathf.Max(peak, Mathf.Abs(data[i]));
            if (peak > 0.0001f) { float k = 0.85f / peak; for (int i = 0; i < data.Length; i++) data[i] *= k; }
            var clip = AudioClip.Create(final10 ? "music_final10" : "music_normal", loopLen, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
