using System.Collections;
using UnityEngine;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;

/// <summary>
/// Starts a local-only host session (127.0.0.1, no Relay) for solo
/// practice. Waits for the game scene to actually finish loading before
/// entering solo mode - calling EnterSoloMode() immediately after
/// LoadScene() would run before MatchManager exists in the new scene.
///
/// Solo picks a free local port each time instead of always using 7777,
/// so it can't fail because something else (another Unity window, a
/// build of the game, or a session that didn't close cleanly) is still
/// holding that port.
/// </summary>
public class SoloMode : MonoBehaviour
{
    public GameObject connectUI;
    public string gameSceneName = "Game";

    bool starting;

    public void StartSolo()
    {
        if (!starting) StartCoroutine(StartSoloRoutine());
    }

    IEnumerator StartSoloRoutine()
    {
        starting = true;
        NetworkManager nm = NetworkManager.Singleton;
        if (nm == null)
        {
            MessagePopup.Show("Couldn't Start Solo", "The network manager is missing from this scene.");
            starting = false;
            yield break;
        }

        // Solo has no join code - clear any left over from a session this
        // player hosted earlier, so the pause menu doesn't show (or copy) it.
        NetworkUI.HostJoinCode = "";

        // Close any session that's still running (e.g. a failed join or a
        // previous game that didn't shut down cleanly) before starting a new one.
        if (nm.IsListening || nm.ShutdownInProgress)
        {
            if (nm.IsListening) nm.Shutdown();
            while (nm.ShutdownInProgress) yield return null;
        }

        nm.GetComponent<UnityTransport>().SetConnectionData("127.0.0.1", FindFreeLocalPort());
        ConnectionGate.Install(nm);
        ConnectionGate.SetRequestedName(nm, LocalUsername.Requested);

        if (!nm.StartHost() || nm.SceneManager == null)
        {
            if (nm.IsListening) nm.Shutdown();
            MessagePopup.Show("Couldn't Start Solo", "Something went wrong starting the practice session. Please try again.");
            starting = false;
            yield break;
        }

        nm.SceneManager.OnLoadComplete += OnGameSceneLoaded;
        nm.SceneManager.LoadScene(gameSceneName, UnityEngine.SceneManagement.LoadSceneMode.Single);
        if (connectUI != null) connectUI.SetActive(false);
        starting = false;
    }

    void OnGameSceneLoaded(ulong clientId, string sceneName, UnityEngine.SceneManagement.LoadSceneMode loadSceneMode)
    {
        if (sceneName != gameSceneName) return;
        NetworkManager.Singleton.SceneManager.OnLoadComplete -= OnGameSceneLoaded;
        MatchManager.Singleton?.EnterSoloMode();
    }

    // Asks the operating system for a UDP port nobody is using right now.
    static ushort FindFreeLocalPort()
    {
        try
        {
            using (var probe = new System.Net.Sockets.UdpClient(
                       new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, 0)))
            {
                return (ushort)((System.Net.IPEndPoint)probe.Client.LocalEndPoint).Port;
            }
        }
        catch
        {
            return 7777;
        }
    }
}
