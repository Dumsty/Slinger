using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// Tools > Slingers > Add Clouds Over Arena
///
/// Adds a layer of drifting volumetric clouds above the arena in the Game
/// scene. It:
///   1. makes a tileable 3D noise texture (Assets/Clouds/CloudNoise3D.asset)
///   2. makes the cloud material (Assets/Clouds/VolumetricClouds.mat)
///   3. puts a big invisible box called "Volumetric Clouds" over the arena
///      that the material draws the clouds inside, then saves the scene.
///
/// Running it again just updates the same objects. To tweak the look,
/// select the material and play with Coverage, Thickness, Wind, etc.
/// To remove the clouds, delete the "Volumetric Clouds" object.
/// </summary>
public static class CloudSetupTool
{
    const string GameScenePath = "Assets/Scenes/Game.unity";
    const string Folder = "Assets/Clouds";
    const string NoisePath = Folder + "/CloudNoise3D.asset";
    const string MaterialPath = Folder + "/VolumetricClouds.mat";
    const string ObjectName = "Volumetric Clouds";

    // Cloud layer placement (metres). The arena is 56 m across with an
    // 11.8 m bell tower, so the layer sits well above everything.
    const float CloudBottom = 70f;
    const float CloudThickness = 60f;
    const float CloudWidth = 1000f;   // wide enough to fill the sky from the arena

    [MenuItem("Tools/Slingers/Add Clouds Over Arena")]
    public static void Run()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        Scene scene = SceneManager.GetActiveScene();
        if (scene.path != GameScenePath)
            scene = EditorSceneManager.OpenScene(GameScenePath, OpenSceneMode.Single);

        Shader shader = Shader.Find("Slingers/VolumetricClouds");
        if (shader == null)
        {
            EditorUtility.DisplayDialog("Clouds", "Couldn't find the 'Slingers/VolumetricClouds' shader. " +
                "Check the Console for shader errors.", "OK");
            return;
        }

        if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets", "Clouds");

        Texture3D noise = AssetDatabase.LoadAssetAtPath<Texture3D>(NoisePath);
        if (noise == null)
        {
            EditorUtility.DisplayProgressBar("Clouds", "Making cloud noise...", 0.3f);
            try { noise = MakeNoise(64); }
            finally { EditorUtility.ClearProgressBar(); }
            AssetDatabase.CreateAsset(noise, NoisePath);
        }

        Material mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
        if (mat == null)
        {
            mat = new Material(shader) { name = "VolumetricClouds" };
            AssetDatabase.CreateAsset(mat, MaterialPath);
        }
        mat.shader = shader;
        mat.SetTexture("_NoiseTex", noise);
        EditorUtility.SetDirty(mat);
        AssetDatabase.SaveAssets();

        // Centre the layer over the arena.
        Vector3 centre = FindArenaCentre(scene);

        GameObject go = FindRoot(scene, ObjectName);
        if (go == null)
        {
            go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = ObjectName;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            Undo.RegisterCreatedObjectUndo(go, "Add Clouds");
        }
        go.transform.SetPositionAndRotation(
            new Vector3(centre.x, CloudBottom + CloudThickness / 2f, centre.z), Quaternion.identity);
        go.transform.localScale = new Vector3(CloudWidth, CloudThickness, CloudWidth);
        go.isStatic = false;

        var mr = go.GetComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = ShadowCastingMode.Off;
        mr.receiveShadows = false;
        mr.lightProbeUsage = LightProbeUsage.Off;
        mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
        mr.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Selection.activeObject = mat;
        Debug.Log("[Slingers] Clouds added over the arena at " + centre +
                  ". Tweak them on the selected VolumetricClouds material.");
    }

    static Vector3 FindArenaCentre(Scene scene)
    {
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                GameObject src = PrefabUtility.GetCorrespondingObjectFromOriginalSource(t.gameObject);
                string path = src != null ? AssetDatabase.GetAssetPath(src) : "";
                if (path.Contains("TownPlazaArena") && PrefabUtility.IsOutermostPrefabInstanceRoot(t.gameObject))
                    return t.position;
            }
        }
        foreach (GameObject root in scene.GetRootGameObjects())
            if (root.name.Contains("Arena")) return root.transform.position;
        return Vector3.zero;
    }

    static GameObject FindRoot(Scene scene, string name)
    {
        foreach (GameObject root in scene.GetRootGameObjects())
            if (root.name == name) return root;
        return null;
    }

    // ---------- tileable 3D noise ----------
    // R = big puffy cloud shapes, G = small detail. Both wrap seamlessly so
    // the clouds can drift forever without seams.

    static Texture3D MakeNoise(int size)
    {
        var tex = new Texture3D(size, size, size, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Repeat,
            filterMode = FilterMode.Trilinear,
            name = "CloudNoise3D"
        };
        var px = new Color32[size * size * size];
        for (int z = 0; z < size; z++)
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float u = (float)x / size, v = (float)y / size, w = (float)z / size;

            // Shapes: cellular "puffs" blended with smooth value noise.
            float puffs = 1f - Worley(u, v, w, 4, 11);
            float puffs2 = 1f - Worley(u, v, w, 8, 23);
            float smooth = Fbm(u, v, w, 4, 3, 101);
            float shape = Mathf.Clamp01(smooth * 0.55f + puffs * 0.35f + puffs2 * 0.15f);

            float detail = Mathf.Clamp01((1f - Worley(u, v, w, 16, 37)) * 0.6f + Fbm(u, v, w, 16, 2, 211) * 0.4f);

            px[x + y * size + z * size * size] = new Color32(
                (byte)(shape * 255f), (byte)(detail * 255f), 0, 255);
        }
        tex.SetPixels32(px);
        tex.Apply(false, false);
        return tex;
    }

    static float Hash(int x, int y, int z, int seed)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + z * 2147483647 + seed * 144665);
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return (h & 0xFFFFFF) / (float)0xFFFFFF;
        }
    }

    static int Wrap(int i, int p) => ((i % p) + p) % p;

    static float ValueNoise(float u, float v, float w, int period, int seed)
    {
        float x = u * period, y = v * period, z = w * period;
        int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y), z0 = Mathf.FloorToInt(z);
        float fx = x - x0, fy = y - y0, fz = z - z0;
        fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy); fz = fz * fz * (3 - 2 * fz);
        float c(int dx, int dy, int dz) =>
            Hash(Wrap(x0 + dx, period), Wrap(y0 + dy, period), Wrap(z0 + dz, period), seed);
        float a = Mathf.Lerp(Mathf.Lerp(c(0, 0, 0), c(1, 0, 0), fx), Mathf.Lerp(c(0, 1, 0), c(1, 1, 0), fx), fy);
        float b = Mathf.Lerp(Mathf.Lerp(c(0, 0, 1), c(1, 0, 1), fx), Mathf.Lerp(c(0, 1, 1), c(1, 1, 1), fx), fy);
        return Mathf.Lerp(a, b, fz);
    }

    static float Fbm(float u, float v, float w, int period, int octaves, int seed)
    {
        float sum = 0, amp = 0.5f, norm = 0;
        for (int o = 0; o < octaves; o++)
        {
            sum += ValueNoise(u, v, w, period, seed + o * 17) * amp;
            norm += amp;
            amp *= 0.5f;
            period *= 2;
        }
        return sum / norm;
    }

    // Distance to the nearest random point in a wrapping grid (0..1).
    static float Worley(float u, float v, float w, int cells, int seed)
    {
        float x = u * cells, y = v * cells, z = w * cells;
        int cx = Mathf.FloorToInt(x), cy = Mathf.FloorToInt(y), cz = Mathf.FloorToInt(z);
        float best = 9f;
        for (int dz = -1; dz <= 1; dz++)
        for (int dy = -1; dy <= 1; dy++)
        for (int dx = -1; dx <= 1; dx++)
        {
            int gx = cx + dx, gy = cy + dy, gz = cz + dz;
            int wx = Wrap(gx, cells), wy = Wrap(gy, cells), wz = Wrap(gz, cells);
            float px = gx + Hash(wx, wy, wz, seed);
            float py = gy + Hash(wx, wy, wz, seed + 1);
            float pz = gz + Hash(wx, wy, wz, seed + 2);
            float d = (px - x) * (px - x) + (py - y) * (py - y) + (pz - z) * (pz - z);
            if (d < best) best = d;
        }
        return Mathf.Clamp01(Mathf.Sqrt(best));
    }
}
