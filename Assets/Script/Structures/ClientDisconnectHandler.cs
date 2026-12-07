using UnityEngine;
using Unity.Netcode;

/// <summary>
/// Automatically returns a non-host client to the main menu if they get
/// disconnected (e.g. the host closes the session). The host has their
/// own explicit QuitToMainMenu() flow, so this only reacts for clients.
/// Lives on a persistent object alongside NetworkManager.
/// </summary>
public class ClientDisconnectHandler : MonoBehaviour
{
    // The NetworkManager we're listening to. Hooked up lazily, because this
    // can be enabled before NetworkManager.Singleton is set.
    NetworkManager hooked;

    void OnEnable() { TryHook(); }
    void Start() { TryHook(); }
    void Update() { if (hooked == null) TryHook(); }

    void TryHook()
    {
        NetworkManager nm = NetworkManager.Singleton;
        if (nm == null || nm == hooked) return;
        Unhook();
        nm.OnClientDisconnectCallback += OnDisconnected;
        hooked = nm;
    }

    void Unhook()
    {
        if (hooked != null) hooked.OnClientDisconnectCallback -= OnDisconnected;
        hooked = null;
    }

    void OnDisable() { Unhook(); }

    void OnDisconnected(ulong clientId)
    {
        if (NetworkManager.Singleton == null || NetworkManager.Singleton.IsServer) return;

        // OnClientDisconnectCallback can fire for other clients too - only
        // react when it's this client that was disconnected.
        if (clientId != NetworkManager.Singleton.LocalClientId) return;

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        // Only when we were actually in the game: a refused or failed join
        // happens on the menu, where the Join popup explains what went wrong.
        if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == "MainMenu") return;

        UnityEngine.SceneManagement.SceneManager.LoadScene("MainMenu");
    }
}