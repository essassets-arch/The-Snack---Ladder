using TMPro;
using UnityEngine;
using UnityEngine.UI;
using SnackAndLadder.Board;
using SnackAndLadder.Core;

namespace SnackAndLadder.UI
{
    /// <summary>
    /// Reusable Snack &amp; Ladder 2.5D cartoon uGUI styling helpers ensuring palette consistency,
    /// layered wood-framed plaques, glossy beveled 9-slice buttons, circular snack medallions,
    /// pill badges, progress bars, and responsive auto-sized TMP typography.
    /// </summary>
    public static class SnackUiFactory
    {
        private static Sprite _uiRoundedSprite;
        private static Sprite _uiPillSprite;
        private static Sprite _uiCircleSprite;
        private static Sprite _uiRingSprite;
        private static Sprite _uiGlossSprite;

        public static Sprite GetRoundedPanelSprite()
        {
            if (_uiRoundedSprite != null) return _uiRoundedSprite;
            const int size = 128;
            const int r = 26;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = Mathf.Max(0f, Mathf.Abs(x - (size - 1) * 0.5f) - (size * 0.5f - r));
                    float dy = Mathf.Max(0f, Mathf.Abs(y - (size - 1) * 0.5f) - (size * 0.5f - r));
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float alpha = Mathf.Clamp01((r - dist) * 1.6f);
                    float ny = (float)y / size;
                    float bevel = Mathf.Lerp(0.93f, 1.05f, ny);
                    tex.SetPixel(x, y, new Color(bevel, bevel, bevel, alpha));
                }
            }
            tex.Apply();
            _uiRoundedSprite = Sprite.Create(
                tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect,
                new Vector4(r + 2, r + 2, r + 2, r + 2));
            return _uiRoundedSprite;
        }

        public static Sprite GetPillSprite()
        {
            if (_uiPillSprite != null) return _uiPillSprite;
            const int size = 128;
            const int r = 56;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = Mathf.Max(0f, Mathf.Abs(x - (size - 1) * 0.5f) - (size * 0.5f - r));
                    float dy = Mathf.Max(0f, Mathf.Abs(y - (size - 1) * 0.5f) - (size * 0.5f - r));
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float alpha = Mathf.Clamp01((r - dist) * 1.8f);
                    float ny = (float)y / size;
                    float bevel = Mathf.Lerp(0.94f, 1.04f, ny);
                    tex.SetPixel(x, y, new Color(bevel, bevel, bevel, alpha));
                }
            }
            tex.Apply();
            _uiPillSprite = Sprite.Create(
                tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect,
                new Vector4(r, r, r, r));
            return _uiPillSprite;
        }

        public static Sprite GetGlossSprite()
        {
            if (_uiGlossSprite != null) return _uiGlossSprite;
            const int w = 64;
            const int h = 64;
            const int r = 20;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            for (int y = 0; y < h; y++)
            {
                float ny = (float)y / (h - 1);
                float grad = Mathf.Lerp(0.05f, 1.0f, ny * ny);
                for (int x = 0; x < w; x++)
                {
                    float dx = Mathf.Max(0f, Mathf.Abs(x - (w - 1) * 0.5f) - (w * 0.5f - r));
                    float dy = Mathf.Max(0f, Mathf.Abs(y - (h - 1) * 0.5f) - (h * 0.5f - r));
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float mask = Mathf.Clamp01((r - dist) * 1.5f);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, mask * grad));
                }
            }
            tex.Apply();
            _uiGlossSprite = Sprite.Create(
                tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect,
                new Vector4(r, r, r, r));
            return _uiGlossSprite;
        }

        public static Sprite GetCircleSprite()
        {
            if (_uiCircleSprite != null) return _uiCircleSprite;
            _uiCircleSprite = RuntimeSpriteFactory.CreateSoftCircleSprite(128, 0.05f);
            return _uiCircleSprite;
        }

        public static Sprite GetRingSprite()
        {
            if (_uiRingSprite != null) return _uiRingSprite;
            const int size = 128;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            float half = (size - 1) * 0.5f;
            float outerR = half - 2f;
            float innerR = half * 0.78f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dist = Vector2.Distance(new Vector2(x, y), new Vector2(half, half));
                    float outerA = Mathf.Clamp01((outerR - dist) * 1.5f);
                    float innerA = Mathf.Clamp01((dist - innerR) * 1.5f);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, outerA * innerA));
                }
            }
            tex.Apply();
            _uiRingSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
            return _uiRingSprite;
        }

        public static RectTransform CreatePanel(Transform parent, string name, Color color, bool raycast = false)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(UnityEngine.UI.Image));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<UnityEngine.UI.Image>();
            img.sprite = GetRoundedPanelSprite();
            img.type = UnityEngine.UI.Image.Type.Sliced;
            img.color = color;
            img.raycastTarget = raycast;
            return go.GetComponent<RectTransform>();
        }

        public static RectTransform CreatePill(Transform parent, string name, Color color, bool raycast = false)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(UnityEngine.UI.Image));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<UnityEngine.UI.Image>();
            img.sprite = GetPillSprite();
            img.type = UnityEngine.UI.Image.Type.Sliced;
            img.color = color;
            img.raycastTarget = raycast;
            return go.GetComponent<RectTransform>();
        }

        /// <summary>
        /// Creates a layered 2.5D wooden-framed cream/tinted game plaque with soft drop shadow,
        /// dark wood outer bezel, warm wood bevel rim, and clean inner face.
        /// </summary>
        public static (RectTransform root, RectTransform face) CreateWoodPlaque(
            Transform parent,
            string name,
            Color innerFaceColor,
            float borderThickness = 8f,
            bool darkWoodFrame = false)
        {
            var rootGo = new GameObject(name, typeof(RectTransform));
            rootGo.transform.SetParent(parent, false);
            var rootRt = rootGo.GetComponent<RectTransform>();

            // Soft drop shadow
            var shadow = CreatePanel(rootRt, "Shadow", new Color(0.16f, 0.08f, 0.03f, 0.30f));
            shadow.anchorMin = Vector2.zero;
            shadow.anchorMax = Vector2.one;
            shadow.offsetMin = new Vector2(4f, -7f);
            shadow.offsetMax = new Vector2(4f, -4f);

            // Outer dark wood bezel
            var outerRim = CreatePanel(rootRt, "WoodOuterRim", darkWoodFrame ? SnackPalette.InkBrown : SnackPalette.WoodFrameDark);
            StretchFull(outerRim);

            // Warm wood mid bevel
            var midRim = CreatePanel(outerRim, "WoodMidRim", darkWoodFrame ? SnackPalette.WoodFrameDark : SnackPalette.WoodFrameLight);
            midRim.anchorMin = Vector2.zero;
            midRim.anchorMax = Vector2.one;
            midRim.offsetMin = new Vector2(2f, 4f);
            midRim.offsetMax = new Vector2(-2f, -2f);

            // Inner surface face
            var face = CreatePanel(midRim, "PlaqueFace", innerFaceColor);
            face.anchorMin = Vector2.zero;
            face.anchorMax = Vector2.one;
            face.offsetMin = new Vector2(borderThickness, borderThickness);
            face.offsetMax = new Vector2(-borderThickness, -borderThickness);

            return (rootRt, face);
        }

        /// <summary>
        /// Creates a glossy 2.5D golden/wood ribbon header banner with crisp bold text.
        /// </summary>
        public static RectTransform CreateHeaderRibbon(
            Transform parent,
            string name,
            string title,
            Color fillColor,
            Color shadowColor,
            Color textColor,
            float fontSize = 24f)
        {
            var baseRt = CreatePill(parent, name, shadowColor);

            var face = CreatePill(baseRt, "Face", fillColor);
            face.anchorMin = Vector2.zero;
            face.anchorMax = Vector2.one;
            face.offsetMin = new Vector2(0f, 5f);
            face.offsetMax = Vector2.zero;

            AddGlossStrip(face, 0.24f);

            var txt = CreateText(face, "Title", title, fontSize, textColor);
            StretchFull(txt.rectTransform, 8f);
            return baseRt;
        }

        public static void AddGlossStrip(Transform parent, float alpha = 0.22f)
        {
            var glossGo = new GameObject("Gloss", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            glossGo.transform.SetParent(parent, false);
            var rt = glossGo.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.04f, 0.54f);
            rt.anchorMax = new Vector2(0.96f, 0.92f);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            var img = glossGo.GetComponent<UnityEngine.UI.Image>();
            img.sprite = GetGlossSprite();
            img.type = UnityEngine.UI.Image.Type.Sliced;
            img.color = new Color(1f, 1f, 1f, alpha);
            img.raycastTarget = false;
        }

        /// <summary>
        /// Creates a crisp circular 2.5D snack character medallion with shadow, white rim, tinted disc, and icon.
        /// </summary>
        public static (RectTransform root, UnityEngine.UI.Image discImg, UnityEngine.UI.Image iconImg) CreateAvatarMedallion(
            Transform parent,
            string name,
            Color discColor)
        {
            var rootGo = new GameObject(name, typeof(RectTransform));
            rootGo.transform.SetParent(parent, false);
            var rootRt = rootGo.GetComponent<RectTransform>();

            var arf = rootGo.AddComponent<AspectRatioFitter>();
            arf.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            arf.aspectRatio = 1f;

            // Shadow
            var shGo = new GameObject("Shadow", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            shGo.transform.SetParent(rootRt, false);
            var shRt = shGo.GetComponent<RectTransform>();
            shRt.anchorMin = Vector2.zero;
            shRt.anchorMax = Vector2.one;
            shRt.offsetMin = new Vector2(3f, -5f);
            shRt.offsetMax = new Vector2(3f, -3f);
            var shImg = shGo.GetComponent<UnityEngine.UI.Image>();
            shImg.sprite = GetCircleSprite();
            shImg.color = new Color(0.18f, 0.09f, 0.03f, 0.28f);
            shImg.raycastTarget = false;

            // Crisp white outer rim
            var rimGo = new GameObject("WhiteRim", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            rimGo.transform.SetParent(rootRt, false);
            StretchFull(rimGo.GetComponent<RectTransform>());
            var rimImg = rimGo.GetComponent<UnityEngine.UI.Image>();
            rimImg.sprite = GetCircleSprite();
            rimImg.color = Color.white;
            rimImg.raycastTarget = false;

            // Tinted inner medallion disc
            var discGo = new GameObject("ColorDisc", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            discGo.transform.SetParent(rimGo.transform, false);
            StretchFull(discGo.GetComponent<RectTransform>(), 5f);
            var discImg = discGo.GetComponent<UnityEngine.UI.Image>();
            discImg.sprite = GetCircleSprite();
            discImg.color = discColor;
            discImg.raycastTarget = false;

            // Subtle glossy top crescent
            var hiGo = new GameObject("DiscGloss", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            hiGo.transform.SetParent(discGo.transform, false);
            var hiRt = hiGo.GetComponent<RectTransform>();
            hiRt.anchorMin = new Vector2(0.14f, 0.54f);
            hiRt.anchorMax = new Vector2(0.86f, 0.92f);
            hiRt.offsetMin = Vector2.zero;
            hiRt.offsetMax = Vector2.zero;
            var hiImg = hiGo.GetComponent<UnityEngine.UI.Image>();
            hiImg.sprite = GetCircleSprite();
            hiImg.color = new Color(1f, 1f, 1f, 0.24f);
            hiImg.raycastTarget = false;

            // Cutout snack sprite
            var iconGo = new GameObject("SnackIcon", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            iconGo.transform.SetParent(discGo.transform, false);
            StretchFull(iconGo.GetComponent<RectTransform>(), 6f);
            var iconImg = iconGo.GetComponent<UnityEngine.UI.Image>();
            iconImg.preserveAspect = true;
            iconImg.raycastTarget = false;

            return (rootRt, discImg, iconImg);
        }

        public static (RectTransform root, UnityEngine.UI.Image pillImg, TextMeshProUGUI label) CreateBadgePill(
            Transform parent,
            string name,
            string text,
            Color fillColor,
            Color textColor,
            float fontSize = 16f)
        {
            var pillRt = CreatePill(parent, name, fillColor);
            var img = pillRt.GetComponent<UnityEngine.UI.Image>();
            var txt = CreateText(pillRt, "Label", text, fontSize, textColor);
            StretchFull(txt.rectTransform, 6f);
            return (pillRt, img, txt);
        }

        public static (RectTransform root, UnityEngine.UI.Image fillImg) CreateProgressBar(
            Transform parent,
            string name,
            Color trackColor,
            Color fillColor)
        {
            var track = CreatePanel(parent, name, trackColor);
            var fillGo = new GameObject("Fill", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            fillGo.transform.SetParent(track, false);
            var fillRt = fillGo.GetComponent<RectTransform>();
            fillRt.anchorMin = Vector2.zero;
            fillRt.anchorMax = new Vector2(0.10f, 1f);
            fillRt.offsetMin = new Vector2(2f, 2f);
            fillRt.offsetMax = new Vector2(-2f, -2f);
            var fillImg = fillGo.GetComponent<UnityEngine.UI.Image>();
            fillImg.sprite = GetRoundedPanelSprite();
            fillImg.type = UnityEngine.UI.Image.Type.Sliced;
            fillImg.color = fillColor;
            fillImg.raycastTarget = false;
            return (track, fillImg);
        }

        public static TMP_FontAsset GetSafeFont()
        {
            if (TMP_Settings.instance != null && TMP_Settings.defaultFontAsset != null)
            {
                return TMP_Settings.defaultFontAsset;
            }
            return Resources.Load<TMP_FontAsset>("Fonts & Materials/LiberationSans SDF");
        }

        public static TextMeshProUGUI CreateText(
            Transform parent,
            string name,
            string text,
            float fontSize,
            Color color,
            TextAlignmentOptions align = TextAlignmentOptions.Center,
            FontStyles style = FontStyles.Bold,
            bool autoSize = true)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var tmp = go.GetComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = fontSize;
            tmp.enableAutoSizing = autoSize;
            tmp.fontSizeMin = Mathf.Max(11f, Mathf.Min(14f, fontSize * 0.55f));
            tmp.fontSizeMax = fontSize;
            tmp.color = color;
            tmp.alignment = align;
            tmp.fontStyle = style;
            tmp.raycastTarget = false;
            tmp.textWrappingMode = TextWrappingModes.Normal;
            tmp.overflowMode = TextOverflowModes.Ellipsis;
            TMP_FontAsset safeFont = GetSafeFont();
            if (safeFont != null)
            {
                tmp.font = safeFont;
            }
            return tmp;
        }

        public static UnityEngine.UI.Button CreateCartoonButton(
            Transform parent,
            string name,
            string label,
            Color fillColor,
            Color shadowColor,
            Color textColor,
            float fontSize = 32f,
            Vector2? sizeDelta = null)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(UnityEngine.UI.Image), typeof(UnityEngine.UI.Button), typeof(UiButtonFeedback));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            if (sizeDelta.HasValue) rt.sizeDelta = sizeDelta.Value;

            // Chunky bottom rim shadow
            var baseImg = go.GetComponent<UnityEngine.UI.Image>();
            baseImg.sprite = GetRoundedPanelSprite();
            baseImg.type = UnityEngine.UI.Image.Type.Sliced;
            baseImg.color = shadowColor;
            baseImg.raycastTarget = true;

            // Raised glossy top face
            var face = CreatePanel(go.transform, "Face", fillColor, raycast: false);
            face.anchorMin = Vector2.zero;
            face.anchorMax = Vector2.one;
            face.offsetMin = new Vector2(0f, 8f);
            face.offsetMax = Vector2.zero;

            // Candy specular gloss bar
            AddGlossStrip(face, 0.22f);

            var tmp = CreateText(face, "Label", label, fontSize, textColor);
            var tmpRt = tmp.rectTransform;
            tmpRt.anchorMin = Vector2.zero;
            tmpRt.anchorMax = Vector2.one;
            tmpRt.offsetMin = new Vector2(14f, 6f);
            tmpRt.offsetMax = new Vector2(-14f, -6f);

            var btn = go.GetComponent<UnityEngine.UI.Button>();
            btn.targetGraphic = face.GetComponent<UnityEngine.UI.Image>();
            var colors = btn.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.04f, 1.04f, 1.04f, 1f);
            colors.pressedColor = new Color(0.92f, 0.92f, 0.92f, 1f);
            colors.disabledColor = new Color(0.80f, 0.77f, 0.73f, 0.85f);
            btn.colors = colors;
            return btn;
        }

        public static TMP_InputField CreateInputField(Transform parent, string name, string placeholderText, float fontSize = 30f, int charLimit = 18)
        {
            RectTransform root = CreatePanel(parent, name, Color.white, raycast: true);
            var outline = root.gameObject.AddComponent<UnityEngine.UI.Outline>();
            outline.effectColor = SnackPalette.WoodFrame;
            outline.effectDistance = new Vector2(3f, -3f);

            var viewport = new GameObject("TextArea", typeof(RectTransform), typeof(RectMask2D));
            viewport.transform.SetParent(root, false);
            var vpRt = viewport.GetComponent<RectTransform>();
            vpRt.anchorMin = Vector2.zero;
            vpRt.anchorMax = Vector2.one;
            vpRt.offsetMin = new Vector2(18f, 8f);
            vpRt.offsetMax = new Vector2(-18f, -8f);

            var ph = CreateText(viewport.transform, "Placeholder", placeholderText, fontSize, SnackPalette.InkBrownMuted, TextAlignmentOptions.MidlineLeft, FontStyles.Italic, autoSize: false);
            StretchFull(ph.rectTransform);

            var txt = CreateText(viewport.transform, "Text", string.Empty, fontSize, SnackPalette.InkBrown, TextAlignmentOptions.MidlineLeft, FontStyles.Bold, autoSize: false);
            StretchFull(txt.rectTransform);

            var input = root.gameObject.AddComponent<TMP_InputField>();
            input.textViewport = vpRt;
            input.textComponent = txt;
            input.placeholder = ph;
            input.characterLimit = charLimit;
            input.targetGraphic = root.GetComponent<UnityEngine.UI.Image>();
            return input;
        }

        public static UnityEngine.UI.Slider CreateSlider(Transform parent, string name, Color fillColor)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(UnityEngine.UI.Slider));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(460f, 44f);

            var bg = CreatePill(go.transform, "Background", SnackPalette.CreamWarm, raycast: false);
            bg.anchorMin = new Vector2(0f, 0.25f);
            bg.anchorMax = new Vector2(1f, 0.75f);
            bg.offsetMin = Vector2.zero;
            bg.offsetMax = Vector2.zero;

            var fillArea = new GameObject("FillArea", typeof(RectTransform));
            fillArea.transform.SetParent(go.transform, false);
            var faRt = fillArea.GetComponent<RectTransform>();
            faRt.anchorMin = new Vector2(0f, 0.25f);
            faRt.anchorMax = new Vector2(1f, 0.75f);
            faRt.offsetMin = new Vector2(4f, 0f);
            faRt.offsetMax = new Vector2(-4f, 0f);

            var fill = CreatePill(fillArea.transform, "Fill", fillColor, raycast: false);
            StretchFull(fill);

            var handleArea = new GameObject("HandleSlideArea", typeof(RectTransform));
            handleArea.transform.SetParent(go.transform, false);
            var haRt = handleArea.GetComponent<RectTransform>();
            haRt.anchorMin = Vector2.zero;
            haRt.anchorMax = Vector2.one;
            haRt.offsetMin = new Vector2(20f, 0f);
            haRt.offsetMax = new Vector2(-20f, 0f);

            var handle = new GameObject("Handle", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            handle.transform.SetParent(handleArea.transform, false);
            var hRt = handle.GetComponent<RectTransform>();
            hRt.sizeDelta = new Vector2(44f, 44f);
            var hImg = handle.GetComponent<UnityEngine.UI.Image>();
            hImg.sprite = GetCircleSprite();
            hImg.color = SnackPalette.WarmOrange;

            var slider = go.GetComponent<UnityEngine.UI.Slider>();
            slider.fillRect = fill;
            slider.handleRect = hRt;
            slider.targetGraphic = hImg;
            slider.minValue = 0f;
            slider.maxValue = 1f;
            slider.value = 0.75f;
            return slider;
        }

        public static void StretchFull(RectTransform rt, float pad = 0f)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(pad, pad);
            rt.offsetMax = new Vector2(-pad, -pad);
        }
    }
}
