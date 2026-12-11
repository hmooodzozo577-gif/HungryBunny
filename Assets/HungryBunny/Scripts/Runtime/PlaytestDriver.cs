using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.EventSystems;

namespace HungryBunny
{
    /// <summary>
    /// Automatic playtest, enabled only with the command line flag -hbautotest (see README). It survives the scene
    /// changes (DontDestroyOnLoad) and walks through all five scenes with real button clicks:
    /// Main Menu -> Settings -> Main Menu -> Gameplay (solve Maze 1) -> Win -> Play Again (Maze 2) -> Win ->
    /// Play Again (Maze 3) -> Win -> Main Menu -> Gameplay (no input) -> Game Over -> Try Again -> Esc -> Main Menu.
    /// A bot walks Mochi along the solution strings of mazes.json using the real PlayerMovement. The test checks the
    /// scene navigation, the settings, the score, stars and best score, and the zoom. It logs PASS / FAIL lines and
    /// quits with exit code 0 only if everything passed. It uses its own saved-data keys (GameSession.UseTestRecords).
    /// </summary>
    public sealed class PlaytestDriver : MonoBehaviour
    {
        List<Vector2Int> way = new List<Vector2Int>();
        int wayIdx;
        bool solving;
        GameState lastState;
        int lastMaze = -1;
        string result;
        int failures;
        string shotDir;
        int bestAfterA;

        static MazeManager Mgr { get { return MazeManager.Instance; } }

        IEnumerator Start()
        {
            Log("driver started");
            Application.logMessageReceived += (msg, stack, type) =>
            {
                if (type == LogType.Exception && stack != null && stack.Contains("HungryBunny"))
                {
                    Log("FAIL exception: " + msg);
                    Quit(1);
                }
            };
            string arg = null;
            foreach (var a in Environment.GetCommandLineArgs()) if (a.StartsWith("-hbshots=")) arg = a.Substring(9).Trim('"');
            shotDir = !string.IsNullOrEmpty(arg) ? arg : Path.Combine(Application.dataPath, "..", "Screenshots");
            Directory.CreateDirectory(shotDir);
            Time.timeScale = 4f;

            // ---------------------------------------------------------- Main Menu and Settings
            yield return WaitFront(SceneKind.MainMenu);
            var fe = FrontEndScene.Current;
            Check(fe != null && fe.kind == SceneKind.MainMenu, "Scene 1 MainMenu opens first");
            Check(fe.ui.BestText.Contains("no win yet"), "Main Menu shows the empty best score (" + fe.ui.BestText + ")");
            yield return Settle();
            yield return Shot("menu");
            CheckTopmost(fe.ui.StartButton, "Start");
            CheckTopmost(fe.ui.SettingsButton, "Settings");

            Click(fe.ui.SettingsButton);
            yield return WaitFront(SceneKind.Settings);
            fe = FrontEndScene.Current;
            Check(fe != null && fe.kind == SceneKind.Settings, "Settings button opens scene 2 Settings");
            yield return Settle();
            yield return Shot("settings");
            float music = GameSession.MusicVolume;
            Click(fe.ui.MusicMinus);
            Check(Mathf.Abs(GameSession.MusicVolume - (music - 0.1f)) < 0.01f, "Music - lowers the music volume to " + GameSession.MusicVolume.ToString("0.0"));
            Click(fe.ui.MusicPlus);
            Check(Mathf.Abs(GameSession.MusicVolume - music) < 0.01f, "Music + raises it back to " + GameSession.MusicVolume.ToString("0.0"));
            Click(fe.ui.ZoomToggle);
            Check(GameSession.StartZoomed, "Camera toggle switches the start view to zoomed");
            Click(fe.ui.ZoomToggle);
            Check(!GameSession.StartZoomed, "Camera toggle switches back to the full maze");
            CheckTopmost(fe.ui.BackButton, "Back");
            Click(fe.ui.BackButton);
            yield return WaitFront(SceneKind.MainMenu);
            Check(FrontEndScene.Current != null && FrontEndScene.Current.kind == SceneKind.MainMenu, "Back returns to the Main Menu");

            // ---------------------------------------------------------- Gameplay
            Click(FrontEndScene.Current.ui.StartButton);
            yield return WaitGameplay();
            Check(Mgr != null && Mgr.state == GameState.Playing, "Start opens scene 3 Gameplay (state=" + (Mgr != null ? Mgr.state.ToString() : "none") + ")");
            Vector3 cp0 = Mgr.carrot.root.transform.position;
            yield return ShotClose("close_mochi_top", Mgr.mochi.root.transform.position, 1.5f, false);
            yield return ShotClose("close_carrot_tilt", cp0, 1.5f, true);

            // Scenario A: solve maze 1 -> Win scene, 3 stars, new best
            yield return RunScenario("A: solve maze 1", 0, true, SceneKind.Win, 80f);
            CheckWin(0, true);
            bestAfterA = GameSession.BestScore;
            yield return Settle();
            yield return Shot("win");
            CheckTopmost(FrontEndScene.Current.ui.PrimaryButton, "Play Again");

            // Scenario B: maze 1 expires, solve maze 2 -> Win, 2 stars
            Click(FrontEndScene.Current.ui.PrimaryButton);
            yield return WaitGameplay();
            Check(Mgr != null && Mgr.state == GameState.Playing, "Play Again opens Gameplay again");
            yield return RunScenario("B: expire maze 1, solve maze 2", 1, true, SceneKind.Win, 200f);
            CheckWin(1, false);
            Check(GameSession.BestScore == bestAfterA, "Best score stays " + GameSession.Format(bestAfterA) + " after a lower score");

            // Scenario C: two mazes expire, solve maze 3 -> Win, 1 star
            Click(FrontEndScene.Current.ui.PrimaryButton);
            yield return WaitGameplay();
            yield return RunScenario("C: expire two mazes, solve maze 3", 2, true, SceneKind.Win, 300f);
            CheckWin(2, false);

            // Win -> Main Menu shows the best score
            Click(FrontEndScene.Current.ui.MenuButton);
            yield return WaitFront(SceneKind.MainMenu);
            fe = FrontEndScene.Current;
            Check(fe != null && fe.ui.BestText.Contains(GameSession.Format(bestAfterA)), "Main Menu button returns to the menu, which shows the best score (" + (fe != null ? fe.ui.BestText : "") + ")");

            // Scenario D: never move -> Game Over scene
            Click(fe.ui.StartButton);
            yield return WaitGameplay();
            yield return RunScenario("D: run out of time", -1, false, SceneKind.GameOver, 400f);
            fe = FrontEndScene.Current;
            Check(fe != null && fe.ui.ScoreText == "SCORE 0" && GameSession.Score == 0 && !GameSession.Won, "Game Over shows score 0 (" + (fe != null ? fe.ui.ScoreText : "") + ")");
            yield return Settle();
            yield return Shot("gameover");
            CheckTopmost(fe.ui.PrimaryButton, "Try Again");
            Click(fe.ui.PrimaryButton);
            yield return WaitGameplay();
            Check(Mgr != null && Mgr.state == GameState.Playing, "Try Again opens Gameplay again");

            // Esc -> Main Menu
            Mgr.ExitToMenu();
            yield return WaitFront(SceneKind.MainMenu);
            Check(FrontEndScene.Current != null && FrontEndScene.Current.kind == SceneKind.MainMenu, "Esc in Gameplay returns to the Main Menu");

            Log(failures == 0 ? "PLAYTEST PASSED" : "PLAYTEST FAILED (" + failures + ")");
            Quit(failures == 0 ? 0 : 1);
        }

        // ------------------------------------------------------------------ scenarios

        IEnumerator RunScenario(string name, int solveInMaze, bool solve, SceneKind expectScene, float timeoutSeconds)
        {
            Log("--- " + name);
            result = null;
            var mgr = Mgr;
            mgr.OnResult = r => result = r;
            solving = solve;
            lastMaze = -1;
            float waited = 0f;
            bool shot1 = false, urgentShot = false;
            int shifts = 0;
            int resultMaze = -1;
            float resultTimer = 0f;
            while (result == null && waited < timeoutSeconds && mgr != null)
            {
                waited += Time.unscaledDeltaTime;
                // let the bot walk only in the target maze; earlier mazes simply time out
                solving = solve && mgr.mazeIndex == solveInMaze;
                Time.timeScale = (mgr.state == GameState.Playing && !solving) ? 40f : 4f;
                if (!shot1 && mgr.state == GameState.Playing && mgr.timer < G.ShiftSeconds - 10f)
                {
                    shot1 = true;
                    int hud = Digits(mgr.ui.ScoreText);
                    int expect = GameSession.ScoreFor(mgr.mazeIndex, mgr.timer);
                    Check(Math.Abs(hud - expect) <= 3 * GameSession.PointsPerSecond, "HUD score " + hud + " follows the clock (expected about " + expect + ")");
                    yield return Shot(name.Substring(0, 1) + "_play");
                    if (name.StartsWith("A")) yield return ZoomTest();
                }
                if (!urgentShot && name.StartsWith("B") && mgr.state == GameState.Playing && !solving && mgr.timer < 8.5f)
                {
                    urgentShot = true;
                    Time.timeScale = 1f;
                    yield return new WaitForSecondsRealtime(0.45f);
                    yield return Shot("urgent");
                    Time.timeScale = 4f;
                }
                if (mgr.state == GameState.Shifting && shifts < 2 && name.StartsWith("B"))
                {
                    shifts++;
                    Time.timeScale = 1f;
                    yield return new WaitForSecondsRealtime(0.25f);
                    yield return Shot("B_shift" + shifts);
                    Time.timeScale = 4f;
                    yield return new WaitForSecondsRealtime(0.1f);
                }
                resultMaze = mgr.mazeIndex;
                resultTimer = mgr.timer;
                yield return null;
            }
            Time.timeScale = 4f;
            bool ok = result == (expectScene == SceneKind.Win ? "win" : "lose");
            if (result == "win" && solveInMaze >= 0 && resultMaze != solveInMaze) ok = false;
            Log((ok ? "PASS " : "FAIL ") + name + " -> result=" + (result ?? "timeout") + " maze=" + (resultMaze + 1) + " timer=" + resultTimer.ToString("0.0"));
            if (!ok) failures++;
            yield return WaitFront(expectScene);
            Check(FrontEndScene.Current != null && FrontEndScene.Current.kind == expectScene,
                (expectScene == SceneKind.Win ? "Scene 4 Win" : "Scene 5 GameOver") + " opens after the run");
        }

        void CheckWin(int maze, bool expectNewBest)
        {
            var fe = FrontEndScene.Current;
            int expectScore = GameSession.ScoreFor(maze, GameSession.TimeLeft);
            bool ok = GameSession.Won && GameSession.Maze == maze && GameSession.Score == expectScore &&
                      GameSession.Stars == 3 - maze && GameSession.NewBest == expectNewBest &&
                      fe != null && fe.ui.ScoreText == "SCORE " + GameSession.Format(GameSession.Score);
            Check(ok, "Win scene: maze " + (maze + 1) + ", score " + GameSession.Format(GameSession.Score) + " = " +
                GameSession.Format(GameSession.MazeBonusPoints) + " + " + GameSession.Format(GameSession.TimeBonusPoints) +
                " (" + GameSession.TimeLeft.ToString("0.0") + " s left), " + GameSession.Stars + " stars, new best=" + GameSession.NewBest +
                ", panel shows '" + (fe != null ? fe.ui.ScoreText : "") + "'");
        }

        IEnumerator ZoomTest()
        {
            // zoom feature: zooming in must shrink the view and follow Mochi, zooming out must restore it.
            // Checked at normal speed: at 4x test speed Mochi outruns the smoothed camera follow.
            float oldScale = Time.timeScale;
            Time.timeScale = 1f;
            var mc = Camera.main.GetComponent<MazeCamera>();
            float before = Camera.main.orthographicSize;
            mc.SetZoomed(true);
            yield return new WaitForSecondsRealtime(1.4f);
            float zoomed = Camera.main.orthographicSize;
            Vector3 cp = Camera.main.transform.position, mp = Mgr.mochi.root.transform.position;
            float dist = new Vector2(cp.x - mp.x, cp.z - mp.z).magnitude;
            Check(zoomed < before - 3f && dist < 1.5f, "Zoom in: size " + before.ToString("0.0") + " -> " + zoomed.ToString("0.0") + ", camera " + dist.ToString("0.00") + " tiles from Mochi");
            yield return Shot("A_zoom");
            mc.SetZoomed(false);
            yield return new WaitForSecondsRealtime(1.4f);
            Check(Mathf.Abs(Camera.main.orthographicSize - before) < 0.3f, "Zoom out restores the full view (" + Camera.main.orthographicSize.ToString("0.0") + ")");
            Time.timeScale = oldScale;
        }

        // ------------------------------------------------------------------ waiting and clicking

        IEnumerator WaitFront(SceneKind kind)
        {
            float w = 0f;
            while (w < 30f)
            {
                var fe = FrontEndScene.Current;
                if (fe != null && fe.kind == kind && fe.Ready && Scenes.Current == Scenes.Name(kind)) yield break;
                w += Time.unscaledDeltaTime;
                yield return null;
            }
            Log("FAIL timeout waiting for scene " + kind + " (active scene: " + Scenes.Current + ")");
            failures++;
        }

        IEnumerator WaitGameplay()
        {
            float w = 0f;
            while (w < 30f)
            {
                var m = Mgr;
                if (m != null && m.Ready && m.state == GameState.Playing && Scenes.Current == Scenes.Gameplay) yield break;
                w += Time.unscaledDeltaTime;
                yield return null;
            }
            Log("FAIL timeout waiting for the Gameplay scene (active scene: " + Scenes.Current + ")");
            failures++;
        }

        static void Click(HbButton b)
        {
            if (b == null) { Debug.Log("[HB-PLAYTEST] FAIL click on a missing button"); return; }
            var ped = new PointerEventData(EventSystem.current);
            ExecuteEvents.Execute(b.gameObject, ped, ExecuteEvents.pointerClickHandler);
        }

        /// <summary>
        /// Same test the GraphicRaycaster does (topmost raycast-enabled graphic under the button centre); the real
        /// raycaster cannot be used here because a batch run has no game window.
        /// </summary>
        void CheckTopmost(HbButton btn, string label)
        {
            if (btn == null) { Check(false, "UI: button " + label + " exists"); return; }
            UnityEngine.UI.Graphic top = null;
            var canvas = btn.GetComponentInParent<Canvas>();
            var graphics = UnityEngine.UI.GraphicRegistry.GetGraphicsForCanvas(canvas);
            var brt = (RectTransform)btn.transform;
            for (int gi = 0; gi < graphics.Count; gi++)
            {
                var g = graphics[gi];
                if (!g.raycastTarget || !g.gameObject.activeInHierarchy || g.canvasRenderer.cull) continue;
                Vector3 local = g.rectTransform.InverseTransformPoint(brt.TransformPoint(brt.rect.center));
                if (!g.rectTransform.rect.Contains(new Vector2(local.x, local.y))) continue;
                if (top == null || g.depth > top.depth) top = g;
            }
            bool hit = top != null && top.GetComponentInParent<HbButton>() == btn;
            Check(hit, "UI: topmost clickable graphic at the " + label + " button is the button (" + (top != null ? top.name : "nothing") + ")");
        }

        // ------------------------------------------------------------------ bot

        void Update()
        {
            if (Time.realtimeSinceStartup > 1500f) { Log("FAIL watchdog timeout"); Quit(2); }
            var mgr = Mgr;
            if (mgr == null) return;
            var p = mgr.player;
            if (!solving || mgr.state != GameState.Playing)
            {
                p.useExternalInput = false;
                if (mgr.state != GameState.Playing) lastState = mgr.state;
                return;
            }
            p.useExternalInput = true;
            if (lastState != GameState.Playing || lastMaze != mgr.mazeIndex)
            {
                BuildWay(mgr, mgr.mazeIndex);
                lastState = GameState.Playing;
                lastMaze = mgr.mazeIndex;
            }
            Vector3 pos = p.transform.position;
            if (wayIdx >= way.Count) { p.externalInput = Vector2.zero; return; }
            Vector3 tgt = G.Tile(way[wayIdx].x, way[wayIdx].y);
            Vector3 d = tgt - pos; d.y = 0f;
            if (d.magnitude < 0.12f) { wayIdx++; if (wayIdx >= way.Count) { p.externalInput = Vector2.zero; return; } tgt = G.Tile(way[wayIdx].x, way[wayIdx].y); d = tgt - pos; d.y = 0f; }
            p.externalInput = Mathf.Abs(d.x) > Mathf.Abs(d.z) ? new Vector2(Mathf.Sign(d.x), 0f) : new Vector2(0f, Mathf.Sign(d.z));
        }

        void BuildWay(MazeManager mgr, int maze)
        {
            way.Clear();
            wayIdx = 0;
            var m = mgr.view.Maze(maze);
            Vector2Int cur = m.start;
            foreach (char c in m.solution)
            {
                if (c == 'U') cur += new Vector2Int(0, -1);
                else if (c == 'D') cur += new Vector2Int(0, 1);
                else if (c == 'L') cur += new Vector2Int(-1, 0);
                else if (c == 'R') cur += new Vector2Int(1, 0);
                way.Add(cur);
            }
        }

        // ------------------------------------------------------------------ screenshots and logging

        IEnumerator ShotClose(string name, Vector3 focus, float size, bool tilt)
        {
            var mc = Camera.main.GetComponent<MazeCamera>();
            bool oldTilt = mc.tilt;
            mc.focus = focus;
            mc.sizeOverride = size;
            mc.SetTilt(tilt, true);
            yield return null;
            yield return null;
            yield return Shot(name);
            mc.focus = Vector3.zero;
            mc.sizeOverride = 0f;
            mc.SetTilt(oldTilt, true);
            yield return null;
        }

        IEnumerator Shot(string name)
        {
            yield return null;
            try
            {
                var cam = Camera.main;
                int w = 1280, h = 720;
                var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                var prev = cam.targetTexture;
                cam.targetTexture = rt;
                cam.Render();
                cam.targetTexture = prev;
                RenderTexture.active = rt;
                var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                tex.Apply();
                RenderTexture.active = null;
                File.WriteAllBytes(Path.Combine(shotDir, name + ".png"), tex.EncodeToPNG());
                Destroy(tex);
                rt.Release();
            }
            catch (Exception e)
            {
                Log("screenshot skipped: " + e.Message);
            }
        }

        /// <summary>Lets the menu and panel animations finish (they run on real time) before a screenshot.</summary>
        static IEnumerator Settle()
        {
            float old = Time.timeScale;
            Time.timeScale = 1f;
            yield return new WaitForSecondsRealtime(1.8f);
            Time.timeScale = old;
        }

        static int Digits(string s)
        {
            int v = 0;
            bool any = false;
            foreach (char c in s ?? "") if (c >= '0' && c <= '9') { v = v * 10 + (c - '0'); any = true; }
            return any ? v : -1;
        }

        void Check(bool ok, string what)
        {
            Log((ok ? "PASS " : "FAIL ") + what);
            if (!ok) failures++;
        }

        static void Log(string s) { Debug.Log("[HB-PLAYTEST] " + s); }

        static void Quit(int code)
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.Exit(code);
#else
            Application.Quit(code);
#endif
        }
    }
}
