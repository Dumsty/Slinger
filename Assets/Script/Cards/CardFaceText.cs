using TMPro;
using UnityEngine;

/// <summary>
/// Prints the card's real name, mana cost and description onto its face, so the
/// card always matches the deck builder (DisplayName, manaCost and description on
/// the Card component). The art behind it ("<name> Face.png") has the old printed
/// name, cost and description cleared out.
///
/// Fonts (both free, SIL Open Font License, in Assets/Resources/CardFonts):
///   Cinzel ExtraBold for the name and cost, Alegreya Medium for the description.
///
/// Added to every card prefab by Tools > Slingers > Show Real Name Cost And Description On Cards.
/// </summary>
[DisallowMultipleComponent]
public class CardFaceText : MonoBehaviour
{
    // Areas on the card art, in pixels of the 768 x 1080 art image (measured from the top-left).
    const float ArtW = 768f, ArtH = 1080f;
    static readonly Rect NameArea = Rect.MinMaxRect(204f, 64f, 702f, 162f);
    static readonly Rect CostArea = Rect.MinMaxRect(40f, 52f, 160f, 208f);
    static readonly Rect DescArea = Rect.MinMaxRect(100f, 728f, 668f, 942f);

    // Text size as the font's em height in art pixels. Name and description
    // shrink to fit if they're long; the cost is always this size.
    const float NameEmPx = 110f;
    const float CostEmPx = 150f;
    const float DescEmPx = 50f;

    public Color nameColor = Color.white;
    public Color costColor = Color.white;
    public Color descriptionColor = new Color(0.96f, 0.94f, 0.9f, 1f);

    static TMP_FontAsset titleFont, bodyFont;
    static bool fontsLoaded;

    Card card;
    TextMeshPro nameText, costText, descText;
    string shownName, shownDesc;
    int shownCost = int.MinValue;

    void Awake()
    {
        card = GetComponent<Card>();
        Transform art = transform.Find("Card Art");
        if (card == null || art == null) { enabled = false; return; }
        LoadFonts();

        nameText = MakeText(art, "Face Name", NameArea, NameEmPx, titleFont, true);
        nameText.textWrappingMode = TextWrappingModes.NoWrap;
        nameText.color = nameColor;
        nameText.outlineWidth = 0.12f;
        nameText.outlineColor = new Color32(0, 0, 0, 255);

        costText = MakeText(art, "Face Cost", CostArea, CostEmPx, titleFont, false);
        costText.textWrappingMode = TextWrappingModes.NoWrap;
        costText.color = costColor;
        costText.outlineWidth = 0.25f;
        costText.outlineColor = new Color32(0, 0, 0, 255);

        descText = MakeText(art, "Face Description", DescArea, DescEmPx, bodyFont, true);
        descText.color = descriptionColor;

        Refresh();
        AddBack(art);
    }

    // ---------- Card back ----------
    // Every card gets the same back (Assets/Resources/CardBack.png), on a copy
    // of the face's card-shaped mesh turned round to face backwards.

    static Material backMaterial;
    static bool backLoaded;

    void AddBack(Transform art)
    {
        if (transform.Find("Card Back") != null) return;
        var artFilter = art.GetComponent<MeshFilter>();
        var bodyFilter = GetComponent<MeshFilter>();
        if (artFilter == null || artFilter.sharedMesh == null || bodyFilter == null || bodyFilter.sharedMesh == null) return;

        if (!backLoaded)
        {
            backLoaded = true;
            Texture2D tex = Resources.Load<Texture2D>("CardBack");
            if (tex != null)
            {
                var artRenderer = art.GetComponent<MeshRenderer>();
                Shader shader = artRenderer != null && artRenderer.sharedMaterial != null
                    ? artRenderer.sharedMaterial.shader
                    : Shader.Find("Universal Render Pipeline/Unlit");
                backMaterial = new Material(shader) { name = "Card Back (runtime)" };
                if (backMaterial.HasProperty("_BaseMap")) backMaterial.SetTexture("_BaseMap", tex);
                if (backMaterial.HasProperty("_MainTex")) backMaterial.SetTexture("_MainTex", tex);
                if (backMaterial.HasProperty("_BaseColor")) backMaterial.SetColor("_BaseColor", Color.white);
            }
            else Debug.LogWarning("[Card Faces] Assets/Resources/CardBack.png not found - cards will have plain backs.");
        }
        if (backMaterial == null) return;

        // The face sits just in front of the body's front; put the back just
        // behind the body's back by the same small gap.
        Bounds body = bodyFilter.sharedMesh.bounds;
        float gap = Mathf.Max(Mathf.Abs(art.localPosition.z - body.min.z), body.size.z * 0.05f);

        var go = new GameObject("Card Back");
        go.layer = gameObject.layer;
        go.transform.SetParent(transform, false);
        go.transform.localPosition = new Vector3(art.localPosition.x, art.localPosition.y, body.max.z + gap);
        go.transform.localRotation = art.localRotation * Quaternion.Euler(0f, 180f, 0f);
        go.transform.localScale = art.localScale;
        go.AddComponent<MeshFilter>().sharedMesh = artFilter.sharedMesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = backMaterial;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
    }

    void LateUpdate()
    {
        // Picks up changes made in the Inspector while playing.
        if (card.manaCost != shownCost || card.description != shownDesc || card.DisplayName != shownName) Refresh();
    }

    void Refresh()
    {
        shownName = card.DisplayName;
        shownCost = card.manaCost;
        shownDesc = card.description;
        nameText.text = shownName;
        costText.text = shownCost.ToString();
        descText.text = shownDesc ?? "";
        Fit(nameText, NameEmPx);
        Fit(descText, DescEmPx);
    }

    // Shrinks text until it fits its area. (TextMeshPro's own auto-size steps
    // are too coarse for text this small, so it would shrink far too much.)
    void Fit(TextMeshPro t, float emPx)
    {
        Transform art = transform.Find("Card Art");
        float max = emPx / ArtH * art.localScale.y * 10f;
        Vector2 box = t.rectTransform.sizeDelta;
        float size = max;
        for (int i = 0; i < 12; i++) // never below about half size
        {
            t.fontSize = size;
            bool oneLine = t.textWrappingMode == TextWrappingModes.NoWrap;
            // Lay the text out for real and measure what it actually takes up.
            t.ForceMeshUpdate(true, true);
            Vector3 used = t.textBounds.size;
            if (string.IsNullOrEmpty(t.text) || used.x <= 0f) break;
            // One-line text (the name) only has to fit across; wrapped text
            // (the description) only has to fit top to bottom.
            if (oneLine ? used.x <= box.x * 1.001f : used.y <= box.y * 1.001f) break;
            size *= 0.94f;
        }
    }

    static void LoadFonts()
    {
        if (fontsLoaded) return;
        fontsLoaded = true;
        titleFont = MakeFont("CardFonts/Cinzel-ExtraBold");
        bodyFont = MakeFont("CardFonts/Alegreya-Medium");
    }

    static TMP_FontAsset MakeFont(string resourcePath)
    {
        Font f = Resources.Load<Font>(resourcePath);
        if (f == null) { Debug.LogWarning($"[Card Faces] Font '{resourcePath}' not found in a Resources folder, using the default font."); return null; }
        TMP_FontAsset fa = TMP_FontAsset.CreateFontAsset(f);
        if (fa != null) fa.name = f.name + " (Card)";
        return fa;
    }

    TextMeshPro MakeText(Transform art, string childName, Rect areaPx, float emPx, TMP_FontAsset font, bool shrinkToFit)
    {
        Transform old = transform.Find(childName);
        if (old != null) Destroy(old.gameObject);

        var go = new GameObject(childName);
        go.layer = gameObject.layer;
        go.transform.SetParent(transform, false);

        // The art quad spans -0.5..0.5 in its own space, stretched by its scale.
        Vector3 s = art.localScale;
        float cx = (areaPx.center.x / ArtW - 0.5f) * s.x;
        float cy = (0.5f - areaPx.center.y / ArtH) * s.y;
        float lift = Mathf.Max(s.x, s.y) * 0.004f; // sit just in front of the art
        go.transform.localRotation = art.localRotation;
        go.transform.localPosition = art.localPosition + art.localRotation * new Vector3(cx, cy, -lift);

        var tmp = go.AddComponent<TextMeshPro>();
        if (font != null) tmp.font = font;
        else if (tmp.font == null && TMP_Settings.defaultFontAsset != null) tmp.font = TMP_Settings.defaultFontAsset;
        tmp.rectTransform.sizeDelta = new Vector2(areaPx.width / ArtW * s.x, areaPx.height / ArtH * s.y);
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.textWrappingMode = TextWrappingModes.Normal;
        tmp.richText = true;
        tmp.overflowMode = TextOverflowModes.Overflow;
        tmp.margin = Vector4.zero;

        // TextMeshPro 3D text: font size 10 = one unit per em.
        float size = emPx / ArtH * s.y * 10f;
        tmp.fontSize = size;
        tmp.enableAutoSizing = false; // sized by Fit() instead

        var mr = go.GetComponent<MeshRenderer>();
        if (mr != null)
        {
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }
        return tmp;
    }
}
