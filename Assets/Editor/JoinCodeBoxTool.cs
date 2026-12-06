using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Tools > Slingers > Make Join Code Box Clearer
///
/// Makes the "Enter Code..." box on the Duel (Join/Host) menu easier to see:
/// a bigger box, a darker background, white centred text, and a brighter
/// non-italic placeholder. Saves the MainMenu scene. Safe to run again.
/// </summary>
public static class JoinCodeBoxTool
{
    const string ScenePath = "Assets/Scenes/MainMenu.unity";

    // Sizes are in the box's own units (it's scaled 2x on the canvas).
    static readonly Vector2 BoxSize = new Vector2(220f, 36f);
    const float BoxY = -250f;
    const float FontSize = 17f;

    [MenuItem("Tools/Slingers/Make Join Code Box Clearer")]
    public static void Run()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        Scene scene = SceneManager.GetActiveScene();
        if (scene.path != ScenePath) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

        TMP_InputField field = null;
        foreach (GameObject root in scene.GetRootGameObjects())
            foreach (TMP_InputField f in root.GetComponentsInChildren<TMP_InputField>(true))
                if (f.name == "Code" && f.transform.parent != null && f.transform.parent.name == "Duel Menu")
                    field = f;

        if (field == null)
        {
            EditorUtility.DisplayDialog("Join Code Box", "Couldn't find the 'Code' box under 'Duel Menu' in the MainMenu scene.", "OK");
            return;
        }

        // Bigger box, nudged up a little so it doesn't touch Join Game.
        var rt = (RectTransform)field.transform;
        Undo.RecordObject(rt, "Join Code Box");
        rt.sizeDelta = BoxSize;
        rt.anchoredPosition = new Vector2(0f, BoxY);
        PrefabUtility.RecordPrefabInstancePropertyModifications(rt);

        // Darker, more solid background so white text stands out.
        var bg = field.GetComponent<Image>();
        if (bg != null)
        {
            Undo.RecordObject(bg, "Join Code Box");
            bg.color = new Color(0f, 0f, 0f, 0.6f);
            PrefabUtility.RecordPrefabInstancePropertyModifications(bg);
        }

        // What the player types: white, centred.
        Style(field.textComponent, Color.white, FontStyles.Bold);

        // "Enter Code...": light grey, upright, same size.
        if (field.placeholder is TMP_Text ph)
        {
            Undo.RecordObject(ph, "Join Code Box");
            ph.text = "Enter Code...";
            PrefabUtility.RecordPrefabInstancePropertyModifications(ph);
            Style(ph, new Color(1f, 1f, 1f, 0.75f), FontStyles.Normal);
        }

        // Caret and selection visible on a dark box too.
        Undo.RecordObject(field, "Join Code Box");
        field.customCaretColor = true;
        field.caretColor = Color.white;
        field.caretWidth = 2;
        field.selectionColor = new Color(0.4f, 0.65f, 1f, 0.5f);
        field.pointSize = FontSize;
        PrefabUtility.RecordPrefabInstancePropertyModifications(field);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("[Slingers] Join code box made bigger and clearer. MainMenu scene saved.");
    }

    static void Style(TMP_Text t, Color color, FontStyles style)
    {
        if (t == null) return;
        Undo.RecordObject(t, "Join Code Box");
        t.color = color;
        t.fontStyle = style;
        t.enableAutoSizing = false;
        t.fontSize = FontSize;
        t.alignment = TextAlignmentOptions.Center;
        PrefabUtility.RecordPrefabInstancePropertyModifications(t);
    }
}
