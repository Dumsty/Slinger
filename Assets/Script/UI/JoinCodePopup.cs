using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The "Enter Code" popup opened by the Duel panel's Join Game button.
/// Has a code box (6 letters/numbers, typed in capitals), a Join button and a
/// Cancel button. Join hands the code to NetworkUI.JoinWithCode, which shows a
/// MessagePopup on top of this one if anything goes wrong, so the player can
/// fix the code and try again. Closes by itself once connected.
///
/// Builds itself in code, the same way as MessagePopup (no scene setup).
/// Enter = Join, Escape = Cancel.
/// </summary>
public class JoinCodePopup : MonoBehaviour
{
    static JoinCodePopup instance;

    NetworkUI network;
    TMP_InputField codeInput;
    TMP_Text statusText;
    Button joinButton, cancelButton;
    TMP_Text joinButtonText;

    static readonly Color Dim = new Color(0f, 0f, 0f, 0.55f);
    static readonly Color PanelColor = new Color(0.08f, 0.09f, 0.12f, 0.95f);
    static readonly Color TitleColor = new Color(1f, 0.78f, 0.25f);   // same gold as MessagePopup
    static readonly Color ButtonColor = new Color(1f, 1f, 1f, 0.12f);
    static readonly Color BoxColor = new Color(0f, 0f, 0f, 0.6f);

    public static bool IsOpen => instance != null && instance.gameObject.activeSelf;

    public static void Show(NetworkUI network)
    {
        if (instance == null) instance = Build();
        instance.network = network;
        instance.codeInput.text = "";
        instance.codeInput.placeholder.gameObject.SetActive(true);
        instance.SetBusy(false);
        instance.gameObject.SetActive(true);

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    public static void Hide()
    {
        if (instance != null) instance.gameObject.SetActive(false);
    }

    void Focus()
    {
        codeInput.Select();
        codeInput.ActivateInputField();
    }

    void Update()
    {
        // An error message is on top: leave the keys to it, and don't let the
        // Enter/Escape that closed it also press Join or Cancel here.
        if (MessagePopup.IsOpen)
        {
            if (codeInput.isFocused) codeInput.DeactivateInputField();
            return;
        }
        if (Time.frameCount - MessagePopup.ClosedFrame <= 1)
        {
            if (!busy) Focus();
            return;
        }
        if (busy) return;

        if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) TryJoin();
        else if (Input.GetKeyDown(KeyCode.Escape)) Hide();
    }

    bool busy;

    async void TryJoin()
    {
        if (busy || network == null) return;
        SetBusy(true);
        bool connected = false;
        try
        {
            connected = await network.JoinWithCode(codeInput.text);
        }
        finally
        {
            // The popup may have been destroyed if the scene changed.
            if (this != null)
            {
                if (connected) Hide();
                else SetBusy(false);
            }
        }
    }

    void SetBusy(bool value)
    {
        busy = value;
        codeInput.interactable = !value;
        joinButton.interactable = !value;
        cancelButton.interactable = !value;
        joinButtonText.text = value ? "JOINING..." : "JOIN";
        statusText.text = value ? "Connecting to the game..." : "Enter the 6-character code shown on your friend's screen.";
    }

    // Only letters and numbers, always in capitals.
    static char ValidateChar(string text, int index, char c)
    {
        c = char.ToUpperInvariant(c);
        return (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') ? c : '\0';
    }

    // ---------- building the UI ----------

    static JoinCodePopup Build()
    {
        var root = new GameObject("[JoinCodePopup]");
        root.SetActive(false);   // build everything first, so the code box only wakes up once it's wired
        DontDestroyOnLoad(root);

        var canvas = root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 4000;   // above menus, below MessagePopup (5000) so errors show on top
        var scaler = root.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;
        root.AddComponent<GraphicRaycaster>();

        var popup = root.AddComponent<JoinCodePopup>();

        Image dim = NewImage("Dim", root.transform, Dim);
        Stretch(dim.rectTransform);

        Image panel = NewImage("Panel", dim.transform, PanelColor);
        RoundedUISprite.Apply(panel, 28f);
        Center(panel.rectTransform, new Vector2(760, 400), Vector2.zero);

        TMP_Text title = NewText("Title", panel.transform, 44, TitleColor, FontStyles.Bold);
        title.text = "Join a Game";
        Center(title.rectTransform, new Vector2(700, 60), new Vector2(0, 145));

        popup.statusText = NewText("Status", panel.transform, 28, Color.white, FontStyles.Normal);
        popup.statusText.textWrappingMode = TextWrappingModes.Normal;
        Center(popup.statusText.rectTransform, new Vector2(680, 70), new Vector2(0, 80));

        popup.codeInput = BuildCodeBox(panel.transform);

        popup.joinButton = NewButton("Join", panel.transform, new Vector2(-130, -140), out popup.joinButtonText);
        popup.joinButton.onClick.AddListener(popup.TryJoin);
        popup.cancelButton = NewButton("Cancel", panel.transform, new Vector2(130, -140), out _);
        popup.cancelButton.onClick.AddListener(Hide);

        return popup;
    }

    static TMP_InputField BuildCodeBox(Transform parent)
    {
        Image box = NewImage("Code", parent, BoxColor);
        RoundedUISprite.Apply(box, 16f);
        Center(box.rectTransform, new Vector2(420, 90), new Vector2(0, -15));

        var area = new GameObject("Text Area", typeof(RectTransform), typeof(RectMask2D));
        area.transform.SetParent(box.transform, false);
        var areaRt = (RectTransform)area.transform;
        Stretch(areaRt);
        areaRt.offsetMin = new Vector2(16, 6);
        areaRt.offsetMax = new Vector2(-16, -6);

        TMP_Text placeholder = NewText("Placeholder", area.transform, 40, new Color(1f, 1f, 1f, 0.45f), FontStyles.Bold);
        placeholder.text = "ENTER CODE";
        Stretch(placeholder.rectTransform);

        TMP_Text text = NewText("Text", area.transform, 48, Color.white, FontStyles.Bold);
        text.characterSpacing = 12;
        Stretch(text.rectTransform);

        var input = box.gameObject.AddComponent<TMP_InputField>();
        input.targetGraphic = box;
        input.textViewport = areaRt;
        input.textComponent = text;
        input.placeholder = placeholder;
        input.characterLimit = 6;
        input.lineType = TMP_InputField.LineType.SingleLine;
        input.contentType = TMP_InputField.ContentType.Custom;
        input.onValidateInput = ValidateChar;
        input.caretWidth = 3;
        input.customCaretColor = true;
        input.caretColor = Color.white;
        input.selectionColor = new Color(1f, 0.78f, 0.25f, 0.4f);
        if (TMP_Settings.defaultFontAsset != null) input.fontAsset = TMP_Settings.defaultFontAsset;

        // "ENTER CODE" disappears as soon as the box is clicked, and only comes
        // back if the player clicks away without typing anything.
        input.onSelect.AddListener(_ => placeholder.gameObject.SetActive(false));
        input.onDeselect.AddListener(t => placeholder.gameObject.SetActive(string.IsNullOrEmpty(t)));
        return input;
    }

    static Button NewButton(string label, Transform parent, Vector2 pos, out TMP_Text text)
    {
        Image img = NewImage(label, parent, ButtonColor);
        RoundedUISprite.Apply(img, 14f);
        Center(img.rectTransform, new Vector2(220, 64), pos);
        var btn = img.gameObject.AddComponent<Button>();
        btn.targetGraphic = img;
        text = NewText("Text", img.transform, 34, Color.white, FontStyles.Bold);
        text.text = label.ToUpperInvariant();
        Stretch(text.rectTransform);
        return btn;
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
}
