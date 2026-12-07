using UnityEngine;
using Unity.Netcode;
using System.Collections;

/// <summary>
/// In-game pause menu: Escape opens/closes it, or - if the player is
/// currently in the deck shop - closes the shop and opens pause instead,
/// remembering to return to the shop (not gameplay) on resume.
/// </summary>
public class PauseMenu : MonoBehaviour
{
    public GameObject pauseUI;
    public GameObject settingsUI;
    public GameObject hud;
    public GameObject deckBuilderUI;
    public static bool paused;

    [Tooltip("Optional. Leave empty and a 'Return to Lobby' button is made automatically by copying the Settings button.")]
    public UnityEngine.UI.Button returnToLobbyButton;

    // Tracks whether the current pause was triggered from inside the shop,
    // so Resume() knows whether to return to gameplay or back to the shop.
    private bool pausedFromShop;

    void Update()
    {
        if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsListening) return;
        // Esc while choosing a key on the Key Bindings page only cancels that.
        if (ControlsMenu.CapturingKey) return;
        if (Input.GetKeyDown(KeyCode.Escape))
        {
            if (DeckStation.editingDeck)
            {
                CloseShopAndPause();
            }
            else if (paused)
            {
                Resume();
            }
            else
            {
                Pause();
            }
        }
    }

    void CloseShopAndPause()
    {
        pausedFromShop = true;
        if (deckBuilderUI != null) deckBuilderUI.SetActive(false);
        DeckStation.editingDeck = false;
        Pause();
    }

    public void Pause()
    {
        paused = true;
        pauseUI.SetActive(true);
        UpdateReturnToLobbyButton();
        if (hud != null) hud.SetActive(false);
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    public void Resume()
    {
        paused = false;
        pauseUI.SetActive(false);
        settingsUI.SetActive(false);

        if (pausedFromShop)
        {
            // Re-open the shop instead of returning to normal gameplay -
            // cursor stays unlocked/visible, matching shop state.
            pausedFromShop = false;
            if (deckBuilderUI != null) deckBuilderUI.SetActive(true);
            DeckStation.editingDeck = true;
            if (hud != null) hud.SetActive(false);
        }
        else
        {
            if (hud != null) hud.SetActive(true);
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
    }

    public void OpenSettings()
    {
        settingsUI.SetActive(true);
        pauseUI.SetActive(false);
    }

    public void QuitToMainMenu()
    {
        paused = false;
        DeckStation.editingDeck = false;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        StartCoroutine(ShutdownAndReturnToMenu());
    }

    // Waits for NetworkManager.Shutdown() to fully complete before loading
    // the menu scene - loading immediately after calling Shutdown() can
    // race with Netcode still tearing down the old scene's network
    // objects, causing the two scenes' UI to briefly overlap.
    IEnumerator ShutdownAndReturnToMenu()
    {
        if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
        {
            NetworkManager.Singleton.Shutdown();
            while (NetworkManager.Singleton.ShutdownInProgress)
                yield return null;
        }

        UnityEngine.SceneManagement.SceneManager.LoadScene("MainMenu");
    }

    // ---------- Solo: Return to Lobby ----------

    // Only offered in solo mode while actually practicing - never in a
    // multiplayer match, and not when you're already standing in the lobby.
    bool CanReturnToLobby()
    {
        MatchManager mm = MatchManager.Singleton;
        return mm != null && mm.isSoloMode.Value && mm.phase.Value == MatchPhase.Solo && mm.soloPracticing.Value;
    }

    public void ReturnToLobby()
    {
        if (!CanReturnToLobby()) return;   // safety net: does nothing in multiplayer

        // Leave the pause menu (and the shop, if paused from it) and go back
        // to normal play, then let MatchManager reset the player.
        pausedFromShop = false;
        DeckStation.editingDeck = false;
        if (deckBuilderUI != null) deckBuilderUI.SetActive(false);
        Resume();

        MatchManager.Singleton.ReturnSoloToLobby();
    }

    // Original button positions, so they can be put back when the extra
    // button is hidden.
    RectTransform[] stackButtons;
    Vector2[] stackOriginalPos;

    void UpdateReturnToLobbyButton()
    {
        if (returnToLobbyButton == null) returnToLobbyButton = CreateReturnToLobbyButton();
        if (returnToLobbyButton == null) return;

        bool show = CanReturnToLobby();
        returnToLobbyButton.gameObject.SetActive(show);
        LayoutPauseButtons(show);
    }

    // Copies the existing Settings button so the new one looks the same.
    UnityEngine.UI.Button CreateReturnToLobbyButton()
    {
        if (pauseUI == null) return null;
        Transform template = pauseUI.transform.Find("Settings");
        if (template == null) return null;

        GameObject go = Instantiate(template.gameObject, template.parent, false);
        go.name = "Return To Lobby";
        go.transform.SetSiblingIndex(template.GetSiblingIndex() + 1);

        var btn = go.GetComponent<UnityEngine.UI.Button>();
        btn.onClick = new UnityEngine.UI.Button.ButtonClickedEvent();   // drop the copied "open settings" click
        btn.onClick.AddListener(ReturnToLobby);

        var rt = (RectTransform)go.transform;
        rt.sizeDelta = new Vector2(rt.sizeDelta.x * 1.35f, rt.sizeDelta.y);

        TMPro.TMP_Text label = go.GetComponentInChildren<TMPro.TMP_Text>(true);
        if (label != null)
        {
            float size = label.fontSize;
            label.text = "Return to Lobby";
            label.enableAutoSizing = true;
            label.fontSizeMax = size;
            label.fontSizeMin = size * 0.5f;
        }
        return btn;
    }

    // Spreads Resume / Settings / Return to Lobby / Quit evenly when the
    // extra button is showing; otherwise restores the original layout.
    void LayoutPauseButtons(bool withLobbyButton)
    {
        if (stackButtons == null)
        {
            string[] names = { "Resume", "Settings", "Quit" };
            stackButtons = new RectTransform[names.Length];
            stackOriginalPos = new Vector2[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                Transform t = pauseUI.transform.Find(names[i]);
                if (t == null) { stackButtons = null; return; }
                stackButtons[i] = (RectTransform)t;
                stackOriginalPos[i] = stackButtons[i].anchoredPosition;
            }
        }

        if (!withLobbyButton)
        {
            for (int i = 0; i < stackButtons.Length; i++)
                stackButtons[i].anchoredPosition = stackOriginalPos[i];
            return;
        }

        // Fit four buttons into the space the original three used.
        float top = stackOriginalPos[0].y;
        float bottom = stackOriginalPos[2].y;
        float x = stackOriginalPos[1].x;
        float step = (top - bottom) / 3f;
        RectTransform lobby = (RectTransform)returnToLobbyButton.transform;

        stackButtons[0].anchoredPosition = new Vector2(stackOriginalPos[0].x, top);
        stackButtons[1].anchoredPosition = new Vector2(x, top - step);
        lobby.anchoredPosition = new Vector2(x, top - step * 2f);
        stackButtons[2].anchoredPosition = new Vector2(stackOriginalPos[2].x, bottom);
    }

    public void Quit()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }
}