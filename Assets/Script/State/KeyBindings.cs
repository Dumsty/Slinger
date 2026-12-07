using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

/// <summary>
/// Everything the player can rebind in Settings > Key Bindings.
/// (Esc, the 1-7 card keys, the mouse wheel and mouse look stay fixed.)
/// </summary>
public enum GameAction
{
    MoveForward,
    MoveBack,
    MoveLeft,
    MoveRight,
    Jump,
    Crouch,
    PlayCard,
    Melee,
    Ready,
}

/// <summary>
/// The key (or mouse button) for each GameAction, saved in PlayerPrefs so it
/// sticks between launches. Gameplay scripts ask this instead of hard-coding
/// keys, e.g. if (KeyBindings.Pressed(GameAction.Jump)) ...
///
/// Giving an action a key that another action already uses swaps the two, so
/// no key ever does two things. The arrow keys always move as well, unless
/// the player has bound one of them to something else.
/// The ControlsMenu screen is the UI for changing these.
/// </summary>
public static class KeyBindings
{
    struct Binding
    {
        public readonly string label;
        public readonly KeyCode defaultKey;
        public Binding(string label, KeyCode defaultKey) { this.label = label; this.defaultKey = defaultKey; }
    }

    // One entry per GameAction, in the same order.
    static readonly Binding[] bindings =
    {
        new Binding("Move Forward", KeyCode.W),
        new Binding("Move Back", KeyCode.S),
        new Binding("Move Left", KeyCode.A),
        new Binding("Move Right", KeyCode.D),
        new Binding("Jump", KeyCode.Space),
        new Binding("Crouch / Slide", KeyCode.C),
        new Binding("Play Card", KeyCode.Mouse0),
        new Binding("Melee", KeyCode.F),
        new Binding("Ready Up", KeyCode.R),
    };

    const string PrefsPrefix = "Key_";   // e.g. "Key_Jump" = "Space"

    static KeyCode[] keys;
    static KeyCode[] Keys
    {
        get
        {
            if (keys == null) Load();
            return keys;
        }
    }

    /// <summary>Fires whenever a binding changes, so on-screen key hints can update.</summary>
    public static event Action Changed;

    public static int Count => bindings.Length;

    // ---------- reading input ----------

    /// <summary>The key is held down this frame.</summary>
    public static bool Held(GameAction action) => Input.GetKey(Get(action));

    /// <summary>The key went down this frame.</summary>
    public static bool Pressed(GameAction action) => Input.GetKeyDown(Get(action));

    /// <summary>
    /// Movement keys as x = right/left and y = forward/back, each -1, 0 or 1
    /// (the same values the old "Horizontal"/"Vertical" axes gave).
    /// </summary>
    public static Vector2 Move()
    {
        float x = Dir(GameAction.MoveRight, KeyCode.RightArrow) - Dir(GameAction.MoveLeft, KeyCode.LeftArrow);
        float y = Dir(GameAction.MoveForward, KeyCode.UpArrow) - Dir(GameAction.MoveBack, KeyCode.DownArrow);
        return new Vector2(x, y);
    }

    static float Dir(GameAction action, KeyCode arrow)
    {
        bool arrowHeld = Input.GetKey(arrow) && !IsBound(arrow);
        return Held(action) || arrowHeld ? 1f : 0f;
    }

    // ---------- reading / changing bindings ----------

    public static KeyCode Get(GameAction action) => Keys[(int)action];

    public static KeyCode Default(GameAction action) => bindings[(int)action].defaultKey;

    /// <summary>Plain-English name of the action, e.g. "Crouch / Slide".</summary>
    public static string Label(GameAction action) => bindings[(int)action].label;

    /// <summary>Name of the action's current key, e.g. "Space" or "Left Click".</summary>
    public static string KeyLabel(GameAction action) => KeyName(Get(action));

    public static bool IsBound(KeyCode key)
    {
        if (key == KeyCode.None) return false;
        foreach (KeyCode k in Keys)
            if (k == key) return true;
        return false;
    }

    /// <summary>
    /// Gives the action a new key and saves it. If another action was using
    /// that key, the two swap keys; that action is returned in swappedWith.
    /// </summary>
    public static bool Set(GameAction action, KeyCode key, out GameAction swappedWith)
    {
        swappedWith = action;
        KeyCode old = Get(action);
        if (old == key) return false;

        bool swapped = false;
        for (int i = 0; i < Keys.Length; i++)
        {
            if (i == (int)action || Keys[i] != key) continue;
            Keys[i] = old;
            swappedWith = (GameAction)i;
            swapped = true;
        }

        Keys[(int)action] = key;
        Save();
        Changed?.Invoke();
        return swapped;
    }

    public static void ResetToDefaults()
    {
        for (int i = 0; i < bindings.Length; i++) Keys[i] = bindings[i].defaultKey;
        Save();
        Changed?.Invoke();
    }

    /// <summary>
    /// Why a key can't be bound (it already does something that can't be
    /// changed), or null if it can.
    /// </summary>
    public static string WhyReserved(KeyCode key)
    {
        if (key == KeyCode.Escape) return "Esc opens the pause menu.";
        if (key >= KeyCode.Alpha1 && key <= KeyCode.Alpha7) return "1 to 7 pick cards from your hand.";
        return null;
    }

    // Every key and mouse button a player could press (no joystick buttons),
    // for the "press a key" prompt to check.
    static KeyCode[] pressable;
    public static KeyCode[] PressableKeys
    {
        get
        {
            if (pressable != null) return pressable;
            var list = new List<KeyCode>();
            foreach (KeyCode k in Enum.GetValues(typeof(KeyCode)))
                if (k != KeyCode.None && k < KeyCode.JoystickButton0 && !list.Contains(k)) list.Add(k);
            pressable = list.ToArray();
            return pressable;
        }
    }

    // ---------- saving ----------

    static void Load()
    {
        keys = new KeyCode[bindings.Length];
        for (int i = 0; i < bindings.Length; i++)
        {
            keys[i] = bindings[i].defaultKey;
            string saved = PlayerPrefs.GetString(PrefsPrefix + (GameAction)i, "");
            if (saved.Length > 0 && Enum.TryParse(saved, out KeyCode k) && k != KeyCode.None)
                keys[i] = k;
        }
    }

    static void Save()
    {
        for (int i = 0; i < Keys.Length; i++)
            PlayerPrefs.SetString(PrefsPrefix + (GameAction)i, Keys[i].ToString());
        PlayerPrefs.Save();
    }

    // ---------- key names ----------

    /// <summary>Short, readable name for a key, e.g. "W", "Left Shift", "Mouse 4".</summary>
    public static string KeyName(KeyCode key)
    {
        switch (key)
        {
            case KeyCode.None: return "None";
            case KeyCode.Mouse0: return "Left Click";
            case KeyCode.Mouse1: return "Right Click";
            case KeyCode.Mouse2: return "Middle Click";
            case KeyCode.Return: return "Enter";
            case KeyCode.KeypadEnter: return "Num Enter";
            case KeyCode.LeftControl: return "Left Ctrl";
            case KeyCode.RightControl: return "Right Ctrl";
            case KeyCode.LeftWindows: return "Left Win";
            case KeyCode.RightWindows: return "Right Win";
            case KeyCode.UpArrow: return "Up Arrow";
            case KeyCode.DownArrow: return "Down Arrow";
            case KeyCode.LeftArrow: return "Left Arrow";
            case KeyCode.RightArrow: return "Right Arrow";
            case KeyCode.Numlock: return "Num Lock";
            case KeyCode.BackQuote: return "`";
            case KeyCode.Minus: return "-";
            case KeyCode.Equals: return "=";
            case KeyCode.LeftBracket: return "[";
            case KeyCode.RightBracket: return "]";
            case KeyCode.Backslash: return "\\";
            case KeyCode.Semicolon: return ";";
            case KeyCode.Quote: return "'";
            case KeyCode.Comma: return ",";
            case KeyCode.Period: return ".";
            case KeyCode.Slash: return "/";
            case KeyCode.KeypadPeriod: return "Num .";
            case KeyCode.KeypadDivide: return "Num /";
            case KeyCode.KeypadMultiply: return "Num *";
            case KeyCode.KeypadMinus: return "Num -";
            case KeyCode.KeypadPlus: return "Num +";
            case KeyCode.KeypadEquals: return "Num =";
        }
        if (key >= KeyCode.Alpha0 && key <= KeyCode.Alpha9) return ((int)(key - KeyCode.Alpha0)).ToString();
        if (key >= KeyCode.Keypad0 && key <= KeyCode.Keypad9) return "Num " + (int)(key - KeyCode.Keypad0);
        if (key >= KeyCode.Mouse3 && key <= KeyCode.Mouse6) return "Mouse " + ((int)(key - KeyCode.Mouse0) + 1);
        return SplitWords(key.ToString());   // "LeftShift" -> "Left Shift", "F5" -> "F5"
    }

    static string SplitWords(string s)
    {
        var sb = new StringBuilder(s.Length + 4);
        for (int i = 0; i < s.Length; i++)
        {
            if (i > 0 && char.IsUpper(s[i]) && char.IsLower(s[i - 1])) sb.Append(' ');
            sb.Append(s[i]);
        }
        return sb.ToString();
    }
}
