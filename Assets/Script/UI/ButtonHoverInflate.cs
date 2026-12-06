using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Smoothly "inflates" a UI control when the mouse hovers over it, then
/// shrinks it back when the mouse leaves. Buttons and dropdowns grow as a
/// whole; sliders grow only their handle and toggles only their checkbox.
/// Uses unscaled time so it still animates while the game is paused.
///
/// Menu buttons (main menu, pause menu and other full-size buttons, not the
/// small +/- buttons, sliders, toggles or dropdowns) also show a small white
/// card spinning to their left while hovered.
///
/// You don't need to add this by hand: a small helper (AutoAttacher, below)
/// puts it on every UI control in every scene, including menus that are
/// spawned or opened later (pause menu, settings, deck builder rows).
/// You can still add it to a control yourself to tweak the values.
/// </summary>
[DisallowMultipleComponent]
public class ButtonHoverInflate : MonoBehaviour,
    IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
{
    [Tooltip("How big the control gets on hover (1.08 = 8% bigger).")]
    public float hoverScale = 1.08f;

    [Tooltip("How big a slider's handle (the dot) gets. It's small, so it needs a bigger pop to be noticeable.")]
    public float sliderHandleScale = 1.4f;

    [Tooltip("How big a toggle's checkbox gets.")]
    public float checkboxScale = 1.2f;

    [Tooltip("How fast it grows and shrinks. Higher is snappier.")]
    public float speed = 14f;

    [Header("Spinning card (menu buttons only)")]
    [Tooltip("Show a small spinning white card to the left of menu buttons while hovered.")]
    public bool showSpinningCard = true;
    [Tooltip("Turns per second.")]
    public float cardSpinSpeed = 0.6f;
    [Tooltip("Card height compared to the button's height.")]
    public float cardHeightRatio = 0.8f;

    // Buttons narrower than this (in screen-canvas units) are treated as small
    // utility buttons (+/-, arrows) and don't get the card.
    const float MinMenuButtonWidth = 140f;

    RectTransform card;
    float cardShow;   // 0 = hidden, 1 = fully shown
    float cardAngle;
    static Sprite cardSprite;

    // What actually grows:
    //  - sliders: only the handle (the dot you drag)
    //  - toggles: only the checkbox
    //  - everything else: the whole control, but its side label and value
    //    text stay put so nothing slides out from under the cursor.
    Transform target;
    Vector3 baseScale;
    float growBy;
    bool hovering, pressed;
    Selectable selectable;

    // Children that should stay still while the control grows.
    static readonly string[] PinnedChildNames = { "RowLabel", "ValueText" };
    Transform[] pinned;
    Vector3[] pinnedPos, pinnedScale;

    void Awake()
    {
        selectable = GetComponent<Selectable>();
        target = transform;

        if (selectable is Slider slider && slider.handleRect != null)
            target = slider.handleRect;
        else if (selectable is Toggle toggle && toggle.targetGraphic != null
                 && toggle.targetGraphic.transform != transform)
            target = toggle.targetGraphic.transform;

        baseScale = target.localScale;
        growBy = selectable is Slider && target != transform ? sliderHandleScale
               : selectable is Toggle && target != transform ? checkboxScale
               : hoverScale;

        if (target == transform)
        {
            var list = new System.Collections.Generic.List<Transform>();
            foreach (string n in PinnedChildNames)
            {
                Transform c = transform.Find(n);
                if (c != null) list.Add(c);
            }
            pinned = list.ToArray();
            pinnedPos = new Vector3[pinned.Length];
            pinnedScale = new Vector3[pinned.Length];
            for (int i = 0; i < pinned.Length; i++)
            {
                pinnedPos[i] = pinned[i].localPosition;
                pinnedScale[i] = pinned[i].localScale;
            }
        }
    }

    void OnDisable()
    {
        // Reset when a menu is hidden so the control isn't stuck big
        // the next time the menu opens.
        hovering = pressed = false;
        if (target != null) target.localScale = baseScale;
        ApplyPinned(1f);
        cardShow = 0f;
        if (card != null) card.gameObject.SetActive(false);
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        hovering = selectable == null || selectable.IsInteractable();
    }

    public void OnPointerExit(PointerEventData eventData) { hovering = false; }

    // Stay big while dragging a slider, even if the cursor drifts off it.
    public void OnPointerDown(PointerEventData eventData)
    {
        pressed = selectable == null || selectable.IsInteractable();
    }
    public void OnPointerUp(PointerEventData eventData) { pressed = false; }

    void Update()
    {
        bool big = hovering || pressed;
        Vector3 goal = big ? baseScale * growBy : baseScale;
        float t = 1f - Mathf.Exp(-speed * Time.unscaledDeltaTime);
        target.localScale = Vector3.Lerp(target.localScale, goal, t);

        if (target == transform && baseScale.x != 0f)
            ApplyPinned(target.localScale.x / baseScale.x);

        UpdateCard(hovering, t);
    }

    // ---------- Spinning card ----------

    bool IsMenuButton()
    {
        if (!showSpinningCard || !(selectable is Button)) return false;
        var rt = transform as RectTransform;
        Canvas canvas = GetComponentInParent<Canvas>();
        if (rt == null || canvas == null) return false;
        Canvas root = canvas.rootCanvas;
        if (root.renderMode == RenderMode.WorldSpace) return false;
        float canvasScale = root.transform.lossyScale.x;
        if (canvasScale <= 0f) return false;
        float width = rt.rect.width * rt.lossyScale.x / canvasScale;
        return width >= MinMenuButtonWidth;
    }

    void UpdateCard(bool show, float t)
    {
        if (card == null)
        {
            if (!show || !IsMenuButton()) return;
            card = BuildCard();
        }

        cardShow = Mathf.Lerp(cardShow, show ? 1f : 0f, t);
        if (!show && cardShow < 0.02f)
        {
            cardShow = 0f;
            if (card.gameObject.activeSelf) card.gameObject.SetActive(false);
            return;
        }
        if (!card.gameObject.activeSelf) { card.gameObject.SetActive(true); cardAngle = 0f; }

        PlaceCard();
        cardAngle = (cardAngle + cardSpinSpeed * 360f * Time.unscaledDeltaTime) % 360f;
        card.localRotation = Quaternion.Euler(0f, cardAngle, 0f);
        card.localScale = Vector3.one * cardShow;
    }

    // Keeps the card just left of the button's word (or the button's edge if
    // it has no text), sized to the word's height.
    void PlaceCard()
    {
        var rt = (RectTransform)transform;
        Rect r = rt.rect;
        float left = r.xMin, midY = r.center.y, h = r.height * cardHeightRatio;

        if (label == null) label = GetComponentInChildren<TMPro.TMP_Text>();
        if (label != null && label.gameObject.activeInHierarchy && !string.IsNullOrEmpty(label.text))
        {
            Bounds b = label.textBounds;   // the drawn letters, in the label's space
            if (b.size.x > 0f)
            {
                Vector3 min = rt.InverseTransformPoint(label.transform.TransformPoint(b.min));
                Vector3 max = rt.InverseTransformPoint(label.transform.TransformPoint(b.max));
                left = Mathf.Min(min.x, max.x);
                midY = (min.y + max.y) * 0.5f;
                h = Mathf.Abs(max.y - min.y) * 1.0f;   // same height as the letters
            }
        }

        h = Mathf.Max(8f, h);
        float w = h * 0.7f;
        card.sizeDelta = new Vector2(w, h);
        card.localPosition = new Vector3(left - w * 0.5f - h * 0.25f, midY, 0f);
    }

    TMPro.TMP_Text label;

    RectTransform BuildCard()
    {
        var go = new GameObject("HoverCard", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
        go.layer = gameObject.layer;
        var rt = (RectTransform)go.transform;
        rt.SetParent(transform, false);
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        go.GetComponent<LayoutElement>().ignoreLayout = true;

        var img = go.GetComponent<Image>();
        img.sprite = GetCardSprite();
        img.color = Color.white;
        img.raycastTarget = false;   // never steals the hover from the button
        img.preserveAspect = false;

        go.SetActive(false);
        return rt;
    }

    // A small white playing card: rounded corners, a soft grey border and a
    // diamond in the middle. Made in code so there's no image file to manage.
    static Sprite GetCardSprite()
    {
        if (cardSprite != null) return cardSprite;
        const int W = 70, H = 100, R = 9, B = 4;
        var tex = new Texture2D(W, H, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        var px = new Color32[W * H];
        for (int y = 0; y < H; y++)
        for (int x = 0; x < W; x++)
        {
            float outer = RoundedRectDist(x + 0.5f, y + 0.5f, 0f, 0f, W, H, R);
            float a = Mathf.Clamp01(0.5f - outer);
            float inner = RoundedRectDist(x + 0.5f, y + 0.5f, B, B, W - B, H - B, R - B * 0.5f);
            float border = Mathf.Clamp01(inner + 0.5f);
            // Diamond in the centre
            float dx = Mathf.Abs(x + 0.5f - W * 0.5f) / (W * 0.22f);
            float dy = Mathf.Abs(y + 0.5f - H * 0.5f) / (H * 0.2f);
            float diamond = Mathf.Clamp01((1f - (dx + dy)) * 6f);
            float shade = Mathf.Lerp(1f, 0.72f, border);
            shade = Mathf.Lerp(shade, 0.78f, diamond);
            byte c = (byte)(shade * 255f);
            px[y * W + x] = new Color32(c, c, c, (byte)(a * 255f));
        }
        tex.SetPixels32(px);
        tex.Apply();
        cardSprite = Sprite.Create(tex, new Rect(0, 0, W, H), new Vector2(0.5f, 0.5f), 100f);
        cardSprite.name = "HoverCardSprite";
        return cardSprite;
    }

    // Signed distance (pixels) from a point to a rounded rectangle; negative inside.
    static float RoundedRectDist(float x, float y, float x0, float y0, float x1, float y1, float r)
    {
        float cx = (x0 + x1) * 0.5f, cy = (y0 + y1) * 0.5f;
        float hx = (x1 - x0) * 0.5f - r, hy = (y1 - y0) * 0.5f - r;
        float qx = Mathf.Abs(x - cx) - hx, qy = Mathf.Abs(y - cy) - hy;
        float ox = Mathf.Max(qx, 0f), oy = Mathf.Max(qy, 0f);
        return Mathf.Sqrt(ox * ox + oy * oy) + Mathf.Min(Mathf.Max(qx, qy), 0f) - r;
    }

    // Undo the parent's growth on pinned children so they stay in place.
    void ApplyPinned(float factor)
    {
        if (pinned == null || factor == 0f) return;
        for (int i = 0; i < pinned.Length; i++)
        {
            if (pinned[i] == null) continue;
            pinned[i].localPosition = pinnedPos[i] / factor;
            pinned[i].localScale = pinnedScale[i] / factor;
        }
    }

    // Runs once when the game starts (in the editor or a build) and creates
    // the helper that adds this effect to every menu control.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void CreateAutoAttacher()
    {
        if (FindAnyObjectByType<AutoAttacher>() != null) return;
        var go = new GameObject("[ButtonHoverInflate]");
        go.hideFlags = HideFlags.HideInHierarchy;
        DontDestroyOnLoad(go);
        go.AddComponent<AutoAttacher>();
    }

    // Controls that should NOT inflate: scrollbars, the parts inside a
    // dropdown (its option list), and anything inside another control.
    static bool ShouldInflate(Selectable s)
    {
        if (s is Scrollbar) return false;

        for (Transform p = s.transform.parent; p != null; p = p.parent)
        {
            if (p.name == "Dropdown List") return false;      // open dropdown's option list
            if (p.GetComponent<Selectable>() != null) return false; // e.g. dropdown template items
        }
        return true;
    }

    /// <summary>
    /// Lives for the whole game and, a few times a second, adds
    /// ButtonHoverInflate to any visible UI control that doesn't have it yet.
    /// This catches menus that open or spawn at any point (pause menu on the
    /// player, settings, deck builder rows created at runtime).
    /// </summary>
    class AutoAttacher : MonoBehaviour
    {
        const float ScanInterval = 0.25f;
        float nextScan;
        Selectable[] buffer = new Selectable[64];

        void Update()
        {
            if (Time.unscaledTime < nextScan) return;
            nextScan = Time.unscaledTime + ScanInterval;

            int count = Selectable.allSelectableCount;   // active, enabled controls only
            if (buffer.Length < count) buffer = new Selectable[count * 2];
            count = Selectable.AllSelectablesNoAlloc(buffer);

            for (int i = 0; i < count; i++)
            {
                Selectable s = buffer[i];
                if (s == null || s.GetComponent<ButtonHoverInflate>() != null) continue;
                if (ShouldInflate(s)) s.gameObject.AddComponent<ButtonHoverInflate>();
            }
        }
    }
}
