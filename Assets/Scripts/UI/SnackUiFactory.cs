using TMPro;
using UnityEngine;
using UnityEngine.UI;
using SnackAndLadder.Board;
using SnackAndLadder.Core;

namespace SnackAndLadder.UI
{
    /// <summary>
    /// Reusable Snack &amp; Ladder 2.5D cartoon uGUI styling helpers ensuring palette consistency,
    /// rounded 9-slice buttons, bold high-contrast TMP labels, and zero default-Unity gray UI.
    /// </summary>
    public static class SnackUiFactory
    {
        private static Sprite _uiRoundedSprite;
        private static Sprite _uiCircleSprite;

        public static Sprite GetRoundedPanelSprite()
        {
            if (_uiRoundedSprite != null) return _uiRoundedSprite;
            const int size = 128;
            const int r = 28;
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
                    float alpha = Mathf.Clamp01((r - dist) * 1.4f);
                    float ny = (float)y / size;
                    float bevel = Mathf.Lerp(0.92f, 1.04f, ny);
                    tex.SetPixel(x, y, new Color(bevel, bevel, bevel, alpha));
                }
            }
            tex.Apply();
            _uiRoundedSprite = Sprite.Create(
                tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect,
                new Vector4(r + 2, r + 2, r + 2, r + 2));
            return _uiRoundedSprite;
        }

        public static Sprite GetCircleSprite()
        {
            if (_uiCircleSprite != null) return _uiCircleSprite;
            _uiCircleSprite = RuntimeSpriteFactory.CreateSoftCircleSprite(128, 0.06f);
            return _uiCircleSprite;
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
            FontStyles style = FontStyles.Bold)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var tmp = go.GetComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = fontSize;
            tmp.color = color;
            tmp.alignment = align;
            tmp.fontStyle = style;
            tmp.raycastTarget = false;
            tmp.textWrappingMode = TextWrappingModes.Normal;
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
            colors.disabledColor = new Color(0.75f, 0.72f, 0.68f, 0.7f);
            btn.colors = colors;
            return btn;
        }

        public static TMP_InputField CreateInputField(Transform parent, string name, string placeholderText, float fontSize = 30f, int charLimit = 18)
        {
            RectTransform root = CreatePanel(parent, name, SnackPalette.CreamLight, raycast: true);
            var outline = root.gameObject.AddComponent<UnityEngine.UI.Outline>();
            outline.effectColor = SnackPalette.WoodFrame;
            outline.effectDistance = new Vector2(3f, -3f);

            var viewport = new GameObject("TextArea", typeof(RectTransform), typeof(RectMask2D));
            viewport.transform.SetParent(root, false);
            var vpRt = viewport.GetComponent<RectTransform>();
            vpRt.anchorMin = Vector2.zero;
            vpRt.anchorMax = Vector2.one;
            vpRt.offsetMin = new Vector2(22f, 10f);
            vpRt.offsetMax = new Vector2(-22f, -10f);

            var ph = CreateText(viewport.transform, "Placeholder", placeholderText, fontSize, SnackPalette.InkBrownMuted, TextAlignmentOptions.MidlineLeft, FontStyles.Italic);
            StretchFull(ph.rectTransform);

            var txt = CreateText(viewport.transform, "Text", string.Empty, fontSize, SnackPalette.InkBrown, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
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

            var bg = CreatePanel(go.transform, "Background", SnackPalette.CreamWarm, raycast: false);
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

            var fill = CreatePanel(fillArea.transform, "Fill", fillColor, raycast: false);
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
