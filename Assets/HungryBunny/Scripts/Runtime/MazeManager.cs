using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace HungryBunny
{
    public enum GameState { Spawning, Playing, Shifting, Eating, Won, Losing, Lost }

    /// <summary>
    /// Runs the Gameplay scene: countdown per maze (G.ShiftSeconds), automatic hedge shift to the next of three
    /// layouts when it reaches zero, win when Mochi reaches the carrot (then the Win scene), Game Over when all
    /// three mazes expire (then the GameOver scene). The live score (GameSession) is shown on the HUD.
    /// Timing of the shift follows transition.json; clips, events and effects come from the design package.
    /// </summary>
    public sealed class MazeManager : MonoBehaviour
    {
        public static MazeManager Instance;

        public GameState state = GameState.Spawning;
        /// <summary>True once the run has started (used by the automatic test).</summary>
        public bool Ready { get; private set; }
        public int mazeIndex;
        public float timer = G.ShiftSeconds;

        public MazeView view;
        public Rig mochi, carrot, hole;
        public PlayerMovement player;
        public MazeCamera cam;
        public GameUI ui;
        public Light sun;
        public SoundManager sound;
        public Vfx vfx;
        public FinishTrigger finish;

        public Action<string> OnResult;   // "win" / "lose" (used by the automatic playtest)

        List<MazeDef> mazes;
        bool leaving;
        float winTime;
        int lastWhole;
        bool urgent;
        float pulseT = 1f, pulsePeriod = 1f;
        int biteCount;
        ThemeDef shownTheme;
        ParticleSystem[] leafPass;

        // ------------------------------------------------------------------ setup

        public void Setup(Camera camera, Light light, GameBootstrap boot)
        {
            Instance = this;
            sun = light;
            cam = camera.GetComponent<MazeCamera>();
            Physics.autoSyncTransforms = true;

            mazes = MazeDef.LoadAll();
            sound = SoundManager.Create();
            vfx = Vfx.Create(transform);

            var viewGO = new GameObject("MazeParent");
            view = viewGO.AddComponent<MazeView>();
            view.hedgePrefab = boot != null ? boot.hedgePrefab : null;
            view.floorPrefab = boot != null ? boot.floorPrefab : null;
            view.Build(mazes);

            mochi = Rigs.Create("mochi", null, null, "Mochi_Bunny", "animations_mochi");
            player = mochi.root.AddComponent<PlayerMovement>();
            player.anim = mochi.player;
            cam.followTarget = mochi.root.transform;
            player.inputEnabled = false;
            mochi.player.OnEvent = OnMochiEvent;
            mochi.player.OnClipEnd = OnMochiClipEnd;
            mochi.player.Play("idle", 0f);

            carrot = Rigs.Create("carrot", null, null, "CarrotTarget");
            if (boot != null && boot.carrotTriggerPrefab != null)
            {
                // CarrotTrigger prefab: trigger BoxCollider + kinematic Rigidbody + FinishTrigger, placed on the carrot
                var trig = Instantiate(boot.carrotTriggerPrefab, carrot.root.transform, false);
                trig.name = "CarrotTrigger";
                finish = trig.GetComponent<FinishTrigger>();
            }
            else
            {
                carrot.root.AddComponent<BoxCollider>();
                finish = carrot.root.AddComponent<FinishTrigger>();
            }
            finish.OnReached = OnCarrotReached;
            carrot.player.OnEvent = OnCarrotEvent;
            vfx.Attach("carrot_sparkle:ambient", carrot.root.transform);

            hole = Rigs.Create("kit_RabbitHole", null, null, "RabbitHole");
            hole.player.OnClipEnd = clip => { if (clip == "spawn_flash" && hole.root.activeSelf) hole.player.Play("idle_pulse", 0.1f); };

            ui = GameUI.Create(transform, SceneKind.Gameplay);
            ui.SetBestHud(GameSession.BestScore);
        }

        // ------------------------------------------------------------------ start / leave

        void Start()
        {
            BeginRun();
            ui.Fade(false);
        }

        /// <summary>Esc: back to the Main Menu scene.</summary>
        public void ExitToMenu()
        {
            if (leaving) return;
            leaving = true;
            player.inputEnabled = false;
            Scenes.Go(Scenes.MainMenu);
        }

        void BeginRun()
        {
            StopAllCoroutines();
            leaving = false;
            ui.ShowHud(true);
            mazeIndex = 0;
            view.ApplyLayout(0);
            ApplyTheme(ThemeDef.Get(mazes[0].theme));
            cam.SetTilt(false, true);
            cam.zoomAllowed = true;
            cam.SetZoomed(GameSession.StartZoomed);
            PlaceMaze(0);
            urgent = false;
            ui.SetUrgent(false);
            ui.StartTimerAnimations();
            ui.SetMaze(0);
            timer = G.ShiftSeconds;
            lastWhole = Mathf.CeilToInt(G.ShiftSeconds);
            ui.SetTimer(timer);
            sound.StartMusic();
            sound.SetFinalLoop(false);
            mochi.player.baseExpression = "neutral";
            mochi.player.StopAll();
            SpawnMochi(0);
            ui.SetScore(GameSession.ScoreFor(0, G.ShiftSeconds));
            ui.SetVignette(Color.black, 0f);
            Ready = true;
        }

        void PlaceMaze(int m)
        {
            var md = mazes[m];
            hole.root.SetActive(true);
            hole.root.transform.position = view.TileWorld(md.start);
            hole.player.Play("idle_pulse", 0f, true);
            carrot.root.SetActive(true);
            carrot.root.transform.SetPositionAndRotation(view.TileWorld(md.carrot), Quaternion.identity);
            carrot.root.transform.localScale = Vector3.one;
            carrot.player.StopAll();
            carrot.player.PlayOverlay("idle_bob");
            carrot.player.PlayOverlay("idle_spin");
            finish.ResetTrigger();
            biteCount = 0;
        }

        float YawFor(int m)
        {
            string s = mazes[m].solution;
            if (string.IsNullOrEmpty(s)) return 0f;
            switch (s[0])
            {
                case 'R': return 90f;
                case 'D': return 180f;
                case 'L': return 270f;
                default: return 0f;
            }
        }

        void SpawnMochi(int m)
        {
            state = GameState.Spawning;
            player.inputEnabled = false;
            mochi.root.SetActive(true);
            player.Teleport(view.TileWorld(mazes[m].start), YawFor(m));
            mochi.player.speed = 1f;
            mochi.player.Play("spawn", 0f, true);
            hole.player.Play("spawn_flash", 0f, true);
        }

        void EnterPlaying()
        {
            state = GameState.Playing;
            player.inputEnabled = true;
            mochi.player.Play("idle", 0.1f);
            timer = G.ShiftSeconds;
            lastWhole = Mathf.CeilToInt(G.ShiftSeconds);
            urgent = false;
        }

        // ------------------------------------------------------------------ update

        void Update()
        {
            if (leaving) return;
            if (Input.GetKeyDown(KeyCode.Escape) && state != GameState.Shifting)
            {
                ExitToMenu();
                return;
            }
            UpdateVignette();
            if (state != GameState.Playing) return;

            timer -= Time.deltaTime;
            if (timer < 0f) timer = 0f;
            ui.SetTimer(timer);
            ui.SetScore(GameSession.ScoreFor(mazeIndex, timer));
            int whole = Mathf.CeilToInt(timer - 0.0001f);
            if (whole != lastWhole)
            {
                lastWhole = whole;
                if (!urgent && whole > 0) ui.DigitPop();
                if (urgent && whole > 0)
                {
                    bool last3 = whole <= 3;
                    sound.Play("timer_tick", last3 ? 1.4f : 1f, last3 ? 1.26f : 1f);
                    ui.UrgentTick(last3);
                    pulseT = 0f;
                    pulsePeriod = last3 ? 0.5f : 1f;
                }
            }
            if (!urgent && timer < 10f && timer > 0f) EnterUrgent();

            if (timer <= 0f)
            {
                OnTimerZero();
                return;
            }
            // fallback for the trigger: close enough to the carrot
            Vector3 d = carrot.root.transform.position - mochi.root.transform.position;
            d.y = 0f;
            if (d.magnitude < 0.28f) OnCarrotReached();
        }

        void EnterUrgent()
        {
            urgent = true;
            ui.SetUrgent(true);
            sound.SetFinalLoop(true);
            mochi.player.baseExpression = "worried";
            mochi.player.PlayOverlay("worried_shake", "body_pivot", "head_pivot", "arm_l_pivot", "arm_r_pivot", "leg_l_pivot", "leg_r_pivot");
            pulseT = 0f;
            pulsePeriod = 1f;
        }

        void LeaveUrgent()
        {
            urgent = false;
            ui.SetUrgent(false);
            mochi.player.StopOverlay("worried_shake");
            mochi.player.baseExpression = "neutral";
            sound.SetFinalLoop(false);
        }

        void UpdateVignette()
        {
            if (shownTheme == null) return;
            float baseA = shownTheme.vignetteIntensity;
            Color c = shownTheme.vignetteColor;
            if (urgent && state == GameState.Playing)
            {
                pulseT += Time.deltaTime / pulsePeriod;
                float t = Mathf.Clamp01(pulseT);
                float k = t < 0.25f ? Easing.Apply("easeInOut", t / 0.25f) : 1f - Easing.Apply("easeInOut", (t - 0.25f) / 0.75f);
                ui.SetVignette(Color.Lerp(c, new Color(1f, 0.29f, 0.29f), 0.65f), baseA + 0.18f * k);
            }
            else ui.SetVignette(c, baseA);
        }

        // ------------------------------------------------------------------ themes

        void ApplyTheme(ThemeDef t)
        {
            shownTheme = t;
            t.ApplyTo(sun, cam);
        }

        void BlendTheme(ThemeDef a, ThemeDef b, float u)
        {
            u = Easing.Apply("easeInOut", u);
            sun.transform.rotation = Quaternion.Slerp(Quaternion.Euler(a.lightEuler), Quaternion.Euler(b.lightEuler), u);
            sun.color = Color.Lerp(Color.Lerp(a.lightColor, Color.white, 0.4f), Color.Lerp(b.lightColor, Color.white, 0.4f), u);
            sun.intensity = Mathf.Lerp(a.lightIntensity, b.lightIntensity, u);
            sun.shadowStrength = Mathf.Lerp(a.shadowStrength, b.shadowStrength, u);
            RenderSettings.ambientLight = Color.Lerp(a.ambient * (a.ambientIntensity + 0.35f), b.ambient * (b.ambientIntensity + 0.35f), u);
            cam.SetBackground(Color.Lerp(a.clear, b.clear, u));
            if (shownTheme != null)
            {
                shownTheme = new ThemeDef
                {
                    vignetteColor = Color.Lerp(a.vignetteColor, b.vignetteColor, u),
                    vignetteIntensity = Mathf.Lerp(a.vignetteIntensity, b.vignetteIntensity, u)
                };
            }
        }

        // ------------------------------------------------------------------ hedge shift

        void OnTimerZero()
        {
            if (mazeIndex < G.MazeCount - 1) StartCoroutine(ShiftRoutine());
            else StartCoroutine(LoseRoutine());
        }

        IEnumerator ShiftRoutine()
        {
            state = GameState.Shifting;
            player.inputEnabled = false;
            int from = mazeIndex, to = mazeIndex + 1;
            cam.zoomAllowed = false;   // show the whole garden during the hedge wave
            ThemeDef thFrom = ThemeDef.Get(mazes[from].theme), thTo = ThemeDef.Get(mazes[to].theme);
            view.BeginShift(from, to);
            ui.SetTimer(0f);
            LeaveUrgent();
            mochi.player.StopOverlay("worried_shake");

            var clock = view.ActiveClock;
            sound.Play("clock_chime");
            if (clock != null) clock.player.Play("chime_shake", 0f, true);
            cam.Shake(0.05f, 0.35f);

            float t = 0f;
            bool mochiDive = false, mochiHeld = false, mochiResumed = false, swapped = false, banner = false, carrotIn = false;
            bool leaf1 = false, leaf2 = false, rustle1 = false, rustle2 = false, musicBack = false;
            ParticleSystem[] pass = null;
            int passKind = 0;
            Vector3 newStart = view.TileWorld(mazes[to].start);
            Vector3 center = G.Tile(12, 7);
            mochi.player.baseExpression = "neutral";

            while (t < 1.6f)
            {
                t += Time.deltaTime;
                view.UpdateShift(t);

                if (!mochiDive && t >= 0.05f)
                {
                    mochiDive = true;
                    mochi.player.speed = 1f;
                    mochi.player.Play("respawn_pop", 0f, true);
                    hole.root.transform.position = mochi.root.transform.position;
                    hole.root.SetActive(true);
                    hole.player.Play("spawn_flash", 0f, true);
                }
                if (mochiDive && !mochiHeld && mochi.player.CurrentClip == "respawn_pop" && mochi.player.CurrentTime >= 0.34f)
                {
                    mochiHeld = true;
                    mochi.player.speed = 0f;
                }
                if (!rustle1 && t >= 0.30f) { rustle1 = true; sound.Play("hedge_rustle", 1f, 0.9f); }
                if (!leaf1 && t >= 0.30f) { leaf1 = true; pass = vfx.Play("leaf_burst", center, Quaternion.identity); passKind = 1; }
                if (!swapped && t >= 0.88f)
                {
                    swapped = true;
                    mazeIndex = to;
                    hole.root.transform.position = newStart;
                    hole.root.SetActive(false);
                    carrot.root.SetActive(false);
                    carrot.root.transform.SetPositionAndRotation(view.TileWorld(mazes[to].carrot), Quaternion.identity);
                    carrot.root.transform.localScale = Vector3.zero;
                    carrot.player.StopAll();
                    carrot.player.PlayOverlay("idle_bob");
                    carrot.player.PlayOverlay("idle_spin");
                    finish.ResetTrigger();
                    ui.SetMaze(to);
                    ui.PipAdvance(from, to);
                    ui.SetScore(GameSession.ScoreFor(to, G.ShiftSeconds));
                    shownTheme = thTo;
                }
                if (t >= 0.85f) BlendTheme(thFrom, thTo, Mathf.Clamp01((t - 0.85f) / 0.75f));
                if (!rustle2 && t >= 0.92f) { rustle2 = true; sound.Play("hedge_rustle", 1f, 1.1f); }
                if (!leaf2 && t >= 0.92f)
                {
                    leaf2 = true;
                    pass = vfx.Play("leaf_burst", center, Quaternion.identity);
                    passKind = 2;
                    if (pass != null) { var em = pass[0].emission; em.rateOverTime = 228f; }
                }
                if (pass != null && pass.Length > 0)
                {
                    var sh = pass[0].shape;
                    sh.radius = Mathf.Max(0.01f, passKind == 1 ? 14f * Mathf.Clamp01((t - 0.25f) / 0.63f) : 14f * Mathf.Clamp01((t - 0.90f) / 0.68f));
                }
                if (!banner && t >= 1.0f) { banner = true; ui.ShowBanner(); }
                if (!musicBack && t >= 1.0f) { musicBack = true; sound.SetFinalLoop(false); }
                if (!mochiResumed && t >= 1.14f)
                {
                    mochiResumed = true;
                    player.Teleport(newStart, YawFor(to));
                    mochi.player.speed = 1f;
                    hole.root.SetActive(true);
                    hole.player.Play("spawn_flash", 0f, true);
                }
                if (!carrotIn && t >= 1.30f)
                {
                    carrotIn = true;
                    carrot.root.SetActive(true);
                    StartCoroutine(PopCarrot());
                    vfx.Play("carrot_sparkle:burst", carrot.root.transform.position, Quaternion.identity);
                }
                yield return null;
            }
            view.EndShift();
            cam.zoomAllowed = true;
            ApplyTheme(thTo);
            mochi.player.speed = 1f;
            mochi.player.Play("idle", 0.1f);
            state = GameState.Playing;
            player.inputEnabled = true;
            timer = G.ShiftSeconds;
            lastWhole = Mathf.CeilToInt(G.ShiftSeconds);
            ui.SetTimer(timer);
            urgent = false;
        }

        IEnumerator PopCarrot()
        {
            float x = 0f;
            while (x < 0.3f)
            {
                x += Time.deltaTime;
                float s = Easing.Apply("back", x / 0.3f);
                carrot.root.transform.localScale = Vector3.one * s;
                yield return null;
            }
            carrot.root.transform.localScale = Vector3.one;
        }

        // ------------------------------------------------------------------ win

        void OnCarrotReached()
        {
            if (state != GameState.Playing) return;
            state = GameState.Eating;
            winTime = timer;   // the clock stops when Mochi reaches the carrot; this is the time bonus
            ui.SetScore(GameSession.ScoreFor(mazeIndex, winTime));
            player.inputEnabled = false;
            LeaveUrgent();
            mochi.player.baseExpression = "neutral";
            Vector3 cp = carrot.root.transform.position, mp = mochi.root.transform.position;
            Vector3 d = cp - mp; d.y = 0f;
            if (d.magnitude < 0.01f) d = mochi.root.transform.forward;
            d.Normalize();
            float yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
            player.Teleport(cp - d * 0.42f, yaw);
            carrot.root.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            carrot.player.StopAll();
            carrot.player.Play("eaten", 0.1f, true);
            mochi.player.StopOverlays();
            mochi.player.Play("eat", 0.1f, true);
            biteCount = 0;
            sound.StopMusic();
        }

        /// <summary>After the cheer and confetti, saves the result and opens the Win scene.</summary>
        IEnumerator WinRoutine()
        {
            yield return new WaitForSeconds(1.8f);
            state = GameState.Won;
            GameSession.RecordWin(mazeIndex, winTime, mochi.root.transform.position, mochi.root.transform.eulerAngles.y);
            if (OnResult != null) OnResult("win");
            leaving = true;
            Scenes.Go(Scenes.Win);
        }

        // ------------------------------------------------------------------ lose

        IEnumerator LoseRoutine()
        {
            state = GameState.Losing;
            cam.zoomAllowed = false;   // the game-over panel shows the whole maze
            player.inputEnabled = false;
            LeaveUrgent();
            ui.SetTimer(0f);
            sound.StopMusic();
            sound.Play("clock_chime");
            var clock = view.ActiveClock;
            if (clock != null) clock.player.Play("chime_shake", 0f, true);
            cam.Shake(0.05f, 0.35f);
            mochi.player.StopOverlays();
            mochi.player.Play("lose", 0.1f, true);
            yield break;
        }

        // ------------------------------------------------------------------ events

        void OnMochiClipEnd(string clip)
        {
            if (clip == "spawn" && state == GameState.Spawning) EnterPlaying();
            else if (clip == "eat" && state == GameState.Eating)
            {
                mochi.player.Play("win", 0.1f, true);
                StartCoroutine(WinRoutine());
            }
        }

        void OnMochiEvent(string clip, string ev)
        {
            if (ev.StartsWith("sfx:"))
            {
                string id = ev.Substring(4);
                float pitch = 1f;
                if (id == "carrot_crunch") { pitch = 1f + 0.06f * biteCount; biteCount++; }
                sound.Play(id, 1f, pitch);
            }
            else if (ev.StartsWith("vfx:"))
            {
                string id = ev.Substring(4);
                Vector3 p = mochi.root.transform.position;
                if (id == "dust_puff") vfx.Play("dust_puff", p, Quaternion.identity);
                else if (id == "confetti") vfx.Play("confetti", p, Quaternion.identity);
                else if (id == "carrot_sparkle") vfx.Play("carrot_sparkle:burst", carrot.root.transform.position, Quaternion.identity);
            }
            else if (ev == "game:show_lose_panel")
            {
                if (state != GameState.Losing) return;
                state = GameState.Lost;
                GameSession.RecordLoss(mochi.root.transform.position, mochi.root.transform.eulerAngles.y);
                if (OnResult != null) OnResult("lose");
                leaving = true;
                Scenes.Go(Scenes.GameOver);
            }
        }

        void OnCarrotEvent(string clip, string ev)
        {
            Vector3 cp = carrot.root.transform.position;
            if (ev == "vfx:carrot_sparkle") vfx.Play("carrot_sparkle:burst", cp, Quaternion.identity);
            else if (ev == "vfx:crumbs")
            {
                Vector3 toMochi = mochi.root.transform.position - cp; toMochi.y = 0f;
                Vector3 dir = new Vector3(toMochi.x * 0.8f, 0.5f, toMochi.z * 0.8f).normalized;
                vfx.Play("crumbs", cp + Vector3.up * 0.0f, Quaternion.FromToRotation(Vector3.up, dir));
            }
            else if (ev == "game:carrot_consumed") carrot.root.SetActive(false);
        }
    }
}
