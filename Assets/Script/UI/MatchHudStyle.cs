using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// Shared look for the match HUD built in code (countdown and score):
/// the Cinzel "magic" font, the gold/dark colours used by the other menus,
/// an overlay canvas helper and a few procedural textures.
/// </summary>
public static class MatchHudStyle
{
    public static readonly Color Gold = new Color(1f, 0.78f, 0.25f);
    public static readonly Color Panel = new Color(0.07f, 0.08f, 0.11f, 0.92f);
    public static readonly Color TeamA = new Color(0.4f, 0.7f, 1f);
    public static readonly Color TeamB = new Color(1f, 0.42f, 0.38f);

    static TMP_FontAsset font;
    static bool fontLoaded;
    static Sprite ring, glow, vignette;

    public static TMP_FontAsset Font()
    {
        if (fontLoaded) return font;
        fontLoaded = true;
        Font f = Resources.Load<Font>("CardFonts/Cinzel-ExtraBold");
        if (f == null) { Debug.LogWarning("[Match HUD] Cinzel font not found in Resources/CardFonts, using the default font."); return null; }
        font = TMP_FontAsset.CreateFontAsset(f);
        if (font != null) font.name = "Cinzel ExtraBold (Match HUD)";
        return font;
    }

    public static Canvas NewCanvas(string name, int order)
    {
        var go = new GameObject(name);
        var canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = order;
        var scaler = go.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;
        return canvas;
    }

    public static RectTransform Rect(string name, Transform parent, Vector2 anchor, Vector2 pos, Vector2 size)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = 5;
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        rt.anchorMin = rt.anchorMax = anchor;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        return rt;
    }

    public static Image Img(string name, Transform parent, Vector2 anchor, Vector2 pos, Vector2 size, Color color, Sprite sprite = null)
    {
        var img = Rect(name, parent, anchor, pos, size).gameObject.AddComponent<Image>();
        img.sprite = sprite;
        img.color = color;
        img.raycastTarget = false;
        return img;
    }

    public static TextMeshProUGUI Text(string name, Transform parent, Vector2 anchor, Vector2 pos, Vector2 size, float fontSize, Color color)
    {
        var t = Rect(name, parent, anchor, pos, size).gameObject.AddComponent<TextMeshProUGUI>();
        if (Font() != null) t.font = Font();
        t.fontSize = fontSize;
        t.color = color;
        t.alignment = TextAlignmentOptions.Center;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.overflowMode = TextOverflowModes.Overflow;
        t.raycastTarget = false;
        return t;
    }

    /// <summary>Gives a text its own material with a dark outline and a soft coloured glow behind it.</summary>
    public static void Glow(TMP_Text t, Color glowColor, float outline = 0.18f)
    {
        Material m = t.fontMaterial; // per-text copy
        m.EnableKeyword(ShaderUtilities.Keyword_Outline);
        m.SetFloat(ShaderUtilities.ID_OutlineWidth, outline);
        m.SetColor(ShaderUtilities.ID_OutlineColor, new Color(0f, 0f, 0f, 0.9f));
        m.EnableKeyword(ShaderUtilities.Keyword_Underlay);
        m.SetColor(ShaderUtilities.ID_UnderlayColor, glowColor);
        m.SetFloat(ShaderUtilities.ID_UnderlaySoftness, 0.9f);
        m.SetFloat(ShaderUtilities.ID_UnderlayDilate, 0.9f);
        m.SetFloat(ShaderUtilities.ID_UnderlayOffsetX, 0f);
        m.SetFloat(ShaderUtilities.ID_UnderlayOffsetY, 0f);
        t.UpdateMeshPadding();
    }

    public static void SetGlowColor(TMP_Text t, Color glowColor)
    {
        if (t.fontMaterial.HasProperty(ShaderUtilities.ID_UnderlayColor))
            t.fontMaterial.SetColor(ShaderUtilities.ID_UnderlayColor, glowColor);
    }

    public static Sprite Ring()
    {
        if (ring == null) ring = Radial(256, d => Mathf.Clamp01(1f - Mathf.Abs(d - 0.86f) / 0.07f));
        return ring;
    }

    public static Sprite SoftGlow()
    {
        if (glow == null) glow = Radial(128, d => Mathf.Pow(Mathf.Clamp01(1f - d), 2f));
        return glow;
    }

    public static Sprite Vignette()
    {
        if (vignette == null) vignette = Radial(256, d => Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((d - 0.35f) / 0.75f)));
        return vignette;
    }

    // d = distance from centre, 0 at the centre and 1 at the edge midpoints.
    static Sprite Radial(int size, System.Func<float, float> alpha)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        var px = new Color32[size * size];
        float h = (size - 1) * 0.5f;
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = Mathf.Sqrt((x - h) * (x - h) + (y - h) * (y - h)) / h;
                px[y * size + x] = new Color(1f, 1f, 1f, alpha(d));
            }
        tex.SetPixels32(px);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
    }

    public static float BackOut(float t, float s = 2.2f)
    {
        t = Mathf.Clamp01(t) - 1f;
        return t * t * ((s + 1f) * t + s) + 1f;
    }
}
