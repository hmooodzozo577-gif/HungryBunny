using System;
using System.Globalization;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace HungryBunny
{
    /// <summary>The five scenes of the game, in build order. The game opens in MainMenu.</summary>
    public enum SceneKind { MainMenu, Settings, Gameplay, Win, GameOver }

    /// <summary>
    /// Scene names and navigation between the five interconnected scenes:
    /// MainMenu -> Gameplay / Settings; Settings -> MainMenu; Gameplay -> Win / GameOver / MainMenu (Esc);
    /// Win -> Gameplay (Play Again) / MainMenu; GameOver -> Gameplay (Try Again) / MainMenu.
    /// </summary>
    public static class Scenes
    {
        public const string MainMenu = "MainMenu";
        public const string Settings = "Settings";
        public const string Gameplay = "Gameplay";
        public const string Win = "Win";
        public const string GameOver = "GameOver";

        public static readonly string[] All = { MainMenu, Settings, Gameplay, Win, GameOver };

        public static string Name(SceneKind kind) { return All[(int)kind]; }
        public static string AssetPath(string name) { return "Assets/HungryBunny/Scenes/" + name + ".unity"; }

        static bool loading;
        public static bool Loading { get { return loading; } }
        public static string Current { get { return SceneManager.GetActiveScene().name; } }

        /// <summary>Fades the current scene to black, then loads the requested scene.</summary>
        public static void Go(string name)
        {
            if (loading) return;
            loading = true;
            Debug.Log("[HungryBunny] Scene -> " + name);
            Action load = () => SceneManager.LoadScene(name);
            var ui = GameUI.Current;
            if (ui != null) ui.Fade(true, load);
            else load();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Init()
        {
            loading = false;
            SceneManager.sceneLoaded += (scene, mode) => loading = false;
        }
    }

    /// <summary>
    /// Scoring rules, the result of the last run (shown by the Win and Game Over scenes) and the saved
    /// settings and best score (PlayerPrefs).
    ///
    /// Score = maze bonus + 50 points for every second left on the clock.
    /// Maze bonus: Maze 1 = 5,000, Maze 2 = 3,000, Maze 3 = 1,000. Because a maze lasts 40 s
    /// (40 x 50 = 2,000 points), the score a player can still get only goes down while the clock runs:
    /// 7,000 at the start of Maze 1, 5,000 when the hedges shift into Maze 2, and so on down to 1,000.
    /// Stars: winning in Maze 1 = 3 stars, Maze 2 = 2 stars, Maze 3 = 1 star.
    /// </summary>
    public static class GameSession
    {
        public const int PointsPerSecond = 50;

        public static int MazeBonus(int maze) { return 5000 - 2000 * Mathf.Clamp(maze, 0, G.MazeCount - 1); }
        public static int TimeBonus(float secondsLeft) { return Mathf.RoundToInt(Mathf.Max(0f, secondsLeft) * PointsPerSecond); }
        public static int ScoreFor(int maze, float secondsLeft) { return MazeBonus(maze) + TimeBonus(secondsLeft); }
        public static int StarsFor(int maze) { return Mathf.Clamp(G.MazeCount - maze, 1, 3); }

        public static string Format(int value) { return value.ToString("N0", CultureInfo.InvariantCulture); }

        // ------------------------------------------------------------------ last run

        public static bool HasResult, Won, NewBest;
        public static int Maze, Score, MazeBonusPoints, TimeBonusPoints, Stars;
        public static float TimeLeft;
        public static Vector3 MochiPos;
        public static float MochiYaw;

        public static void RecordWin(int maze, float timeLeft, Vector3 mochiPos, float mochiYaw)
        {
            HasResult = true;
            Won = true;
            Maze = maze;
            TimeLeft = Mathf.Max(0f, timeLeft);
            MazeBonusPoints = MazeBonus(maze);
            TimeBonusPoints = TimeBonus(timeLeft);
            Score = MazeBonusPoints + TimeBonusPoints;
            Stars = StarsFor(maze);
            MochiPos = mochiPos;
            MochiYaw = mochiYaw;
            NewBest = Score > BestScore;
            if (NewBest)
            {
                PlayerPrefs.SetInt(Prefix + "best", Score);
                PlayerPrefs.SetInt(Prefix + "best_stars", Stars);
                PlayerPrefs.Save();
            }
        }

        public static void RecordLoss(Vector3 mochiPos, float mochiYaw)
        {
            HasResult = true;
            Won = false;
            Maze = G.MazeCount - 1;
            TimeLeft = 0f;
            MazeBonusPoints = 0;
            TimeBonusPoints = 0;
            Score = 0;
            Stars = 0;
            NewBest = false;
            MochiPos = mochiPos;
            MochiYaw = mochiYaw;
        }

        // ------------------------------------------------------------------ saved data

        /// <summary>Key prefix of the saved data. The automatic test switches to its own keys so it never changes the player's records.</summary>
        public static string Prefix = "hb_";

        public static int BestScore { get { return PlayerPrefs.GetInt(Prefix + "best", 0); } }
        public static int BestStars { get { return PlayerPrefs.GetInt(Prefix + "best_stars", 0); } }

        public static float MusicVolume
        {
            get { return PlayerPrefs.GetFloat(Prefix + "music", 1f); }
            set { PlayerPrefs.SetFloat(Prefix + "music", Mathf.Clamp01(value)); PlayerPrefs.Save(); }
        }

        public static float SfxVolume
        {
            get { return PlayerPrefs.GetFloat(Prefix + "sfx", 1f); }
            set { PlayerPrefs.SetFloat(Prefix + "sfx", Mathf.Clamp01(value)); PlayerPrefs.Save(); }
        }

        /// <summary>When true, the Gameplay scene starts with the camera zoomed in on Mochi.</summary>
        public static bool StartZoomed
        {
            get { return PlayerPrefs.GetInt(Prefix + "zoom", 0) == 1; }
            set { PlayerPrefs.SetInt(Prefix + "zoom", value ? 1 : 0); PlayerPrefs.Save(); }
        }

        /// <summary>Used by the automatic test: separate keys, starting from an empty record.</summary>
        public static void UseTestRecords()
        {
            Prefix = "hbtest_";
            foreach (var k in new[] { "best", "best_stars", "music", "sfx", "zoom" }) PlayerPrefs.DeleteKey(Prefix + k);
            PlayerPrefs.Save();
            HasResult = false;
        }
    }
}
