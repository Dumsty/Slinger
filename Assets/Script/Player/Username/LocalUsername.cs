using UnityEngine;

/// <summary>
/// The username this player asks for when they host, join or start solo.
/// The menu's username box (UsernameInput) sets it, PlayerName sends it to
/// the server when the player spawns, and the last accepted name is saved
/// in PlayerPrefs so it's still there next launch.
/// </summary>
public static class LocalUsername
{
    private const string PrefsKey = "Username";

    private static string requested;

    /// <summary>What's typed in the username box (or the saved name, if the box hasn't been touched).</summary>
    public static string Requested
    {
        get
        {
            if (requested == null) requested = PlayerPrefs.GetString(PrefsKey, "");
            return requested;
        }
        set { requested = value ?? ""; }
    }

    /// <summary>Remembers a name for the next launch. Only call it with a name UsernameRules accepts (or "").</summary>
    public static void Save(string name)
    {
        PlayerPrefs.SetString(PrefsKey, name ?? "");
        PlayerPrefs.Save();
    }
}
