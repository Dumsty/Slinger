using UnityEngine;
using Unity.Netcode;
using Unity.Services.Core;
using Unity.Services.Authentication;
using Unity.Services.Relay;
using Unity.Services.Relay.Models;
using Unity.Netcode.Transports.UTP;

/// <summary>
/// Handles Unity Relay + Netcode setup for hosting and joining a match
/// from the main menu. Traffic is relayed through Unity's servers, so
/// neither player ever sees the other's IP address.
/// </summary>
public class NetworkUI : MonoBehaviour
{
    public TMPro.TMP_InputField joinCodeInput;
    public TMPro.TMP_Text joinCodeDisplay;
    public TMPro.TMP_Text errorDisplay;
    public GameObject connectUI;
    public GameObject duelUI;
    public string gameSceneName = "Game";

    // Stored here so it can be read later (e.g. displayed on the in-game
    // pause menu) after this object's own UI has been hidden.
    public static string HostJoinCode = "";

    async void Start()
    {
        // The code is typed into the Enter Code popup now (JoinCodePopup),
        // so the old box on the Duel panel is hidden.
        if (joinCodeInput != null) joinCodeInput.gameObject.SetActive(false);

        await UnityServices.InitializeAsync();
        if (!AuthenticationService.Instance.IsSignedIn)
            await AuthenticationService.Instance.SignInAnonymouslyAsync();
    }

    public async void Host()
    {
        try
        {
            await EnsureCleanNetworkState();

            Allocation allocation = await RelayService.Instance.CreateAllocationAsync(2);
            string joinCode = await RelayService.Instance.GetJoinCodeAsync(allocation.AllocationId);
            HostJoinCode = joinCode;
            if (joinCodeDisplay != null) joinCodeDisplay.text = "Code: " + joinCode;

            NetworkManager.Singleton.GetComponent<UnityTransport>().SetRelayServerData(
                allocation.RelayServer.IpV4, (ushort)allocation.RelayServer.Port,
                allocation.AllocationIdBytes, allocation.Key, allocation.ConnectionData);

            NetworkManager.Singleton.StartHost();

            // Only the host/server triggers the scene load - Netcode's
            // scene manager pulls any connected clients along with it.
            NetworkManager.Singleton.SceneManager.LoadScene(gameSceneName, UnityEngine.SceneManagement.LoadSceneMode.Single);
            CloseMenus();
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("Host failed: " + e);
            MessagePopup.Show("Couldn't Host", "Couldn't create a game. Check your internet connection and try again.");
        }
    }

    // How long to wait for the host to answer before giving up.
    const float JoinTimeoutSeconds = 15f;
    bool joining;

    // The Duel panel's "Join Game" button calls this: it opens the Enter Code
    // popup, and the popup's Join button calls JoinWithCode.
    public void Join()
    {
        if (joining) return;
        JoinCodePopup.Show(this);
    }

    public bool IsJoining => joining;

    // Tries to join the game with this code. Returns true once connected.
    // Every failure shows a MessagePopup explaining what went wrong.
    public async System.Threading.Tasks.Task<bool> JoinWithCode(string rawCode)
    {
        if (joining) return false;   // ignore double-clicks while a join is in progress

        // Joining someone else's game - a code left over from a session this
        // player hosted earlier no longer applies, so the pause menu
        // shouldn't show (or copy) it.
        HostJoinCode = "";

        string code = (rawCode ?? "").Trim().ToUpperInvariant();
        if (code.Length == 0)
        {
            MessagePopup.Show("No Code Entered", "Type the join code your friend sees on their screen, then press Join.");
            return false;
        }
        // Relay join codes are always 6 letters/numbers.
        if (code.Length != 6 || !System.Text.RegularExpressions.Regex.IsMatch(code, "^[A-Z0-9]+$"))
        {
            MessagePopup.Show("Invalid Code", "Join codes are 6 letters or numbers. Check the code and try again.");
            return false;
        }

        joining = true;
        try
        {
            await EnsureCleanNetworkState();

            JoinAllocation allocation = await RelayService.Instance.JoinAllocationAsync(code);

            NetworkManager.Singleton.GetComponent<UnityTransport>().SetRelayServerData(
                allocation.RelayServer.IpV4, (ushort)allocation.RelayServer.Port,
                allocation.AllocationIdBytes, allocation.Key, allocation.ConnectionData,
                allocation.HostConnectionData);

            // Only close the menu once we're actually connected, so a failed
            // connection leaves the player on the join screen with a popup.
            if (!NetworkManager.Singleton.StartClient())
            {
                MessagePopup.Show("Couldn't Connect", "Something went wrong starting the connection. Please try again.");
                return false;
            }
            // No scene load here - the host's LoadScene call above brings
            // this client along automatically once connected.
            bool connected = await WaitForConnection();
            if (connected)
            {
                CloseMenus();
                return true;
            }
            else
            {
                string reason = NetworkManager.Singleton != null ? NetworkManager.Singleton.DisconnectReason : "";
                if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
                    NetworkManager.Singleton.Shutdown();
                MessagePopup.Show("Couldn't Connect",
                    string.IsNullOrEmpty(reason)
                        ? "Found the game, but couldn't connect to the host. They may have left or their game may be full."
                        : "The host turned down the connection: " + reason);
                return false;
            }
        }
        catch (RelayServiceException e) when (e.Reason == RelayExceptionReason.JoinCodeNotFound ||
                                               e.Reason == RelayExceptionReason.InvalidRequest)
        {
            MessagePopup.Show("Game Not Found", "No game was found with the code \"" + code + "\". Check the code, or ask the host if their game is still open.");
            return false;
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("Join failed: " + e);
            MessagePopup.Show("Couldn't Connect", "Couldn't reach the game server. Check your internet connection and try again.");
            return false;
        }
        finally
        {
            joining = false;
        }
    }

    // Waits until this client is connected (true), or the connection fails
    // or times out (false).
    async System.Threading.Tasks.Task<bool> WaitForConnection()
    {
        NetworkManager nm = NetworkManager.Singleton;
        bool? result = null;

        void OnConnected(ulong id) { if (id == nm.LocalClientId) result = true; }
        void OnDisconnected(ulong id) { if (!nm.IsConnectedClient) result = false; }
        void OnTransportFailure() { result = false; }

        nm.OnClientConnectedCallback += OnConnected;
        nm.OnClientDisconnectCallback += OnDisconnected;
        nm.OnTransportFailure += OnTransportFailure;
        try
        {
            float giveUpAt = Time.realtimeSinceStartup + JoinTimeoutSeconds;
            while (result == null)
            {
                if (nm.IsConnectedClient) return true;
                if (Time.realtimeSinceStartup > giveUpAt) return false;
                await System.Threading.Tasks.Task.Yield();
            }
            return result.Value;
        }
        finally
        {
            nm.OnClientConnectedCallback -= OnConnected;
            nm.OnClientDisconnectCallback -= OnDisconnected;
            nm.OnTransportFailure -= OnTransportFailure;
        }
    }

    // Guards against "Can't start while listening" - if NetworkManager is
    // still listening from a previous session (e.g. a prior solo/duel that
    // didn't shut down cleanly), StartHost()/StartClient() silently no-op
    // with just a console warning instead of throwing, which left stale
    // player/match state behind on intermittent occasions. Forcing a clean
    // shutdown first guarantees Host()/Join() always start fresh.
    async System.Threading.Tasks.Task EnsureCleanNetworkState()
    {
        if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
        {
            NetworkManager.Singleton.Shutdown();
            while (NetworkManager.Singleton.ShutdownInProgress)
                await System.Threading.Tasks.Task.Yield();
        }
    }

    void CloseMenus()
    {
        if (connectUI != null) connectUI.SetActive(false);
        if (duelUI != null) duelUI.SetActive(false);
    }

}