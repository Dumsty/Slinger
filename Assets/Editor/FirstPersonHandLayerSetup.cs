using UnityEditor;
using UnityEngine;

/// <summary>
/// Names a free layer "FirstPersonHand" (used to draw the hand of cards on
/// top of the world) the first time the project opens with this script.
/// If every layer is taken, FirstPersonHandCamera just uses layer 30.
/// </summary>
[InitializeOnLoad]
static class FirstPersonHandLayerSetup
{
    static FirstPersonHandLayerSetup()
    {
        EditorApplication.delayCall += EnsureLayer;
    }

    static void EnsureLayer()
    {
        if (LayerMask.NameToLayer(FirstPersonHandCamera.LayerName) >= 0) return;

        var assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset");
        if (assets == null || assets.Length == 0) return;
        var tagManager = new SerializedObject(assets[0]);
        SerializedProperty layers = tagManager.FindProperty("layers");
        if (layers == null) return;

        // Prefer layer 30 so it matches the fallback; otherwise any free user layer.
        int[] order = { 30, 29, 28, 27, 26, 25, 24, 23, 22, 21, 20, 19, 18, 17, 16, 15, 14, 13, 12, 11, 10, 9, 8 };
        foreach (int i in order)
        {
            SerializedProperty slot = layers.GetArrayElementAtIndex(i);
            if (string.IsNullOrEmpty(slot.stringValue))
            {
                slot.stringValue = FirstPersonHandCamera.LayerName;
                tagManager.ApplyModifiedPropertiesWithoutUndo();
                Debug.Log("[Slingers] Added the '" + FirstPersonHandCamera.LayerName + "' layer (layer " + i + ") for the first-person hand.");
                return;
            }
        }
    }
}
