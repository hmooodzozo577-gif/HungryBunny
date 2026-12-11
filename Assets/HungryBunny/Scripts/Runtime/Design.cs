using System.Collections.Generic;
using UnityEngine;

namespace HungryBunny
{
    /// <summary>Loads and caches the JSON files of the design package from Resources/HungryBunny/Data.</summary>
    public static class Design
    {
        static readonly Dictionary<string, Dictionary<string, object>> cache = new Dictionary<string, Dictionary<string, object>>();

        public static Dictionary<string, object> Load(string name)
        {
            Dictionary<string, object> d;
            if (cache.TryGetValue(name, out d)) return d;
            var ta = Resources.Load<TextAsset>("HungryBunny/Data/" + name);
            if (ta == null)
            {
                Debug.LogError("[HungryBunny] Missing design file: " + name);
                return null;
            }
            d = MiniJson.Parse(ta.text) as Dictionary<string, object>;
            cache[name] = d;
            return d;
        }
    }

    /// <summary>Named colours and theme tables from palette.json.</summary>
    public static class Palette
    {
        static Dictionary<string, Color> named;
        static Dictionary<string, object> data;

        static void Init()
        {
            if (named != null) return;
            named = new Dictionary<string, Color>();
            data = Design.Load("palette");
            foreach (var o in data.Arr("colors"))
            {
                var d = o.D();
                named[d.Str("name")] = J.Hex(d.Str("hex"));
            }
        }

        public static Color Named(string name)
        {
            Init();
            Color c;
            return named.TryGetValue(name, out c) ? c : Color.magenta;
        }

        public static Dictionary<string, object> Material(string key)
        {
            Init();
            return data.Obj("materials").Obj(key);
        }

        public static Dictionary<string, object> Theme(string theme)
        {
            Init();
            return data.Obj("themes").Obj(theme);
        }
    }

    /// <summary>
    /// Builds Unity materials from palette.json "materials". Opaque presets use the Standard shader
    /// (smoothness, optional emission). Transparent / unlit presets use HungryBunny/UnlitAlpha.
    /// </summary>
    public static class MaterialLib
    {
        static readonly Dictionary<string, Material> cache = new Dictionary<string, Material>();
        static Shader std, unlit, vcol;
        static Material vertexColorMat;

        static void Shaders()
        {
            if (std != null) return;
            std = Shader.Find("Standard");
            unlit = Shader.Find("HungryBunny/UnlitAlpha");
            vcol = Shader.Find("HungryBunny/VertexColor");
        }

        public static bool IsFlat(string key)
        {
            var p = Palette.Material(key);
            return p != null && p.Bool("flat");
        }

        public static bool IsTransparent(string key)
        {
            var p = Palette.Material(key);
            return p != null && (p.Bool("transparent") || p.Bool("unlit"));
        }

        public static bool HasEmission(string key, out Color color, out float intensity)
        {
            var p = Palette.Material(key);
            color = Color.black;
            intensity = 0f;
            if (p == null || !p.Has("emission")) return false;
            color = J.Hex(p.Str("emission"));
            intensity = p.Num("emissionIntensity", 1f);
            return true;
        }

        public static Material Get(string key, Color color)
        {
            Shaders();
            string id = key + "#" + ColorUtility.ToHtmlStringRGBA(color);
            Material m;
            if (cache.TryGetValue(id, out m) && m != null) return m;
            var p = Palette.Material(key) ?? new Dictionary<string, object>();
            if (p.Bool("transparent") || p.Bool("unlit"))
            {
                m = new Material(unlit);
                Color c = color;
                c.a = p.Num("alpha", 1f);
                m.color = c;
                m.renderQueue = 3000;
            }
            else
            {
                m = new Material(std);
                m.color = color;
                m.SetFloat("_Glossiness", p.Num("smoothness", 0.05f));
                m.SetFloat("_Metallic", 0f);
                Color ec; float ei;
                if (HasEmission(key, out ec, out ei))
                {
                    m.EnableKeyword("_EMISSION");
                    m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                    m.SetColor("_EmissionColor", ec.linear * ei);
                }
            }
            m.name = "HB_" + id;
            cache[id] = m;
            return m;
        }

        /// <summary>
        /// Single shared material for baked, vertex coloured kit pieces. It is the material asset
        /// Resources/HungryBunny/Materials/HB_VertexColor (also used by the HedgeCell and FloorTile prefabs);
        /// if that asset is missing, an equivalent material is created in code.
        /// </summary>
        public static Material VertexColor()
        {
            Shaders();
            if (vertexColorMat == null) vertexColorMat = Resources.Load<Material>("HungryBunny/Materials/HB_VertexColor");
            if (vertexColorMat == null)
            {
                vertexColorMat = new Material(vcol);
                vertexColorMat.SetFloat("_Glossiness", 0.1f);
                vertexColorMat.name = "HB_VertexColor";
            }
            return vertexColorMat;
        }

        public static Material Unlit(Color color)
        {
            Shaders();
            string id = "unlit#" + ColorUtility.ToHtmlStringRGBA(color);
            Material m;
            if (cache.TryGetValue(id, out m) && m != null) return m;
            m = new Material(unlit);
            m.color = color;
            m.renderQueue = 3000;
            m.name = "HB_" + id;
            cache[id] = m;
            return m;
        }
    }
}
