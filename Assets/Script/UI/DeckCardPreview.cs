using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The deck builder's hover preview: a puffy cloud that pops up next to the
/// hovered card tile with the card's name, cost and description (the same
/// Card fields the old tooltip used), and beside it a spinning 3D model of the
/// card itself.
///
///     DeckCardPreview.Show(card, tileRect);   DeckCardPreview.Hide();
///
/// Everything is built in code. The 3D model is a copy of the card prefab
/// placed far below the level and filmed by its own camera into a texture.
/// </summary>
public class DeckCardPreview : MonoBehaviour
{
    static DeckCardPreview instance;

    // Layout (canvas units)
    const float CloudW = 430f, CloudH = 300f;
    const float ModelSize = 300f;
    const float Gap = 18f;

    static readonly Color CloudColor = new Color(0.97f, 0.97f, 1f, 0.97f);
    static readonly Color InkColor = new Color(0.1f, 0.11f, 0.2f, 1f);

    RectTransform group, cloudRT, modelRT, canvasRT;
    Image cloud, puffSmall, puffTiny;
    TMP_Text nameText, costText, descText;
    RawImage modelImage;
    CanvasGroup fade;

    Card current;
    RectTransform currentTile;
    float shown;        // 0..1 pop-in amount
    float popTime;
    bool visible;

    // 3D model rig
    Camera rigCam;
    Light rigLight;
    GameObject rigRoot;
    Transform rigPivot;
    RenderTexture rt;
    readonly Dictionary<GameObject, GameObject> models = new Dictionary<GameObject, GameObject>();
    GameObject activeModel;
    static readonly Vector3 RigPosition = new Vector3(0f, -5000f, 0f);

    // ---------- public API ----------

    public static void Show(Card card, RectTransform tile)
    {
        if (card == null || tile == null) return;
        if (instance == null) instance = Build();
        instance.Open(card, tile);
    }

    /// Hides the preview (only if it's showing this tile, when one is given).
    public static void Hide(RectTransform tile = null)
    {
        if (instance == null) return;
        if (tile != null && instance.currentTile != tile) return;
        instance.visible = false;
        instance.currentTile = null;
    }

    void Open(Card card, RectTransform tile)
    {
        bool sameCard = current == card && visible;
        current = card;
        currentTile = tile;
        visible = true;
        if (!sameCard) { popTime = 0f; if (shown > 0.5f) shown = 0.5f; }

        nameText.text = card.DisplayName;
        costText.text = "Cost: " + card.manaCost + " mana";
        descText.text = card.description;

        ShowModel(card.gameObject);
        gameObject.SetActive(true);
        FitDescription();
        SetRigOn(true);
    }

    void SetRigOn(bool on)
    {
        if (rigCam != null) rigCam.enabled = on;
        if (rigLight != null) rigLight.enabled = on;
        if (activeModel != null && !on) activeModel.SetActive(false);
        if (activeModel != null && on) activeModel.SetActive(true);
    }

    // ---------- every frame: animation and placement ----------

    void Update()
    {
        float dt = Time.unscaledDeltaTime;
        popTime += dt;
        shown = Mathf.MoveTowards(shown, visible ? 1f : 0f, dt * (visible ? 5f : 7f));

        if (!visible && shown <= 0f)
        {
            SetRigOn(false);
            gameObject.SetActive(false);
            return;
        }
        if (visible && (currentTile == null || !currentTile.gameObject.activeInHierarchy)) { visible = false; }

        Place();

        // Pop in with a little overshoot, then float gently.
        float pop = visible ? BackOut(shown) : shown;
        fade.alpha = Mathf.Clamp01(shown * 1.5f);
        float t = Time.unscaledTime;
        cloudRT.localScale = Vector3.one * (0.6f + 0.4f * pop) * (1f + 0.012f * Mathf.Sin(t * 2.1f));
        cloudRT.localRotation = Quaternion.Euler(0, 0, 1.2f * Mathf.Sin(t * 1.3f));
        cloudRT.anchoredPosition = cloudPos + new Vector2(0f, 6f * Mathf.Sin(t * 1.7f));
        modelRT.localScale = Vector3.one * (0.5f + 0.5f * pop);
        modelRT.anchoredPosition = modelPos + new Vector2(0f, 8f * Mathf.Sin(t * 1.7f + 1f));
        // The little puffs appear first, then the cloud, like a thought bubble.
        float puffPop = Mathf.Clamp01(shown * 3f);
        puffSmall.rectTransform.localScale = Vector3.one * puffPop;
        puffTiny.rectTransform.localScale = Vector3.one * puffPop;
        puffSmall.rectTransform.anchoredPosition = puffPos + new Vector2(0, 4f * Mathf.Sin(t * 2.3f + 0.5f));
        puffTiny.rectTransform.anchoredPosition = puffTinyPos + new Vector2(0, 3f * Mathf.Sin(t * 2.6f + 1.2f));

        // Spin the card.
        if (rigPivot != null)
            rigPivot.localRotation = Quaternion.Euler(8f * Mathf.Sin(t * 0.9f), t * 70f, 0f);
    }

    Vector2 cloudPos, modelPos, puffPos, puffTinyPos;
    const float TailGap = 64f;   // room between the tile and the cloud for the little puffs

    // Thought-bubble layout: the cloud comes out of the side of the hovered
    // tile (little puffs lead from the tile to it), and the spinning card sits
    // on the far side of the cloud. Uses whichever side of the tile has room,
    // and is kept on screen.
    void Place()
    {
        if (currentTile == null) return;
        Vector3[] c = new Vector3[4];
        currentTile.GetWorldCorners(c);   // screen space for an overlay canvas
        Vector2 min = canvasRT.InverseTransformPoint(c[0]);
        Vector2 max = canvasRT.InverseTransformPoint(c[2]);
        Vector2 half = canvasRT.rect.size * 0.5f;
        const float edge = 12f;

        // The spinning card's picture has empty space around the card, so its
        // centre sits just past the cloud's edge: the card overlaps the cloud a bit.
        float modelOffset = CloudW + ModelSize * 0.17f;
        float groupW = TailGap + modelOffset + ModelSize * 0.3f;
        float roomRight = (half.x - edge) - max.x;
        float roomLeft = min.x - (-half.x + edge);
        bool right = roomRight >= groupW || roomRight >= roomLeft;
        float dir = right ? 1f : -1f;
        float tileEdge = right ? max.x : min.x;

        // Start right next to the tile; if it doesn't fit, slide it inwards.
        float start = tileEdge + dir * TailGap;
        float cloudX = start + dir * CloudW * 0.5f;
        float modelX = start + dir * modelOffset;
        float farEdge = modelX + dir * ModelSize * 0.3f;   // the card's visible edge
        float overflow = right ? farEdge - (half.x - edge) : (-half.x + edge) - farEdge;
        if (overflow > 0f) { cloudX -= dir * overflow; modelX -= dir * overflow; }

        // A bit above the tile's middle, like a rising thought; kept on screen.
        float tileMidY = (min.y + max.y) * 0.5f;
        float y = tileMidY + 30f;
        float h = Mathf.Max(CloudH, ModelSize) * 0.5f;
        y = Mathf.Clamp(y, -half.y + h + edge, half.y - h - edge);

        cloudPos = new Vector2(cloudX, y);
        modelPos = new Vector2(modelX, y);

        // Puffs run from the tile's edge to the cloud's edge.
        float cloudNear = cloudX - dir * CloudW * 0.42f;
        float baseY = Mathf.Min(tileMidY, y - CloudH * 0.25f);
        puffTinyPos = new Vector2(Mathf.Lerp(tileEdge, cloudNear, 0.25f) + dir * 4f, baseY - 10f);
        puffPos = new Vector2(Mathf.Lerp(tileEdge, cloudNear, 0.7f), Mathf.Lerp(baseY, y - CloudH * 0.3f, 0.5f));
    }

    static float BackOut(float x)
    {
        const float s = 1.9f;
        x -= 1f;
        return x * x * ((s + 1f) * x + s) + 1f;
    }

    // Shrinks long descriptions to fit the cloud.
    void FitDescription()
    {
        descText.fontSize = 28f;
        Vector2 box = descText.rectTransform.rect.size;
        for (int i = 0; i < 10; i++)
        {
            descText.ForceMeshUpdate(true, true);
            if (descText.textBounds.size.y <= box.y || descText.fontSize <= 18f) break;
            descText.fontSize -= 1.5f;
        }
    }

    // ---------- 3D model ----------

    void ShowModel(GameObject prefab)
    {
        if (activeModel != null) activeModel.SetActive(false);
        if (prefab == null || rigPivot == null) return;

        if (!models.TryGetValue(prefab, out GameObject model) || model == null)
        {
            model = MakeModel(prefab);
            models[prefab] = model;
        }
        activeModel = model;
        if (activeModel != null) activeModel.SetActive(true);
    }

    GameObject MakeModel(GameObject prefab)
    {
        int layer = FirstPersonHandCamera.HandLayer;

        // Build it while switched off, so nothing on it wakes up before it's ready.
        rigPivot.localRotation = Quaternion.identity;   // measure it facing the camera
        var holder = new GameObject("Preview " + prefab.name);
        holder.SetActive(false);
        holder.transform.SetParent(rigPivot, false);

        GameObject copy = Instantiate(prefab, holder.transform);
        copy.transform.localPosition = Vector3.zero;
        copy.transform.localRotation = Quaternion.identity;
        foreach (var col in copy.GetComponentsInChildren<Collider>(true)) Destroy(col);
        foreach (var rb in copy.GetComponentsInChildren<Rigidbody>(true)) Destroy(rb);
        FirstPersonHandCamera.SetLayerRecursively(holder, layer);

        holder.SetActive(true);   // CardFaceText prints the name/cost/description now

        // Centre the card on the pivot so it spins in place, and size the camera to it.
        Bounds b = new Bounds();
        bool any = false;
        foreach (var r in copy.GetComponentsInChildren<MeshRenderer>(true))
        {
            if (r.GetComponent<TMP_Text>() != null) continue;
            if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
        }
        if (any)
        {
            copy.transform.position -= b.center - rigPivot.position;
            float size = Mathf.Max(b.size.x, b.size.y);
            float dist = size * 0.62f / Mathf.Tan(rigCam.fieldOfView * 0.5f * Mathf.Deg2Rad);
            rigCam.transform.localPosition = new Vector3(0f, 0f, -dist);
            rigCam.nearClipPlane = Mathf.Max(0.01f, dist * 0.1f);
            rigCam.farClipPlane = dist * 4f;
        }
        holder.SetActive(false);
        return holder;
    }

    // ---------- building everything ----------

    static DeckCardPreview Build()
    {
        var root = new GameObject("[DeckCardPreview]");
        var canvas = root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 3000;
        var scaler = root.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;
        // No GraphicRaycaster: the preview never blocks the mouse.

        var p = root.AddComponent<DeckCardPreview>();
        p.canvasRT = (RectTransform)root.transform;

        var groupGo = new GameObject("Group", typeof(RectTransform), typeof(CanvasGroup));
        p.group = (RectTransform)groupGo.transform;
        p.group.SetParent(root.transform, false);
        p.group.anchorMin = p.group.anchorMax = new Vector2(0.5f, 0.5f);
        p.group.pivot = new Vector2(0.5f, 0.5f);
        p.group.sizeDelta = Vector2.zero;   // children are placed in canvas units around the centre
        p.fade = groupGo.GetComponent<CanvasGroup>();
        p.fade.blocksRaycasts = false;
        p.fade.interactable = false;

        // Model view (behind a soft dark glow so the card reads on any background)
        var modelGo = new GameObject("Model", typeof(RectTransform));
        p.modelRT = (RectTransform)modelGo.transform;
        p.modelRT.SetParent(p.group, false);
        p.modelRT.anchorMin = p.modelRT.anchorMax = new Vector2(0.5f, 0.5f);
        p.modelRT.sizeDelta = new Vector2(ModelSize, ModelSize);
        Image glow = NewImage("Glow", p.modelRT, new Color(0.05f, 0.06f, 0.12f, 0.75f));
        glow.sprite = SoftCircle();
        Stretch(glow.rectTransform);
        var rawGo = new GameObject("View", typeof(RectTransform), typeof(RawImage));
        rawGo.transform.SetParent(p.modelRT, false);
        p.modelImage = rawGo.GetComponent<RawImage>();
        p.modelImage.raycastTarget = false;
        Stretch(p.modelImage.rectTransform);

        // Cloud
        p.cloud = NewImage("Cloud", p.group, CloudColor);
        p.cloud.sprite = CloudSprite();
        p.cloudRT = p.cloud.rectTransform;
        p.cloudRT.anchorMin = p.cloudRT.anchorMax = new Vector2(0.5f, 0.5f);
        p.cloudRT.sizeDelta = new Vector2(CloudW, CloudH);

        p.puffSmall = NewImage("Puff", p.group, CloudColor);
        p.puffSmall.sprite = SoftCircle(true);
        p.puffSmall.rectTransform.anchorMin = p.puffSmall.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
        p.puffSmall.rectTransform.sizeDelta = new Vector2(46, 40);
        p.puffTiny = NewImage("PuffTiny", p.group, CloudColor);
        p.puffTiny.sprite = SoftCircle(true);
        p.puffTiny.rectTransform.anchorMin = p.puffTiny.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
        p.puffTiny.rectTransform.sizeDelta = new Vector2(26, 23);

        p.nameText = NewText("Name", p.cloudRT, 36, InkColor, FontStyles.Bold);
        Place(p.nameText.rectTransform, new Vector2(0, 84), new Vector2(330, 44));
        p.costText = NewText("Cost", p.cloudRT, 26, new Color(0.15f, 0.4f, 0.9f), FontStyles.Bold);
        Place(p.costText.rectTransform, new Vector2(0, 47), new Vector2(330, 32));
        p.descText = NewText("Description", p.cloudRT, 28, InkColor, FontStyles.Normal);
        p.descText.textWrappingMode = TextWrappingModes.Normal;
        Place(p.descText.rectTransform, new Vector2(0, -36), new Vector2(320, 128));

        p.modelRT.SetAsLastSibling();   // the card draws over the edge of the cloud
        p.BuildRig();
        root.SetActive(false);
        return p;
    }

    void BuildRig()
    {
        var rig = new GameObject("[DeckCardPreview Rig]");
        rig.transform.position = RigPosition;   // its own root object, removed in OnDestroy
        rigRoot = rig;

        var pivot = new GameObject("Pivot");
        rigPivot = pivot.transform;
        rigPivot.SetParent(rig.transform, false);

        var camGo = new GameObject("Preview Camera");
        camGo.transform.SetParent(rig.transform, false);
        rigCam = camGo.AddComponent<Camera>();
        rigCam.clearFlags = CameraClearFlags.SolidColor;
        rigCam.backgroundColor = new Color(0f, 0f, 0f, 0f);
        rigCam.cullingMask = 1 << FirstPersonHandCamera.HandLayer;
        rigCam.fieldOfView = 26f;
        rigCam.transform.localPosition = new Vector3(0f, 0f, -1f);
        rigCam.transform.localRotation = Quaternion.identity;   // looks at the card's front
        var data = rigCam.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
        if (data == null) data = camGo.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
        data.renderPostProcessing = false;
        data.renderShadows = false;

        rt = new RenderTexture(512, 512, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4, name = "DeckCardPreviewRT" };
        rigCam.targetTexture = rt;
        rigCam.enabled = false;
        modelImage.texture = rt;

        // A soft light so the card's edges aren't pitch black.
        var lightGo = new GameObject("Light");
        lightGo.transform.SetParent(rig.transform, false);
        lightGo.transform.localRotation = Quaternion.Euler(20f, -30f, 0f);
        rigLight = lightGo.AddComponent<Light>();
        rigLight.type = LightType.Directional;
        rigLight.intensity = 0.8f;
        rigLight.cullingMask = rigCam.cullingMask;
        rigLight.enabled = false;   // only on while the preview shows (it shares the hand cards' layer)
    }

    void OnDestroy()
    {
        if (rt != null) { rt.Release(); Destroy(rt); }
        if (rigRoot != null) Destroy(rigRoot);
        if (instance == this) instance = null;
    }

    // ---------- shapes made in code ----------

    static Sprite cloudSprite, circleSprite, puffSprite;

    // A puffy cloud: a rounded base with bumps along the top and sides.
    static Sprite CloudSprite()
    {
        if (cloudSprite != null) return cloudSprite;
        const int W = 470, H = 330;
        // (x, y, radius) in pixels, y from the bottom
        var blobs = new[]
        {
            new Vector3(120, 120, 95), new Vector3(235, 110, 105), new Vector3(350, 120, 95),
            new Vector3(85, 175, 70),  new Vector3(390, 175, 72),
            new Vector3(150, 225, 85), new Vector3(255, 240, 88), new Vector3(345, 215, 75),
            new Vector3(60, 115, 52),  new Vector3(415, 118, 50),
        };
        var tex = new Texture2D(W, H, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[W * H];
        for (int y = 0; y < H; y++)
        for (int x = 0; x < W; x++)
        {
            // Signed distance to the union of circles (negative inside)
            float d = float.MaxValue;
            foreach (var b in blobs)
                d = Mathf.Min(d, Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(b.x, b.y)) - b.z);
            // Flatten the bottom a little
            d = Mathf.Max(d, 28f - y);
            float a = Mathf.Clamp01(0.5f - d / 1.5f);
            // Soft grey shading towards the bottom edge, for depth
            float shade = 1f - 0.12f * Mathf.Clamp01((70f - y) / 70f);
            byte c = (byte)(Mathf.Clamp01(shade) * 255f);
            px[y * W + x] = new Color32(c, c, c, (byte)(a * 255f));
        }
        tex.SetPixels32(px);
        tex.Apply();
        cloudSprite = Sprite.Create(tex, new Rect(0, 0, W, H), new Vector2(0.5f, 0.5f), 100f);
        cloudSprite.name = "CloudSprite";
        return cloudSprite;
    }

    // A circle; hard-edged for the little puffs, soft for the glow behind the model.
    static Sprite SoftCircle(bool hard = false)
    {
        if (hard && puffSprite != null) return puffSprite;
        if (!hard && circleSprite != null) return circleSprite;
        const int S = 128;
        var tex = new Texture2D(S, S, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[S * S];
        for (int y = 0; y < S; y++)
        for (int x = 0; x < S; x++)
        {
            float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(S / 2f, S / 2f)) / (S / 2f);
            float a = hard ? Mathf.Clamp01((1f - d) * S * 0.5f) : Mathf.Clamp01(1f - d) * Mathf.Clamp01(1f - d) * 1.6f;
            px[y * S + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(a) * 255f));
        }
        tex.SetPixels32(px);
        tex.Apply();
        var s = Sprite.Create(tex, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), 100f);
        if (hard) puffSprite = s; else circleSprite = s;
        return s;
    }

    // ---------- small helpers ----------

    static Image NewImage(string name, Transform parent, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var img = go.GetComponent<Image>();
        img.color = color;
        img.raycastTarget = false;
        return img;
    }

    static TMP_Text NewText(string name, Transform parent, float size, Color color, FontStyles style)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var t = go.AddComponent<TextMeshProUGUI>();
        if (TMP_Settings.defaultFontAsset != null) t.font = TMP_Settings.defaultFontAsset;
        t.fontSize = size;
        t.color = color;
        t.fontStyle = style;
        t.alignment = TextAlignmentOptions.Center;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.raycastTarget = false;
        t.richText = true;
        return t;
    }

    static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
    }

    static void Place(RectTransform rt, Vector2 pos, Vector2 size)
    {
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
    }
}
