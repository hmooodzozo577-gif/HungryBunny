using System.Collections.Generic;
using UnityEngine;

namespace HungryBunny
{
    /// <summary>
    /// Plays the synthesised sound effects and music loops (audio.json). Buses follow the mix rules:
    /// music -12 dB, sfx -6 dB. Music ducks on chime / fanfare / sting and switches to the faster
    /// "final 10 seconds" loop when the timer gets low. It is created once and kept between scenes
    /// (DontDestroyOnLoad), so the music continues across the menus. The Settings scene sets the
    /// music and sound effect volumes.
    /// </summary>
    public sealed class SoundManager : MonoBehaviour
    {
        public static SoundManager I;
        float musicVolume = 1f, sfxVolume = 1f;

        public void SetVolumes(float music, float sfx)
        {
            musicVolume = Mathf.Clamp01(music);
            sfxVolume = Mathf.Clamp01(sfx);
        }

        readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
        readonly Dictionary<string, float> volumes = new Dictionary<string, float>();
        readonly Dictionary<string, int> concurrency = new Dictionary<string, int>();
        readonly Dictionary<string, string> playing = new Dictionary<string, string>();
        AudioSource[] pool;
        AudioSource musicA, musicB;
        int poolIdx;
        float duck = 1f, duckTarget = 1f, duckHold;
        float musicLevel = 0f, musicTarget = 0f;
        bool finalActive;
        float finalMix;
        // Music was lowered by about 6 dB (was 0.25) so the sound effects stay clear.
        const float MusicBus = 0.12f, SfxBus = 0.5f;
        public bool muted;

        /// <summary>Optional trace of every sound event (debugging).</summary>
        public static System.Action<string> Trace;
        static string F(float v) { return v.ToString("0.0000", System.Globalization.CultureInfo.InvariantCulture); }

        /// <summary>Returns the shared sound manager, building it (and its synthesised clips) the first time.</summary>
        public static SoundManager Create()
        {
            if (I != null) return I;
            var go = new GameObject("SoundManager");
            DontDestroyOnLoad(go);
            var sm = go.AddComponent<SoundManager>();
            sm.Build();
            sm.SetVolumes(GameSession.MusicVolume, GameSession.SfxVolume);
            I = sm;
            return sm;
        }

        void Build()
        {
            var audio = Design.Load("audio");
            foreach (var o in audio.Arr("sfx"))
            {
                var d = o.D();
                string id = d.Str("id");
                clips[id] = AudioSynth.BuildSfx(d);
                volumes[id] = d.Num("volume", 0.7f);
            }
            var conc = audio.Obj("mix").Obj("concurrency");
            foreach (var kv in conc) concurrency[kv.Key] = (int)(double)kv.Value;
            pool = new AudioSource[12];
            for (int i = 0; i < pool.Length; i++)
            {
                var s = new GameObject("sfx_" + i).AddComponent<AudioSource>();
                s.transform.SetParent(transform, false);
                s.playOnAwake = false;
                pool[i] = s;
            }
            musicA = MakeMusic("music_normal", AudioSynth.BuildMusic(audio.Obj("music"), false));
            musicB = MakeMusic("music_final10", AudioSynth.BuildMusic(audio.Obj("music"), true));
        }

        AudioSource MakeMusic(string name, AudioClip clip)
        {
            var s = new GameObject(name).AddComponent<AudioSource>();
            s.transform.SetParent(transform, false);
            s.clip = clip;
            s.loop = true;
            s.playOnAwake = false;
            s.volume = 0f;
            return s;
        }

        public bool Has(string id) { return clips.ContainsKey(id); }

        public void Play(string id, float volumeScale = 1f, float pitch = 1f)
        {
            if (muted) return;
            AudioClip clip;
            if (!clips.TryGetValue(id, out clip)) return;
            int limit;
            if (concurrency.TryGetValue(id, out limit))
            {
                int active = 0;
                foreach (var p in pool) if (p.isPlaying && p.clip == clip) active++;
                if (active >= limit) return;
            }
            if (id == "hop" || id == "carrot_crunch" || id == "button_click")
                pitch *= 1f + Random.Range(-0.08f, 0.08f);
            var src = pool[poolIdx];
            poolIdx = (poolIdx + 1) % pool.Length;
            src.clip = clip;
            src.pitch = pitch;
            src.volume = Mathf.Clamp01(volumes[id] * volumeScale * SfxBus * 2f) * sfxVolume;
            if (src.volume <= 0.0001f) return;
            src.Play();
            if (Trace != null) Trace("sfx " + id + " " + F(src.volume) + " " + F(pitch));
            if (id == "clock_chime" || id == "win_fanfare" || id == "lose_sting") Duck(0.4f, 0.2f);
        }

        public void Duck(float level, float seconds)
        {
            duckTarget = level;
            duckHold = seconds;
        }

        public void StartMusic()
        {
            finalActive = false;
            finalMix = 0f;
            musicTarget = 1f;
            if (!musicA.isPlaying) { musicA.Play(); if (Trace != null) Trace("musicA_play"); }
            if (!musicB.isPlaying) { musicB.Play(); if (Trace != null) Trace("musicB_play"); }
        }

        public void SetFinalLoop(bool on)
        {
            if (on && !finalActive) { musicB.time = 0f; if (Trace != null) Trace("musicB_reset"); }
            finalActive = on;
        }

        public void StopMusic()
        {
            musicTarget = 0f;
        }

        void Update()
        {
            if (duckHold > 0f)
            {
                duckHold -= Time.unscaledDeltaTime;
                if (duckHold <= 0f) duckTarget = 1f;
            }
            duck = Mathf.MoveTowards(duck, duckTarget, Time.unscaledDeltaTime * (duckTarget < duck ? 8f : 1.6f));
            musicLevel = Mathf.MoveTowards(musicLevel, musicTarget, Time.unscaledDeltaTime * 2f);
            finalMix = Mathf.MoveTowards(finalMix, finalActive ? 1f : 0f, Time.unscaledDeltaTime * 4f);
            float master = muted ? 0f : musicLevel * duck * MusicBus * 2f * musicVolume;
            musicA.volume = master * (1f - finalMix);
            musicB.volume = master * finalMix;
            if (musicTarget <= 0f && musicLevel <= 0.001f)
            {
                if (musicA.isPlaying) { musicA.Stop(); if (Trace != null) Trace("musicA_stop"); }
                if (musicB.isPlaying) { musicB.Stop(); if (Trace != null) Trace("musicB_stop"); }
            }
        }
    }
}
