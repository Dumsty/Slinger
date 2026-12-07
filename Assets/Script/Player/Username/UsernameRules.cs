using System.Text;

/// <summary>Why a username can't be used (None = it's fine).</summary>
public enum UsernameProblem : byte
{
    None,
    Empty,              // nothing typed: the player gets the default "Player N" name (not an error)
    TooShort,
    TooLong,
    BadCharacters,
    NoLettersOrNumbers,
    Blocked,            // contains a slur or cuss word (see UsernameBlocklist.txt)
    Taken,              // only used by PlayerName: someone in the match already has it
}

/// <summary>
/// What makes a username acceptable. The same check runs in three places:
/// the menu (UsernameInput, for instant feedback), the server (PlayerName,
/// before anyone else sees the name) and every client again when it shows
/// a name, so a modified game can't get a bad name onto other screens.
/// </summary>
public static class UsernameRules
{
    public const int MinLength = 3;
    public const int MaxLength = 16;

    /// <summary>The characters allowed besides A-Z, a-z and 0-9.</summary>
    public const string AllowedSymbols = " -_.";

    public static bool IsAllowedCharacter(char c)
    {
        return (c >= 'a' && c <= 'z')
            || (c >= 'A' && c <= 'Z')
            || (c >= '0' && c <= '9')
            || AllowedSymbols.IndexOf(c) >= 0;
    }

    /// <summary>Trims spaces off both ends and squeezes runs of spaces down to one.</summary>
    public static string Clean(string raw)
    {
        if (string.IsNullOrEmpty(raw)) return "";

        var sb = new StringBuilder(raw.Length);
        bool pendingSpace = false;
        foreach (char c in raw)
        {
            if (char.IsWhiteSpace(c))
            {
                pendingSpace = sb.Length > 0;
                continue;
            }
            if (pendingSpace)
            {
                sb.Append(' ');
                pendingSpace = false;
            }
            sb.Append(c);
        }
        return sb.ToString();
    }

    public static UsernameProblem Check(string raw)
    {
        string cleaned;
        return Check(raw, out cleaned);
    }

    /// <summary>
    /// Checks a username. <paramref name="cleaned"/> is the version to use
    /// if it passes (see <see cref="Clean"/>).
    /// </summary>
    public static UsernameProblem Check(string raw, out string cleaned)
    {
        cleaned = Clean(raw);
        if (cleaned.Length == 0) return UsernameProblem.Empty;
        if (cleaned.Length > MaxLength) return UsernameProblem.TooLong;

        bool hasLetterOrNumber = false;
        foreach (char c in cleaned)
        {
            if (!IsAllowedCharacter(c)) return UsernameProblem.BadCharacters;
            if (AllowedSymbols.IndexOf(c) < 0) hasLetterOrNumber = true;
        }

        if (cleaned.Length < MinLength) return UsernameProblem.TooShort;
        if (!hasLetterOrNumber) return UsernameProblem.NoLettersOrNumbers;
        if (UsernameFilter.Shared.IsBlocked(cleaned)) return UsernameProblem.Blocked;
        return UsernameProblem.None;
    }

    /// <summary>A short explanation to show the player.</summary>
    public static string Describe(UsernameProblem problem)
    {
        switch (problem)
        {
            case UsernameProblem.TooShort: return "Usernames need at least " + MinLength + " characters.";
            case UsernameProblem.TooLong: return "Usernames can have at most " + MaxLength + " characters.";
            case UsernameProblem.BadCharacters: return "Only letters, numbers, spaces, dashes, underscores and dots are allowed.";
            case UsernameProblem.NoLettersOrNumbers: return "Usernames need at least one letter or number.";
            case UsernameProblem.Blocked: return "That username isn't allowed - please pick another.";
            case UsernameProblem.Taken: return "Someone in this match already has that username.";
            default: return "";
        }
    }

    /// <summary>
    /// The name used when a player hasn't picked one (or theirs was
    /// rejected): "Player 1" for the host, "Player 2" for the first player
    /// to join, and so on.
    /// </summary>
    public static string DefaultName(ulong clientId)
    {
        return clientId == ulong.MaxValue ? "Player" : "Player " + (clientId + 1);
    }
}
