using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace HungryBunny
{
    /// <summary>
    /// Entry point of every scene (instance of the GameBootstrap prefab; the "scene" field says which scene it is).
    /// It prepares the camera, sun and event system (instances of the MainCamera, Sun and EventSystem prefabs),
    /// then starts the scene: MazeManager for Gameplay, FrontEndScene for Main Menu, Settings, Win and Game Over.
    /// It also passes the HedgeCell, FloorTile and CarrotTrigger prefabs to the code that builds the garden.
    /// </summary>
    public sealed class GameBootstrap : MonoBehaviour
    {
        [Tooltip("Which of the five scenes this object starts.")]
        public SceneKind scene = SceneKind.MainMenu;

        [Header("Prefabs used to build the garden")]
        public GameObject hedgePrefab;
        public GameObject floorPrefab;
        public GameObject carrotTriggerPrefab;

        static bool flagsRead;

        void Awake()
        {
            Debug.Log("[HungryBunny] Bootstrap start: " + scene);
            Application.targetFrameRate = 60;
            QualitySettings.shadows = ShadowQuality.All;
            QualitySettings.shadowResolution = ShadowResolution.High;
            QualitySettings.shadowDistance = 40f;
            QualitySettings.antiAliasing = 4;

            Camera cam = Camera.main;
            if (cam == null)
            {
                var cg = new GameObject("Main Camera");
                cg.tag = "MainCamera";
                cam = cg.AddComponent<Camera>();
                cg.AddComponent<AudioListener>();
            }
            if (cam.GetComponent<MazeCamera>() == null) cam.gameObject.AddComponent<MazeCamera>();

            Light sun = null;
            foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (l.type == LightType.Directional) { sun = l; break; }
            if (sun == null)
            {
                var lg = new GameObject("Directional Light");
                sun = lg.AddComponent<Light>();
                sun.type = LightType.Directional;
            }

            if (FindFirstObjectByType<EventSystem>() == null)
            {
                var es = new GameObject("EventSystem");
                es.AddComponent<EventSystem>();
                es.AddComponent<StandaloneInputModule>();
            }

            ReadCommandLine();
            SoundManager.Create();

            if (scene == SceneKind.Gameplay)
            {
                var mgr = new GameObject("MazeManager").AddComponent<MazeManager>();
                mgr.Setup(cam, sun, this);
            }
            else
            {
                var fe = new GameObject(scene + "Screen").AddComponent<FrontEndScene>();
                fe.Setup(scene, cam, sun, this);
            }
        }

        /// <summary>-hbautotest starts the automatic playtest once (it stays alive across the scene changes).</summary>
        static void ReadCommandLine()
        {
            if (flagsRead) return;
            flagsRead = true;
            foreach (var a in Environment.GetCommandLineArgs())
            {
                if (a == "-hbautotest")
                {
                    GameSession.UseTestRecords();
                    var d = new GameObject("PlaytestDriver");
                    DontDestroyOnLoad(d);
                    d.AddComponent<PlaytestDriver>();
                }
            }
        }
    }
}
