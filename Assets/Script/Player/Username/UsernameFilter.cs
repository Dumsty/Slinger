using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
#if UNITY_5_3_OR_NEWER
using UnityEngine;
#endif

/// <summary>
/// Finds slurs and cuss words in a username. The words come from
/// Resources/UsernameBlocklist.txt (next to this script), so the team can
/// add words without touching code - see the top of that file.
///
/// It sees through the usual dodges:
///  - capitals ("FuCk"), spaces or symbols between letters ("f u c k",
///    "f.u.c.k", "fu_ck") and stretched letters ("fuuuck");
///  - number and symbol swaps: 4/@ = a, 8 = b, ( = c, 3 = e, 6/9 = g,
///    # = h, 1/!/| = i or l, 0 = o, 5/$ = s, 7/+ = t, * = any vowel, plus
///    look-alike letters (capital I for l, k for c, v for u, q for g).
///
/// And it avoids blocking innocent names (the "Scunthorpe problem"):
///  - [whole words] entries such as "ass" only count as a whole word, so
///    "Class", "Assassin" and "BassPlayer" are fine but "Big Ass" and
///    "BigAss" aren't;
///  - [allowed] entries are innocent words that contain a blocked word
///    ("scunthorpe", "cocktail", "therapist"), so those don't count - unless
///    a capital letter picks the bad word out ("TheRapist");
///  - letters that run across two words only count when they make up those
///    whole words ("fu ck"), so "Push It" and "Pen Island" are fine.
///
/// It's meant for short text such as usernames. UsernameRules decides
/// everything else about a name (length, allowed characters).
/// </summary>
public sealed class UsernameFilter
{
    /// <summary>The word list's file name inside a Resources folder.</summary>
    public const string ResourceName = "UsernameBlocklist";

    // The matcher tracks its progress through a word in a 64-bit mask.
    private const int MaxWordLength = 60;

    // Stands in for letters from other alphabets: matches nothing on the list.
    private const string OtherLetter = "?";

    private static readonly string[] PlainLetters = BuildPlainLetters();

    private readonly List<string> anywhereWords = new List<string>();
    private readonly List<string> wholeWords = new List<string>();
    private readonly List<string> allowedWords = new List<string>();

    private static UsernameFilter shared;

    /// <summary>
    /// The filter built from Resources/UsernameBlocklist.txt, loaded the first
    /// time it's needed. Can be replaced (e.g. by tests).
    /// </summary>
    public static UsernameFilter Shared
    {
        get
        {
            if (shared == null) shared = LoadShared();
            return shared;
        }
        set { shared = value; }
    }

    public int AnywhereWordCount { get { return anywhereWords.Count; } }
    public int WholeWordCount { get { return wholeWords.Count; } }
    public int AllowedWordCount { get { return allowedWords.Count; } }

    // One character of the name, after removing spaces and symbols that
    // aren't standing in for a letter.
    private struct Unit
    {
        public string Letters;     // lowercase letters this character could stand for
        public bool StartsToken;   // first character after a space/symbol, or of the whole name
        public bool StartsPiece;   // StartsToken, or a capital right after a lowercase letter ("Big|Ass")
    }

    /// <summary>True if the text contains a blocked word.</summary>
    public bool IsBlocked(string text)
    {
        return FindBlockedWord(text) != null;
    }

    /// <summary>
    /// The list entry the text was blocked for, or null if it's clean.
    /// Useful when testing the list; don't show it to players.
    /// </summary>
    public string FindBlockedWord(string text)
    {
        Unit[] units = ToUnits(text);
        int n = units.Length;
        if (n == 0) return null;

        var ends = new List<int>(4);
        var allowedRanges = new List<int>(); // start/end pairs where an [allowed] word sits
        foreach (string word in allowedWords)
        {
            for (int start = 0; start < n; start++)
            {
                MatchEnds(word, units, start, ends);
                foreach (int end in ends)
                {
                    if (SpansTokens(units, start, end)) continue; // allowed words never stretch across a space
                    allowedRanges.Add(start);
                    allowedRanges.Add(end);
                }
            }
        }

        foreach (string word in anywhereWords)
        {
            for (int start = 0; start < n; start++)
            {
                MatchEnds(word, units, start, ends);
                foreach (int end in ends)
                {
                    if (SpansTokens(units, start, end))
                    {
                        // Spread over several words, it only counts when it is
                        // exactly those words: "f u c k" and "fu ck" are blocked,
                        // "Push It" and "Pen Island" aren't.
                        if (units[start].StartsToken && IsTokenEnd(units, end)) return word;
                    }
                    else if (!IsExcused(units, start, end, allowedRanges))
                    {
                        return word;
                    }
                }
            }
        }

        foreach (string word in wholeWords)
        {
            for (int start = 0; start < n; start++)
            {
                if (!units[start].StartsPiece) continue;
                MatchEnds(word, units, start, ends);
                foreach (int end in ends)
                {
                    if (end == n || units[end].StartsPiece) return word;
                }
            }
        }

        return null;
    }

    /// <summary>
    /// Builds a filter from the text of a word list (the format described at
    /// the top of UsernameBlocklist.txt).
    /// </summary>
    public static UsernameFilter Parse(string listText)
    {
        var filter = new UsernameFilter();
        if (string.IsNullOrEmpty(listText)) return filter;

        List<string> section = filter.anywhereWords;
        string[] lines = listText.Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i];
            int comment = line.IndexOf('#');
            if (comment >= 0) line = line.Substring(0, comment);
            line = line.Trim();
            if (line.Length == 0) continue;

            if (line.StartsWith("[") && line.EndsWith("]"))
            {
                string name = line.Substring(1, line.Length - 2).ToLowerInvariant();
                if (name.Contains("whole")) section = filter.wholeWords;
                else if (name.Contains("allow")) section = filter.allowedWords;
                else if (name.Contains("anywhere")) section = filter.anywhereWords;
                else
                {
                    Warn("line " + (i + 1) + ": unknown section " + line + " - its words count as [anywhere].");
                    section = filter.anywhereWords;
                }
                continue;
            }

            string word = ToPlainLetters(line);
            if (word.Length < 2 || word.Length > MaxWordLength)
            {
                Warn("line " + (i + 1) + ": \"" + line + "\" was skipped - entries need 2 to " + MaxWordLength + " letters.");
                continue;
            }
            if (!section.Contains(word)) section.Add(word);
        }

        return filter;
    }

    private static UsernameFilter LoadShared()
    {
#if UNITY_5_3_OR_NEWER
        TextAsset list = Resources.Load<TextAsset>(ResourceName);
        if (list == null)
        {
            Debug.LogError("UsernameFilter: Resources/" + ResourceName + ".txt is missing, so usernames aren't being checked for bad words.");
            return new UsernameFilter();
        }
        return Parse(list.text);
#else
        return new UsernameFilter();
#endif
    }

    private static void Warn(string message)
    {
#if UNITY_5_3_OR_NEWER
        Debug.LogWarning("UsernameBlocklist.txt " + message);
#endif
    }

    // Every way `word` can match the units starting at `start`, as end
    // positions (exclusive). Each letter of the word can use one or more
    // units in a row, so "fuuuck" matches "fuck" (but "as" doesn't match
    // "ass" - doubled letters still need two).
    private static void MatchEnds(string word, Unit[] units, int start, List<int> ends)
    {
        ends.Clear();
        if (start >= units.Length || units[start].Letters.IndexOf(word[0]) < 0) return;

        int length = word.Length;
        ulong done = 1UL << length;
        ulong active = 1UL << 1; // bit k: the first k letters are matched, the last unit used was word[k - 1]

        for (int i = start + 1; ; i++)
        {
            if ((active & done) != 0) ends.Add(i);
            if (i >= units.Length) return;

            string letters = units[i].Letters;
            ulong next = 0;
            for (int k = 1; k <= length; k++)
            {
                if ((active & (1UL << k)) == 0) continue;
                if (letters.IndexOf(word[k - 1]) >= 0) next |= 1UL << k;                    // same letter again
                if (k < length && letters.IndexOf(word[k]) >= 0) next |= 1UL << (k + 1);    // next letter
            }
            if (next == 0) return;
            active = next;
        }
    }

    private static bool SpansTokens(Unit[] units, int start, int end)
    {
        for (int i = start + 1; i < end; i++)
        {
            if (units[i].StartsToken) return true;
        }
        return false;
    }

    private static bool IsTokenEnd(Unit[] units, int end)
    {
        return end >= units.Length || units[end].StartsToken;
    }

    // A match inside an [allowed] word doesn't count - unless a capital
    // letter starts the bad word partway through it ("TheRapist").
    private static bool IsExcused(Unit[] units, int start, int end, List<int> allowedRanges)
    {
        for (int i = 0; i < allowedRanges.Count; i += 2)
        {
            int allowedStart = allowedRanges[i];
            int allowedEnd = allowedRanges[i + 1];
            if (allowedStart > start || end > allowedEnd) continue;
            if (start > allowedStart && units[start].StartsPiece) continue;
            return true;
        }
        return false;
    }

    private static Unit[] ToUnits(string text)
    {
        if (string.IsNullOrEmpty(text)) return new Unit[0];

        string normalized;
        try
        {
            // Splits accents off letters (e-acute -> "e" + accent) and turns
            // fancy forms (full-width letters, ligatures) into plain ones.
            normalized = text.Normalize(NormalizationForm.FormKD);
        }
        catch (ArgumentException)
        {
            normalized = text; // broken Unicode - check it as it is
        }

        var units = new List<Unit>(normalized.Length);
        bool newToken = true;
        char previous = '\0';
        foreach (char c in normalized)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;

            string letters = LettersFor(c);
            if (letters == null)
            {
                newToken = true;
                continue;
            }

            bool capitalAfterLowercase = char.IsUpper(c) && char.IsLower(previous);
            units.Add(new Unit
            {
                Letters = letters,
                StartsToken = newToken,
                StartsPiece = newToken || capitalAfterLowercase,
            });
            newToken = false;
            previous = c;
        }
        return units.ToArray();
    }

    // The lowercase letters a character could be standing in for, or null if
    // it just separates words (spaces, most punctuation).
    private static string LettersFor(char c)
    {
        if (c == 'I') return "il"; // a capital I looks like a lowercase l
        if (c == 'L') return "l";
        if (c >= 'A' && c <= 'Z') c = (char)(c + ('a' - 'A'));

        if (c >= 'a' && c <= 'z')
        {
            switch (c)
            {
                case 'l': return "li";
                case 'k': return "kc"; // "kunt"
                case 'v': return "vu"; // "fvck"
                case 'q': return "qg"; // "niqqa"
                default: return PlainLetters[c - 'a'];
            }
        }

        switch (c)
        {
            case '4': case '@': case '^': return "a";
            case '8': return "b";
            case '(': case '<': case '{': case '[': case '\u00A2': return "c"; // cent sign
            case '3': case '\u20AC': return "e";                              // euro sign
            case '6': return "gb";
            case '9': return "g";
            case '#': return "h";
            case '1': case '!': case '|': case '\u00A1': return "il";          // upside-down !
            case '0': return "o";
            case '5': case '$': case '\u00A7': return "s";                    // section sign
            case '7': case '+': return "t";
            case '2': return "z";
            case '*': return "aeiou"; // "f*ck", "sh*t"
        }

        // A letter or digit from another alphabet is still part of a word,
        // it just can't match anything on the (a-z) list.
        return char.IsLetterOrDigit(c) ? OtherLetter : null;
    }

    // List entries are plain letters: "F-U-C-K" means "fuck" and "a55" means "ass".
    private static string ToPlainLetters(string entry)
    {
        var sb = new StringBuilder(entry.Length);
        string normalized;
        try { normalized = entry.Normalize(NormalizationForm.FormKD); }
        catch (ArgumentException) { normalized = entry; }

        foreach (char c in normalized)
        {
            string letters = LettersFor(c);
            if (letters != null && letters[0] >= 'a' && letters[0] <= 'z') sb.Append(letters[0]);
        }
        return sb.ToString();
    }

    private static string[] BuildPlainLetters()
    {
        var letters = new string[26];
        for (int i = 0; i < 26; i++) letters[i] = ((char)('a' + i)).ToString();
        return letters;
    }
}
