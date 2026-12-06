using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools > Slingers > Shape Cards To Art Border
///
/// Reshapes every card in Assets/Objects/Cards so the 3D card follows the
/// outline of its art frame (the clipped corners, the cost gem sticking out
/// at the top-left and the star at the bottom) instead of being a plain
/// rectangle with sharp corners.
///
/// The outline was traced from all 15 card art images (they share the same
/// frame), and is stored below as points from 0 to 1 across the art.
/// Two meshes are made in Assets/Objects/Cards/Shapes:
///   - CardArtShape: the art face, cut to the outline (replaces the quad)
///   - CardBodyShape: the card's body, the same outline given thickness
/// Safe to run again. If you re-run Tools > SLINGERS > Apply Card Art, it
/// keeps the shaped face, but run this again afterwards to be safe.
/// </summary>
public static class CardShapeTool
{
    const string PrefabFolder = "Assets/Objects/Cards";
    const string ShapeFolder = "Assets/Objects/Cards/Shapes";
    public const string ArtMeshPath = ShapeFolder + "/CardArtShape.asset";
    const string ArtChildName = "Card Art";

    // Outline of the card frame, as (u, v) pairs from 0 to 1 across the art
    // (u = left to right, v = bottom to top), counter-clockwise.
    static readonly float[] Outline =
    {
        0.5156f, 0.0094f, 0.5273f, 0.0265f, 0.5352f, 0.0210f, 0.5417f, 0.0199f,
        0.6315f, 0.0218f, 0.9440f, 0.0210f, 0.9544f, 0.0265f, 0.9904f, 0.0593f,
        0.9915f, 0.9343f, 0.9893f, 0.9444f, 0.9427f, 0.9843f, 0.9310f, 0.9884f,
        0.5091f, 0.9857f, 0.1549f, 0.9866f, 0.1458f, 0.9848f, 0.1419f, 0.9775f,
        0.1380f, 0.9796f, 0.1333f, 0.9898f, 0.1302f, 0.9921f, 0.1185f, 0.9825f,
        0.1068f, 0.9865f, 0.0599f, 0.9859f, 0.0543f, 0.9833f, 0.0130f, 0.9463f,
        0.0121f, 0.8917f, 0.0083f, 0.8843f, 0.0134f, 0.8741f, 0.0137f, 0.1759f,
        0.0163f, 0.1583f, 0.0170f, 0.0620f, 0.0554f, 0.0296f, 0.0677f, 0.0229f,
        0.0951f, 0.0208f, 0.4844f, 0.0218f, 0.4896f, 0.0224f, 0.4961f, 0.0261f,
        0.5000f, 0.0240f, 0.5084f, 0.0093f, 0.5117f, 0.0072f
    };

    // Triangles filling the outline (indexes into the points above).
    static readonly int[] Fill =
    {
        38, 0, 1, 1, 2, 3, 1, 3, 4, 1, 4, 5, 1, 5, 6, 1, 6, 7,
        1, 7, 8, 38, 1, 8, 38, 8, 9, 38, 9, 10, 38, 10, 11, 38, 11, 12,
        38, 12, 13, 38, 13, 14, 38, 14, 15, 38, 15, 16, 38, 16, 17, 38, 17, 18,
        38, 18, 19, 38, 19, 20, 38, 20, 21, 38, 21, 22, 38, 22, 23, 38, 23, 24,
        38, 24, 25, 38, 25, 26, 26, 27, 28, 26, 28, 29, 26, 29, 30, 26, 30, 31,
        26, 31, 32, 26, 32, 33, 26, 33, 34, 26, 34, 35, 26, 35, 36, 38, 26, 36,
        36, 37, 38
    };

    static Vector2 P(int i) => new Vector2(Outline[i * 2], Outline[i * 2 + 1]);
    static int Count => Outline.Length / 2;

    [MenuItem("Tools/Slingers/Shape Cards To Art Border")]
    public static void Run()
    {
        if (!AssetDatabase.IsValidFolder(ShapeFolder))
            AssetDatabase.CreateFolder(PrefabFolder, "Shapes");

        Mesh artMesh = SaveMesh(BuildArtMesh(), ArtMeshPath);
        var bodyMeshes = new Dictionary<string, Mesh>();

        int done = 0;
        foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { PrefabFolder }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (path.StartsWith(ShapeFolder)) continue;

            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                MeshFilter body = root.GetComponent<MeshFilter>();
                Transform art = root.transform.Find(ArtChildName);
                if (body == null || body.sharedMesh == null || art == null || art.GetComponent<MeshFilter>() == null)
                {
                    Debug.LogWarning("[Card Shape] Skipped '" + root.name + "' (needs a card mesh and a 'Card Art' child - run Apply Card Art first).");
                    continue;
                }

                // Face: the art, cut to the frame outline.
                art.GetComponent<MeshFilter>().sharedMesh = artMesh;

                // Body: the same outline, just inside the art's edge, with the
                // card's original thickness. Cards that share a size share a mesh.
                Bounds b = body.sharedMesh.bounds;
                float zMin = b.min.z, zMax = b.max.z;
                if (b.size.z > Mathf.Min(b.size.x, b.size.y))
                {
                    Debug.LogWarning("[Card Shape] '" + root.name + "' isn't facing the expected way - skipped.");
                    continue;
                }
                Vector3 c = art.localPosition;
                Vector2 size = new Vector2(art.localScale.x, art.localScale.y) / 1.01f;  // art overhangs the body by 1%
                string key = string.Format("{0:F5}_{1:F5}_{2:F5}_{3:F5}_{4:F5}_{5:F5}", c.x, c.y, size.x, size.y, zMin, zMax);
                if (!bodyMeshes.TryGetValue(key, out Mesh bodyMesh))
                {
                    string meshPath = ShapeFolder + "/CardBodyShape" + (bodyMeshes.Count == 0 ? "" : " " + (bodyMeshes.Count + 1)) + ".asset";
                    bodyMesh = SaveMesh(BuildBodyMesh(new Vector2(c.x, c.y), size, zMin, zMax), meshPath);
                    bodyMeshes[key] = bodyMesh;
                }
                body.sharedMesh = bodyMesh;

                // A box/mesh collider would still be the old rectangle; refresh a MeshCollider if there is one.
                MeshCollider mc = root.GetComponent<MeshCollider>();
                if (mc != null) mc.sharedMesh = bodyMesh;

                PrefabUtility.SaveAsPrefabAsset(root, path);
                done++;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        AssetDatabase.SaveAssets();
        Debug.Log("[Card Shape] Shaped " + done + " cards to follow their art border.");
    }

    // ---------- meshes ----------

    // Flat face in the art quad's own space (-0.5..0.5), double-sided so it
    // shows no matter which way the quad faces.
    static Mesh BuildArtMesh()
    {
        var verts = new List<Vector3>();
        var uvs = new List<Vector2>();
        var normals = new List<Vector3>();
        for (int i = 0; i < Count; i++)
        {
            Vector2 p = P(i);
            verts.Add(new Vector3(p.x - 0.5f, p.y - 0.5f, 0f));
            uvs.Add(p);
            normals.Add(Vector3.back);
        }
        var tris = new List<int>();
        for (int i = 0; i < Fill.Length; i += 3)
        {
            tris.Add(Fill[i]); tris.Add(Fill[i + 1]); tris.Add(Fill[i + 2]);
            tris.Add(Fill[i]); tris.Add(Fill[i + 2]); tris.Add(Fill[i + 1]);
        }
        var m = new Mesh { name = "CardArtShape" };
        m.SetVertices(verts); m.SetUVs(0, uvs); m.SetNormals(normals); m.SetTriangles(tris, 0);
        m.RecalculateBounds();
        return m;
    }

    // Solid card: front and back caps in the outline shape plus side walls.
    static Mesh BuildBodyMesh(Vector2 centre, Vector2 size, float zMin, float zMax)
    {
        var verts = new List<Vector3>();
        var uvs = new List<Vector2>();
        var tris = new List<int>();
        int n = Count;
        Vector3 At(int i, float z) { Vector2 p = P(i); return new Vector3(centre.x + (p.x - 0.5f) * size.x, centre.y + (p.y - 0.5f) * size.y, z); }

        // Front (facing -Z, the art side) and back (facing +Z) caps.
        foreach (var cap in new[] { (z: zMin, n: Vector3.back), (z: zMax, n: Vector3.forward) })
        {
            int start = verts.Count;
            for (int i = 0; i < n; i++) { verts.Add(At(i, cap.z)); uvs.Add(P(i)); }
            for (int i = 0; i < Fill.Length; i += 3)
                AddTri(verts, tris, start + Fill[i], start + Fill[i + 1], start + Fill[i + 2], cap.n);
        }

        // Side walls, each edge with its own verts for crisp shading.
        for (int i = 0; i < n; i++)
        {
            int j = (i + 1) % n;
            Vector3 a0 = At(i, zMin), b0 = At(j, zMin), a1 = At(i, zMax), b1 = At(j, zMax);
            Vector3 edge = b0 - a0;
            Vector3 outward = new Vector3(edge.y, -edge.x, 0f).normalized;   // outline is counter-clockwise
            int s = verts.Count;
            verts.Add(a0); verts.Add(b0); verts.Add(b1); verts.Add(a1);
            uvs.Add(new Vector2(0, 0)); uvs.Add(new Vector2(1, 0)); uvs.Add(new Vector2(1, 1)); uvs.Add(new Vector2(0, 1));
            AddTri(verts, tris, s, s + 1, s + 2, outward);
            AddTri(verts, tris, s, s + 2, s + 3, outward);
        }

        var m = new Mesh { name = "CardBodyShape" };
        m.SetVertices(verts); m.SetUVs(0, uvs); m.SetTriangles(tris, 0);
        m.RecalculateNormals();
        m.RecalculateBounds();
        m.RecalculateTangents();
        return m;
    }

    // Adds a triangle wound so it faces the given direction.
    static void AddTri(List<Vector3> v, List<int> tris, int a, int b, int c, Vector3 facing)
    {
        Vector3 n = Vector3.Cross(v[b] - v[a], v[c] - v[a]);
        if (Vector3.Dot(n, facing) < 0f) { int t = b; b = c; c = t; }
        tris.Add(a); tris.Add(b); tris.Add(c);
    }

    static Mesh SaveMesh(Mesh mesh, string path)
    {
        Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (existing == null)
        {
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }
        // Update in place so prefabs that already use it keep their link.
        existing.Clear();
        existing.SetVertices(mesh.vertices);
        existing.SetUVs(0, mesh.uv);
        existing.SetNormals(mesh.normals);
        if (mesh.tangents.Length > 0) existing.SetTangents(mesh.tangents);
        existing.SetTriangles(mesh.triangles, 0);
        existing.RecalculateBounds();
        EditorUtility.SetDirty(existing);
        Object.DestroyImmediate(mesh);
        return existing;
    }
}
