using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// One-click cleanup of BOTH settings menus (main menu and in-game pause).
/// Menu: Tools > Slingers > Tidy Settings Menus
///
/// Lays the settings out as the same clear, evenly spaced list in both:
///   SETTINGS
///   DISPLAY   Resolution / Fullscreen
///   CONTROLS  Mouse Sensitivity / Field of View
///   AUDIO     Master Volume
///   Back
/// The in-game menu was missing Resolution, Fullscreen and Volume, so they're
/// copied over from the main menu and hooked up to its SettingsMenu.
/// (The Key Bindings row under CONTROLS isn't saved in the scenes: ControlsMenu
/// adds it when the game runs, making room by moving these rows.)
/// Every control gets a plain-English label on the left, and sliders get
/// their current value shown on the right. Sizes are in 1920x1080 canvas
/// units and the canvas scales with the screen, so it looks the same on any
/// resolution or aspect ratio (4:3 up to ultrawide). Safe to run more than once.
/// To undo, revert Assets/Scenes/MainMenu.unity and Game.unity in git.
/// </summary>
public static class TidySettingsMenu
{
    const string MainMenuScenePath = "Assets/Scenes/MainMenu.unity";
    const string GameScenePath = "Assets/Scenes/Game.unity";
    const string MainMenuPanelName = "SettingsMainMenu";

    // Layout, in canvas units of the 1920x1080 reference resolution
    // (0,0 = screen centre). The root canvas scales this to any screen.
    // Everything spans about x -540..+480, so it fits screens as narrow as 4:3.
    const float ControlX = 140f;       // centre of the control column
    const float ControlWidth = 460f;
    const float LabelGap = 30f;        // space between label and control
    const float LabelWidth = 420f;
    const float LabelFont = 32f;
    const float ValueFont = 30f;
    const float HeaderFont = 32f;
    const float TitleFont = 60f;
    const float RowStep = 64f;         // distance between rows
    const float SectionGap = 76f;      // header to previous row
    static readonly Color HeaderColor = new Color(1f, 0.78f, 0.25f);  // warm gold
    static readonly Color ValueColor = new Color(0.9f, 0.9f, 0.9f);

    static float LeftEdge => ControlX - ControlWidth / 2f - LabelGap - LabelWidth;

    struct Controls
    {
        public TMP_Dropdown resolution;
        public Toggle fullscreen;
        public Slider sensitivity, fov, volume;
        public Button back;
    }

    [MenuItem("Tools/Slingers/Tidy Settings Menus")]
    public static void Run()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        string startScene = SceneManager.GetActiveScene().path;

        // --- Main menu ---
        Scene menu = EditorSceneManager.OpenScene(MainMenuScenePath, OpenSceneMode.Single);
        RectTransform menuPanel = FindInScene(menu, MainMenuPanelName) as RectTransform;
        if (menuPanel == null) { Fail("Couldn't find '" + MainMenuPanelName + "' in the MainMenu scene."); return; }
        Controls mc = FindByName(menuPanel);
        if (!Layout(menuPanel, mc)) return;
        EditorSceneManager.MarkSceneDirty(menu);
        EditorSceneManager.SaveScene(menu);

        // --- In-game (pause) settings ---
        // Keep the main menu open alongside so its controls can be copied.
        Scene game = EditorSceneManager.OpenScene(GameScenePath, OpenSceneMode.Additive);
        SettingsMenu sm = FindGameSettingsMenu(game);
        if (sm == null || sm.settingsUI == null)
        {
            Fail("Couldn't find the in-game SettingsMenu (with Settings UI set) in the Game scene.");
        }
        else
        {
            RectTransform gamePanel = (RectTransform)sm.settingsUI.transform;
            Controls gc = new Controls
            {
                sensitivity = sm.sensitivitySlider,
                fov = sm.fovSlider,
                volume = sm.volumeSlider,
                fullscreen = sm.fullscreenToggle,
                resolution = sm.resolutionDropdown,
            };
            Transform backT = gamePanel.Find("Back");
            gc.back = backT != null ? backT.GetComponent<Button>() : null;

            // Copy any controls the in-game menu is missing from the main menu.
            if (gc.resolution == null) gc.resolution = CopyControl(mc.resolution, gamePanel, "Resolution");
            if (gc.fullscreen == null) gc.fullscreen = CopyControl(mc.fullscreen, gamePanel, "FullscreenToggle");
            if (gc.volume == null) gc.volume = CopyControl(mc.volume, gamePanel, "Volume");

            Undo.RecordObject(sm, "Tidy Settings");
            sm.resolutionDropdown = gc.resolution;
            sm.fullscreenToggle = gc.fullscreen;
            sm.volumeSlider = gc.volume;
            PrefabUtility.RecordPrefabInstancePropertyModifications(sm);
            EditorUtility.SetDirty(sm);

            // Same control sizes as the main menu, so both menus look alike.
            MatchSize(gc.sensitivity, mc.sensitivity);
            MatchSize(gc.fov, mc.fov);
            MatchSize(gc.back, mc.back);

            if (Layout(gamePanel, gc))
            {
                EditorSceneManager.MarkSceneDirty(game);
                EditorSceneManager.SaveScene(game);
            }
        }

        // Go back to whichever scene was open before.
        EditorSceneManager.OpenScene(string.IsNullOrEmpty(startScene) ? MainMenuScenePath : startScene,
                                     OpenSceneMode.Single);
        Debug.Log("[Slingers] Main menu and in-game settings tidied, and both scenes saved.");
    }

    static void MatchSize(Component target, Component reference)
    {
        if (target == null || reference == null) return;
        var rt = (RectTransform)target.transform;
        var rr = (RectTransform)reference.transform;
        Undo.RecordObject(rt, "Tidy Settings");
        rt.localScale = rr.localScale;
        rt.sizeDelta = rr.sizeDelta;
        PrefabUtility.RecordPrefabInstancePropertyModifications(rt);
    }

    static void Fail(string msg) => EditorUtility.DisplayDialog("Tidy Settings", msg, "OK");

    static Controls FindByName(Transform panel) => new Controls
    {
        resolution = Child<TMP_Dropdown>(panel, "Resolution"),
        fullscreen = Child<Toggle>(panel, "FullscreenToggle"),
        sensitivity = Child<Slider>(panel, "Sensitivity"),
        fov = Child<Slider>(panel, "Field Of View"),
        volume = Child<Slider>(panel, "Volume"),
        back = Child<Button>(panel, "Back"),
    };

    static SettingsMenu FindGameSettingsMenu(Scene scene)
    {
        foreach (GameObject root in scene.GetRootGameObjects())
            foreach (SettingsMenu m in root.GetComponentsInChildren<SettingsMenu>(true))
                if (m.settingsUI != null && m.pauseUI != null) return m;
        return null;
    }

    // Plain copy of a main-menu control into another panel. Its old
    // inspector events pointed at the main menu, so they're cleared;
    // SettingsMenu hooks volume, fullscreen and resolution up in code.
    static T CopyControl<T>(T source, Transform parent, string name) where T : Selectable
    {
        if (source == null) return null;
        GameObject go = Object.Instantiate(source.gameObject, parent, false);
        go.name = name;
        Undo.RegisterCreatedObjectUndo(go, "Tidy Settings");
        T copy = go.GetComponent<T>();
        if (copy is Slider sl) sl.onValueChanged = new Slider.SliderEvent();
        if (copy is Toggle tg) tg.onValueChanged = new Toggle.ToggleEvent();
        if (copy is TMP_Dropdown dd) dd.onValueChanged = new TMP_Dropdown.DropdownEvent();
        return copy;
    }

    static bool Layout(RectTransform panel, Controls c)
    {
        EnsureScalesWithScreen(panel);

        // Use an existing label as the style template (font, colour, etc).
        TMP_Text template = OwnLabel(c.sensitivity) ?? OwnLabel(c.fov) ?? OwnLabel(c.volume);
        if (template == null) { Fail("Couldn't find an existing label in " + panel.name + " to copy the font from."); return false; }

        float y = 300f;
        TMP_Text title = MakeText(panel, template, "Title", "SETTINGS", 1f, TitleFont, Color.white,
                                  TextAlignmentOptions.Center, FontStyles.Bold);
        Place(title.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, y), new Vector2(800, 80));

        y -= 80f;  Header(panel, template, "Header_Display", "DISPLAY", y);
        y -= 60f;  DropdownRow(c.resolution, template, "Resolution", y);
        y -= RowStep; ToggleRow(c.fullscreen, template, "Fullscreen", y);

        y -= SectionGap; Header(panel, template, "Header_Controls", "CONTROLS", y);
        y -= 60f;  SliderRow(c.sensitivity, template, "Mouse Sensitivity", y, SliderValueText.Format.OneDecimal, "");
        y -= RowStep; SliderRow(c.fov, template, "Field of View", y, SliderValueText.Format.WholeNumber, "°");

        y -= SectionGap; Header(panel, template, "Header_Audio", "AUDIO", y);
        y -= 60f;  SliderRow(c.volume, template, "Master Volume", y, SliderValueText.Format.Percent, "");

        if (c.back != null)
        {
            RectTransform rt = (RectTransform)c.back.transform;
            Undo.RecordObject(rt, "Tidy Settings");
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(0, y - 110f);
            PrefabUtility.RecordPrefabInstancePropertyModifications(rt);
        }
        return true;
    }

    // The top canvas must scale with the screen so the layout looks the same
    // at any resolution. (A nested canvas's own scaler is ignored by Unity.)
    static void EnsureScalesWithScreen(RectTransform panel)
    {
        // If the panel isn't itself the top canvas, make it fill the screen
        // so (0,0) is the screen centre.
        // (Walk the parents by hand: Unity's rootCanvas isn't reliable on
        // hidden objects, and these menus are hidden in the editor.)
        Canvas root = null;
        for (Transform t = panel; t != null; t = t.parent)
        {
            Canvas c = t.GetComponent<Canvas>();
            if (c != null) root = c;
        }
        if (root == null || root.transform != panel)
        {
            Undo.RecordObject(panel, "Tidy Settings");
            panel.anchorMin = Vector2.zero; panel.anchorMax = Vector2.one;
            panel.pivot = new Vector2(0.5f, 0.5f);
            panel.anchoredPosition = Vector2.zero;
            panel.sizeDelta = Vector2.zero;
            panel.localScale = Vector3.one;
            PrefabUtility.RecordPrefabInstancePropertyModifications(panel);
        }

        if (root == null) return;
        CanvasScaler scaler = root.GetComponent<CanvasScaler>();
        if (scaler == null) scaler = Undo.AddComponent<CanvasScaler>(root.gameObject);
        // Already scaling with the screen? Leave it alone so the HUD and
        // other menus on the same canvas don't change.
        if (scaler.uiScaleMode == CanvasScaler.ScaleMode.ScaleWithScreenSize) return;
        Undo.RecordObject(scaler, "Tidy Settings");
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;
        PrefabUtility.RecordPrefabInstancePropertyModifications(scaler);
    }

    // ---------- rows ----------
    // Controls in this menu are scaled up (about 2.5x) on the object itself,
    // so sizes inside a control are divided by its scale to land on the
    // canvas-unit numbers above.

    static float S(Component c) => Mathf.Max(0.01f, c.transform.localScale.x);

    static void PlaceControl(Selectable control, float y, float localHeight)
    {
        RectTransform rt = (RectTransform)control.transform;
        float s = S(control);
        Undo.RecordObject(rt, "Tidy Settings");
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = new Vector2(ControlX, y);
        rt.sizeDelta = new Vector2(ControlWidth / s, localHeight);
        PrefabUtility.RecordPrefabInstancePropertyModifications(rt);
    }

    static void DropdownRow(TMP_Dropdown dd, TMP_Text template, string label, float y)
    {
        if (dd == null) return;
        PlaceControl(dd, y, 52f / S(dd));
        RowLabel(dd, template, label);
    }

    static void SliderRow(Slider slider, TMP_Text template, string label, float y,
                          SliderValueText.Format format, string suffix)
    {
        if (slider == null) return;
        float s = S(slider);
        PlaceControl(slider, y, 50f / s);

        // Reuse the slider's existing label (e.g. "FOV") as the row label.
        TMP_Text own = OwnLabel(slider);
        if (own != null && own.name != "RowLabel")
        {
            Undo.RecordObject(own.gameObject, "Tidy Settings");
            own.gameObject.name = "RowLabel";
            PrefabUtility.RecordPrefabInstancePropertyModifications(own.gameObject);
        }
        RowLabel(slider, template, label);

        // Value read-out on the right of the slider.
        TMP_Text value = MakeText(slider.transform, template, "ValueText", "", s, ValueFont, ValueColor,
                                  TextAlignmentOptions.MidlineLeft, FontStyles.Normal);
        RectTransform vrt = value.rectTransform;
        vrt.pivot = new Vector2(0f, 0.5f);
        Place(vrt, new Vector2(1f, 0.5f), new Vector2(20f / s, 0f), new Vector2(110f / s, 50f / s));

        SliderValueText svt = value.GetComponent<SliderValueText>();
        if (svt == null) svt = Undo.AddComponent<SliderValueText>(value.gameObject);
        svt.slider = slider;
        svt.format = format;
        svt.suffix = suffix;
        EditorUtility.SetDirty(svt);
    }

    static void ToggleRow(Toggle toggle, TMP_Text template, string label, float y)
    {
        if (toggle == null) return;
        float s = S(toggle);
        PlaceControl(toggle, y, 44f / s);

        // The checkbox sits at the start of the control column.
        Transform box = toggle.transform.Find("Background");
        if (box is RectTransform brt)
        {
            Undo.RecordObject(brt, "Tidy Settings");
            brt.pivot = new Vector2(0f, 0.5f);
            Place(brt, new Vector2(0f, 0.5f), Vector2.zero, new Vector2(40f / s, 40f / s));

            // Checkmark fills the box.
            Transform check = box.Find("Checkmark");
            if (check is RectTransform crt)
            {
                Undo.RecordObject(crt, "Tidy Settings");
                crt.anchorMin = Vector2.zero; crt.anchorMax = Vector2.one;
                crt.pivot = new Vector2(0.5f, 0.5f);
                crt.anchoredPosition = Vector2.zero;
                crt.sizeDelta = new Vector2(-6f / s, -6f / s);
                PrefabUtility.RecordPrefabInstancePropertyModifications(crt);
            }
        }

        // Its built-in "Label" child becomes the row label.
        Transform old = toggle.transform.Find("Label");
        if (old != null)
        {
            Undo.RecordObject(old.gameObject, "Tidy Settings");
            old.gameObject.name = "RowLabel";
            PrefabUtility.RecordPrefabInstancePropertyModifications(old.gameObject);
        }
        RowLabel(toggle, template, label);
    }

    static void Header(RectTransform panel, TMP_Text template, string name, string text, float y)
    {
        float width = ControlX + ControlWidth / 2f + 130f - LeftEdge;
        TMP_Text t = MakeText(panel, template, name, text, 1f, HeaderFont, HeaderColor,
                              TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
        t.characterSpacing = 4f;
        t.fontStyle = FontStyles.Bold | FontStyles.UpperCase;
        RectTransform rt = t.rectTransform;
        rt.pivot = new Vector2(0f, 0.5f);
        Place(rt, new Vector2(0.5f, 0.5f), new Vector2(LeftEdge, y), new Vector2(width, 40));
    }

    // Right-aligned label sitting just left of the control.
    static void RowLabel(Selectable control, TMP_Text template, string text)
    {
        float s = S(control);
        TMP_Text t = MakeText(control.transform, template, "RowLabel", text, s, LabelFont, Color.white,
                              TextAlignmentOptions.MidlineRight, FontStyles.Normal);
        RectTransform rt = t.rectTransform;
        rt.pivot = new Vector2(1f, 0.5f);
        Place(rt, new Vector2(0f, 0.5f), new Vector2(-LabelGap / s, 0f), new Vector2(LabelWidth / s, 50f / s));
    }

    // ---------- helpers ----------

    static void Place(RectTransform rt, Vector2 anchor, Vector2 pos, Vector2 size)
    {
        Undo.RecordObject(rt, "Tidy Settings");
        rt.anchorMin = rt.anchorMax = anchor;
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        rt.localScale = Vector3.one;
        PrefabUtility.RecordPrefabInstancePropertyModifications(rt);
    }

    // Finds or creates a text object called `name` under `parent`, styled from `template`.
    static TMP_Text MakeText(Transform parent, TMP_Text template, string name, string text,
                             float parentScale, float fontSize, Color color,
                             TextAlignmentOptions align, FontStyles style)
    {
        Transform existing = parent.Find(name);
        TMP_Text t = existing != null ? existing.GetComponent<TMP_Text>() : null;
        if (t == null)
        {
            GameObject go = Object.Instantiate(template.gameObject, parent, false);
            go.name = name;
            go.SetActive(true);
            foreach (Transform c in go.transform) Object.DestroyImmediate(c.gameObject);
            foreach (var extra in go.GetComponents<MonoBehaviour>())
                if (!(extra is TMP_Text)) Object.DestroyImmediate(extra);
            Undo.RegisterCreatedObjectUndo(go, "Tidy Settings");
            t = go.GetComponent<TMP_Text>();
        }

        Undo.RecordObject(t, "Tidy Settings");
        Undo.RecordObject(t.rectTransform, "Tidy Settings");
        t.text = text;
        t.enableAutoSizing = false;
        t.fontSize = fontSize / parentScale;
        t.color = color;
        t.alignment = align;
        t.fontStyle = style;
        t.characterSpacing = 0f;
        t.margin = Vector4.zero;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.overflowMode = TextOverflowModes.Overflow;
        t.raycastTarget = false;
        t.rectTransform.localRotation = Quaternion.identity;
        t.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        PrefabUtility.RecordPrefabInstancePropertyModifications(t);
        return t;
    }

    // A slider's own descriptive label: a direct child with text on it.
    static TMP_Text OwnLabel(Component control)
    {
        if (control == null) return null;
        foreach (Transform c in control.transform)
        {
            if (c.name == "ValueText") continue;
            TMP_Text t = c.GetComponent<TMP_Text>();
            if (t != null) return t;
        }
        return null;
    }

    static T Child<T>(Transform panel, string name) where T : Component
    {
        Transform t = panel.Find(name);
        T c = t != null ? t.GetComponent<T>() : null;
        if (c == null) Debug.LogWarning("[Slingers] Tidy Settings: couldn't find '" + name + "' under " + panel.name + ", skipping it.");
        return c;
    }

    static Transform FindInScene(Scene scene, string name)
    {
        foreach (GameObject root in scene.GetRootGameObjects())
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                if (t.name == name) return t;
        return null;
    }
}
