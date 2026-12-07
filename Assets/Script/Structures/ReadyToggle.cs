using System;
using UnityEngine;
using Unity.Netcode;
using TMPro;

/// <summary>
/// Ready/Unready prompt shown in the lobby (or solo, before practicing).
/// Press the Ready key (R unless rebound in Settings > Key Bindings) to
/// toggle; "Press R" shows under "Unready" as a reminder.
/// Reads the server-confirmed ready state from MatchManager rather
/// than tracking it locally, so a rejected ready request (e.g. incomplete
/// deck) can't desync the displayed text.
/// This lives in the HUD, which is hidden while the deck shop is open, so
/// the shop (DeckBuilderUI) has its own ready button; both use the static
/// helpers below.
/// Important: must live on a different, always-active object than label
/// itself - if attached directly to the object it hides, that would stop
/// this script's own Update() from ever running again.
/// </summary>
public class ReadyToggle : MonoBehaviour
{
    public TMP_Text label;
    public TMP_Text messageText;
    private float messageTimer;

    // Static so MatchManager's ClientRpc can show a rejection message
    // without needing a direct reference to this instance.
    private static ReadyToggle activeInstance;

    /// <summary>Fires on this client when the server turns down its ready request.</summary>
    public static event Action<string> Rejected;

    // A message sent before the HUD was up (e.g. PlayerName's username
    // notice, which can arrive while the game scene is still loading). It's
    // shown once a ReadyToggle is enabled, unless it's too old by then.
    private static string pendingMessage;
    private static float pendingDuration;
    private static float pendingExpiresAt;
    private const float PendingMessageLifetime = 15f;

    void OnEnable()
    {
        activeInstance = this;

        if (pendingMessage != null)
        {
            string message = pendingMessage;
            pendingMessage = null;
            if (Time.unscaledTime <= pendingExpiresAt) ShowMessage(message, pendingDuration);
        }
    }

    void Update()
    {
        if (messageText != null && messageTimer > 0)
        {
            messageTimer -= Time.deltaTime;
            if (messageTimer <= 0) messageText.text = "";
        }

        if (label == null || MatchManager.Singleton == null || NetworkManager.Singleton == null) return;

        bool showing = CanReadyNow();
        label.gameObject.SetActive(showing);
        if (!showing) return;

        bool isReady = LocalIsReady();
        label.text = isReady ? "Ready" : "Unready";
        UpdateKeyHint(isReady);

        if (PauseMenu.paused || DeckStation.editingDeck || UITyping.IsTyping) return;

        if (KeyBindings.Pressed(GameAction.Ready))
            Toggle(!isReady);
    }

    public void Toggle(bool ready)
    {
        SetLocalReady(ready);
    }

    // White "Press R" under "Unready" (it follows the Ready key if that's
    // rebound). Made in code as a child of the label, so it hides with it.
    private TMP_Text keyHint;
    private string shownKey;

    void UpdateKeyHint(bool isReady)
    {
        if (keyHint == null)
        {
            var go = new GameObject("PressKeyHint", typeof(RectTransform));
            go.layer = label.gameObject.layer;
            var rt = (RectTransform)go.transform;
            rt.SetParent(label.transform, false);
            rt.anchorMin = rt.anchorMax = Vector2.zero;   // the label's bottom-left corner
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(0f, -10f);  // clear of the "y" in Unready
            rt.sizeDelta = new Vector2(400f, 40f);

            keyHint = go.AddComponent<TextMeshProUGUI>();
            keyHint.font = label.font;
            keyHint.fontSharedMaterial = label.fontSharedMaterial;
            keyHint.fontSize = 30f;
            keyHint.fontStyle = FontStyles.Bold;
            keyHint.color = Color.white;
            keyHint.alignment = TextAlignmentOptions.TopLeft;
            keyHint.textWrappingMode = TextWrappingModes.NoWrap;
            keyHint.overflowMode = TextOverflowModes.Overflow;
            keyHint.raycastTarget = false;
        }

        if (keyHint.gameObject.activeSelf == isReady) keyHint.gameObject.SetActive(!isReady);

        string key = KeyBindings.KeyLabel(GameAction.Ready);
        if (key != shownKey)
        {
            shownKey = key;
            keyHint.text = "Press " + key;
        }
    }

    /// <summary>True while readying up means something: lobby, countdown, or the solo lobby.</summary>
    public static bool CanReadyNow()
    {
        MatchManager mm = MatchManager.Singleton;
        if (mm == null || NetworkManager.Singleton == null) return false;
        MatchPhase p = mm.phase.Value;
        return p == MatchPhase.Lobby || p == MatchPhase.Countdown
            || (p == MatchPhase.Solo && !mm.soloPracticing.Value);
    }

    /// <summary>The server-confirmed ready state of this player.</summary>
    public static bool LocalIsReady()
    {
        if (MatchManager.Singleton == null || NetworkManager.Singleton == null) return false;
        return MatchManager.Singleton.IsClientReady(NetworkManager.Singleton.LocalClientId);
    }

    /// <summary>Asks the server to (un)ready this player.</summary>
    public static void SetLocalReady(bool ready)
    {
        if (MatchManager.Singleton == null || NetworkManager.Singleton == null) return;
        MatchManager.Singleton.SetReady(NetworkManager.Singleton.LocalClientId, ready);
    }

    // Called via MatchManager's ClientRpc when a ready request is rejected
    // (currently: deck isn't full).
    public static void ShowRejectionMessage(string message)
    {
        Rejected?.Invoke(message);
        ShowMessage(message, 2.5f);
    }

    // Shows a message in the HUD's message line for `duration` seconds. If
    // the HUD isn't up yet, it's shown as soon as it is.
    public static void ShowMessage(string message, float duration)
    {
        if (activeInstance == null || activeInstance.messageText == null)
        {
            pendingMessage = message;
            pendingDuration = duration;
            pendingExpiresAt = Time.unscaledTime + PendingMessageLifetime;
            return;
        }

        activeInstance.messageText.text = message;
        activeInstance.messageTimer = duration;
    }
}