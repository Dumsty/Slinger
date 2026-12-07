using System.Text;
using Unity.Netcode;

/// <summary>
/// Decides who may connect to a hosted game (Netcode connection approval).
/// The host turns away a player when:
///  - the game already has two players (it's a 1v1), or
///  - the joining player's username isn't allowed (UsernameRules).
/// The joining player sends their username with the connection request,
/// and gets the reason back as the disconnect reason, which the Join flow
/// shows in a popup.
///
/// Install() must run on every copy of the game before it hosts, joins or
/// starts solo, because Netcode refuses to connect two games whose
/// "connection approval" setting doesn't match.
/// </summary>
public static class ConnectionGate
{
    public const int MaxPlayers = 2;

    public static void Install(NetworkManager nm)
    {
        if (nm == null) return;
        nm.NetworkConfig.ConnectionApproval = true;
        nm.ConnectionApprovalCallback = Approve;
    }

    /// <summary>Puts our username in the connection request (call before StartClient/StartHost).</summary>
    public static void SetRequestedName(NetworkManager nm, string username)
    {
        if (nm == null) return;
        nm.NetworkConfig.ConnectionData = Encoding.UTF8.GetBytes(UsernameRules.Clean(username ?? ""));
    }

    /// <summary>
    /// The problem with the local username that should stop this player from
    /// hosting or joining, or None. An empty name is fine (they become "Player N").
    /// </summary>
    public static UsernameProblem LocalUsernameProblem()
    {
        UsernameProblem p = UsernameRules.Check(LocalUsername.Requested);
        return p == UsernameProblem.Empty ? UsernameProblem.None : p;
    }

    /// <summary>Shows a popup and returns false if the local username can't be used online.</summary>
    public static bool CheckLocalUsername()
    {
        UsernameProblem p = LocalUsernameProblem();
        if (p == UsernameProblem.None) return true;
        MessagePopup.Show("Change Your Username", UsernameRules.Describe(p) + " Change it on this screen, then try again.");
        return false;
    }

    static void Approve(NetworkManager.ConnectionApprovalRequest request, NetworkManager.ConnectionApprovalResponse response)
    {
        NetworkManager nm = NetworkManager.Singleton;
        response.CreatePlayerObject = true;
        response.Pending = false;

        // The host's own player (also solo practice) is always let in.
        if (nm == null || request.ClientNetworkId == NetworkManager.ServerClientId)
        {
            response.Approved = true;
            return;
        }

        if (nm.ConnectedClientsIds.Count >= MaxPlayers)
        {
            Reject(response, "That game is already full.");
            return;
        }

        string requested = "";
        try
        {
            if (request.Payload != null && request.Payload.Length > 0 && request.Payload.Length <= 256)
                requested = Encoding.UTF8.GetString(request.Payload);
        }
        catch { requested = ""; }

        UsernameProblem problem = UsernameRules.Check(requested);
        if (problem != UsernameProblem.None && problem != UsernameProblem.Empty)
        {
            Reject(response, "Your username isn't allowed. Pick a different one and try again.");
            return;
        }

        response.Approved = true;
    }

    static void Reject(NetworkManager.ConnectionApprovalResponse response, string reason)
    {
        response.Approved = false;
        response.CreatePlayerObject = false;
        response.Reason = reason;
    }
}
