using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Key binding screen for both settings menus (main menu and in-game pause).
///
/// Adds a "Key Bindings" row under CONTROLS in the settings list. Its
/// Customize button swaps the settings list for a KEY BINDINGS page that
/// lists every rebindable action with its key. Click a key, then press the
/// new key or mouse button (Esc cancels). Taking a key that another action
/// uses swaps the two. KeyBindings saves the choices.
///
/// The page is built in code the first time the settings menu opens. It uses
/// copies of the settings menu's own pieces (title, gold headings, row labels,
/// Back button, the white Resolution box), so the two pages look alike. The
/// "press a key" prompt looks like MessagePopup. SettingsMenu attaches this
/// to its settings panel, so neither scene needs any setup.
/// </summary>
[DisallowMultipleComponent]
public class ControlsMenu : MonoBehaviour
{
    public SettingsMenu settings;

    // Layout, in canvas units of the 1920x1080 reference resolution, with
    // (0,0) = screen centre. Matches TidySettingsMenu's spacing.
    const float RowStep = 64f;          // distance between rows
    const float SectionGap = 76f;       // last row to the next heading
    const float HeaderToRow = 60f;      // heading to its first row
    const float TitleToHeader = 80f;
    const float LabelFont = 32f;
    const float HeaderFont = 32f;
    const float NoteFont = 24f;
    const float LabelGap = 30f;         // row label to its control
    const float SettingsLabelWidth = 420f;
    const float PageLabelWidth = 300f;
    const float KeyWidth = 240f;
    const float KeyHeight = 52f;
    const float ColumnGap = 110f;
    const float ButtonSpread = 300f;    // Reset / Back distance from the centre
    const float FlashTime = 0.6f;
    const float StatusTime = 3f;

    static readonly Color Gold = new Color(1f, 0.78f, 0.25f);           // settings headings
    static readonly Color NoteColor = new Color(1f, 1f, 1f, 0.6f);
    static readonly Color PromptDim = new Color(0f, 0f, 0f, 0.55f);     // same as MessagePopup
    static readonly Color PromptPanel = new Color(0.08f, 0.09f, 0.12f, 0.95f);

    const string DefaultNote =
        "Arrow keys also move  \u00B7  Mouse to look  \u00B7  Scroll or 1\u20137 to pick a card  \u00B7  Esc to pause";

    RectTransform panel;          // the settings panel this sits on
    bool setUp;                   // Key Bindings row added and page built
    bool resetPending;            // show the settings list (not this page) when the menu reopens

    // Pieces of the settings menu copied for the look (any may be missing).
    TMP_Text titleStyle, headerStyle, labelStyle, boxTextStyle;
    Button menuButtonTemplate;    // the text-only "Back" button
    Selectable boxTemplate;       // the white Resolution box
    Image boxImage, arrowImage;
    float boxScale = 1f;

    GameObject page;
    readonly List<GameObject> hiddenSettings = new List<GameObject>();
    TMP_Text note;
    float statusTimer;

    // "Press a key" prompt
    GameObject prompt;
    TMP_Text promptTitle, promptBody, promptNote;

    class Row
    {
        public GameAction action;
        public Image box;
        public TMP_Text keyText;
        public float flash;
    }
    readonly List<Row> rows = new List<Row>();
    Color boxColor = Color.white;

    Row capturing;
    int captureStartFrame;
    KeyCode holdUntilReleased = KeyCode.None;   // mouse button that was just bound
    static ControlsMenu capturingMenu;
    static int captureEndedFrame = -10;

    /// <summary>
    /// True while the "press a key" prompt is up, and on the frame it closes,
    /// so the pause menu doesn't also act on the Escape that cancelled it.
    /// </summary>
    public static bool CapturingKey => capturingMenu != null || Time.frameCount - captureEndedFrame <= 1;

    /// <summary>Called by SettingsMenu: adds this screen to its settings panel (once).</summary>
    public static void AttachTo(SettingsMenu sm)
    {
        if (sm == null || sm.settingsUI == null) return;
        var menu = sm.settingsUI.GetComponent<ControlsMenu>();
        if (menu == null) menu = sm.settingsUI.AddComponent<ControlsMenu>();
        // The main menu has two SettingsMenus pointing at the same panel;
        // prefer the one with its Resolution box hooked up.
        if (menu.settings == null || (menu.settings.resolutionDropdown == null && sm.resolutionDropdown != null))
            menu.settings = sm;
    }

    void OnEnable()
    {
        resetPending = true;
        KeyBindings.Changed += RefreshKeys;
    }

    void OnDisable()
    {
        KeyBindings.Changed -= RefreshKeys;
        if (capturing != null)
        {
            capturing.box.color = boxColor;
            captureEndedFrame = Time.frameCount;
        }
        capturing = null;
        holdUntilReleased = KeyCode.None;
        if (capturingMenu == this) capturingMenu = null;
    }

    // Building and page switching happen here rather than in OnEnable, so the
    // settings panel has finished switching on first. Still runs before the
    // frame is drawn, so nothing flickers.
    void LateUpdate()
    {
        if (!setUp)
        {
            setUp = true;
            panel = transform as RectTransform;
            if (panel == null) return;
            if (settings == null) settings = GetComponent<SettingsMenu>();
            FindStyles();
            AddSettingsRow();
            BuildPage();
        }

        if (resetPending)
        {
            resetPending = false;
            if (page != null && page.activeSelf) ClosePage();
        }
    }

    // ---------- page switching ----------

    void OpenPage()
    {
        if (page == null) return;
        hiddenSettings.Clear();
        foreach (Transform child in panel)
        {
            if (child.gameObject == page || !child.gameObject.activeSelf) continue;
            child.gameObject.SetActive(false);
            hiddenSettings.Add(child.gameObject);
        }
        page.SetActive(true);
        RefreshKeys();
        ShowNote();
        ClearSelection();
    }

    void ClosePage()
    {
        CancelCapture();
        holdUntilReleased = KeyCode.None;
        if (prompt != null) prompt.SetActive(false);
        if (page != null) page.SetActive(false);
        foreach (GameObject go in hiddenSettings)
            if (go != null) go.SetActive(true);
        hiddenSettings.Clear();
        ClearSelection();
    }

    void ResetToDefaults()
    {
        CancelCapture();
        var before = new KeyCode[KeyBindings.Count];
        for (int i = 0; i < before.Length; i++) before[i] = KeyBindings.Get((GameAction)i);

        KeyBindings.ResetToDefaults();
        foreach (Row r in rows)
            if (before[(int)r.action] != KeyBindings.Get(r.action)) r.flash = FlashTime;
        ShowStatus("All keys are back to their defaults");
    }

    // ---------- choosing a key ----------

    void BeginCapture(Row row)
    {
        if (capturing != null || prompt == null) return;
        capturing = row;
        capturingMenu = this;
        captureStartFrame = Time.frameCount;
        row.flash = 0f;
        row.box.color = Gold;

        promptTitle.text = KeyBindings.Label(row.action);
        promptBody.text = "Press a key or mouse button";
        promptNote.text = "Currently " + KeyBindings.KeyLabel(row.action) + "  \u00B7  Esc to cancel";
        promptNote.color = NoteColor;
        prompt.transform.SetAsLastSibling();
        prompt.SetActive(true);

        // With nothing selected, Space or Enter can't also "click" a button.
        ClearSelection();
    }

    void CancelCapture()
    {
        if (capturing == null) return;
        capturing.box.color = boxColor;
        EndCapture();
    }

    void EndCapture()
    {
        capturing = null;
        if (capturingMenu == this) capturingMenu = null;
        captureEndedFrame = Time.frameCount;
        // A just-bound mouse button keeps the prompt (which blocks clicks) up
        // until it's let go, so the release can't click whatever is behind it.
        if (holdUntilReleased == KeyCode.None && prompt != null) prompt.SetActive(false);
    }

    void Update()
    {
        float dt = Time.unscaledDeltaTime;   // the game may be paused
        foreach (Row r in rows)
        {
            if (r.flash <= 0f || r == capturing) continue;
            r.flash = Mathf.Max(0f, r.flash - dt);
            r.box.color = Color.Lerp(boxColor, Gold, r.flash / FlashTime);
        }
        if (statusTimer > 0f)
        {
            statusTimer -= dt;
            if (statusTimer <= 0f) ShowNote();
        }

        if (capturing == null)
        {
            if (holdUntilReleased != KeyCode.None && !Input.GetKey(holdUntilReleased))
            {
                holdUntilReleased = KeyCode.None;
                if (prompt != null) prompt.SetActive(false);
            }
            return;
        }

        // Ignore the click that opened the prompt.
        if (Time.frameCount == captureStartFrame || !Input.anyKeyDown) return;

        if (Input.GetKeyDown(KeyCode.Escape))
        {
            CancelCapture();
            return;
        }

        foreach (KeyCode key in KeyBindings.PressableKeys)
        {
            if (!Input.GetKeyDown(key)) continue;

            string reserved = KeyBindings.WhyReserved(key);
            if (reserved != null)
            {
                promptNote.text = reserved + " Try another key.";
                promptNote.color = Gold;
                return;
            }

            Row row = capturing;
            if (key >= KeyCode.Mouse0 && key <= KeyCode.Mouse6) holdUntilReleased = key;
            EndCapture();
            Bind(row, key);
            return;
        }
    }

    void Bind(Row row, KeyCode key)
    {
        row.flash = FlashTime;
        if (KeyBindings.Set(row.action, key, out GameAction other))
        {
            Row otherRow = rows.Find(r => r.action == other);
            if (otherRow != null) otherRow.flash = FlashTime;
            ShowStatus(KeyBindings.Label(other) + " moved to " + KeyBindings.KeyLabel(other));
        }
    }

    void RefreshKeys()
    {
        foreach (Row r in rows)
            r.keyText.text = KeyBindings.KeyLabel(r.action);
    }

    void ShowNote()
    {
        statusTimer = 0f;
        if (note == null) return;
        note.text = DefaultNote;
        note.color = NoteColor;
    }

    void ShowStatus(string message)
    {
        if (note == null) return;
        note.text = message;
        note.color = Gold;
        statusTimer = StatusTime;
    }

    static void ClearSelection()
    {
        if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
    }

    // ---------- reading the settings menu's look ----------

    void FindStyles()
    {
        titleStyle = TextOn(panel.Find("Title"));
        headerStyle = TextOn(panel.Find("Header_Controls"));
        if (headerStyle == null)
            foreach (Transform child in panel)
                if (child.name.StartsWith("Header_") && (headerStyle = TextOn(child)) != null) break;

        if (settings != null)
        {
            labelStyle = RowLabelOf(settings.sensitivitySlider);
            if (labelStyle == null) labelStyle = RowLabelOf(settings.fovSlider);
            if (settings.resolutionDropdown != null) boxTemplate = settings.resolutionDropdown;
        }
        if (boxTemplate == null)
        {
            Transform res = panel.Find("Resolution");
            if (res != null) boxTemplate = res.GetComponent<Selectable>();
        }
        if (boxTemplate != null)
        {
            if (labelStyle == null) labelStyle = RowLabelOf(boxTemplate);
            boxImage = boxTemplate.targetGraphic as Image;
            boxScale = Mathf.Max(0.01f, boxTemplate.transform.localScale.x);
            if (boxTemplate is TMP_Dropdown dd) boxTextStyle = dd.captionText;
            Transform arrow = boxTemplate.transform.Find("Arrow");
            if (arrow != null) arrowImage = arrow.GetComponent<Image>();
        }
        if (boxImage != null) boxColor = boxImage.color;

        Transform back = panel.Find("Back");
        if (back != null) menuButtonTemplate = back.GetComponent<Button>();
    }

    static TMP_Text TextOn(Transform t) => t != null ? t.GetComponent<TMP_Text>() : null;

    static TMP_Text RowLabelOf(Component control)
    {
        if (control == null) return null;
        TMP_Text t = TextOn(control.transform.Find("RowLabel"));
        if (t != null) return t;
        foreach (Transform child in control.transform)
            if (child.name != "ValueText" && (t = TextOn(child)) != null) return t;
        return null;
    }

    static bool CentreAnchored(RectTransform rt) =>
        rt.anchorMin == new Vector2(0.5f, 0.5f) && rt.anchorMax == new Vector2(0.5f, 0.5f);

    // ---------- the row in the settings list ----------

    void AddSettingsRow()
    {
        // The new row goes under the last CONTROLS row (Field of View).
        RectTransform anchor = null;
        if (settings != null && settings.fovSlider != null) anchor = (RectTransform)settings.fovSlider.transform;
        else if (settings != null && settings.sensitivitySlider != null) anchor = (RectTransform)settings.sensitivitySlider.transform;

        // Same x and size as the other controls (the Resolution box).
        float x = 140f, width = 460f, height = KeyHeight;
        if (boxTemplate != null)
        {
            var b = (RectTransform)boxTemplate.transform;
            x = b.anchoredPosition.x;
            width = b.rect.width * b.localScale.x;
            height = b.rect.height * b.localScale.y;
        }
        else if (anchor != null) x = anchor.anchoredPosition.x;

        float y;
        if (anchor != null)
        {
            // Make room: the rows from CONTROLS up move up half a row and the
            // rest (AUDIO, Back) move down half a row, so the list stays centred.
            float anchorY = anchor.anchoredPosition.y;
            foreach (Transform child in panel)
            {
                var rt = child as RectTransform;
                if (rt == null || !CentreAnchored(rt)) continue;
                rt.anchoredPosition += new Vector2(0f, rt.anchoredPosition.y >= anchorY - 1f ? RowStep / 2f : -RowStep / 2f);
            }
            y = anchorY + RowStep / 2f - RowStep;
        }
        else
        {
            // Unknown layout: put it just above Back.
            y = menuButtonTemplate != null ? ((RectTransform)menuButtonTemplate.transform).anchoredPosition.y + 100f : 0f;
        }

        Button entry = NewBox("KeyBindings", panel, new Vector2(x, y), width, height, true, out TMP_Text text);
        text.text = "Customize";
        AddArrow(entry.transform);
        AddRowLabel(entry.transform, "Key Bindings", SettingsLabelWidth);
        AddHover(entry.gameObject);
        entry.onClick.AddListener(OpenPage);
    }

    void AddArrow(Transform box)
    {
        if (arrowImage == null) return;
        var go = new GameObject("Arrow", typeof(RectTransform), typeof(Image));
        go.layer = box.gameObject.layer;
        var rt = (RectTransform)go.transform;
        rt.SetParent(box, false);
        var src = arrowImage.rectTransform;
        rt.anchorMin = src.anchorMin; rt.anchorMax = src.anchorMax; rt.pivot = src.pivot;
        rt.sizeDelta = src.sizeDelta; rt.anchoredPosition = src.anchoredPosition;
        rt.localRotation = Quaternion.Euler(0f, 0f, 90f);   // the dropdown's arrow, pointing right: "opens a page"
        var img = go.GetComponent<Image>();
        img.sprite = arrowImage.sprite;
        img.type = arrowImage.type;
        img.color = arrowImage.color;
        img.preserveAspect = arrowImage.preserveAspect;
        img.raycastTarget = false;
    }

    // ---------- the KEY BINDINGS page ----------

    void BuildPage()
    {
        page = new GameObject("KeyBindingsPage", typeof(RectTransform));
        page.layer = gameObject.layer;
        var root = (RectTransform)page.transform;
        root.SetParent(panel, false);
        root.anchorMin = Vector2.zero; root.anchorMax = Vector2.one;
        root.offsetMin = root.offsetMax = Vector2.zero;
        page.SetActive(false);

        // Line the title and Back button up with the settings page's.
        float titleY = 300f + RowStep / 2f;
        float titleSize = 60f;
        Vector2 titleBox = new Vector2(800f, 80f);
        if (titleStyle != null)
        {
            titleY = titleStyle.rectTransform.anchoredPosition.y;
            titleSize = titleStyle.fontSize;
            titleBox = titleStyle.rectTransform.sizeDelta;
        }
        float bottomY = menuButtonTemplate != null
            ? ((RectTransform)menuButtonTemplate.transform).anchoredPosition.y
            : -350f - RowStep / 2f;

        TMP_Text title = NewText("Title", root, titleStyle, titleSize, Color.white, TextAlignmentOptions.Center);
        title.text = "KEY BINDINGS";
        Place(title.rectTransform, new Vector2(0f, titleY), titleBox, new Vector2(0.5f, 0.5f));

        // Two columns: movement on the left, everything else on the right.
        float columnWidth = PageLabelWidth + LabelGap + KeyWidth;
        float left = -(columnWidth * 2f + ColumnGap) / 2f;
        float right = left + columnWidth + ColumnGap;
        float headerY = titleY - TitleToHeader;

        float lowest = Section(root, left, headerY, "Header_Movement", "MOVEMENT",
            GameAction.MoveForward, GameAction.MoveBack, GameAction.MoveLeft,
            GameAction.MoveRight, GameAction.Jump, GameAction.Crouch);
        float y = Section(root, right, headerY, "Header_Combat", "COMBAT", GameAction.PlayCard, GameAction.Melee);
        y = Section(root, right, y - SectionGap, "Header_Lobby", "LOBBY", GameAction.Ready);
        lowest = Mathf.Min(lowest, y);

        // Fixed controls, and short messages after a change.
        float buttonTop = bottomY + 40f;
        float noteY = ((lowest - KeyHeight / 2f) + buttonTop) / 2f;
        note = NewText("Note", root, labelStyle, NoteFont, NoteColor, TextAlignmentOptions.Center);
        Place(note.rectTransform, new Vector2(0f, noteY), new Vector2(columnWidth * 2f + ColumnGap, 40f), new Vector2(0.5f, 0.5f));
        ShowNote();

        Button reset = NewMenuButton("ResetDefaults", "Reset to Defaults", new Vector2(-ButtonSpread, bottomY), 1.5f);
        reset.onClick.AddListener(ResetToDefaults);
        Button back = NewMenuButton("Back", "Back", new Vector2(ButtonSpread, bottomY), 1f);
        back.onClick.AddListener(ClosePage);

        BuildPrompt(root);
        RefreshKeys();
    }

    // A gold heading and its rows. Returns the last row's height.
    float Section(RectTransform root, float x0, float headerY, string name, string text, params GameAction[] actions)
    {
        TMP_Text header = NewText(name, root, headerStyle != null ? headerStyle : labelStyle, HeaderFont, Gold,
                                  TextAlignmentOptions.MidlineLeft);
        header.text = text;
        header.characterSpacing = 4f;
        header.fontStyle = FontStyles.Bold | FontStyles.UpperCase;
        Place(header.rectTransform, new Vector2(x0, headerY), new Vector2(PageLabelWidth + LabelGap + KeyWidth, 40f),
              new Vector2(0f, 0.5f));

        float y = headerY - HeaderToRow;
        foreach (GameAction action in actions)
        {
            AddKeyRow(root, action, x0 + PageLabelWidth + LabelGap + KeyWidth / 2f, y);
            y -= RowStep;
        }
        return y + RowStep;
    }

    void AddKeyRow(RectTransform root, GameAction action, float x, float y)
    {
        Button key = NewBox("Key_" + action, root, new Vector2(x, y), KeyWidth, KeyHeight, false, out TMP_Text text);
        AddRowLabel(key.transform, KeyBindings.Label(action), PageLabelWidth);
        AddHover(key.gameObject);

        var row = new Row { action = action, box = (Image)key.targetGraphic, keyText = text };
        key.onClick.AddListener(() => BeginCapture(row));
        rows.Add(row);
    }

    // Looks like MessagePopup: dark see-through backdrop (which also stops
    // clicks reaching the page, so mouse buttons can be bound) and a panel.
    void BuildPrompt(RectTransform root)
    {
        Image dim = NewImage("KeyPrompt", root, PromptDim);
        dim.rectTransform.anchorMin = Vector2.zero; dim.rectTransform.anchorMax = Vector2.one;
        dim.rectTransform.offsetMin = dim.rectTransform.offsetMax = Vector2.zero;
        prompt = dim.gameObject;

        Image box = NewImage("Panel", dim.transform, PromptPanel);
        RoundedUISprite.Apply(box, 28f);
        Place(box.rectTransform, Vector2.zero, new Vector2(760f, 300f), new Vector2(0.5f, 0.5f));

        promptTitle = NewText("Title", box.transform, null, 44f, Gold, TextAlignmentOptions.Center);
        Place(promptTitle.rectTransform, new Vector2(0f, 85f), new Vector2(700f, 60f), new Vector2(0.5f, 0.5f));
        promptBody = NewText("Message", box.transform, null, 30f, Color.white, TextAlignmentOptions.Center);
        Place(promptBody.rectTransform, new Vector2(0f, 5f), new Vector2(700f, 50f), new Vector2(0.5f, 0.5f));
        promptNote = NewText("Note", box.transform, null, 24f, NoteColor, TextAlignmentOptions.Center);
        Place(promptNote.rectTransform, new Vector2(0f, -80f), new Vector2(700f, 40f), new Vector2(0.5f, 0.5f));

        prompt.SetActive(false);
    }

    // ---------- building blocks ----------

    // White box control like the Resolution dropdown (same sprite, colours,
    // text and scale), used for the key buttons and the Customize button.
    Button NewBox(string name, Transform parent, Vector2 pos, float width, float height, bool leftText, out TMP_Text label)
    {
        float s = boxScale;
        var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
        go.layer = gameObject.layer;
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(width / s, height / s);
        rt.localScale = new Vector3(s, s, 1f);
        rt.anchoredPosition = pos;

        var img = go.GetComponent<Image>();
        if (boxImage != null)
        {
            img.sprite = boxImage.sprite;
            img.type = boxImage.type;
            img.pixelsPerUnitMultiplier = boxImage.pixelsPerUnitMultiplier;
        }
        else RoundedUISprite.Apply(img, 8f / s);
        img.color = boxColor;

        var button = go.GetComponent<Button>();
        button.targetGraphic = img;
        if (boxTemplate != null) button.colors = boxTemplate.colors;

        float fontSize = boxTextStyle != null ? boxTextStyle.fontSize * s : 35f;
        Color textColor = boxTextStyle != null ? boxTextStyle.color : new Color(0.2f, 0.2f, 0.2f);
        label = NewText("Label", rt, boxTextStyle, fontSize / s, textColor,
                        leftText ? TextAlignmentOptions.MidlineLeft : TextAlignmentOptions.Center);
        var lr = label.rectTransform;
        lr.anchorMin = Vector2.zero; lr.anchorMax = Vector2.one;
        if (leftText && boxTextStyle != null)
        {
            // Same text box as the Resolution dropdown's caption.
            lr.offsetMin = boxTextStyle.rectTransform.offsetMin;
            lr.offsetMax = boxTextStyle.rectTransform.offsetMax;
        }
        else
        {
            lr.offsetMin = new Vector2(10f / s, 4f / s);
            lr.offsetMax = new Vector2(-10f / s, -4f / s);
            label.enableAutoSizing = true;   // long key names like "Middle Click" shrink to fit
            label.fontSizeMax = fontSize / s;
            label.fontSizeMin = fontSize * 0.6f / s;
        }
        return button;
    }

    // Right-aligned label just left of a control, like the settings rows.
    // Named "RowLabel" so ButtonHoverInflate keeps it still on hover.
    void AddRowLabel(Transform control, string text, float width)
    {
        float s = Mathf.Max(0.01f, control.localScale.x);
        TMP_Text t = NewText("RowLabel", control, labelStyle, LabelFont / s, Color.white, TextAlignmentOptions.MidlineRight);
        t.text = text;
        var rt = t.rectTransform;
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 0.5f);
        rt.pivot = new Vector2(1f, 0.5f);
        rt.anchoredPosition = new Vector2(-LabelGap / s, 0f);
        rt.sizeDelta = new Vector2(width / s, 50f / s);
    }

    // Grows on hover like the other controls, without the spinning card
    // (that's for the big text buttons).
    static void AddHover(GameObject go)
    {
        var hover = go.GetComponent<ButtonHoverInflate>();
        if (hover == null) hover = go.AddComponent<ButtonHoverInflate>();
        hover.showSpinningCard = false;
    }

    // Big text-only button, copied from the settings Back button so it looks
    // and animates the same (including the spinning card on hover).
    Button NewMenuButton(string name, string text, Vector2 pos, float widen)
    {
        if (menuButtonTemplate == null) return NewPlainMenuButton(name, text, pos);

        GameObject go = Instantiate(menuButtonTemplate.gameObject, page.transform, false);
        go.name = name;
        go.SetActive(true);
        Transform card = go.transform.Find("HoverCard");   // the original's hover card, if it had one
        if (card != null) Destroy(card.gameObject);

        var button = go.GetComponent<Button>();
        button.onClick = new Button.ButtonClickedEvent();   // drop the copied "Back" click
        var rt = (RectTransform)go.transform;
        rt.anchoredPosition = pos;
        rt.sizeDelta = new Vector2(rt.sizeDelta.x * widen, rt.sizeDelta.y);

        TMP_Text label = go.GetComponentInChildren<TMP_Text>(true);
        if (label != null)
        {
            float size = label.fontSize;
            label.text = text;
            label.enableAutoSizing = true;
            label.fontSizeMax = size;
            label.fontSizeMin = size * 0.5f;
        }
        return button;
    }

    Button NewPlainMenuButton(string name, string text, Vector2 pos)
    {
        Image img = NewImage(name, page.transform, new Color(1f, 1f, 1f, 0f));
        Place(img.rectTransform, pos, new Vector2(600f, 75f), new Vector2(0.5f, 0.5f));
        var button = img.gameObject.AddComponent<Button>();
        button.targetGraphic = img;
        TMP_Text label = NewText("Text (TMP)", img.transform, labelStyle, 60f, Color.white, TextAlignmentOptions.Center);
        label.text = text;
        label.rectTransform.anchorMin = Vector2.zero; label.rectTransform.anchorMax = Vector2.one;
        label.rectTransform.offsetMin = label.rectTransform.offsetMax = Vector2.zero;
        return button;
    }

    // Bold, like everything in the settings menus (UITextOutline would make
    // it bold a moment later anyway). Font and material come from `style`.
    TMP_Text NewText(string name, Transform parent, TMP_Text style, float size, Color color, TextAlignmentOptions align)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = gameObject.layer;
        go.transform.SetParent(parent, false);
        var t = go.AddComponent<TextMeshProUGUI>();
        if (style != null && style.font != null)
        {
            t.font = style.font;
            t.fontSharedMaterial = style.fontSharedMaterial;
        }
        else if (TMP_Settings.defaultFontAsset != null) t.font = TMP_Settings.defaultFontAsset;
        t.fontSize = size;
        t.color = color;
        t.fontStyle = FontStyles.Bold;
        t.alignment = align;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.overflowMode = TextOverflowModes.Overflow;
        t.raycastTarget = false;
        return t;
    }

    Image NewImage(string name, Transform parent, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.layer = gameObject.layer;
        go.transform.SetParent(parent, false);
        var img = go.GetComponent<Image>();
        img.color = color;
        return img;
    }

    static void Place(RectTransform rt, Vector2 pos, Vector2 size, Vector2 pivot)
    {
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = pivot;
        rt.sizeDelta = size;
        rt.anchoredPosition = pos;
    }
}
