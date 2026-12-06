using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools > Slingers > Show Real Name Cost And Description On Cards
///
/// For every card prefab in Assets/Objects/Cards:
///  - swaps the card art for "<name> Face.png" (from Assets/Textures/Cards/Faces), which is the
///    same art with the printed name, mana cost and description cleared out, and
///  - adds a CardFaceText component, which prints the card's real name, manaCost and description
///    (from the Card component) onto the face in game.
///
/// After this, change a card's cost or description in the Inspector and the card shows it.
/// If you run Tools > SLINGERS > Apply Card Art again later, run this again afterwards.
/// </summary>
public static class CardFaceTool
{
    const string PrefabFolder = "Assets/Objects/Cards";
    const string FaceFolder = "Assets/Textures/Cards/Faces";

    [MenuItem("Tools/Slingers/Show Real Name Cost And Description On Cards")]
    public static void ApplyAll()
    {
        int done = 0;
        var problems = new System.Text.StringBuilder();

        foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { PrefabFolder }))
        {
            string prefabPath = AssetDatabase.GUIDToAssetPath(guid);
            string cardName = Path.GetFileNameWithoutExtension(prefabPath);

            GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
            try
            {
                if (root.GetComponent<Card>() == null) continue;

                Transform art = root.transform.Find("Card Art");
                if (art == null) { problems.AppendLine($"{cardName}: no 'Card Art' (run Apply Card Art first)"); continue; }

                string facePath = $"{FaceFolder}/{cardName} Face.png";
                Texture2D face = PrepareTexture(facePath);
                if (face == null) { problems.AppendLine($"{cardName}: missing {facePath}"); continue; }

                var mr = art.GetComponent<MeshRenderer>();
                Material mat = mr != null ? mr.sharedMaterial : null;
                if (mat == null) { problems.AppendLine($"{cardName}: card art has no material"); continue; }
                if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", face);
                if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", face);
                EditorUtility.SetDirty(mat);

                if (root.GetComponent<CardFaceText>() == null) root.AddComponent<CardFaceText>();
                PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                done++;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        AssetDatabase.SaveAssets();
        string msg = $"Updated {done} card(s). Their name, cost and description now come from the Card component (same as the deck builder).";
        if (problems.Length > 0) { msg += "\n\nSkipped:\n" + problems; Debug.LogWarning("[Card Faces] " + problems); }
        EditorUtility.DisplayDialog("Card Faces", msg, "OK");
    }

    static Texture2D PrepareTexture(string path)
    {
        var importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (importer == null) return null;
        bool changed = false;
        if (importer.textureType != TextureImporterType.Default) { importer.textureType = TextureImporterType.Default; changed = true; }
        if (importer.npotScale != TextureImporterNPOTScale.None) { importer.npotScale = TextureImporterNPOTScale.None; changed = true; }
        if (importer.maxTextureSize != 1024) { importer.maxTextureSize = 1024; changed = true; }
        if (importer.wrapMode != TextureWrapMode.Clamp) { importer.wrapMode = TextureWrapMode.Clamp; changed = true; }
        if (importer.mipmapEnabled) { importer.mipmapEnabled = false; changed = true; }
        if (changed) importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }
}
