using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace HungryBunny
{
    /// <summary>
    /// Runs the four non-gameplay scenes: Main Menu, Settings, Win and Game Over.
    /// Each one builds a garden backdrop with Mochi from the design package (one maze only), frames the camera,
    /// handles the music, builds its UI (GameUI) and connects the buttons to the scene navigation (Scenes.Go).
    /// </summary>
    public sealed class FrontEndScene : MonoBehaviour
    {
        public static FrontEndScene Current;

        public SceneKind kind;
        public GameUI ui;
        /// <summary>True once the scene has faded in and its buttons can be used (used by the automatic test).</summary>
        public bool Ready { get; private set; }

        MazeCamera cam;
        SoundManager sound;
        Vfx vfx;
        MazeView view;
        Rig mochi, carrot, hole;
        float winLoopWait = -1f;

        // ------------------------------------------------------------------ setup

        public void Setup(SceneKind sceneKind, Camera camera, Light sun, GameBootstrap boot)
        {
            Current = this;
            kind = sceneKind;
            cam = camera.GetComponent<MazeCamera>();
            sound = SoundManager.Create();
            vfx = Vfx.Create(transform);

            // garden backdrop: Main Menu = Maze 1, Settings = Maze 2, Win = the maze that was won, Game Over = Maze 3
            var mazes = MazeDef.LoadAll();
            int m = 0;
            if (kind == SceneKind.Settings) m = 1;
            else if (kind == SceneKind.Win) m = GameSession.HasResult ? Mathf.Clamp(GameSession.Maze, 0, mazes.Count - 1) : 0;
            else if (kind == SceneKind.GameOver) m = mazes.Count - 1;
            var md = mazes[m];

            var viewGO = new GameObject("MazeParent");
            view = viewGO.AddComponent<MazeView>();
            view.hedgePrefab = boot != null ? boot.hedgePrefab : null;
            view.floorPrefab = boot != null ? boot.floorPrefab : null;
            view.Build(new List<MazeDef> { md });
            view.ApplyLayout(0);
            ThemeDef.Get(md.theme).ApplyTo(sun, cam);
            var clock = view.ActiveClock;
            if (clock != null) clock.player.Play("pendulum_idle", 0f);

            mochi = Rigs.Create("mochi", null, null, "Mochi_Bunny", "animations_mochi");
            mochi.player.OnEvent = OnMochiEvent;
            mochi.player.OnClipEnd = OnMochiClipEnd;

            ui = GameUI.Create(transform, kind);
            cam.zoomAllowed = false;
            cam.SetZoomed(false);

            switch (kind)
            {
                case SceneKind.MainMenu: SetupMenu(md); break;
                case SceneKind.Settings: SetupSettings(md); break;
                case SceneKind.Win: SetupWin(md); break;
                case SceneKind.GameOver: SetupGameOver(md); break;
            }
        }

        void Start()
        {
            ui.Fade(false, () => Ready = true);
        }

        static float YawFor(MazeDef m)
        {
            string s = m.solution;
            if (string.IsNullOrEmpty(s)) return 0f;
            switch (s[0])
            {
                case 'R': return 90f;
                case 'D': return 180f;
                case 'L': return 270f;
                default: return 0f;
            }
        }

        void PlaceMochi(Vector3 pos, float yaw, string expression)
        {
            mochi.root.transform.SetPositionAndRotation(new Vector3(pos.x, 0f, pos.z), Quaternion.Euler(0f, yaw, 0f));
            mochi.player.baseExpression = expression;
            mochi.player.Play("idle", 0f);
        }

        void AddCarrotAndHole(MazeDef md)
        {
            carrot = Rigs.Create("carrot", null, null, "CarrotTarget");
            carrot.root.transform.position = view.TileWorld(md.carrot);
            carrot.player.PlayOverlay("idle_bob");
            carrot.player.PlayOverlay("idle_spin");
            vfx.Attach("carrot_sparkle:ambient", carrot.root.transform);
            hole = Rigs.Create("kit_RabbitHole", null, null, "RabbitHole");
            hole.root.transform.position = view.TileWorld(md.start);
            hole.player.Play("idle_pulse", 0f, true);
        }

        /// <summary>Close tilted view with Mochi on the left third of the screen (the result panel is on the right).</summary>
        void FrameMochiLeft()
        {
            cam.SetTilt(true, true);
            cam.sizeOverride = 3.2f;
            float halfWidth = cam.sizeOverride * Mathf.Max(1f, cam.GetComponent<Camera>().aspect);
            cam.focus = mochi.root.transform.position + new Vector3(halfWidth * 0.5f, 0f, 0f);
        }

        // ------------------------------------------------------------------ Main Menu

        void SetupMenu(MazeDef md)
        {
            AddCarrotAndHole(md);
            PlaceMochi(view.TileWorld(md.start), YawFor(md), "neutral");
            cam.SetTilt(true, true);
            ui.SetVignette(Color.black, 0.1f);
            ui.ShowTitle(true);
            ui.SetBest(GameSession.BestScore, GameSession.BestStars);
            ui.StartButton.onClick = () => Scenes.Go(Scenes.Gameplay);
            ui.SettingsButton.onClick = () => Scenes.Go(Scenes.Settings);
            ui.QuitButton.onClick = Quit;
            sound.StartMusic();
            sound.SetFinalLoop(false);
        }

        static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        // ------------------------------------------------------------------ Settings

        void SetupSettings(MazeDef md)
        {
            AddCarrotAndHole(md);
            PlaceMochi(view.TileWorld(md.start), YawFor(md), "happy");
            cam.SetTilt(true, true);
            ui.SetVignette(Color.black, 0.35f);
            RefreshSettings();
            ui.MusicMinus.onClick = () => ChangeVolume(true, -0.1f);
            ui.MusicPlus.onClick = () => ChangeVolume(true, 0.1f);
            ui.SfxMinus.onClick = () => ChangeVolume(false, -0.1f);
            ui.SfxPlus.onClick = () => ChangeVolume(false, 0.1f);
            ui.ZoomToggle.onClick = () => { GameSession.StartZoomed = !GameSession.StartZoomed; RefreshSettings(); };
            ui.BackButton.onClick = () => Scenes.Go(Scenes.MainMenu);
            ui.ShowSettingsPanel();
            sound.StartMusic();
            sound.SetFinalLoop(false);
        }

        void ChangeVolume(bool music, float delta)
        {
            if (music) GameSession.MusicVolume = Mathf.Round((GameSession.MusicVolume + delta) * 10f) / 10f;
            else GameSession.SfxVolume = Mathf.Round((GameSession.SfxVolume + delta) * 10f) / 10f;
            sound.SetVolumes(GameSession.MusicVolume, GameSession.SfxVolume);
            if (!music) sound.Play("hop");
            RefreshSettings();
        }

        void RefreshSettings()
        {
            ui.SetSettings(GameSession.MusicVolume, GameSession.SfxVolume, GameSession.StartZoomed);
        }

        // ------------------------------------------------------------------ Win

        void SetupWin(MazeDef md)
        {
            Vector3 pos = GameSession.HasResult ? GameSession.MochiPos : view.TileWorld(md.carrot);
            float yaw = GameSession.HasResult ? GameSession.MochiYaw : 180f;
            PlaceMochi(pos, yaw, "happy");
            mochi.player.Play("win", 0f, true);
            FrameMochiLeft();
            ui.SetVignette(Color.black, 0.12f);
            ui.PrimaryButton.onClick = () => Scenes.Go(Scenes.Gameplay);
            ui.MenuButton.onClick = () => Scenes.Go(Scenes.MainMenu);
            ui.ShowWinResult(GameSession.Maze, GameSession.Score, GameSession.MazeBonusPoints, GameSession.TimeBonusPoints,
                GameSession.TimeLeft, GameSession.Stars, GameSession.BestScore, GameSession.NewBest);
            sound.StartMusic();
            sound.SetFinalLoop(false);
        }

        // ------------------------------------------------------------------ Game Over

        void SetupGameOver(MazeDef md)
        {
            Vector3 pos = GameSession.HasResult ? GameSession.MochiPos : view.TileWorld(md.start);
            float yaw = GameSession.HasResult ? GameSession.MochiYaw : YawFor(md);
            PlaceMochi(pos, yaw, "sad");
            FrameMochiLeft();
            ui.SetVignette(new Color(0.29f, 0.18f, 0.16f), 0.3f);
            ui.PrimaryButton.onClick = () => Scenes.Go(Scenes.Gameplay);
            ui.MenuButton.onClick = () => Scenes.Go(Scenes.MainMenu);
            ui.ShowLoseResult(GameSession.BestScore);
            sound.StopMusic();
        }

        // ------------------------------------------------------------------ update and events

        void Update()
        {
            if (Ready && kind != SceneKind.MainMenu && Input.GetKeyDown(KeyCode.Escape)) Scenes.Go(Scenes.MainMenu);
            // Win scene: Mochi keeps celebrating, with a short pause between two cheers
            if (winLoopWait > 0f)
            {
                winLoopWait -= Time.deltaTime;
                if (winLoopWait <= 0f) mochi.player.Play("win", 0.1f, true);
            }
        }

        void OnMochiClipEnd(string clip)
        {
            if (clip == "win" && kind == SceneKind.Win)
            {
                mochi.player.Play("idle", 0.1f);
                winLoopWait = 1.4f;
            }
        }

        void OnMochiEvent(string clip, string ev)
        {
            Vector3 p = mochi.root.transform.position;
            if (ev.StartsWith("vfx:"))
            {
                string id = ev.Substring(4);
                if (id == "dust_puff") vfx.Play("dust_puff", p, Quaternion.identity);
                else if (id == "confetti") vfx.Play("confetti", p, Quaternion.identity);
            }
            else if (ev == "sfx:hop" && sound != null) sound.Play("hop", 0.6f);
            // the win fanfare and the other jingles already played in the Gameplay scene
        }
    }
}
