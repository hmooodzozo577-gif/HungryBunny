using System;
using System.Collections.Generic;
using UnityEngine;

namespace HungryBunny
{
    /// <summary>Shared constants and the tile to world mapping from manifest.json ("x = col - 12, z = 7 - row").</summary>
    public static class G
    {
        public const int Cols = 25;
        public const int Rows = 15;
        public const float MochiSpeed = 2.86f;   // tiles per second, one hop per tile (hop_run clip is 0.35 s)
        // Seconds per maze. The shortest route takes about 25 to 28 s at MochiSpeed, so 40 s leaves little room for mistakes.
        public const float ShiftSeconds = 40f;
        public const int MazeCount = 3;

        public static Vector3 Tile(float col, float row) { return new Vector3(col - 12f, 0f, 7f - row); }
        public static Vector2Int ToTile(Vector3 w) { return new Vector2Int(Mathf.RoundToInt(w.x + 12f), Mathf.RoundToInt(7f - w.z)); }
    }

    public sealed class DecorDef
    {
        public string type, variant;
        public Vector2Int tile;
        public float rotY;
    }

    public sealed class MazeDef
    {
        public string name, theme, difficulty, solution;
        public string[] grid;
        public Vector2Int start, carrot;
        public List<DecorDef> decor = new List<DecorDef>();

        public bool IsWall(int col, int row)
        {
            if (row < 0 || row >= G.Rows || col < 0 || col >= G.Cols) return true;
            return grid[row][col] == '#';
        }

        public static List<MazeDef> LoadAll()
        {
            var list = new List<MazeDef>();
            var root = Design.Load("mazes");
            foreach (var o in root.Arr("mazes"))
            {
                var d = o.D();
                var m = new MazeDef();
                m.name = d.Str("name");
                m.theme = d.Str("theme");
                m.difficulty = d.Str("difficulty");
                m.solution = d.Str("solution", "");
                var g = d.Arr("grid");
                m.grid = new string[g.Count];
                for (int i = 0; i < g.Count; i++) m.grid[i] = (string)g[i];
                var s = d.Get("start").FloatArray();
                var c = d.Get("carrot").FloatArray();
                m.start = new Vector2Int((int)s[0], (int)s[1]);
                m.carrot = new Vector2Int((int)c[0], (int)c[1]);
                var dec = d.Arr("decor");
                if (dec != null)
                {
                    foreach (var x in dec)
                    {
                        var dd = x.D();
                        var t = dd.Get("tile").FloatArray();
                        m.decor.Add(new DecorDef
                        {
                            type = dd.Str("type"),
                            variant = dd.Str("variant", null),
                            tile = new Vector2Int((int)t[0], (int)t[1]),
                            rotY = dd.Num("rotY", 0f)
                        });
                    }
                }
                list.Add(m);
            }
            return list;
        }
    }

    /// <summary>Colours and lighting of one maze mood (palette.json themes + lighting.json themes).</summary>
    public sealed class ThemeDef
    {
        public string name;
        public Color groundA, groundB, hedgeBody, hedgeTop, pathA, pathB, clear, vignette;
        public string borderVariant;
        public Vector3 lightEuler;
        public Color lightColor, ambient, vignetteColor;
        public float lightIntensity, ambientIntensity, shadowStrength, vignetteIntensity, bloom;

        static readonly Dictionary<string, ThemeDef> cache = new Dictionary<string, ThemeDef>();

        public static ThemeDef Get(string theme)
        {
            ThemeDef t;
            if (cache.TryGetValue(theme, out t)) return t;
            t = new ThemeDef();
            t.name = theme;
            var p = Palette.Theme(theme);
            t.groundA = J.Hex(p.Str("ground_a"));
            t.groundB = J.Hex(p.Str("ground_b"));
            t.hedgeBody = J.Hex(p.Str("hedge_body"));
            t.hedgeTop = J.Hex(p.Str("hedge_top"));
            t.pathA = J.Hex(p.Str("path_a"));
            t.pathB = J.Hex(p.Str("path_b"));
            t.clear = J.Hex(p.Str("clear"));
            t.vignette = J.Hex(p.Str("vignette"));
            t.borderVariant = theme == "BlossomGarden" ? "Blossom" : theme == "GoldenHour" ? "Golden" : "Meadow";
            var l = Design.Load("lighting").Obj("themes").Obj(theme);
            var dl = l.Obj("directional");
            t.lightEuler = dl.Get("rotation").V3(new Vector3(50, 35, 0));
            t.lightColor = J.Hex(dl.Str("color"));
            t.lightIntensity = dl.Num("intensity", 1f);
            t.shadowStrength = dl.Num("shadowStrength", 0.55f);
            var am = l.Obj("ambient");
            t.ambient = J.Hex(am.Str("color"));
            t.ambientIntensity = am.Num("intensity", 0.5f);
            var post = l.Obj("post");
            t.vignetteColor = J.Hex(post.Obj("vignette").Str("color"));
            t.vignetteIntensity = post.Obj("vignette").Num("intensity", 0.12f);
            t.bloom = post.Obj("bloom").Num("intensity", 0.2f);
            cache[theme] = t;
            return t;
        }

        /// <summary>Sets the sun, ambient light and background colour of this theme (used by every scene).</summary>
        public void ApplyTo(Light sun, MazeCamera cam)
        {
            sun.transform.rotation = Quaternion.Euler(lightEuler);
            sun.color = Color.Lerp(lightColor, Color.white, 0.4f);
            sun.intensity = lightIntensity;
            sun.shadowStrength = shadowStrength;
            sun.shadows = LightShadows.Soft;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = ambient * (ambientIntensity + 0.35f);
            if (cam != null) cam.SetBackground(clear);
        }

        /// <summary>Maps the base (SunnyMeadow) kit colours to this theme.</summary>
        public Func<Color, Color> Remap()
        {
            var map = new Dictionary<string, Color>
            {
                { "8FD16B", groundA }, { "86C963", groundB },
                { "2E8A45", hedgeBody }, { "25773B", hedgeBody * 0.86f },
                { "3FA655", hedgeTop },
                { "DEBC82", pathA }, { "D7B378", pathB }
            };
            return c =>
            {
                Color r;
                if (map.TryGetValue(ColorUtility.ToHtmlStringRGB(c), out r)) { r.a = 1f; return r; }
                return c;
            };
        }
    }
}
