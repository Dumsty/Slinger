using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// Styles the text in the settings menus (main menu and in-game):
///  - every label, value and heading is bold, and
///  - the gold section headings (DISPLAY, CONTROLS, AUDIO, named "Header_...")
///    get a black outline so they're easier to read.
/// Other menus are left as they are.
///
/// Runs by itself: a hidden helper finds the settings panels (the
/// "SettingsMainMenu" panel and SettingsMenu.settingsUI) a few times a second,
/// so it also covers panels and dropdown lists that appear later.
/// </summary>
public class UITextOutline : MonoBehaviour
{
    // Heading outline thickness (TextMeshPro units, 0-1).
    public static float HeadingOutlineWidth = 0.2f;
    // How much fatter the heading letters are drawn (TextMeshPro face dilate, 0-1).
    // Pushes the letter edge outwards so the outline sits outside the letter
    // instead of eating into it.
    public static float HeadingThickness = 0.45f;
    public static Color32 OutlineColor = new Color32(0, 0, 0, 255);

    const string MainMenuSettingsName = "SettingsMainMenu";
    const string HeadingPrefix = "Header_";
    const float ScanInterval = 0.3f;
    float nextScan;

    // One outlined copy per original font material, shared by all headings using it.
    static readonly Dictionary<Material, Material> outlined = new Dictionary<Material, Material>();
    static readonly HashSet<Material> ours = new HashSet<Material>();
    readonly List<Transform> roots = new List<Transform>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Create()
    {
        if (FindAnyObjectByType<UITextOutline>() != null) return;
        var go = new GameObject("[SettingsTextStyle]");
        go.hideFlags = HideFlags.HideInHierarchy;
        DontDestroyOnLoad(go);
        go.AddComponent<UITextOutline>();
    }

    void Update()
    {
        if (Time.unscaledTime < nextScan) return;
        nextScan = Time.unscaledTime + ScanInterval;

        // Looking for the panels is the slow part, so only do it every couple of seconds.
        roots.RemoveAll(r => r == null);
        if (Time.unscaledTime >= nextRootSearch) FindRoots();

        foreach (Transform root in roots)
            foreach (var text in root.GetComponentsInChildren<TextMeshProUGUI>(true))
                Style(text);
    }

    float nextRootSearch;

    void FindRoots()
    {
        nextRootSearch = Time.unscaledTime + 2f;
        roots.Clear();
        foreach (var sm in FindObjectsByType<SettingsMenu>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (sm.settingsUI != null) roots.Add(sm.settingsUI.transform);
        foreach (var t in FindObjectsByType<RectTransform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (t.name == MainMenuSettingsName && !roots.Contains(t)) roots.Add(t);
    }

    static void Style(TextMeshProUGUI t)
    {
        if ((t.fontStyle & FontStyles.Bold) == 0) t.fontStyle |= FontStyles.Bold;
        if (t.name.StartsWith(HeadingPrefix)) Outline(t);
    }

    static void Outline(TextMeshProUGUI t)
    {
        Material src = t.fontSharedMaterial;
        if (src == null || ours.Contains(src)) return;
        if (!src.HasProperty(ShaderUtilities.ID_OutlineWidth)) return;

        if (!outlined.TryGetValue(src, out Material m) || m == null)
        {
            m = new Material(src) { name = src.name + " (Heading Thick Outline)" };
            m.SetFloat(ShaderUtilities.ID_OutlineWidth, HeadingOutlineWidth);
            if (m.HasProperty(ShaderUtilities.ID_FaceDilate))
                m.SetFloat(ShaderUtilities.ID_FaceDilate, HeadingThickness);
            m.SetColor(ShaderUtilities.ID_OutlineColor, OutlineColor);
            m.EnableKeyword(ShaderUtilities.Keyword_Outline);
            outlined[src] = m;
            ours.Add(m);
        }
        t.fontSharedMaterial = m;
        t.UpdateMeshPadding();   // room for the thicker letters and outline, so they aren't clipped
    }
}
