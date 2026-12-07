using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// Deck builder screen: lists owned cards from CardInventory, lets the
/// player add/remove copies to their Deck up to maxDeckSize, and reports
/// the resulting deck size to the server via Hand for the ready-up check.
///
/// The look is built in code the first time the shop opens: a rounded panel
/// with a header (title + capacity bar), a grid of card tiles (art, cost,
/// name, count, - and + buttons) and a sidebar for saved builds. The save /
/// load controls from the scene are moved into that sidebar, so they keep
/// working exactly as before. Hovering a tile shows DeckCardPreview: a cloud
/// with the card's description and a spinning 3D model of the card.
///
/// The lobby HUD (with its Ready/Unready text) is hidden while the shop is
/// open, so the bottom of the sidebar has a ready button, and the Ready key
/// (R by default) readies up from here too.
/// </summary>
public class DeckBuilderUI : MonoBehaviour
{
    [Tooltip("Not used any more - tiles are built in code. Kept so the scene reference stays valid.")]
    public GameObject rowPrefab;
    public Transform contentParent;
    public TMP_Text deckSizeText;

    private CardInventory inventory;
    private Deck deck;
    private Hand hand;

    // Set whenever the deck is edited - DeckStation checks this on exit
    // to decide whether to wipe the player's current hand.
    public static bool deckChanged;

    [Header("Save / Load")]
    public TMP_InputField buildNameInput;
    public Button saveButton;
    public TMP_Dropdown buildsDropdown;
    public Button deleteButton;
    public TMP_Text statusText;          // optional, shows "Saved" / "Loaded (2 cards skipped)"
    const string Placeholder = "Select build...";

    private List<string> buildNames = new List<string>();

    void OnEnable()
    {
        inventory = CardInventory.Local();
        hand = Hand.Local();
        deck = hand != null ? hand.deck : null;
        deckChanged = false;

        BuildLayout();
        ReconcileDeckWithInventory();
        Refresh();

        if (buildNameInput != null) buildNameInput.characterLimit = 24;

        HookButton(saveButton, SaveBuild);
        HookButton(deleteButton, DeleteBuild);
        RebuildBuildsDropdown(null);
        SetStatus("");

        ReadyToggle.Rejected += OnReadyRejected;
        UpdateReadyButton();
    }

    void OnDisable()
    {
        DeckCardPreview.Hide();
        ReadyToggle.Rejected -= OnReadyRejected;
    }

    // Trims the deck to match what's actually owned (in case inventory
    // changed since the deck was last built) and to respect maxDeckSize.
    void ReconcileDeckWithInventory()
    {
        if (inventory == null || deck == null) return;

        var owned = new Dictionary<GameObject, int>();
        foreach (var entry in inventory.entries)
            owned[entry.cardPrefab] = entry.quantity;

        var kept = new List<GameObject>(deck.deckList.Count);
        var used = new Dictionary<GameObject, int>();

        foreach (var card in deck.deckList)
        {
            int limit = owned.TryGetValue(card, out int q) ? q : 0;
            used.TryGetValue(card, out int soFar);

            if (soFar < limit && kept.Count < deck.maxDeckSize)
            {
                kept.Add(card);
                used[card] = soFar + 1;
            }
        }

        if (kept.Count != deck.deckList.Count)
        {
            deck.deckList.Clear();
            deck.deckList.AddRange(kept);
            deckChanged = true;
        }
    }

    // ---------- Card tiles ----------

    class Tile
    {
        public InventoryEntry entry;
        public GameObject go;
        public Image bg;
        public TMP_Text count;
        public Button add, remove;
    }
    readonly List<Tile> tiles = new List<Tile>();

    void Refresh()
    {
        if (inventory == null || deck == null)
        {
            foreach (Transform child in contentParent) Destroy(child.gameObject);
            tiles.Clear();
            return;
        }

        UpdateDeckSizeText();
        UpdateDeckHint();
        if (hand != null) hand.ReportDeckSize(deck.deckList.Count);

        // Rebuild tiles only if the owned cards changed; otherwise just update
        // them, so the hovered tile (and its preview) doesn't flicker on click.
        bool rebuild = tiles.Count != inventory.entries.Count;
        for (int i = 0; !rebuild && i < tiles.Count; i++)
            if (tiles[i].entry != inventory.entries[i] || tiles[i].go == null) rebuild = true;

        if (rebuild)
        {
            foreach (Transform child in contentParent) Destroy(child.gameObject);
            tiles.Clear();
            foreach (var entry in inventory.entries) tiles.Add(MakeTile(entry));
            FitGrid();
        }

        bool deckFull = !deck.CanAddCard();
        foreach (var t in tiles)
        {
            int inDeck = deck.deckList.FindAll(c => c == t.entry.cardPrefab).Count;
            t.count.text = inDeck + " / " + t.entry.quantity;
            t.count.color = inDeck > 0 ? Gold : new Color(1f, 1f, 1f, 0.75f);
            t.bg.color = inDeck > 0 ? TileInDeckColor : TileColor;
            t.add.interactable = inDeck < t.entry.quantity && !deckFull;
            t.remove.interactable = inDeck > 0;
        }
    }

    void AddCard(InventoryEntry entry)
    {
        int inDeck = deck.deckList.FindAll(c => c == entry.cardPrefab).Count;
        if (inDeck < entry.quantity && deck.CanAddCard())
        {
            deck.deckList.Add(entry.cardPrefab);
            deckChanged = true;
            Refresh();
        }
    }

    void RemoveCard(InventoryEntry entry)
    {
        if (deck.deckList.Remove(entry.cardPrefab)) { deckChanged = true; Refresh(); }
    }

    Tile MakeTile(InventoryEntry entry)
    {
        var card = entry.cardPrefab.GetComponent<Card>();
        var t = new Tile { entry = entry };

        t.bg = NewImage("Tile " + entry.cardPrefab.name, contentParent, TileColor, 16f);
        t.go = t.bg.gameObject;
        var hover = t.go.AddComponent<TileHover>();
        hover.card = card;

        // Card art (just the picture, cropped out of the card image)
        Image art = NewImage("Art", t.go.transform, new Color(0.2f, 0.2f, 0.25f), 10f);
        Stretch(art.rectTransform, new Vector2(0f, 0.42f), new Vector2(1f, 1f), new Vector2(10, 0), new Vector2(-10, -10));
        Sprite pic = CardPicture(entry.cardPrefab, card);
        if (pic != null) { art.sprite = pic; art.type = Image.Type.Simple; art.color = Color.white; art.preserveAspect = true; }
        art.raycastTarget = false;

        // Mana cost gem in the top-left corner of the art
        Image gem = NewImage("Cost", t.go.transform, CostColor, 8f);
        gem.rectTransform.anchorMin = gem.rectTransform.anchorMax = new Vector2(0f, 1f);
        gem.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        gem.rectTransform.sizeDelta = new Vector2(34, 34);
        gem.rectTransform.anchoredPosition = new Vector2(22, -22);
        gem.rectTransform.localRotation = Quaternion.Euler(0, 0, 45);
        gem.raycastTarget = false;
        TMP_Text cost = NewText("Value", gem.transform, 24, Color.white, FontStyles.Bold);
        cost.rectTransform.localRotation = Quaternion.Euler(0, 0, -45);
        Stretch(cost.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        cost.text = card != null ? card.manaCost.ToString() : "?";

        // Name
        TMP_Text name = NewText("Name", t.go.transform, 24, Color.white, FontStyles.Bold);
        Stretch(name.rectTransform, new Vector2(0f, 0.24f), new Vector2(1f, 0.42f), new Vector2(8, 0), new Vector2(-8, 0));
        name.enableAutoSizing = true; name.fontSizeMin = 14; name.fontSizeMax = 26;
        name.text = card != null ? card.DisplayName : entry.cardPrefab.name;

        // - count +
        t.remove = NewButton("RemoveButton", t.go.transform, "−", new Vector2(0f, 0f), new Vector2(30, 30));
        t.add = NewButton("AddButton", t.go.transform, "+", new Vector2(1f, 0f), new Vector2(-30, 30));
        t.count = NewText("Count", t.go.transform, 26, Color.white, FontStyles.Bold);
        Stretch(t.count.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0.24f), new Vector2(56, 4), new Vector2(-56, -2));

        var e = entry;
        t.add.onClick.AddListener(() => AddCard(e));
        t.remove.onClick.AddListener(() => RemoveCard(e));
        return t;
    }

    // Shows the card preview while the mouse is over a tile.
    class TileHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        public Card card;
        public void OnPointerEnter(PointerEventData e) { DeckCardPreview.Show(card, (RectTransform)transform); }
        public void OnPointerExit(PointerEventData e) { DeckCardPreview.Hide((RectTransform)transform); }
        void OnDisable() { DeckCardPreview.Hide((RectTransform)transform); }
    }

    // The illustration part of the card art (between the name banner and the
    // type banner), taken from the picture on the card itself. (The card's
    // "icon" is a small buff icon on some cards, so it isn't used for this.)
    static readonly Dictionary<GameObject, Sprite> cropped = new Dictionary<GameObject, Sprite>();
    static Sprite CardPicture(GameObject prefab, Card card)
    {
        if (cropped.TryGetValue(prefab, out Sprite s) && s != null) return s;

        Texture2D tex = null;
        Transform art = prefab.transform.Find("Card Art");
        var mr = art != null ? art.GetComponent<MeshRenderer>() : null;
        Material m = mr != null ? mr.sharedMaterial : null;
        if (m != null)
        {
            if (m.HasProperty("_BaseMap")) tex = m.GetTexture("_BaseMap") as Texture2D;
            if (tex == null && m.HasProperty("_MainTex")) tex = m.GetTexture("_MainTex") as Texture2D;
        }

        Rect r;
        if (tex != null) r = new Rect(0, 0, tex.width, tex.height);
        else if (card != null && card.icon != null) { tex = card.icon.texture; r = card.icon.textureRect; }
        else return null;

        var crop = new Rect(r.x + r.width * 0.07f, r.y + r.height * 0.45f, r.width * 0.86f, r.height * 0.36f);
        s = Sprite.Create(tex, crop, new Vector2(0.5f, 0.5f), 100f);
        s.name = prefab.name + " (art)";
        cropped[prefab] = s;
        return s;
    }

    // Picks a column count so every tile fits on screen without scrolling.
    void FitGrid()
    {
        var grid = contentParent.GetComponent<GridLayoutGroup>();
        if (grid == null) grid = contentParent.gameObject.AddComponent<GridLayoutGroup>();
        var area = (RectTransform)contentParent;
        Canvas.ForceUpdateCanvases();
        float W = area.rect.width, H = area.rect.height;
        int n = Mathf.Max(1, tiles.Count);
        const float gap = 16f;

        int bestCols = 5; float bestW = 0f, bestH = 0f;
        for (int cols = 3; cols <= 8; cols++)
        {
            int rows = Mathf.CeilToInt(n / (float)cols);
            float w = (W - gap * (cols - 1)) / cols;
            float h = (H - gap * (rows - 1)) / rows;
            // Tiles look best about 1.05x as tall as wide.
            float useW = Mathf.Min(w, h / 1.05f);
            if (useW > bestW) { bestW = useW; bestH = useW * 1.05f; bestCols = cols; }
        }
        bestW = Mathf.Min(bestW, 260f); bestH = Mathf.Min(bestH, 275f);

        grid.cellSize = new Vector2(Mathf.Floor(bestW), Mathf.Floor(bestH));
        grid.spacing = new Vector2(gap, gap);
        grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        grid.constraintCount = bestCols;
        grid.childAlignment = TextAnchor.MiddleCenter;
        grid.startCorner = GridLayoutGroup.Corner.UpperLeft;
        grid.startAxis = GridLayoutGroup.Axis.Horizontal;
        grid.padding = new RectOffset(0, 0, 0, 0);
    }

    void UpdateDeckSizeText()
    {
        int count = deck.deckList.Count, max = Mathf.Max(1, deck.maxDeckSize);
        if (deckSizeText != null)
            deckSizeText.text = "DECK  <color=#FFC840>" + count + "</color> / " + max;
        if (capacityFill != null)
        {
            capacityFill.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(count / (float)max), 1f);
            capacityFill.color = count >= max ? Gold : new Color(0.35f, 0.65f, 1f);
        }
    }

    void HookButton(Button b, UnityEngine.Events.UnityAction action)
    {
        if (b == null) return;
        b.onClick.RemoveListener(action);
        b.onClick.AddListener(action);
    }

    void SetStatus(string msg)
    {
        deckHintShowing = false;
        if (statusText != null) statusText.text = msg;
    }

    // A "your deck isn't full" message: kept up to date as cards are added,
    // and cleared once the deck is full.
    bool deckHintShowing;
    void ShowDeckHint(string msg)
    {
        SetStatus(msg);
        deckHintShowing = true;
    }

    void UpdateDeckHint()
    {
        if (!deckHintShowing) return;
        if (DeckFull()) SetStatus("");
        else ShowDeckHint(FillDeckMessage());
    }

    string FillDeckMessage()
    {
        int count = deck != null ? deck.deckList.Count : 0, max = deck != null ? deck.maxDeckSize : 0;
        return "Fill your deck to ready up (" + count + " / " + max + ")";
    }

    // ---------- Ready up ----------

    Button readyButton;
    Image readyBack, readyKeyBack;
    TMP_Text readyLabel, readyKeyText;
    string shownReadyKey;
    float deckFlash;        // capacity bar flashes red when readying with a short deck
    float nextUnreadyTime;
    const float FlashTime = 0.6f;

    void Update()
    {
        UpdateReadyButton();

        if (deckFlash > 0f)
        {
            deckFlash = Mathf.Max(0f, deckFlash - Time.unscaledDeltaTime);
            if (capacityBack != null) capacityBack.color = Color.Lerp(CapacityBackColor, DeckShortColor, deckFlash / FlashTime);
        }

        if (!ReadyToggle.CanReadyNow()) return;

        // A ready player has to keep a full deck (MatchManager only checks it
        // when they ready up), so taking a card out un-readies them.
        if (deck != null && ReadyToggle.LocalIsReady() && !DeckFull() && Time.unscaledTime >= nextUnreadyTime)
        {
            nextUnreadyTime = Time.unscaledTime + 0.5f;   // give the server time to answer
            ReadyToggle.SetLocalReady(false);
            ShowDeckHint("Deck isn't full, so you're no longer ready");
        }

        // Typing a build name: R is just a letter.
        if (PauseMenu.paused || UITyping.IsTyping || MessagePopup.IsOpen) return;
        if (KeyBindings.Pressed(GameAction.Ready)) ToggleReady();
    }

    bool DeckFull() => deck != null && deck.deckList.Count >= deck.maxDeckSize;

    void ToggleReady()
    {
        if (!ReadyToggle.CanReadyNow()) return;

        if (ReadyToggle.LocalIsReady())
        {
            ReadyToggle.SetLocalReady(false);
            return;
        }
        if (!DeckFull())
        {
            ShowDeckHint(FillDeckMessage());
            deckFlash = FlashTime;
            return;
        }
        ReadyToggle.SetLocalReady(true);
    }

    // The server only turns a ready request down for a short deck.
    void OnReadyRejected(string message)
    {
        ShowDeckHint(message);
        deckFlash = FlashTime;
    }

    // Shows the server-confirmed state: "Ready Up", gold "Ready", and dimmed
    // while the deck isn't full yet. The key cap follows the binding.
    void UpdateReadyButton()
    {
        if (readyButton == null) return;

        bool show = ReadyToggle.CanReadyNow();
        if (readyButton.gameObject.activeSelf != show) readyButton.gameObject.SetActive(show);
        if (!show) return;

        bool ready = ReadyToggle.LocalIsReady();
        bool usable = ready || DeckFull();
        readyLabel.text = ready ? "Ready" : "Ready Up";
        readyLabel.color = ready ? Gold : new Color(1f, 1f, 1f, usable ? 1f : 0.4f);
        readyBack.color = ready ? ReadyOnColor : ButtonColor;
        readyKeyBack.color = new Color(1f, 1f, 1f, usable ? 0.92f : 0.35f);

        string key = KeyBindings.KeyLabel(GameAction.Ready);
        if (key != shownReadyKey)
        {
            shownReadyKey = key;
            readyKeyText.text = key;
            // Key cap grows for long names ("Left Click"). With a short key the
            // label stays centred like Save / Delete; otherwise it fills the rest.
            float w = Mathf.Max(42f, readyKeyText.GetPreferredValues(key).x + 20f);
            readyKeyBack.rectTransform.sizeDelta = new Vector2(w, 42f);
            float right = 16f + w + 8f;
            float left = w <= 60f ? right : 16f;
            readyLabel.rectTransform.offsetMin = new Vector2(left, 0f);
            readyLabel.rectTransform.offsetMax = new Vector2(-right, 0f);
        }
    }

    const float ReadyButtonHeight = 60f;   // same as Save / Delete

    // Bottom of the sidebar: the bottom right of the shop, clear of the join
    // code banner that sits at the top of the screen while hosting.
    void BuildReadyButton(Transform sidebar)
    {
        Image back = NewImage("ReadyButton", sidebar, ButtonColor, 12f);
        var rt = back.rectTransform;
        Stretch(rt, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(20, 16), new Vector2(-20, 16 + ReadyButtonHeight));

        readyBack = back;
        readyButton = back.gameObject.AddComponent<Button>();
        readyButton.targetGraphic = back;
        readyButton.onClick.AddListener(ToggleReady);

        readyLabel = NewText("Label", rt, 28, Color.white, FontStyles.Bold);
        Stretch(readyLabel.rectTransform, Vector2.zero, Vector2.one, new Vector2(66, 0), new Vector2(-66, 0));

        // Key cap on the right: a white key with dark text, like the boxes on
        // the Key Bindings page. (The hover card goes left of the label.)
        readyKeyBack = NewImage("Key", rt, Color.white, 8f);
        var k = readyKeyBack.rectTransform;
        k.anchorMin = k.anchorMax = k.pivot = new Vector2(1f, 0.5f);
        k.anchoredPosition = new Vector2(-16f, 0f);
        k.sizeDelta = new Vector2(42f, 42f);
        readyKeyText = NewText("Text", k, 24, new Color(0.12f, 0.12f, 0.15f), FontStyles.Bold);
        Stretch(readyKeyText.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

        // (ButtonHoverInflate adds the same hover grow and spinning card as
        // Save / Delete by itself.)
        shownReadyKey = null;
    }

    // ---------- Saved builds (unchanged behaviour) ----------

    void RebuildBuildsDropdown(string select)
    {
        if (buildsDropdown == null) return;

        buildNames = DeckSaveStore.Names();

        // Entry 0 is the placeholder, real builds start at index 1
        var options = new List<string> { Placeholder };
        options.AddRange(buildNames);

        buildsDropdown.onValueChanged.RemoveListener(OnBuildPicked);
        buildsDropdown.ClearOptions();
        buildsDropdown.AddOptions(options);

        int index = select != null ? buildNames.IndexOf(select) + 1 : 0;
        buildsDropdown.SetValueWithoutNotify(Mathf.Max(0, index));
        buildsDropdown.RefreshShownValue();
        buildsDropdown.onValueChanged.AddListener(OnBuildPicked);

        if (deleteButton != null) deleteButton.interactable = buildNames.Count > 0;
    }

    string SelectedBuildName()
    {
        if (buildsDropdown == null) return null;
        int i = buildsDropdown.value - 1;   // minus the placeholder
        return (i >= 0 && i < buildNames.Count) ? buildNames[i] : null;
    }

    // Fires when the player picks a build from the dropdown
    void OnBuildPicked(int index)
    {
        if (index <= 0) return;   // placeholder
        LoadBuild();
    }

    void SaveBuild()
    {
        if (deck == null) return;

        string n = buildNameInput != null ? buildNameInput.text.Trim() : "";
        if (string.IsNullOrEmpty(n)) n = "Build " + (buildNames.Count + 1);

        bool overwrote = buildNames.Contains(n);
        DeckSaveStore.Save(n, deck.deckList);
        RebuildBuildsDropdown(n);
        SetStatus(overwrote ? "Overwrote \"" + n + "\"" : "Saved \"" + n + "\"");
    }

    void LoadBuild()
    {
        string n = SelectedBuildName();
        if (n == null || inventory == null || deck == null) return;

        var saved = DeckSaveStore.Get(n);
        if (saved == null) return;

        // Look cards up from what the player actually owns
        var byName = new Dictionary<string, GameObject>();
        var owned = new Dictionary<GameObject, int>();
        foreach (var entry in inventory.entries)
        {
            byName[entry.cardPrefab.name] = entry.cardPrefab;
            owned[entry.cardPrefab] = entry.quantity;
        }

        deck.deckList.Clear();
        var used = new Dictionary<GameObject, int>();
        int skipped = 0;

        foreach (string id in saved.cards)
        {
            if (byName.TryGetValue(id, out GameObject prefab))
            {
                used.TryGetValue(prefab, out int soFar);
                if (soFar < owned[prefab] && deck.deckList.Count < deck.maxDeckSize)
                {
                    deck.deckList.Add(prefab);
                    used[prefab] = soFar + 1;
                    continue;
                }
            }
            skipped++;   // no longer owned, over quantity, or over deck size
        }

        deckChanged = true;
        Refresh();   // updates tiles and reports the new deck size
        SetStatus(skipped > 0 ? "Loaded \"" + n + "\" (" + skipped + " cards skipped)" : "Loaded \"" + n + "\"");
    }

    void DeleteBuild()
    {
        string n = SelectedBuildName();
        if (n == null) return;

        DeckSaveStore.Delete(n);
        RebuildBuildsDropdown(null);
        SetStatus("Deleted \"" + n + "\"");
    }

    // ---------- Layout (built once, in code) ----------

    static readonly Color Gold = new Color(1f, 0.78f, 0.25f);
    static readonly Color PanelColor = new Color(0.07f, 0.08f, 0.11f, 0.94f);
    static readonly Color SidebarColor = new Color(1f, 1f, 1f, 0.05f);
    static readonly Color TileColor = new Color(0.14f, 0.15f, 0.2f, 1f);
    static readonly Color TileInDeckColor = new Color(0.2f, 0.19f, 0.15f, 1f);
    static readonly Color CostColor = new Color(0.2f, 0.45f, 0.95f, 1f);
    static readonly Color ButtonColor = new Color(1f, 1f, 1f, 0.14f);
    static readonly Color FieldColor = new Color(0f, 0f, 0f, 0.45f);
    static readonly Color CapacityBackColor = new Color(1f, 1f, 1f, 0.1f);
    static readonly Color DeckShortColor = new Color(1f, 0.35f, 0.3f, 0.6f);
    static readonly Color ReadyOnColor = new Color(1f, 0.78f, 0.25f, 0.22f);

    RectTransform layout, shopRoot, canvasRT;
    Image capacityFill, capacityBack;

    void BuildLayout()
    {
        if (layout != null) return;

        Canvas canvas = GetComponentInParent<Canvas>();
        if (canvas == null) return;
        canvasRT = (RectTransform)canvas.rootCanvas.transform;

        // The shop's top object (the one DeckStation turns on and off).
        Transform top = transform;
        while (top.parent != null && top.parent != canvasRT) top = top.parent;
        shopRoot = (RectTransform)top;

        // Remember the old containers so they can be hidden once emptied.
        Transform oldScroll = contentParent.parent != null && contentParent.parent.parent != null
            ? contentParent.parent.parent : null;   // DeckBuilder -> Viewport -> Scroll View
        Transform oldSavePanel = saveButton != null ? saveButton.transform.parent : null;

        // Full-screen layer, kept the size of the canvas (see LateUpdate).
        var layoutGo = new GameObject("DeckBuilderLayout", typeof(RectTransform));
        layout = (RectTransform)layoutGo.transform;
        layout.SetParent(shopRoot, false);
        layout.SetAsLastSibling();
        FitToCanvas();

        Image dim = NewImage("Dim", layout, new Color(0f, 0f, 0f, 0.45f), 0f);
        Stretch(dim.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

        Image panel = NewImage("Panel", layout, PanelColor, 26f);
        Stretch(panel.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        panel.rectTransform.sizeDelta = new Vector2(1720, 900);
        var fitter = panel.gameObject.AddComponent<PanelFitter>();
        fitter.canvas = canvasRT;

        // Header: title on the left, capacity on the right
        TMP_Text title = NewText("Title", panel.transform, 46, Gold, FontStyles.Bold);
        title.alignment = TextAlignmentOptions.Left;
        title.characterSpacing = 6;
        title.text = "DECK SHOP";
        Stretch(title.rectTransform, new Vector2(0f, 1f), new Vector2(0.5f, 1f), new Vector2(36, -86), new Vector2(0, -20));

        Image barBack = NewImage("CapacityBar", panel.transform, CapacityBackColor, 9f);
        capacityBack = barBack;
        Stretch(barBack.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), Vector2.zero, Vector2.zero);
        barBack.rectTransform.pivot = new Vector2(1f, 1f);
        barBack.rectTransform.sizeDelta = new Vector2(420, 18);
        barBack.rectTransform.anchoredPosition = new Vector2(-36, -66);
        capacityFill = NewImage("Fill", barBack.transform, Gold, 9f);
        Stretch(capacityFill.rectTransform, Vector2.zero, new Vector2(0f, 1f), Vector2.zero, Vector2.zero);

        if (deckSizeText != null)
        {
            var rt = deckSizeText.rectTransform;
            rt.SetParent(panel.transform, false);
            rt.localScale = Vector3.one; rt.localRotation = Quaternion.identity;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1f, 1f);
            rt.sizeDelta = new Vector2(420, 40);
            rt.anchoredPosition = new Vector2(-36, -22);
            deckSizeText.fontSize = 30; deckSizeText.enableAutoSizing = false;
            deckSizeText.fontStyle = FontStyles.Bold;
            deckSizeText.alignment = TextAlignmentOptions.Right;
            deckSizeText.color = Color.white;
            deckSizeText.richText = true;
            deckSizeText.gameObject.SetActive(true);
        }

        // Card grid on the left
        var gridArea = new GameObject("Cards", typeof(RectTransform)).GetComponent<RectTransform>();
        gridArea.SetParent(panel.transform, false);
        Stretch(gridArea, Vector2.zero, Vector2.one, new Vector2(36, 30), new Vector2(-440, -110));

        var content = (RectTransform)contentParent;
        content.SetParent(gridArea, false);
        content.localScale = Vector3.one; content.localRotation = Quaternion.identity;
        content.pivot = new Vector2(0.5f, 0.5f);
        Stretch(content, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        var sizeFitter = content.GetComponent<ContentSizeFitter>();
        if (sizeFitter != null) Destroy(sizeFitter);
        var contentImage = content.GetComponent<Image>();
        if (contentImage != null) contentImage.enabled = false;

        // Sidebar on the right: saved builds
        Image side = NewImage("Sidebar", panel.transform, SidebarColor, 18f);
        Stretch(side.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-404, 30), new Vector2(-36, -110));

        TMP_Text sideTitle = NewText("Header_Builds", side.transform, 28, Gold, FontStyles.Bold);
        sideTitle.characterSpacing = 4;
        sideTitle.text = "SAVED BUILDS";
        PlaceTop(sideTitle.rectTransform, 24, 40);

        float y = 84;
        TMP_Text nameLabel = NewText("NameLabel", side.transform, 22, new Color(1f, 1f, 1f, 0.7f), FontStyles.Bold);
        nameLabel.alignment = TextAlignmentOptions.Left;
        nameLabel.text = "Build name";
        PlaceTop(nameLabel.rectTransform, y, 28); y += 32;
        if (buildNameInput != null) { MoveControl(buildNameInput.gameObject, side.transform, y, 56, FieldColor, 24); y += 72; }
        if (saveButton != null) { MoveControl(saveButton.gameObject, side.transform, y, 60, ButtonColor, 28); y += 90; }

        TMP_Text loadLabel = NewText("LoadLabel", side.transform, 22, new Color(1f, 1f, 1f, 0.7f), FontStyles.Bold);
        loadLabel.alignment = TextAlignmentOptions.Left;
        loadLabel.text = "Load a build";
        PlaceTop(loadLabel.rectTransform, y, 28); y += 32;
        if (buildsDropdown != null) { MoveControl(buildsDropdown.gameObject, side.transform, y, 56, FieldColor, 24); StyleDropdownList(buildsDropdown); y += 72; }
        if (deleteButton != null) { MoveControl(deleteButton.gameObject, side.transform, y, 60, ButtonColor, 28); y += 80; }

        if (statusText != null)
        {
            var rt = statusText.rectTransform;
            rt.SetParent(side.transform, false);
            rt.localScale = Vector3.one; rt.localRotation = Quaternion.identity;
            PlaceTop(rt, y, 70);
            statusText.fontSize = 22; statusText.enableAutoSizing = false;
            statusText.alignment = TextAlignmentOptions.Center;
            statusText.color = new Color(0.75f, 0.9f, 1f);
            statusText.textWrappingMode = TextWrappingModes.Normal;
            statusText.gameObject.SetActive(true);
        }

        // Ready up button at the very bottom, with the hint just above it.
        BuildReadyButton(side.transform);

        float hintBottom = 16 + ReadyButtonHeight + 10;
        TMP_Text hint = NewText("Hint", side.transform, 20, new Color(1f, 1f, 1f, 0.45f), FontStyles.Italic);
        hint.textWrappingMode = TextWrappingModes.Normal;
        hint.text = "Hover a card to see what it does. Walk away from the station to close.";
        Stretch(hint.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(20, hintBottom), new Vector2(-20, hintBottom + 62));

        // Hide the old containers now that their contents have moved.
        if (oldScroll != null && oldScroll != shopRoot && !layout.IsChildOf(oldScroll)) oldScroll.gameObject.SetActive(false);
        if (oldSavePanel != null && oldSavePanel != shopRoot && !layout.IsChildOf(oldSavePanel)) oldSavePanel.gameObject.SetActive(false);
    }

    // Keeps the full-screen layer matching the canvas, whatever the shop's own
    // RectTransform size is.
    void LateUpdate()
    {
        FitToCanvas();
        // Re-fit the tiles if the card area changed size (window resized).
        if (contentParent != null && tiles.Count > 0)
        {
            Vector2 size = ((RectTransform)contentParent).rect.size;
            if ((size - lastGridSize).sqrMagnitude > 1f) { lastGridSize = size; FitGrid(); }
        }
    }
    Vector2 lastGridSize;

    void FitToCanvas()
    {
        if (layout == null || canvasRT == null) return;
        layout.anchorMin = layout.anchorMax = layout.pivot = new Vector2(0.5f, 0.5f);
        Vector3 s = shopRoot.lossyScale, c = canvasRT.lossyScale;
        float sx = s.x != 0f ? c.x / s.x : 1f, sy = s.y != 0f ? c.y / s.y : 1f;
        layout.localScale = new Vector3(sx, sy, 1f);
        layout.sizeDelta = canvasRT.rect.size;
        layout.position = canvasRT.position;
    }

    // Shrinks the main panel to fit smaller screens.
    class PanelFitter : MonoBehaviour
    {
        public RectTransform canvas;
        void LateUpdate()
        {
            if (canvas == null) return;
            var rt = (RectTransform)transform;
            Vector2 c = canvas.rect.size;
            rt.sizeDelta = new Vector2(Mathf.Min(1720f, c.x - 80f), Mathf.Min(900f, c.y - 80f));
        }
    }

    void MoveControl(GameObject go, Transform parent, float top, float height, Color bg, float fontSize)
    {
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        rt.localScale = Vector3.one; rt.localRotation = Quaternion.identity;
        PlaceTop(rt, top, height);
        go.SetActive(true);

        var img = go.GetComponent<Image>();
        if (img != null) { RoundedUISprite.Apply(img, 12f); img.color = bg; }

        // Text inside the control (button label, input text, dropdown label)
        foreach (var t in go.GetComponentsInChildren<TMP_Text>(true))
        {
            if (t.transform.parent != null && t.transform.parent.name == "Item") continue;   // dropdown list items
            t.enableAutoSizing = false;
            t.fontSize = fontSize;
            t.color = new Color(1f, 1f, 1f, t.color.a);
            if (go.GetComponent<Button>() != null) { t.fontStyle = FontStyles.Bold; t.alignment = TextAlignmentOptions.Center; }
        }
    }

    // The opened list of a dropdown is built from its Template, so make the
    // template's rows as big as the closed dropdown and style it like the shop.
    static void StyleDropdownList(TMP_Dropdown dd)
    {
        const float RowH = 50f;
        const int VisibleRows = 5;

        RectTransform template = dd.template;
        if (template == null) return;

        template.sizeDelta = new Vector2(template.sizeDelta.x, RowH * VisibleRows + 12f);
        var bg = template.GetComponent<Image>();
        if (bg != null) { RoundedUISprite.Apply(bg, 12f); bg.color = new Color(0.1f, 0.11f, 0.15f, 0.98f); }

        var scroll = template.GetComponent<ScrollRect>();
        if (scroll != null) scroll.scrollSensitivity = RowH;

        Toggle item = template.GetComponentInChildren<Toggle>(true);
        if (item == null) return;
        var itemRt = (RectTransform)item.transform;
        itemRt.sizeDelta = new Vector2(itemRt.sizeDelta.x, RowH);

        // Content holds one row in the template; the dropdown clones it per option.
        var content = itemRt.parent as RectTransform;
        if (content != null) content.sizeDelta = new Vector2(content.sizeDelta.x, RowH + 8f);

        var colors = item.colors;
        colors.normalColor = new Color(1f, 1f, 1f, 0f);
        colors.highlightedColor = new Color(1f, 0.78f, 0.25f, 0.25f);
        colors.selectedColor = new Color(1f, 0.78f, 0.25f, 0.15f);
        colors.pressedColor = new Color(1f, 0.78f, 0.25f, 0.4f);
        colors.colorMultiplier = 1f;
        item.colors = colors;

        if (item.targetGraphic is Image itemBg) { itemBg.color = Color.white; RoundedUISprite.Apply(itemBg, 8f); }

        if (item.graphic != null)
        {
            var check = item.graphic.rectTransform;
            check.anchorMin = check.anchorMax = new Vector2(0f, 0.5f);
            check.pivot = new Vector2(0.5f, 0.5f);
            check.sizeDelta = new Vector2(24f, 24f);
            check.anchoredPosition = new Vector2(22f, 0f);
            item.graphic.color = new Color(1f, 0.78f, 0.25f);
        }

        TMP_Text label = dd.itemText != null ? dd.itemText : item.GetComponentInChildren<TMP_Text>(true);
        if (label != null)
        {
            label.enableAutoSizing = false;
            label.fontSize = 24;
            label.color = Color.white;
            label.alignment = TextAlignmentOptions.MidlineLeft;
            var lr = label.rectTransform;
            lr.anchorMin = new Vector2(0f, 0f);
            lr.anchorMax = new Vector2(1f, 1f);
            lr.offsetMin = new Vector2(44f, 2f);
            lr.offsetMax = new Vector2(-12f, -2f);
        }
    }

    static void PlaceTop(RectTransform rt, float top, float height)
    {
        rt.anchorMin = new Vector2(0f, 1f);
        rt.anchorMax = new Vector2(1f, 1f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.offsetMin = new Vector2(20f, -top - height);
        rt.offsetMax = new Vector2(-20f, -top);
    }

    // ---------- small UI helpers ----------

    static Image NewImage(string name, Transform parent, Color color, float radius)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var img = go.GetComponent<Image>();
        img.color = color;
        if (radius > 0f) RoundedUISprite.Apply(img, radius);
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

    static Button NewButton(string name, Transform parent, string label, Vector2 anchor, Vector2 pos)
    {
        Image img = NewImage(name, parent, ButtonColor, 10f);
        var rt = img.rectTransform;
        rt.anchorMin = rt.anchorMax = anchor;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(44, 44);
        rt.anchoredPosition = pos;
        var b = img.gameObject.AddComponent<Button>();
        b.targetGraphic = img;
        var colors = b.colors;
        colors.disabledColor = new Color(1f, 1f, 1f, 0.3f);
        b.colors = colors;
        TMP_Text t = NewText("Text", img.transform, 34, Color.white, FontStyles.Bold);
        t.text = label;
        Stretch(t.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, new Vector2(0, 2));
        return b;
    }

    static void Stretch(RectTransform rt, Vector2 min, Vector2 max, Vector2 offMin, Vector2 offMax)
    {
        rt.anchorMin = min; rt.anchorMax = max;
        rt.offsetMin = offMin; rt.offsetMax = offMax;
    }
}
