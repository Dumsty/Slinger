using UnityEngine;
using TMPro;

/// <summary>
/// The username box on the main menu's Duel screen. Loads the saved name,
/// stops characters that aren't allowed from being typed, and shows right
/// away whether the name is OK (and if not, why) in statusText. Valid
/// names are saved for next launch when the player leaves the box.
///
/// This check is only for the player's convenience: the server checks the
/// name again (PlayerName), so a modified game can't skip it.
/// </summary>
public class UsernameInput : MonoBehaviour
{
    public TMP_InputField input;
    public TMP_Text statusText;

    [Tooltip("Status text color while the name is fine (or empty).")]
    public Color hintColor = new Color(1f, 1f, 1f, 0.8f);

    [Tooltip("Status text color while the name can't be used.")]
    public Color errorColor = new Color(1f, 0.45f, 0.45f, 1f);

    void Awake()
    {
        if (input == null) input = GetComponent<TMP_InputField>();
        if (input == null) return;

        input.characterLimit = UsernameRules.MaxLength;
        input.onValidateInput = ValidateCharacter;
        input.SetTextWithoutNotify(LocalUsername.Requested);
        input.onValueChanged.AddListener(OnValueChanged);
        input.onEndEdit.AddListener(OnEndEdit);
        ShowStatus(input.text);
    }

    void OnDestroy()
    {
        if (input == null) return;
        input.onValueChanged.RemoveListener(OnValueChanged);
        input.onEndEdit.RemoveListener(OnEndEdit);
    }

    // Returning '\0' drops the character, so only letters, numbers, spaces
    // and - _ . can be typed or pasted.
    char ValidateCharacter(string text, int charIndex, char addedChar)
    {
        return UsernameRules.IsAllowedCharacter(addedChar) ? addedChar : '\0';
    }

    void OnValueChanged(string text)
    {
        LocalUsername.Requested = text;
        ShowStatus(text);
    }

    void OnEndEdit(string text)
    {
        string cleaned;
        UsernameProblem problem = UsernameRules.Check(text, out cleaned);
        if (problem == UsernameProblem.None || problem == UsernameProblem.Empty)
        {
            LocalUsername.Requested = cleaned;
            LocalUsername.Save(cleaned);
            if (cleaned != text) input.SetTextWithoutNotify(cleaned);
        }
        ShowStatus(input.text);
    }

    void ShowStatus(string text)
    {
        if (statusText == null) return;

        string cleaned;
        UsernameProblem problem = UsernameRules.Check(text, out cleaned);
        switch (problem)
        {
            case UsernameProblem.None:
                statusText.text = "Other players will see you as " + cleaned;
                statusText.color = hintColor;
                break;
            case UsernameProblem.Empty:
                statusText.text = "Pick a username (or leave it blank to be \"Player 1\", \"Player 2\"...)";
                statusText.color = hintColor;
                break;
            default:
                statusText.text = UsernameRules.Describe(problem);
                statusText.color = errorColor;
                break;
        }
    }
}
