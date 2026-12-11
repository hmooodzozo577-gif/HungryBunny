using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;

namespace HungryBunny.EditorTools
{
    /// <summary>
    /// One-click project setup (menu: Hungry Bunny > Setup Project):
    ///  - player and quality settings (Linear colour space, shadows, anti-aliasing);
    ///  - the shared vertex-colour material (Resources/HungryBunny/Materials/HB_VertexColor.mat);
    ///  - the prefabs in Assets/HungryBunny/Prefabs: MainCamera, Sun, EventSystem, GameBootstrap,
    ///    HedgeCell, FloorTile and CarrotTrigger;
    ///  - the five scenes in Assets/HungryBunny/Scenes (MainMenu, Settings, Gameplay, Win, GameOver),
    ///    each made of prefab instances, and the Build Settings scene list (MainMenu first).
    /// </summary>
    public static class ProjectSetup
    {
        const string SceneDir = "Assets/HungryBunny/Scenes";
        const string PrefabDir = "Assets/HungryBunny/Prefabs";
        const string MaterialPath = "Assets/Resources/HungryBunny/Materials/HB_VertexColor.mat";
        const string OldMainScene = "Assets/HungryBunny/Scenes/Main.unity";

        sealed class PrefabSet
        {
            public GameObject camera, sun, eventSystem, bootstrap, hedge, floor, carrotTrigger;
        }

        [MenuItem("Hungry Bunny/Setup Project")]
        public static void Setup()
        {
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.productName = "Hungry Bunny: Beat the Clock";
            PlayerSettings.companyName = "Mohammed Ziyad";
            PlayerSettings.defaultScreenWidth = 1920;
            PlayerSettings.defaultScreenHeight = 1080;
            PlayerSettings.runInBackground = true;

            for (int i = 0; i < QualitySettings.names.Length; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                QualitySettings.shadows = ShadowQuality.All;
                QualitySettings.shadowResolution = ShadowResolution.High;
                QualitySettings.shadowDistance = 40f;
                QualitySettings.antiAliasing = 4;
                QualitySettings.vSyncCount = 1;
            }

            var mat = EnsureMaterial();
            var prefabs = BuildPrefabs(mat);
            BuildScenes(prefabs);
            if (File.Exists(OldMainScene)) AssetDatabase.DeleteAsset(OldMainScene);

            EditorBuildSettings.scenes = HungryBunny.Scenes.All
                .Select(n => new EditorBuildSettingsScene(HungryBunny.Scenes.AssetPath(n), true)).ToArray();
            AssetDatabase.SaveAssets();
            Debug.Log("[HungryBunny] Project setup done: " + HungryBunny.Scenes.All.Length + " scenes, prefabs in " + PrefabDir);
        }

        public static void SetupBatch()
        {
            Setup();
        }

        // ------------------------------------------------------------------ material

        static Material EnsureMaterial()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(MaterialPath));
            var shader = Shader.Find("HungryBunny/VertexColor");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, MaterialPath);
            }
            if (shader != null) mat.shader = shader;
            if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", 0.1f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        // ------------------------------------------------------------------ prefabs

        static GameObject Save(GameObject go, string name)
        {
            Directory.CreateDirectory(PrefabDir);
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, PrefabDir + "/" + name + ".prefab");
            Object.DestroyImmediate(go);
            return prefab;
        }

        static PrefabSet BuildPrefabs(Material mat)
        {
            var p = new PrefabSet();

            // MainCamera: orthographic top-down camera with the MazeCamera script
            var camGO = new GameObject("MainCamera");
            camGO.tag = "MainCamera";
            var cam = camGO.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 8.4f;
            cam.nearClipPlane = 0.3f;
            cam.farClipPlane = 60f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color32(0x8F, 0xD1, 0x6B, 255);
            camGO.AddComponent<AudioListener>();
            camGO.AddComponent<MazeCamera>();
            camGO.transform.SetPositionAndRotation(new Vector3(0f, 20f, 0f), Quaternion.Euler(90f, 0f, 0f));
            p.camera = Save(camGO, "MainCamera");

            // Sun: the directional light (colour and angle change per maze theme at run time)
            var sunGO = new GameObject("Sun");
            var light = sunGO.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = new Color32(0xFF, 0xF3, 0xD6, 255);
            light.intensity = 0.95f;
            light.shadows = LightShadows.Soft;
            sunGO.transform.rotation = Quaternion.Euler(50f, 35f, 0f);
            p.sun = Save(sunGO, "Sun");

            // EventSystem: mouse input for the UI buttons
            var esGO = new GameObject("EventSystem");
            esGO.AddComponent<EventSystem>();
            esGO.AddComponent<StandaloneInputModule>();
            p.eventSystem = Save(esGO, "EventSystem");

            // HedgeCell: one hedge of the maze grid (the baked hedge mesh is set per maze at run time)
            var hedgeGO = new GameObject("HedgeCell");
            hedgeGO.AddComponent<MeshFilter>();
            hedgeGO.AddComponent<MeshRenderer>().sharedMaterial = mat;
            var bc = hedgeGO.AddComponent<BoxCollider>();
            bc.size = new Vector3(1f, 1.3f, 1f);
            bc.center = new Vector3(0f, 0.65f, 0f);
            p.hedge = Save(hedgeGO, "HedgeCell");

            // FloorTile: one path or grass tile of the maze grid
            var floorGO = new GameObject("FloorTile");
            floorGO.AddComponent<MeshFilter>();
            floorGO.AddComponent<MeshRenderer>().sharedMaterial = mat;
            p.floor = Save(floorGO, "FloorTile");

            // CarrotTrigger: the win trigger attached to the carrot
            var trigGO = new GameObject("CarrotTrigger");
            var tb = trigGO.AddComponent<BoxCollider>();
            tb.isTrigger = true;
            tb.size = new Vector3(0.5f, 1f, 0.5f);
            tb.center = new Vector3(0f, 0.4f, 0f);
            var rb = trigGO.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;
            trigGO.AddComponent<FinishTrigger>();
            p.carrotTrigger = Save(trigGO, "CarrotTrigger");

            // GameBootstrap: entry point of every scene, with references to the garden prefabs
            var bootGO = new GameObject("GameBootstrap");
            var boot = bootGO.AddComponent<GameBootstrap>();
            boot.hedgePrefab = p.hedge;
            boot.floorPrefab = p.floor;
            boot.carrotTriggerPrefab = p.carrotTrigger;
            p.bootstrap = Save(bootGO, "GameBootstrap");

            return p;
        }

        // ------------------------------------------------------------------ scenes

        static void BuildScenes(PrefabSet p)
        {
            Directory.CreateDirectory(SceneDir);
            for (int i = 0; i < HungryBunny.Scenes.All.Length; i++)
            {
                var kind = (SceneKind)i;
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                PrefabUtility.InstantiatePrefab(p.camera, scene);
                PrefabUtility.InstantiatePrefab(p.sun, scene);
                PrefabUtility.InstantiatePrefab(p.eventSystem, scene);
                var bootGO = (GameObject)PrefabUtility.InstantiatePrefab(p.bootstrap, scene);
                var boot = bootGO.GetComponent<GameBootstrap>();
                boot.scene = kind;
                PrefabUtility.RecordPrefabInstancePropertyModifications(boot);
                EditorSceneManager.SaveScene(scene, HungryBunny.Scenes.AssetPath(HungryBunny.Scenes.All[i]));
            }
        }

        // ------------------------------------------------------------------ menu helpers

        [MenuItem("Hungry Bunny/Open Main Menu Scene")]
        public static void OpenMenu()
        {
            EditorSceneManager.OpenScene(HungryBunny.Scenes.AssetPath(HungryBunny.Scenes.MainMenu));
        }

        /// <summary>Opens the MainMenu scene and enters play mode (used by the batch playtest).</summary>
        public static void PlayMain()
        {
            EditorSettings.enterPlayModeOptionsEnabled = false;
            EditorSceneManager.OpenScene(HungryBunny.Scenes.AssetPath(HungryBunny.Scenes.MainMenu));
            EditorApplication.EnterPlaymode();
        }
    }

    /// <summary>Import settings for the UI textures (rendered from the SVG files at 2x).</summary>
    public sealed class UiTextureProcessor : AssetPostprocessor
    {
        void OnPreprocessTexture()
        {
            if (!assetPath.Replace('\\', '/').Contains("Resources/HungryBunny/UI/")) return;
            var ti = (TextureImporter)assetImporter;
            ti.textureType = TextureImporterType.Default;
            ti.npotScale = TextureImporterNPOTScale.None;
            ti.mipmapEnabled = false;
            ti.alphaIsTransparency = true;
            ti.textureCompression = TextureImporterCompression.Uncompressed;
            ti.maxTextureSize = 4096;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.filterMode = FilterMode.Bilinear;
            ti.isReadable = false;
        }
    }
}
