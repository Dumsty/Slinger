using UnityEngine;
using Unity.Netcode;

/// <summary>
/// Handles selecting and playing cards from the local player's hand:
/// number-key and scroll-wheel selection, visual fan layout, and playing
/// the active card with the Play Card key (left click unless rebound).
/// </summary>
public class SelectCard : NetworkBehaviour
{
    private const int HandSize = 7;

    public PlayerHand playerHand;
    private Deck deck;
    private PlayerInvisibility invisibility;
    private PlayerMana mana;

    // Index into playerHand.hand of the currently selected card, or -1 if none.
    public int activeSlot = -1;

    // The card currently raised in hand, or null. Read by PlayerMana's HUD
    // to show the selected card's cost.
    public Card SelectedCard =>
        playerHand != null && activeSlot >= 0 && activeSlot < playerHand.hand.Length
            ? playerHand.hand[activeSlot]
            : null;

    void Update()
    {
        if (!IsOwner) return;

        // Lazily resolve dependencies - these may not exist yet on the
        // frame this object spawns.
        if (playerHand == null) { playerHand = PlayerHand.Local(); return; }
        if (deck == null)
        {
            Hand h = Hand.Local();
            if (h != null) deck = h.deck;
            return;
        }
        if (invisibility == null) invisibility = GetComponent<PlayerInvisibility>();
        if (mana == null) mana = GetComponent<PlayerMana>();

        if (PauseMenu.paused) return;
        if (DeckStation.editingDeck) return;

        bool hasAnyCard = HasAnyCard();

        if (activeSlot == -1 && hasAnyCard)
            activeSlot = FindFirstOccupiedSlot();
        else if (!hasAnyCard)
            activeSlot = -1;

        HandleNumberKeySelection();

        if (hasAnyCard)
            HandleScrollSelection();

        LayoutHand();
        HandlePlayInput();
    }

    private bool HasAnyCard()
    {
        for (int i = 0; i < HandSize; i++)
            if (playerHand.hand[i] != null) return true;
        return false;
    }

    private int FindFirstOccupiedSlot()
    {
        for (int i = 0; i < HandSize; i++)
            if (playerHand.hand[i] != null) return i;
        return -1;
    }

    // Number keys select by visual position among occupied slots (e.g. "2"
    // selects the second card currently in hand), not by raw slot index.
    private void HandleNumberKeySelection()
    {
        for (int i = 0; i < HandSize; i++)
        {
            if (!Input.GetKeyDown(KeyCode.Alpha1 + i)) continue;

            int count = -1;
            for (int s = 0; s < HandSize; s++)
            {
                if (playerHand.hand[s] == null) continue;
                if (++count == i)
                {
                    activeSlot = s;
                    break;
                }
            }
        }
    }

    // Scrolls to the next occupied slot in either direction, wrapping
    // around, and bounded to at most HandSize steps so it can never loop
    // forever even if activeSlot starts at -1 or the hand is empty.
    private void HandleScrollSelection()
    {
        float scroll = Input.GetAxis("Mouse ScrollWheel");
        if (scroll == 0) return;

        int dir = scroll > 0 ? 1 : -1;
        int next = activeSlot;

        for (int step = 0; step < HandSize; step++)
        {
            next = (next + dir + HandSize) % HandSize;
            if (playerHand.hand[next] != null)
            {
                activeSlot = next;
                return;
            }
        }
    }

    // Arranges occupied cards in a fanned arc, raising and pulling the
    // active card slightly forward/up so it's visually distinct.
    private void LayoutHand()
    {
        Card[] active = System.Array.FindAll(playerHand.hand, c => c != null);
        if (active.Length == 0) return;

        float startX = -(active.Length - 1) * playerHand.cardSpacing / 2f;
        for (int i = 0; i < active.Length; i++)
        {
            float offsetFromCenter = startX + i * playerHand.cardSpacing;
            float t = Mathf.Clamp01(Mathf.Abs(offsetFromCenter) / (playerHand.cardSpacing * (active.Length / 2f) + 0.001f));
            float archY = playerHand.archHeight * playerHand.archCurve.Evaluate(t);
            float z = (playerHand.reverseFan ? (active.Length - 1 - i) : i) * playerHand.depthOffset;
            bool isActive = activeSlot != -1 && playerHand.hand[activeSlot] == active[i];

            active[i].transform.localPosition = new Vector3(
                offsetFromCenter,
                archY + (isActive ? selectedLift : 0f),
                isActive ? -0.1f : z);

            if (isActive) UpdateSelectedLift(active[i], archY);
        }
    }

    // ---------- How high the selected card rises ----------
    // The selected card rises at least MinLift, and more if needed so its
    // whole face (including the description at the bottom) is on screen,
    // whatever the screen size, aspect ratio or field of view.

    const float MinLift = 0.2f;
    [Tooltip("Where the bottom of the selected card sits relative to the bottom of the screen (0.02 = 2% of screen height above it, negative = slightly below it).")]
    public float selectedCardFaceGap = -0.05f;
    private float selectedLift = MinLift;
    private Card liftedCard;
    private Camera viewCam;

    void UpdateSelectedLift(Card card, float archY)
    {
        if (viewCam == null)
        {
            var camSetup = GetComponentInParent<PlayerCameraSetup>();
            viewCam = camSetup != null && camSetup.playerCamera != null ? camSetup.playerCamera : Camera.main;
            if (viewCam == null) return;
        }

        Transform hc = playerHand.handCenter;
        // Measure the printed face (the "Card Art" child) rather than the whole
        // card body, so the thick edges of the card don't make it rise too high.
        Transform face = card.transform.Find("Card Art");
        MeshFilter mf = face != null ? face.GetComponent<MeshFilter>() : card.GetComponent<MeshFilter>();
        if (hc == null || mf == null || mf.sharedMesh == null) return;

        // New card selected: start rising from the normal amount again.
        if (card != liftedCard) { liftedCard = card; selectedLift = MinLift; }

        // Where would the face's lowest point be on screen without any lift?
        // Uses the mesh's own corners (not a world-aligned box), so the answer
        // is the same whichever way the player is looking.
        Bounds b = mf.sharedMesh.bounds;
        Matrix4x4 toWorld = mf.transform.localToWorldMatrix;
        Vector3 undoLift = hc.TransformVector(0f, selectedLift, 0f);
        float lowestY = float.MaxValue, depth = 1f;
        for (int k = 0; k < 8; k++)
        {
            Vector3 local = new Vector3(
                (k & 1) == 0 ? b.min.x : b.max.x,
                (k & 2) == 0 ? b.min.y : b.max.y,
                (k & 4) == 0 ? b.min.z : b.max.z);
            Vector3 corner = toWorld.MultiplyPoint3x4(local) - undoLift;
            Vector3 vp = viewCam.WorldToViewportPoint(corner);
            if (vp.y < lowestY) { lowestY = vp.y; depth = Mathf.Max(0.05f, vp.z); }
        }

        // How far up (in metres, then in hand units) to bring it on screen.
        float viewHeightAtDepth = 2f * depth * Mathf.Tan(viewCam.fieldOfView * 0.5f * Mathf.Deg2Rad);
        float neededWorld = Mathf.Max(0f, selectedCardFaceGap - lowestY) * viewHeightAtDepth;
        float scale = Mathf.Max(0.0001f, hc.lossyScale.y);
        float target = Mathf.Clamp(neededWorld / scale, MinLift, 1.5f);

        // Ease towards it so it glides up instead of snapping.
        selectedLift = Mathf.Lerp(selectedLift, target, 1f - Mathf.Exp(-12f * Time.deltaTime));
    }

    // Plays the active card on left click, then re-selects a neighboring
    // occupied slot (preferring left) so selection doesn't jump to -1
    // unnecessarily. Blocked entirely while invisible, and the card stays
    // in hand if the player can't pay its mana cost.
    private void HandlePlayInput()
    {
        if (!KeyBindings.Pressed(GameAction.PlayCard)) return;   // left click unless rebound
        if (activeSlot == -1 || playerHand.hand[activeSlot] == null) return;
        if (invisibility != null && invisibility.IsInvisible) return;
        if (MatchManager.RoundFrozenNow()) return; // start-of-round countdown

        Card card = playerHand.hand[activeSlot];

        // Pays the cost up front. On failure PlayerMana flashes the HUD and
        // nothing is spent. (Without a PlayerMana, cards are free.)
        if (mana != null && !mana.TrySpend(card.manaCost)) return;

        int played = activeSlot;
        card.Play();
        playerHand.RemoveCard(activeSlot, deck);

        int left = played - 1;
        while (left >= 0 && playerHand.hand[left] == null) left--;

        int right = played + 1;
        while (right < HandSize && playerHand.hand[right] == null) right++;

        activeSlot = left >= 0 ? left : (right < HandSize ? right : -1);
    }
}