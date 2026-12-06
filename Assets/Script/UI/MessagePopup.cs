using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// A small "OK" popup for telling the player something went wrong, e.g.
///     MessagePopup.Show("Couldn't Join", "No game was found with that code.");
///
/// It builds itself in code (no prefab or scene setup needed), sits on top of
/// every other menu, and survives scene changes so it can still be read after
/// being sent back to the main menu.
/// </summary>
public class MessagePopup : MonoBehaviour
{
    static MessagePopup instance;

    TMP_Text titleText, bodyText;
    Action onClose;

    static readonly Color Dim = new Color(0f, 0f, 0f, 0.55f);
    static readonly Color PanelColor = new Color(0.08f, 0.09f, 0.12f, 0.95f);
    static readonly Color TitleColor = new Color(1f, 0.78f, 0.25f);    // same gold as the settings headings
    static readonly Color ButtonColor = new Color(1f, 1f, 1f, 0.12f);

    public static void Show(string title, string message, Action onClose = null)
    {
        if (instance == null) instance = Build();
        instance.titleText.text = title;
        instance.bodyText.text = message;
        instance.onClose = onClose;
        instance.gameObject.SetActive(true);

        // Make sure the mouse can click OK even if we came from gameplay.
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        EnsureEventSystem();
    }

    /// True while the popup is on screen.
    public static bool IsOpen => instance != null && instance.gameObject.activeSelf;

    /// Frame the popup was last closed on, so other menus can ignore the
    /// Enter/Escape press that closed it.
    public static int ClosedFrame { get; private set; } = -10;

    public static void Hide()
    {
        if (instance == null) return;
        ClosedFrame = Time.frameCount;
        instance.gameObject.SetActive(false);
        Action cb = instance.onClose;
        instance.onClose = null;
        cb?.Invoke();
    }

    void Update()
    {
        // Enter or Escape also closes it.
        if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) ||
            Input.GetKeyDown(KeyCode.Escape))
            Hide();
    }

    // ---------- building the UI ----------

    static MessagePopup Build()
    {
        var root = new GameObject("[MessagePopup]");
        DontDestroyOnLoad(root);

        var canvas = root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 5000;            // above every other menu
        var scaler = root.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;
        root.AddComponent<GraphicRaycaster>();

        var popup = root.AddComponent<MessagePopup>();

        // Dark see-through backdrop that also blocks clicks on the menu behind.
        Image dim = NewImage("Dim", root.transform, Dim);
        Stretch(dim.rectTransform);

        // Panel
        Image panel = NewImage("Panel", dim.transform, PanelColor);
        RoundedUISprite.Apply(panel, 28f);
        Center(panel.rectTransform, new Vector2(760, 330), Vector2.zero);

        popup.titleText = NewText("Title", panel.transform, 44, TitleColor, FontStyles.Bold);
        Center(popup.titleText.rectTransform, new Vector2(700, 60), new Vector2(0, 105));

        popup.bodyText = NewText("Message", panel.transform, 30, Color.white, FontStyles.Normal);
        popup.bodyText.textWrappingMode = TextWrappingModes.Normal;
        Center(popup.bodyText.rectTransform, new Vector2(680, 120), new Vector2(0, 15));

        // OK button
        Image btnImg = NewImage("OK", panel.transform, ButtonColor);
        RoundedUISprite.Apply(btnImg, 14f);
        Center(btnImg.rectTransform, new Vector2(220, 64), new Vector2(0, -110));
        var btn = btnImg.gameObject.AddComponent<Button>();
        btn.targetGraphic = btnImg;
        btn.onClick.AddListener(Hide);
        TMP_Text okText = NewText("Text", btnImg.transform, 34, Color.white, FontStyles.Bold);
        okText.text = "OK";
        Stretch(okText.rectTransform);

        root.SetActive(false);
        return popup;
    }

    static Image NewImage(string name, Transform parent, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var img = go.GetComponent<Image>();
        img.color = color;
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
        return t;
    }

    static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
    }

    static void Center(RectTransform rt, Vector2 size, Vector2 pos)
    {
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = size;
        rt.anchoredPosition = pos;
    }

    static void EnsureEventSystem()
    {
        if (EventSystem.current != null) return;
        if (FindAnyObjectByType<EventSystem>() != null) return;
        Debug.LogWarning("[MessagePopup] No EventSystem in the scene; press Enter or Escape to close the popup.");
    }
}
