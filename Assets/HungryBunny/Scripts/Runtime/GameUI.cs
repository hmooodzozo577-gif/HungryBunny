using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace HungryBunny
{
    /// <summary>
    /// Loads the UI PNGs (rendered from the design SVGs at 2x) and builds sprites with the 9-slice borders from ui_styles.json.
    /// Also draws a few simple shapes in code (star, rounded plate, white pixel) that the design package does not include.
    /// </summary>
    public static class UiSprites
    {
        static readonly Dictionary<string, Sprite> cache = new Dictionary<string, Sprite>();

        public static Sprite Get(string file, Vector4 borderDesign = default(Vector4))
        {
            string key = file + borderDesign;
            Sprite s;
            if (cache.TryGetValue(key, out s) && s != null) return s;
            var tex = Resources.Load<Texture2D>("HungryBunny/UI/" + file);
            if (tex == null) { Debug.LogWarning("[HungryBunny] Missing UI texture " + file); return null; }
            // textures are rendered at 2x; borders are given in design pixels (left, bottom, right, top)
            s = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f, 0,
                SpriteMeshType.FullRect, borderDesign * 2f);
            cache[key] = s;
            return s;
        }

        public static Sprite Cell(string file, int x, int y, int w, int h)
        {
            string key = file + "#" + x + "," + y;
            Sprite s;
            if (cache.TryGetValue(key, out s) && s != null) return s;
            var tex = Resources.Load<Texture2D>("HungryBunny/UI/" + file);
            s = Sprite.Create(tex, new Rect(x * 2, y * 2, w * 2, h * 2), new Vector2(0.5f, 0.5f), 100f);
            cache[key] = s;
            return s;
        }

        /// <summary>A plain white sprite (tinted by the Image colour), used for bars.</summary>
        public static Sprite White()
        {
            Sprite s;
            if (cache.TryGetValue("#white", out s) && s != null) return s;
            var tex = new Texture2D(4, 4, TextureFormat.RGBA32, false);
            var px = new Color[16];
            for (int i = 0; i < px.Length; i++) px[i] = Color.white;
            tex.SetPixels(px);
            tex.Apply();
            s = Sprite.Create(tex, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 100f);
            cache["#white"] = s;
            return s;
        }

        /// <summary>A five-pointed star (white, anti-aliased), tinted by the Image colour.</summary>
        public static Sprite Star()
        {
            Sprite s;
            if (cache.TryGetValue("#star", out s) && s != null) return s;
            const int n = 128;
            var pts = new Vector2[10];
            for (int i = 0; i < 10; i++)
            {
                float a = Mathf.PI * 0.5f + i * Mathf.PI / 5f;
                float r = (i % 2 == 0) ? 0.48f : 0.20f;
                pts[i] = new Vector2(0.5f + Mathf.Cos(a) * r, 0.47f + Mathf.Sin(a) * r) * n;
            }
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            var px = new Color[n * n];
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    int count = 0;
                    for (int sy = 0; sy < 4; sy++)
                        for (int sx = 0; sx < 4; sx++)
                            if (Inside(pts, new Vector2(x + (sx + 0.5f) / 4f, y + (sy + 0.5f) / 4f))) count++;
                    px[y * n + x] = new Color(1f, 1f, 1f, count / 16f);
                }
            }
            tex.SetPixels(px);
            tex.Apply();
            s = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f);
            cache["#star"] = s;
            return s;
        }

        static bool Inside(Vector2[] poly, Vector2 p)
        {
            bool c = false;
            for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
            {
                if (((poly[i].y > p.y) != (poly[j].y > p.y)) &&
                    (p.x < (poly[j].x - poly[i].x) * (p.y - poly[i].y) / (poly[j].y - poly[i].y) + poly[i].x)) c = !c;
            }
            return c;
        }

        /// <summary>A 9-sliced rounded plate with a stroke (same look as the maze indicator body).</summary>
        public static Sprite Rounded(Color fill, Color stroke, int radius = 24, int strokeWidth = 4)
        {
            string key = "#round" + ColorUtility.ToHtmlStringRGBA(fill) + ColorUtility.ToHtmlStringRGBA(stroke) + radius + "_" + strokeWidth;
            Sprite s;
            if (cache.TryGetValue(key, out s) && s != null) return s;
            int size = radius * 2 + 4;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            var px = new Color[size * size];
            float h = size * 0.5f - 1f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float qx = Mathf.Abs(x + 0.5f - size * 0.5f) - (h - radius);
                    float qy = Mathf.Abs(y + 0.5f - size * 0.5f) - (h - radius);
                    float outside = new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude;
                    float d = outside + Mathf.Min(Mathf.Max(qx, qy), 0f) - radius;
                    float a = Mathf.Clamp01(0.5f - d);
                    float t = Mathf.Clamp01(d + strokeWidth + 0.5f);
                    Color c = Color.Lerp(fill, stroke, t);
                    c.a *= a;
                    px[y * size + x] = c;
                }
            }
            tex.SetPixels(px);
            tex.Apply();
            int b = radius + 2;
            s = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(b, b, b, b));
            cache[key] = s;
            return s;
        }
    }

    /// <summary>Button with sprite swap (normal / hover / pressed) and the scale animations of ui_styles.json.</summary>
    public sealed class HbButton : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler, IPointerClickHandler
    {
        public Image image;
        public Sprite normal, hover, pressed;
        public RectTransform label;
        public Text labelText;
        public Action onClick;
        public bool interactable = true;
        public Color tintNormal = Color.white, tintHover = Color.white, tintPressed = Color.white;
        bool over, down;
        float scale = 1f;
        Vector2 labelRest;
        bool labelInit;

        void Update()
        {
            float target = !interactable ? 1f : down ? 0.96f : over ? 1.06f : 1f;
            scale = Mathf.MoveTowards(scale, target, Time.unscaledDeltaTime * 2.2f);
            transform.localScale = new Vector3(scale, scale, 1f);
            if (label != null)
            {
                if (!labelInit) { labelRest = label.anchoredPosition; labelInit = true; }
                label.anchoredPosition = labelRest + new Vector2(0f, down ? -6f : 0f);
            }
        }

        void Refresh()
        {
            if (image == null) return;
            if (down && pressed != null) { image.sprite = pressed; image.color = tintPressed; }
            else if (over && hover != null) { image.sprite = hover; image.color = tintHover; }
            else { image.sprite = normal; image.color = tintNormal; }
        }

        public void SetLabel(string text) { if (labelText != null) labelText.text = text; }

        public void OnPointerEnter(PointerEventData e) { if (!interactable) return; over = true; Refresh(); if (SoundManager.I != null) SoundManager.I.Play("button_click", 0.5f, 1.5f); }
        public void OnPointerExit(PointerEventData e) { over = false; down = false; Refresh(); }
        public void OnPointerDown(PointerEventData e) { if (!interactable) return; down = true; Refresh(); }
        public void OnPointerUp(PointerEventData e) { down = false; Refresh(); }

        public void OnPointerClick(PointerEventData e)
        {
            if (!interactable) return;
            if (SoundManager.I != null) SoundManager.I.Play("button_click");
            if (onClick != null) onClick();
        }

        public void Click()
        {
            if (!interactable) return;
            if (SoundManager.I != null) SoundManager.I.Play("button_click");
            if (onClick != null) onClick();
        }
    }

    /// <summary>
    /// Builds the UI of each scene from code. Layout, text styles and animations come from ui_styles.json.
    ///  - MainMenu: logo, Start / Settings / Quit buttons and the best score.
    ///  - Settings: music and sound effect volume, camera start mode, controls and a Back button.
    ///  - Gameplay: HUD (grandfather-clock timer, maze indicator, score plate, shift banner) and vignette.
    ///  - Win / GameOver: result panel with score, stars, best score and two buttons.
    /// Every scene has the black fade used for the scene transitions.
    /// </summary>
    public sealed class GameUI : MonoBehaviour
    {
        public static GameUI Current;

        public UiAnimator anim;
        public SceneKind mode;
        Dictionary<string, object> styles;
        Canvas canvas;
        RectTransform root;
        CanvasGroup hudGroup;
        Font fontUi, fontHead, fontBody;
        static readonly Vector4 ButtonBorder = new Vector4(40, 44, 40, 40);
        static readonly Color Ink = new Color32(0x4B, 0x2E, 0x2A, 255);
        static readonly Color Gold = new Color32(0xFF, 0xCF, 0x4A, 255);
        static readonly Color Green = new Color32(0x3F, 0xA6, 0x55, 255);
        static readonly Color Orange = new Color32(0xE8, 0x69, 0x0A, 255);

        // timer
        Text digits;
        Image glassNormal, glassUrgent, glow, pulse;
        bool urgent;

        // maze indicator and score plate
        Text mazeLabel, scoreLabel, bestHudLabel;
        Image[] pips = new Image[3];
        Sprite pipDone, pipCurrent, pipTodo;
        int shownScore = -1;

        // banner / panels
        Text bannerText;
        RectTransform panelRT, titleRoot, fadeRT;
        string panelPath;
        Image vignette;
        HbButton primaryButton, menuButton, startButton, settingsButton, quitButton;
        Text resultBody, resultScore, resultBreakdown, resultBest, bestMenuLabel;
        Image[] starFill = new Image[3];
        Image[] bestStars = new Image[3];

        // settings
        HbButton musicMinus, musicPlus, sfxMinus, sfxPlus, zoomToggle, backButton;
        Image musicFill, sfxFill;
        Text musicValue, sfxValue;

        public bool TitleVisible { get; private set; }
        public HbButton StartButton { get { return startButton; } }
        public HbButton SettingsButton { get { return settingsButton; } }
        public HbButton QuitButton { get { return quitButton; } }
        /// <summary>Win: Play Again. Game Over: Try Again.</summary>
        public HbButton PrimaryButton { get { return primaryButton; } }
        public HbButton MenuButton { get { return menuButton; } }
        public HbButton MusicMinus { get { return musicMinus; } }
        public HbButton MusicPlus { get { return musicPlus; } }
        public HbButton SfxMinus { get { return sfxMinus; } }
        public HbButton SfxPlus { get { return sfxPlus; } }
        public HbButton ZoomToggle { get { return zoomToggle; } }
        public HbButton BackButton { get { return backButton; } }
        public string ScoreText { get { return resultScore != null ? resultScore.text : scoreLabel != null ? scoreLabel.text : ""; } }
        public string BestText { get { return resultBest != null ? resultBest.text : bestMenuLabel != null ? bestMenuLabel.text : ""; } }

        // ------------------------------------------------------------------ build

        public static GameUI Create(Transform parent, SceneKind mode)
        {
            var go = new GameObject("UI Canvas");
            go.transform.SetParent(parent, false);
            var ui = go.AddComponent<GameUI>();
            ui.mode = mode;
            ui.Build(go);
            Current = ui;
            return ui;
        }

        void OnDestroy()
        {
            if (Current == this) Current = null;
        }

        Font LoadFont(string family)
        {
            var f = Resources.Load<Font>("HungryBunny/Fonts/" + family);
            if (f != null) return f;
            return Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }

        void Build(GameObject go)
        {
            styles = Design.Load("ui_styles");
            fontHead = LoadFont("LilitaOne");
            fontUi = LoadFont("Fredoka");
            fontBody = LoadFont("Nunito");

            canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = Camera.main;
            canvas.planeDistance = 5f;
            canvas.sortingOrder = 10;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            go.AddComponent<GraphicRaycaster>();
            root = go.GetComponent<RectTransform>();

            anim = go.AddComponent<UiAnimator>();
            anim.LoadClips();

            BuildVignette();
            switch (mode)
            {
                case SceneKind.MainMenu: BuildTitle(); break;
                case SceneKind.Settings: BuildSettings(); break;
                case SceneKind.Gameplay: BuildHud(); break;
                case SceneKind.Win: BuildResultPanel(true); break;
                case SceneKind.GameOver: BuildResultPanel(false); break;
            }
            BuildFade();
            // every scene opens on black and fades in once it is built
            anim.Target("fade").cg.alpha = 1f;
        }

        RectTransform NewRect(string name, Transform parent, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = go.GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = pivot;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            return rt;
        }

        RectTransform Stretch(string name, Transform parent)
        {
            var rt = NewRect(name, parent, Vector2.zero, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            return rt;
        }

        Image NewImage(string name, Transform parent, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size, Sprite sprite, bool sliced = false)
        {
            var rt = NewRect(name, parent, anchor, pivot, pos, size);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.raycastTarget = false;
            img.preserveAspect = false;
            if (sliced) { img.type = Image.Type.Sliced; img.pixelsPerUnitMultiplier = 2f; }
            return img;
        }

        Text MakeText(string name, Transform parent, string style, string text, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            var rt = NewRect(name, parent, anchor, pivot, pos, size);
            var t = rt.gameObject.AddComponent<Text>();
            var st = styles.Obj("textStyles").Obj(style);
            string family = st.Str("font", "Fredoka");
            t.font = family == "Lilita One" ? fontHead : family == "Nunito" ? fontBody : fontUi;
            t.fontSize = Mathf.RoundToInt(st.Num("size", 32));
            t.fontStyle = st.Num("weight", 400) >= 600 && family != "Lilita One" ? FontStyle.Bold : FontStyle.Normal;
            t.color = J.Hex(st.Str("color", "#FFFFFF"));
            string al = st.Str("align", "center");
            t.alignment = al == "left" ? TextAnchor.MiddleLeft : al == "right" ? TextAnchor.MiddleRight : TextAnchor.MiddleCenter;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            t.text = st.Str("case") == "upper" ? text.ToUpperInvariant() : text;
            var ol = st.Obj("outline");
            if (ol != null)
            {
                var o = rt.gameObject.AddComponent<Outline>();
                o.effectColor = J.Hex(ol.Str("color", "#000000"));
                float w = ol.Num("width", 3f) * 0.8f;
                o.effectDistance = new Vector2(w, -w);
            }
            var sh = st.Obj("shadow");
            if (sh != null)
            {
                var s = rt.gameObject.AddComponent<Shadow>();
                var c = J.Hex(sh.Str("color", "#000000"));
                c.a = sh.Num("alpha", 1f);
                s.effectColor = c;
                s.effectDistance = new Vector2(sh.Num("x"), -sh.Num("y"));
            }
            return t;
        }

        /// <summary>A button with the design sprites. secondary = the brown button with tints from ui_styles.json.</summary>
        HbButton MakeButton(string name, Transform parent, string label, bool secondary, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            var btnRT = NewRect(name, parent, anchor, pivot, pos, size);
            var img = btnRT.gameObject.AddComponent<Image>();
            img.sprite = UiSprites.Get(secondary ? "ui_button_secondary" : "ui_button_normal", ButtonBorder);
            img.type = Image.Type.Sliced;
            img.pixelsPerUnitMultiplier = 2f;
            var hb = btnRT.gameObject.AddComponent<HbButton>();
            hb.image = img;
            hb.normal = img.sprite;
            hb.hover = UiSprites.Get(secondary ? "ui_button_secondary" : "ui_button_hover", ButtonBorder);
            hb.pressed = UiSprites.Get(secondary ? "ui_button_secondary" : "ui_button_pressed", ButtonBorder);
            if (secondary)
            {
                var tints = styles.Obj("buttonStates").Obj("buttonSecondaryTints");
                hb.tintNormal = J.Hex(tints.Str("normal"));
                hb.tintHover = J.Hex(tints.Str("hover"));
                hb.tintPressed = J.Hex(tints.Str("pressed"));
                img.color = hb.tintNormal;
            }
            var lab = MakeText("label", btnRT, secondary ? "buttonLabelSecondary" : "buttonLabel", label,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(size.x - 20f, 80f));
            hb.label = lab.rectTransform;
            hb.labelText = lab;
            return hb;
        }

        /// <summary>Three stars: a brown outline star with a gold (or grey) star on top.</summary>
        Image[] MakeStars(Transform parent, Vector2 center, float size, float gap)
        {
            var fills = new Image[3];
            for (int i = 0; i < 3; i++)
            {
                var pos = center + new Vector2((i - 1) * gap, 0f);
                var c = new Vector2(0.5f, 0.5f);
                var back = NewImage("star" + i, parent, c, c, pos, new Vector2(size, size), UiSprites.Star());
                back.color = new Color32(0x7B, 0x46, 0x26, 255);
                fills[i] = NewImage("fill", back.rectTransform, c, c, Vector2.zero, new Vector2(size * 0.8f, size * 0.8f), UiSprites.Star());
                fills[i].color = Gold;
            }
            return fills;
        }

        static void SetStars(Image[] fills, int count)
        {
            for (int i = 0; i < fills.Length; i++)
                if (fills[i] != null) fills[i].color = i < count ? Gold : new Color32(0xD9, 0xCB, 0xB0, 255);
        }

        void BuildVignette()
        {
            var tex = new Texture2D(128, 128, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            for (int y = 0; y < 128; y++)
            {
                for (int x = 0; x < 128; x++)
                {
                    float dx = (x - 63.5f) / 63.5f, dy = (y - 63.5f) / 63.5f;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.SmoothStep(0.45f, 1.25f, d);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.Apply();
            var sprite = Sprite.Create(tex, new Rect(0, 0, 128, 128), new Vector2(0.5f, 0.5f), 100f);
            var rt = Stretch("Vignette", root);
            vignette = rt.gameObject.AddComponent<Image>();
            vignette.sprite = sprite;
            vignette.raycastTarget = false;
            vignette.color = new Color(1f, 0.29f, 0.29f, 0f);
        }

        public void SetVignette(Color color, float alpha)
        {
            color.a = alpha;
            vignette.color = color;
        }

        // ------------------------------------------------------------------ Gameplay HUD

        void BuildHud()
        {
            var hud = Stretch("HUD", root);
            hudGroup = hud.gameObject.AddComponent<CanvasGroup>();
            hudGroup.blocksRaycasts = false;

            // timer: all six layers share one 300 x 188 rect
            var timer = NewRect("Timer", hud, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(300, 188));
            anim.Register("timer", timer);
            Func<string, string, Image> layer = (n, f) =>
            {
                var img = NewImage(n, timer, new Vector2(0, 1), new Vector2(0, 1), Vector2.zero, new Vector2(300, 188), UiSprites.Get(f));
                return img;
            };
            glow = layer("glow", "ui_timer_glow");
            pulse = layer("pulse_ring", "ui_timer_pulse_ring");
            layer("frame", "ui_timer_frame");
            glassNormal = layer("glass_normal", "ui_timer_glass_normal");
            glassUrgent = layer("glass_urgent", "ui_timer_glass_urgent");
            var pend = layer("pendulum", "ui_timer_pendulum");
            pend.rectTransform.pivot = new Vector2(0.5f, 0.319f);
            pend.rectTransform.anchorMin = pend.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            pend.rectTransform.anchoredPosition = new Vector2(0f, -128f);
            anim.Register("timer/glow", glow.rectTransform);
            anim.Register("timer/pulse_ring", pulse.rectTransform);
            anim.Register("timer/glass_normal", glassNormal.rectTransform);
            anim.Register("timer/glass_urgent", glassUrgent.rectTransform);
            anim.Register("timer/pendulum", pend.rectTransform);
            // layers are children of the timer rect, which is anchored top centre; re-anchor the stack to its top-left
            foreach (var im in new[] { glow, pulse, glassNormal, glassUrgent })
            {
                im.rectTransform.anchorMin = im.rectTransform.anchorMax = new Vector2(0.5f, 1f);
                im.rectTransform.pivot = new Vector2(0.5f, 1f);
                im.rectTransform.anchoredPosition = Vector2.zero;
            }
            foreach (Transform c in timer)
            {
                if (c.name == "frame")
                {
                    var rt = (RectTransform)c;
                    rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
                    rt.pivot = new Vector2(0.5f, 1f);
                    rt.anchoredPosition = Vector2.zero;
                }
            }
            digits = MakeText("digits", timer, "timerDigits", "00:40", new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0f, -94f), new Vector2(172, 48));
            anim.Register("timer/digits", digits.rectTransform, digits);
            anim.Target("timer/glow").cg.alpha = 0f;
            anim.Target("timer/pulse_ring").cg.alpha = 0f;
            anim.Target("timer/glass_urgent").cg.alpha = 0f;

            // maze indicator
            var mi = NewRect("MazeIndicator", hud, new Vector2(0, 1), new Vector2(0, 1), new Vector2(32, -28), new Vector2(300, 64));
            anim.Register("mazeIndicator", mi);
            NewImage("body", mi, new Vector2(0, 1), new Vector2(0, 1), Vector2.zero, new Vector2(300, 64), UiSprites.Get("ui_maze_indicator"));
            mazeLabel = MakeText("label", mi, "mazeLabel", "Maze 1 / 3", new Vector2(0, 1), new Vector2(0, 1), new Vector2(12, -10), new Vector2(170, 44));
            pipDone = UiSprites.Cell("ui_pip_states", 0, 0, 60, 60);
            pipCurrent = UiSprites.Cell("ui_pip_states", 60, 0, 60, 60);
            pipTodo = UiSprites.Cell("ui_pip_states", 120, 0, 60, 60);
            float[] px = { 210f, 244f, 278f };
            for (int i = 0; i < 3; i++)
            {
                pips[i] = NewImage("pip" + i, mi, new Vector2(0, 1), new Vector2(0.5f, 0.5f), new Vector2(px[i], -32f), new Vector2(26, 26), pipTodo);
                anim.Register("mazeIndicator/pip" + i, pips[i].rectTransform);
            }

            // score plate (top right): the score the player gets if Mochi reaches the carrot now
            var sp = NewRect("ScorePlate", hud, new Vector2(1, 1), new Vector2(1, 1), new Vector2(-32, -28), new Vector2(300, 64));
            var plate = NewImage("body", sp, new Vector2(0, 1), new Vector2(0, 1), Vector2.zero, new Vector2(300, 64),
                UiSprites.Rounded(new Color32(0xB8, 0x78, 0x42, 255), new Color32(0x7B, 0x46, 0x26, 255), 28, 4));
            plate.type = Image.Type.Sliced;
            plate.pixelsPerUnitMultiplier = 1f;
            var inner = NewImage("label_plate", sp, new Vector2(0, 1), new Vector2(0, 1), new Vector2(10, -10), new Vector2(280, 44),
                UiSprites.Rounded(new Color32(0x7B, 0x46, 0x26, 255), new Color32(0x7B, 0x46, 0x26, 255), 20, 1));
            inner.type = Image.Type.Sliced;
            inner.pixelsPerUnitMultiplier = 1f;
            scoreLabel = MakeText("label", sp, "mazeLabel", "Score 7,000", new Vector2(0, 1), new Vector2(0, 1), new Vector2(10, -10), new Vector2(280, 44));
            bestHudLabel = MakeText("best", hud, "version", "Best 0", new Vector2(1, 1), new Vector2(1, 1), new Vector2(-40, -96), new Vector2(300, 30));
            bestHudLabel.alignment = TextAnchor.MiddleRight;

            // shift banner
            var banner = NewRect("Banner", hud, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -190), new Vector2(780, 130));
            anim.Register("banner", banner);
            NewImage("art", banner, new Vector2(0, 1), new Vector2(0, 1), Vector2.zero, new Vector2(780, 130), UiSprites.Get("ui_banner_shift"));
            bannerText = MakeText("text", banner, "bannerShift", "HEDGES SHIFTED!", new Vector2(0, 1), new Vector2(0, 1), new Vector2(70, -33), new Vector2(640, 70));

            // small controls hint, bottom left
            var hint = MakeText("hint", hud, "version", "Z / mouse wheel: zoom   |   T: tilt view   |   Esc: main menu", new Vector2(0, 0), new Vector2(0, 0), new Vector2(24, 18), new Vector2(900, 30));
            hint.alignment = TextAnchor.MiddleLeft;
            anim.Target("banner").cg.alpha = 0f;
        }

        public void ShowHud(bool on)
        {
            if (hudGroup != null) hudGroup.alpha = on ? 1f : 0f;
        }

        public void SetTimer(float seconds)
        {
            int s = Mathf.Max(0, Mathf.CeilToInt(seconds - 0.0001f));
            digits.text = (s / 60).ToString("00") + ":" + (s % 60).ToString("00");
        }

        public void SetScore(int score)
        {
            if (scoreLabel == null || score == shownScore) return;
            shownScore = score;
            scoreLabel.text = "Score " + GameSession.Format(score);
        }

        public void SetBestHud(int best)
        {
            if (bestHudLabel != null) bestHudLabel.text = best > 0 ? "Best " + GameSession.Format(best) : "";
        }

        public void SetMaze(int index)
        {
            mazeLabel.text = "Maze " + (index + 1) + " / 3";
            for (int i = 0; i < 3; i++) pips[i].sprite = i < index ? pipDone : i == index ? pipCurrent : pipTodo;
            anim.Stop("pip_current_pulse");
            anim.ResetTarget("mazeIndicator/pip" + index);
            anim.Play("pip_current_pulse", 1f, null, new Dictionary<string, string> { { "mazeIndicator/pip_current", "mazeIndicator/pip" + index } });
        }

        public void PipAdvance(int prev, int next)
        {
            anim.Play("pip_advance", 1f, null, new Dictionary<string, string>
            {
                { "mazeIndicator/pip_prev", "mazeIndicator/pip" + prev },
                { "mazeIndicator/pip_next", "mazeIndicator/pip" + next }
            });
        }

        public void StartTimerAnimations()
        {
            SetUrgent(false);
            anim.Play("timer_enter");
            anim.Play("timer_pendulum_normal");
            anim.Play("maze_indicator_enter");
        }

        public void DigitPop() { anim.Play("timer_digit_pop"); }

        public void SetUrgent(bool on)
        {
            if (on == urgent) return;
            urgent = on;
            if (on)
            {
                anim.Stop("timer_pendulum_normal");
                anim.Play("timer_urgent_enter");
                anim.Play("timer_urgent_loop");
                digits.color = J.Hex("#FF4B4B");
            }
            else
            {
                anim.Stop("timer_urgent_loop");
                anim.Stop("timer_urgent_enter");
                anim.ResetTarget("timer");
                anim.ResetTarget("timer/digits");
                anim.Target("timer/glass_normal").cg.alpha = 1f;
                anim.Target("timer/glass_urgent").cg.alpha = 0f;
                anim.Target("timer/glow").cg.alpha = 0f;
                anim.Target("timer/pulse_ring").cg.alpha = 0f;
                digits.color = J.Hex("#4B2E2A");
                anim.Play("timer_pendulum_normal");
            }
        }

        /// <summary>Called on every whole second while the timer is under 10 s.</summary>
        public void UrgentTick(bool last3)
        {
            anim.Restart("timer_urgent_loop");
            anim.SetSpeed("timer_urgent_loop", last3 ? 2f : 1f);
        }

        public void ShowBanner()
        {
            anim.ResetTarget("banner");
            anim.Target("banner").cg.alpha = 0f;
            anim.Play("banner_shift");
        }

        // ------------------------------------------------------------------ Main Menu

        void BuildTitle()
        {
            titleRoot = Stretch("TitleScreen", root);
            var logo = NewImage("logo", titleRoot, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -30), new Vector2(780, 570), UiSprites.Get("ui_logo"));
            logo.rectTransform.localScale = Vector3.one * 0.95f;
            anim.Register("logo", logo.rectTransform);
            var top = new Vector2(0.5f, 1f);
            startButton = MakeButton("startButton", titleRoot, "Start", false, top, top, new Vector2(0, -600), new Vector2(320, 96));
            settingsButton = MakeButton("settingsButton", titleRoot, "Settings", true, top, top, new Vector2(0, -712), new Vector2(320, 96));
            quitButton = MakeButton("quitButton", titleRoot, "Quit", true, top, top, new Vector2(0, -824), new Vector2(320, 96));
            anim.Register("startButton", (RectTransform)startButton.transform);
            anim.Register("quitButton", (RectTransform)quitButton.transform);
            anim.Register("settingsButton", (RectTransform)settingsButton.transform);

            // best score, bottom centre
            var best = NewRect("BestScore", titleRoot, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0, 34), new Vector2(620, 64));
            var plate = NewImage("plate", best, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(620, 64),
                UiSprites.Rounded(new Color32(0x7B, 0x46, 0x26, 230), new Color32(0x4B, 0x2E, 0x2A, 255), 28, 4));
            plate.type = Image.Type.Sliced;
            plate.pixelsPerUnitMultiplier = 1f;
            bestMenuLabel = MakeText("label", best, "mazeLabel", "Best score: -", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-70, 0), new Vector2(440, 50));
            bestStars = MakeStars(best, new Vector2(215, 0), 44f, 46f);

            MakeText("version", titleRoot, "version", "v1.1", new Vector2(1, 0), new Vector2(1, 0), new Vector2(-24, 20), new Vector2(200, 30));
            titleRoot.gameObject.SetActive(false);
        }

        public void SetBest(int score, int stars)
        {
            if (bestMenuLabel == null) return;
            bestMenuLabel.text = score > 0 ? "Best score: " + GameSession.Format(score) : "Best score: no win yet";
            SetStars(bestStars, score > 0 ? stars : 0);
        }

        public void ShowTitle(bool on)
        {
            TitleVisible = on;
            titleRoot.gameObject.SetActive(on);
            if (on)
            {
                anim.ResetTarget("logo");
                anim.Target("logo").rt.localScale = Vector3.one * 0.95f;
                anim.Play("title_enter", 1f, () => anim.Play("title_idle"));
                anim.Play("title_idle");
                // the design's title_enter clip animates Start (0.7 s) and Quit (0.9 s); Settings comes in between
                StartCoroutine(SlideIn(anim.Target("settingsButton"), 0.8f));
            }
            else
            {
                anim.Stop("title_enter");
                anim.Stop("title_idle");
            }
        }

        IEnumerator SlideIn(UiTarget t, float delay)
        {
            if (t == null) yield break;
            t.cg.alpha = 0f;
            float x = 0f;
            while (x < delay) { x += Time.unscaledDeltaTime; yield return null; }
            x = 0f;
            while (x < 0.4f)
            {
                x += Time.unscaledDeltaTime;
                float u = Mathf.Clamp01(x / 0.4f);
                t.rt.anchoredPosition = t.restPos + new Vector2(0f, -120f * (1f - Easing.Apply("back", u)));
                t.cg.alpha = Mathf.Clamp01(x / 0.2f);
                yield return null;
            }
            t.rt.anchoredPosition = t.restPos;
            t.cg.alpha = 1f;
        }

        // ------------------------------------------------------------------ Settings

        void BuildSettings()
        {
            var c = new Vector2(0.5f, 0.5f);
            panelRT = NewRect("SettingsPanel", root, c, c, Vector2.zero, new Vector2(1000, 820));
            panelPath = "SettingsPanel";
            var bg = panelRT.gameObject.AddComponent<Image>();
            bg.sprite = UiSprites.Get("ui_panel_win", new Vector4(56, 56, 56, 56));
            bg.type = Image.Type.Sliced;
            bg.pixelsPerUnitMultiplier = 2f;
            bg.raycastTarget = false;
            anim.Register(panelPath, panelRT);
            var title = MakeText("title", panelRT, "panelTitleWin", "SETTINGS", c, c, new Vector2(0, 330), new Vector2(800, 100));
            anim.Register(panelPath + "/title", title.rectTransform);

            BuildVolumeRow("Music", 190f, out musicMinus, out musicPlus, out musicFill, out musicValue);
            BuildVolumeRow("Sound effects", 80f, out sfxMinus, out sfxPlus, out sfxFill, out sfxValue);

            var camLabel = MakeText("cameraLabel", panelRT, "panelBody", "Camera at start", c, c, new Vector2(-250, -30), new Vector2(400, 60));
            camLabel.alignment = TextAnchor.MiddleLeft;
            zoomToggle = MakeButton("zoomToggle", panelRT, "Full maze", true, c, c, new Vector2(230, -30), new Vector2(360, 88));

            var controls = MakeText("controls", panelRT, "caption",
                "Move: W A S D or arrow keys      Zoom: Z or mouse wheel\nTilt the camera: T      Back to the main menu: Esc",
                c, c, new Vector2(0, -155), new Vector2(880, 90));
            controls.lineSpacing = 1.2f;
            controls.alignment = TextAnchor.MiddleCenter;

            backButton = MakeButton("backButton", panelRT, "Back", false, c, c, new Vector2(0, -295), new Vector2(320, 96));
            anim.Register(panelPath + "/button", (RectTransform)backButton.transform);
        }

        void BuildVolumeRow(string label, float y, out HbButton minus, out HbButton plus, out Image fill, out Text value)
        {
            var c = new Vector2(0.5f, 0.5f);
            var t = MakeText(label + "Label", panelRT, "panelBody", label, c, c, new Vector2(-250, y), new Vector2(400, 60));
            t.alignment = TextAnchor.MiddleLeft;
            minus = MakeButton(label + "Minus", panelRT, "-", true, c, c, new Vector2(0, y), new Vector2(96, 88));
            plus = MakeButton(label + "Plus", panelRT, "+", false, c, c, new Vector2(400, y), new Vector2(96, 88));
            var barBg = NewImage(label + "Bar", panelRT, c, c, new Vector2(200, y + 6), new Vector2(240, 30),
                UiSprites.Rounded(new Color32(0xD9, 0xCB, 0xB0, 255), new Color32(0x7B, 0x46, 0x26, 255), 13, 3));
            barBg.type = Image.Type.Sliced;
            barBg.pixelsPerUnitMultiplier = 1f;
            fill = NewImage("fill", barBg.rectTransform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(5, 0), new Vector2(230, 20), UiSprites.White());
            fill.type = Image.Type.Filled;
            fill.fillMethod = Image.FillMethod.Horizontal;
            fill.fillOrigin = 0;
            fill.color = Green;
            value = MakeText("value", panelRT, "caption", "100%", c, c, new Vector2(200, y - 30), new Vector2(240, 30));
        }

        public void SetSettings(float music, float sfx, bool zoomed)
        {
            if (musicFill == null) return;
            musicFill.fillAmount = music;
            sfxFill.fillAmount = sfx;
            musicValue.text = Mathf.RoundToInt(music * 100f) + "%";
            sfxValue.text = Mathf.RoundToInt(sfx * 100f) + "%";
            zoomToggle.SetLabel(zoomed ? "Zoomed on Mochi" : "Full maze");
        }

        public void ShowSettingsPanel()
        {
            ShowPanel("panel_win_in");
        }

        // ------------------------------------------------------------------ Win / Game Over

        void BuildResultPanel(bool win)
        {
            var c = new Vector2(0.5f, 0.5f);
            panelPath = win ? "WinPanel" : "LosePanel";
            // the panel sits on the right; Mochi stays visible on the left half of the screen
            panelRT = NewRect(panelPath, root, c, c, new Vector2(430, 0), win ? new Vector2(860, 800) : new Vector2(860, 760));
            var bg = panelRT.gameObject.AddComponent<Image>();
            bg.sprite = UiSprites.Get(win ? "ui_panel_win" : "ui_panel_lose", new Vector4(56, 56, 56, 56));
            bg.type = Image.Type.Sliced;
            bg.pixelsPerUnitMultiplier = 2f;
            bg.raycastTarget = false;
            anim.Register(panelPath, panelRT);

            float top = win ? 310f : 290f;
            var title = MakeText("title", panelRT, win ? "panelTitleWin" : "panelTitleLose", win ? "YOU WIN!" : "GAME OVER!", c, c, new Vector2(0, top), new Vector2(760, 100));
            anim.Register(panelPath + "/title", title.rectTransform);
            var icon = NewImage("icon", panelRT, c, c, new Vector2(0, top - 118), new Vector2(140, 140), UiSprites.Get(win ? "ui_mochi_happy" : "ui_mochi_sad"));
            anim.Register(panelPath + "/icon", icon.rectTransform);
            resultBody = MakeText("body", panelRT, "panelBody", win ? "Mochi got the carrot!" : "Mochi is still hungry!", c, c, new Vector2(0, top - 225), new Vector2(780, 60));
            anim.Register(panelPath + "/body", resultBody.rectTransform);

            float y = top - 300f;
            if (win)
            {
                starFill = MakeStars(panelRT, new Vector2(0, y), 78f, 92f);
                y -= 85f;
            }
            resultScore = MakeText("score", panelRT, "timerDigits", "SCORE 0", c, c, new Vector2(0, y), new Vector2(760, 64));
            resultScore.fontSize = 54;
            resultScore.color = win ? Green : Ink;
            resultBreakdown = MakeText("breakdown", panelRT, "caption", "", c, c, new Vector2(0, y - 58), new Vector2(780, 34));
            resultBest = MakeText("best", panelRT, "caption", "", c, c, new Vector2(0, y - 98), new Vector2(780, 34));
            resultBreakdown.alignment = TextAnchor.MiddleCenter;
            resultBest.alignment = TextAnchor.MiddleCenter;

            float by = win ? -310f : -290f;
            primaryButton = MakeButton("button", panelRT, win ? "Play Again" : "Try Again", false, c, c, new Vector2(-185, by), new Vector2(340, 96));
            anim.Register(panelPath + "/button", (RectTransform)primaryButton.transform);
            menuButton = MakeButton("menuButton", panelRT, "Main Menu", true, c, c, new Vector2(185, by), new Vector2(340, 96));
            anim.Register(panelPath + "/menuButton", (RectTransform)menuButton.transform);
            panelRT.gameObject.SetActive(false);
        }

        public void ShowWinResult(int maze, int score, int mazeBonus, int timeBonus, float timeLeft, int stars, int best, bool newBest)
        {
            resultBody.text = "Mochi got the carrot in Maze " + (maze + 1) + "!";
            resultScore.text = "SCORE " + GameSession.Format(score);
            resultBreakdown.text = "Maze " + (maze + 1) + " bonus " + GameSession.Format(mazeBonus) + "   +   time bonus " +
                GameSession.Format(timeBonus) + " (" + timeLeft.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " s left)";
            resultBest.text = newBest ? "NEW BEST SCORE!" : "Best score: " + GameSession.Format(best);
            resultBest.color = newBest ? Orange : Ink;
            if (newBest) resultBest.fontStyle = FontStyle.Bold;
            SetStars(starFill, stars);
            ShowPanel("panel_win_in");
            anim.Play("panel_win_icon_bounce", 1f, null, new Dictionary<string, string> { { "panel", panelPath } });
        }

        public void ShowLoseResult(int best)
        {
            resultScore.text = "SCORE 0";
            resultBreakdown.text = "The clock ran out in all three mazes.";
            resultBest.text = best > 0 ? "Best score: " + GameSession.Format(best) : "Reach the carrot to set a best score.";
            ShowPanel("panel_lose_in");
        }

        void ShowPanel(string clip)
        {
            panelRT.gameObject.SetActive(true);
            foreach (var p in new[] { panelPath, panelPath + "/title", panelPath + "/icon", panelPath + "/body", panelPath + "/button" }) anim.ResetTarget(p);
            anim.Target(panelPath).cg.alpha = 0f;
            anim.Play(clip, 1f, null, new Dictionary<string, string> { { "panel", panelPath } });
            // the second button is not part of the design clip: it fades in with the first one
            var second = anim.Target(panelPath + "/menuButton");
            if (second != null) StartCoroutine(SlideIn(second, 0.55f));
        }

        // ------------------------------------------------------------------ fade

        void BuildFade()
        {
            fadeRT = Stretch("Fade", root);
            var fi = fadeRT.gameObject.AddComponent<Image>();
            fi.color = Color.black;
            fi.raycastTarget = false;
            anim.Register("fade", fadeRT);
            anim.Target("fade").cg.alpha = 0f;
        }

        public void Fade(bool toBlack, Action done = null)
        {
            var t = anim.Target("fade");
            t.cg.alpha = toBlack ? 0f : 1f;
            StartCoroutine(FadeRoutine(toBlack, done));
        }

        IEnumerator FadeRoutine(bool toBlack, Action done)
        {
            var t = anim.Target("fade");
            float d = 0.25f, x = 0f;
            while (x < d)
            {
                x += Time.unscaledDeltaTime;
                float u = Mathf.Clamp01(x / d);
                t.cg.alpha = toBlack ? u : 1f - u;
                yield return null;
            }
            t.cg.alpha = toBlack ? 1f : 0f;
            if (done != null) done();
        }
    }
}
