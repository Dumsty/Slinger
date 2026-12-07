using System;
using UnityEngine;
using Unity.Netcode;
using TMPro;

/// <summary>
/// Ready/Unready prompt shown in the lobby (or solo, before practicing).
/// Press the Ready key (R unless rebound in Settings > Key Bindings) to
/// toggle. Reads the server-confirmed ready state from MatchManager rather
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

    void OnEnable() { activeInstance = this; }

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

        if (PauseMenu.paused || DeckStation.editingDeck || UITyping.IsTyping) return;

        if (KeyBindings.Pressed(GameAction.Ready))
            Toggle(!isReady);
    }

    public void Toggle(bool ready)
    {
        SetLocalReady(ready);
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
        if (activeInstance == null || activeInstance.messageText == null) return;
        activeInstance.messageText.text = message;
        activeInstance.messageTimer = 2.5f;
    }
}
