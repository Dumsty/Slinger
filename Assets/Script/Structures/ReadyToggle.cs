using UnityEngine;
using Unity.Netcode;
using TMPro;

/// <summary>
/// Ready/Unready prompt shown in the lobby (or solo, before practicing).
/// Press R to toggle. Reads the server-confirmed ready state from
/// MatchManager rather than tracking it locally, so a rejected ready
/// request (e.g. incomplete deck) can't desync the displayed text.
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

        MatchManager mm = MatchManager.Singleton;
        bool showing = mm.phase.Value == MatchPhase.Lobby
                    || mm.phase.Value == MatchPhase.Countdown
                    || (mm.phase.Value == MatchPhase.Solo && !mm.soloPracticing.Value);

        label.gameObject.SetActive(showing);
        if (!showing) return;

        bool isReady = mm.IsClientReady(NetworkManager.Singleton.LocalClientId);
        label.text = isReady ? "Ready" : "Unready";

        if (PauseMenu.paused || DeckStation.editingDeck) return;

        if (Input.GetKeyDown(KeyCode.R))
            Toggle(!isReady);
    }

    public void Toggle(bool ready)
    {
        if (MatchManager.Singleton == null || NetworkManager.Singleton == null) return;
        MatchManager.Singleton.SetReady(NetworkManager.Singleton.LocalClientId, ready);
    }

    // Called via MatchManager's ClientRpc when a ready request is rejected
    // (currently: deck isn't full).
    public static void ShowRejectionMessage(string message)
    {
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