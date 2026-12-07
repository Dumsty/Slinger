using System.Collections.Generic;
using UnityEngine;
using Unity.Collections;
using Unity.Netcode;

/// <summary>
/// This player's username, shown to everyone: above their head (see
/// PlayerNameTag) and in the score and winner text.
///
/// Server-authoritative, like Health: when the player spawns, the owner
/// sends the name typed in the menu (LocalUsername) and the server checks it
/// with UsernameRules before anyone else sees it, so a modified game can't
/// push a bad name to other players. An empty or rejected name falls back
/// to the default "Player N", and a rejected player is told why. Every
/// client checks names again when showing them (DisplayName), so not even a
/// modified host can put a blocked word on someone else's screen.
/// </summary>
public class PlayerName : NetworkBehaviour
{
    [Tooltip("The name tag above this player's head (found automatically if left empty). Hidden on this player's own screen.")]
    public PlayerNameTag nameTag;

    [Tooltip("How long the \"your username was changed\" message stays on screen, in seconds.")]
    [Min(0f)] public float noticeDuration = 6f;

    // Written only by the server, and only with a name UsernameRules accepts
    // or the default "Player N".
    private NetworkVariable<FixedString32Bytes> syncedName = new NetworkVariable<FixedString32Bytes>();

    // Server-side spam guard: a client can change its name at most once a second.
    private float nextSubmitTime;
    private const float SubmitCooldown = 1f;

    // Every spawned player's PlayerName by owner client id, on every client,
    // so the score and winner text can look names up.
    private static readonly Dictionary<ulong, PlayerName> byClientId = new Dictionary<ulong, PlayerName>();

    // DisplayName cache: the name is only re-checked when it changes.
    private FixedString32Bytes checkedValue;
    private string checkedName;

    public string DefaultName
    {
        get { return UsernameRules.DefaultName(OwnerClientId); }
    }

    /// <summary>
    /// This player's name as it should be shown. If the synced name somehow
    /// fails UsernameRules (only possible with a modified host), the default
    /// "Player N" is shown instead.
    /// </summary>
    public string DisplayName
    {
        get
        {
            FixedString32Bytes value = syncedName.Value;
            if (checkedName == null || !value.Equals(checkedValue))
            {
                checkedValue = value;
                string cleaned;
                checkedName = UsernameRules.Check(value.ToString(), out cleaned) == UsernameProblem.None ? cleaned : DefaultName;
            }
            return checkedName;
        }
    }

    /// <summary>
    /// The name to show for a client id (e.g. MatchManager.clientAId), or
    /// that client's default name if their player isn't spawned.
    /// </summary>
    public static string NameFor(ulong clientId)
    {
        PlayerName player;
        if (byClientId.TryGetValue(clientId, out player) && player != null) return player.DisplayName;
        return UsernameRules.DefaultName(clientId);
    }

    public override void OnNetworkSpawn()
    {
        byClientId[OwnerClientId] = this;

        // Your own name would just float above your own camera.
        if (nameTag == null) nameTag = GetComponentInChildren<PlayerNameTag>(true);
        if (nameTag != null) nameTag.gameObject.SetActive(!IsOwner);

        if (IsServer) SetName(MakeUnique(DefaultName));
        if (IsOwner) SubmitNameServerRpc(LocalUsername.Requested);
    }

    public override void OnNetworkDespawn()
    {
        PlayerName current;
        if (byClientId.TryGetValue(OwnerClientId, out current) && current == this)
            byClientId.Remove(OwnerClientId);
    }

    // Only the owner can call this (ServerRpcs require ownership by default),
    // so a player can only ever name themselves.
    [ServerRpc]
    void SubmitNameServerRpc(string requested)
    {
        if (Time.unscaledTime < nextSubmitTime) return;
        nextSubmitTime = Time.unscaledTime + SubmitCooldown;

        string cleaned;
        UsernameProblem problem = UsernameRules.Check(requested, out cleaned);

        if (problem == UsernameProblem.None)
        {
            string unique = MakeUnique(cleaned);
            SetName(unique);
            if (unique != cleaned) NameNoticeClientRpc(UsernameProblem.Taken, unique, OwnerOnly());
            return;
        }

        string fallback = MakeUnique(DefaultName);
        SetName(fallback);
        if (problem != UsernameProblem.Empty) NameNoticeClientRpc(problem, fallback, OwnerOnly());
    }

    // Tells the owner why they didn't get the name they asked for.
    [ClientRpc]
    void NameNoticeClientRpc(UsernameProblem problem, string assignedName, ClientRpcParams rpcParams = default)
    {
        if (!IsOwner) return;

        string shown = UsernameRules.Check(assignedName) == UsernameProblem.None ? UsernameRules.Clean(assignedName) : DefaultName;
        string message = problem == UsernameProblem.Taken
            ? "Someone in this match already has that username, so you're " + shown + "."
            : UsernameRules.Describe(problem) + " For now you're " + shown + ".";

        Debug.Log("Username: " + message);
        ReadyToggle.ShowMessage(message, noticeDuration);
    }

    void SetName(string name)
    {
        syncedName.Value = new FixedString32Bytes(name);
    }

    ClientRpcParams OwnerOnly()
    {
        return new ClientRpcParams
        {
            Send = new ClientRpcSendParams { TargetClientIds = new ulong[] { OwnerClientId } }
        };
    }

    // Adds " 2", " 3"... if another player already has this name (ignoring
    // capitals), keeping it within UsernameRules.MaxLength.
    string MakeUnique(string name)
    {
        if (!IsTaken(name)) return name;

        for (int number = 2; number < 100; number++)
        {
            string suffix = " " + number;
            string stem = name.Length + suffix.Length > UsernameRules.MaxLength
                ? name.Substring(0, UsernameRules.MaxLength - suffix.Length).TrimEnd()
                : name;
            string candidate = stem + suffix;
            if (!IsTaken(candidate) && UsernameRules.Check(candidate) == UsernameProblem.None) return candidate;
        }
        return DefaultName;
    }

    bool IsTaken(string name)
    {
        foreach (KeyValuePair<ulong, PlayerName> entry in byClientId)
        {
            PlayerName other = entry.Value;
            if (other == null || other == this) continue;
            if (string.Equals(other.syncedName.Value.ToString(), name, System.StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }
}
