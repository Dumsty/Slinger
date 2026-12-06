#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// One-click greybox/blockout generator for the circular Town Plaza 1v1 arena.
///
/// Menu items:
///   - Slinger/Build Town Plaza Arena Blockout
///       Builds (or idempotently rebuilds) "TownPlazaArena" in the active scene
///       AND saves/updates Assets/Objects/Arena/TownPlazaArena.prefab.
///   - Slinger/Save Town Plaza Arena Prefab Only
///       Generates/updates Assets/Objects/Arena/TownPlazaArena.prefab on disk
///       without modifying the currently open scene.
///   - Slinger/Create Town Plaza Test Scene
///       Creates a standalone Assets/Scenes/TownPlazaBlockout.unity scene with
///       lighting and the TownPlazaArena prefab (never touches Game.unity).
///   - Slinger/Swap Placeholder Arena With Town Plaza (In Game Scene)
///       Rebuilds TownPlazaArena.prefab, opens Assets/Scenes/Game.unity,
///       non-destructively disables Map/Arena1 (leaving Map/Lobby untouched),
///       instantiates TownPlazaArena at world (20, 0, 0), and wires
///       MatchManager.arenaSpawnPoints (SpawnPoint_1..4), spawnPointA/B, and voidKillY.
///
/// Scale calibration (from Player 1.prefab & PlayerMovement.cs):
///   - Player scale 0.8 -> world capsule diameter 0.80m, height 1.35m,
///     standing eye height ~0.80m, crouch ~0.63m, slide ~0.40m.
///   - playerSpeed = 10 m/s, jumpForce = 6 (apex ~1.83m), maxSlopeAngle = 50 deg.
///   - LightningCard.range = 50m -> 56m arena diameter (R = 28m) prevents
///     wall-to-wall hitscan sniping while keeping ~2.0-2.8s center rotations.
///   - Staircases use smooth 25.3 deg BoxCollider ramps (well under 38 deg / 50 deg)
///     with non-colliding visual steps; the 3-tier central dais uses a smooth
///     26 deg beveled walkable collider so players never snag on step risers.
/// </summary>
public static class TownPlazaArenaBuilder
{
    private const string RootName = "TownPlazaArena";
    private const string ArenaFolder = "Assets/Objects/Arena";
    private const string MeshFolder = "Assets/Objects/Arena/Meshes";
    private const string CombinedVisualsAssetPath = "Assets/Objects/Arena/Meshes/TownPlazaCombinedVisuals.asset";
    private const string MaterialFolder = "Assets/Materials/TownPlaza";
    private const string TextureFolder = "Assets/Textures/TownPlaza";
    private const string PrefabPath = "Assets/Objects/Arena/TownPlazaArena.prefab";
    private const string TestScenePath = "Assets/Scenes/TownPlazaBlockout.unity";
    private const string GameScenePath = "Assets/Scenes/Game.unity";
    private static readonly Vector3 GameSceneArenaWorldPos = new Vector3(20.0f, 0.0f, 0.0f);

    // Core arena dimensions (meters)
    private const float ArenaRadius = 28.0f;
    private const float PerimeterWallThickness = 1.2f;
    private const float PerimeterWallHeight = 4.6f;
    private const float OverlookHeight = 3.2f;
    private const float OverlookSlabThickness = 0.4f;

    // Metric UV tiling densities (world meters per 1x1 texture tile)
    private const float TileCobble = 3.2f;
    private const float TileStone  = 2.8f;
    private const float TileStucco = 3.0f;
    private const float TileRoof   = 2.4f;
    private const float TileWood   = 2.0f;
    private const float TileStatue = 1.8f;

    // Transient per-build cache for quantized metric-UV box meshes (baked into TownPlazaCombinedVisuals.asset, then freed).
    private static Dictionary<string, Mesh> tempBoxMeshCache;

    // Materials cached per build pass
    private class Palette
    {
        public Material Floor;
        public Material FloorAccent;
        public Material PerimeterWall;
        public Material ViaductStone;
        public Material CoverStone;
        public Material HouseWall;
        public Material HouseRoof;
        public Material ChapelWall;
        public Material ChapelRoof;
        public Material WoodProp;
        public Material WoodDark;
        public Material StatueStone;
        public Material StatueOrb;
    }

    [MenuItem("Slinger/Build Town Plaza Arena Blockout", priority = 10)]
    public static void BuildInActiveSceneAndSavePrefab()
    {
        EnsureFolders();
        Palette palette = CreateOrUpdateMaterials();

        // Idempotent rebuild in active scene: replace existing TownPlazaArena root if present.
        GameObject existing = FindRootInActiveScene(RootName);
        if (existing != null)
        {
            Undo.DestroyObjectImmediate(existing);
        }

        GameObject root = BuildArenaHierarchy(palette);
        Undo.RegisterCreatedObjectUndo(root, "Build Town Plaza Arena Blockout");

        SavePrefabAsset(root);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Selection.activeGameObject = root;
        if (SceneView.lastActiveSceneView != null)
        {
            SceneView.lastActiveSceneView.FrameSelected();
        }

        Debug.Log($"[TownPlazaArenaBuilder] Built '{RootName}' in active scene and saved prefab to '{PrefabPath}'.");
    }

    [MenuItem("Slinger/Save Town Plaza Arena Prefab Only", priority = 11)]
    public static void SavePrefabOnly()
    {
        EnsureFolders();
        Palette palette = CreateOrUpdateMaterials();

        GameObject tempRoot = BuildArenaHierarchy(palette);
        try
        {
            SavePrefabAsset(tempRoot);
        }
        finally
        {
            Object.DestroyImmediate(tempRoot);
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        Selection.activeObject = prefab;
        EditorGUIUtility.PingObject(prefab);

        Debug.Log($"[TownPlazaArenaBuilder] Saved prefab '{PrefabPath}' without modifying the open scene.");
    }

    [MenuItem("Slinger/Create Town Plaza Test Scene", priority = 12)]
    public static void CreateStandaloneTestScene()
    {
        EnsureFolders();
        Palette palette = CreateOrUpdateMaterials();

        // First ensure the prefab is freshly built on disk without dirtying the current scene.
        GameObject tempRoot = BuildArenaHierarchy(palette);
        try
        {
            SavePrefabAsset(tempRoot);
        }
        finally
        {
            Object.DestroyImmediate(tempRoot);
        }
        AssetDatabase.SaveAssets();

        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
        {
            return;
        }

        Scene newScene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

        // Configure a pleasant warm directional sun angle so the arena silhouettes read clearly.
        Light[] lights = Object.FindObjectsByType<Light>();
        foreach (Light l in lights)
        {
            if (l.type == LightType.Directional)
            {
                l.transform.rotation = Quaternion.Euler(48f, -35f, 0f);
                l.intensity = 1.25f;
                l.color = new Color(1.0f, 0.96f, 0.89f);
            }
        }

        // Frame camera overlooking the arena from the South-Southeast (matching mockup view).
        Camera mainCam = Camera.main;
        if (mainCam != null)
        {
            mainCam.transform.position = new Vector3(0f, 36f, -44f);
            mainCam.transform.LookAt(new Vector3(0f, 1.5f, 0f));
        }

        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        if (prefab != null)
        {
            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, newScene);
            instance.transform.position = Vector3.zero;
            Selection.activeGameObject = instance;
        }

        EditorSceneManager.SaveScene(newScene, TestScenePath);
        AssetDatabase.Refresh();

        Debug.Log($"[TownPlazaArenaBuilder] Created standalone blockout test scene at '{TestScenePath}'.");
    }

    [MenuItem("Slinger/Swap Placeholder Arena With Town Plaza (In Game Scene)", priority = 13)]
    public static void SwapPlaceholderArenaInGameScene()
    {
        EnsureFolders();
        Palette palette = CreateOrUpdateMaterials();

        // 1. Rebuild TownPlazaArena.prefab cleanly on disk first (with all 4 spawns).
        GameObject tempRoot = BuildArenaHierarchy(palette);
        try
        {
            SavePrefabAsset(tempRoot);
        }
        finally
        {
            Object.DestroyImmediate(tempRoot);
        }
        AssetDatabase.SaveAssets();

        // 2. Ensure Assets/Scenes/Game.unity is active (prompting to save if another scene is dirty).
        Scene activeScene = SceneManager.GetActiveScene();
        if (!activeScene.IsValid() || activeScene.path != GameScenePath)
        {
            if (!File.Exists(GameScenePath))
            {
                Debug.LogError($"[TownPlazaArenaBuilder] Game scene not found at '{GameScenePath}'.");
                return;
            }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return;
            }
            activeScene = EditorSceneManager.OpenScene(GameScenePath, OpenSceneMode.Single);
        }

        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        if (prefab == null)
        {
            Debug.LogError($"[TownPlazaArenaBuilder] Failed to load prefab at '{PrefabPath}'.");
            return;
        }

        Undo.SetCurrentGroupName("Swap Placeholder Arena With Town Plaza");
        int undoGroup = Undo.GetCurrentGroup();

        // 3. Locate Map container, Lobby (kept untouched), and placeholder Arena1.
        GameObject mapRoot = FindRootInActiveScene("Map");
        Transform parentForArena = mapRoot != null ? mapRoot.transform : null;

        GameObject oldArena = null;
        if (mapRoot != null)
        {
            Transform arenaT = mapRoot.transform.Find("Arena1");
            if (arenaT != null) oldArena = arenaT.gameObject;
        }
        if (oldArena == null)
        {
            oldArena = FindRootInActiveScene("Arena1");
        }

        if (oldArena != null && oldArena.activeSelf)
        {
            Undo.RecordObject(oldArena, "Disable Placeholder Arena1");
            oldArena.SetActive(false);
        }

        // 4. Idempotently replace any previous TownPlazaArena instance in Game.unity.
        GameObject existingTownPlaza = null;
        if (mapRoot != null)
        {
            Transform existingT = mapRoot.transform.Find(RootName);
            if (existingT != null) existingTownPlaza = existingT.gameObject;
        }
        if (existingTownPlaza == null)
        {
            existingTownPlaza = FindRootInActiveScene(RootName);
        }
        if (existingTownPlaza != null)
        {
            Undo.DestroyObjectImmediate(existingTownPlaza);
        }

        // 5. Instantiate TownPlazaArena.prefab cleanly away from Lobby (Lobby is X in [-88,-50], Z in [20,48]).
        GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, activeScene);
        if (parentForArena != null)
        {
            instance.transform.SetParent(parentForArena, true);
        }
        instance.transform.position = GameSceneArenaWorldPos;
        instance.transform.rotation = Quaternion.identity;
        Undo.RegisterCreatedObjectUndo(instance, "Instantiate TownPlazaArena");

        // 6. Wire MatchManager spawns (arenaSpawnPoints[0..3], spawnPointA/B), zone culling roots, and verify voidKillY.
        Transform[] spawns = new Transform[4];
        for (int i = 0; i < 4; i++)
        {
            spawns[i] = instance.transform.Find($"Markers/Spawns/SpawnPoint_{i + 1}");
        }

        GameObject lobbyRoot = FindLobbyRoot(mapRoot);
        MatchManager matchManager = Object.FindAnyObjectByType<MatchManager>(FindObjectsInactive.Include);
        string wireSummary;
        if (matchManager != null)
        {
            Undo.RecordObject(matchManager, "Wire Town Plaza Spawns & Zone Culling");
            SerializedObject so = new SerializedObject(matchManager);

            SerializedProperty arrayProp = so.FindProperty("arenaSpawnPoints");
            if (arrayProp != null)
            {
                arrayProp.arraySize = spawns.Length;
                for (int i = 0; i < spawns.Length; i++)
                {
                    arrayProp.GetArrayElementAtIndex(i).objectReferenceValue = spawns[i];
                }
            }

            SerializedProperty spawnAProp = so.FindProperty("spawnPointA");
            SerializedProperty spawnBProp = so.FindProperty("spawnPointB");
            if (spawnAProp != null && spawns[0] != null) spawnAProp.objectReferenceValue = spawns[0];
            if (spawnBProp != null && spawns[1] != null) spawnBProp.objectReferenceValue = spawns[1];

            SerializedProperty lobbyZoneProp = so.FindProperty("lobbyZoneRoot");
            SerializedProperty arenaZoneProp = so.FindProperty("arenaZoneRoot");
            if (lobbyZoneProp != null && lobbyRoot != null) lobbyZoneProp.objectReferenceValue = lobbyRoot;
            if (arenaZoneProp != null) arenaZoneProp.objectReferenceValue = instance;

            // Verify voidKillY sits safely below both Lobby and Town Plaza floor.
            float lobbyY = matchManager.lobbySpawnPoint != null ? matchManager.lobbySpawnPoint.position.y : -4.5f;
            float arenaFloorY = instance.transform.position.y;
            float minSafeFloorY = Mathf.Min(lobbyY, arenaFloorY);
            SerializedProperty voidYProp = so.FindProperty("voidKillY");
            float finalVoidY = voidYProp != null ? voidYProp.floatValue : matchManager.voidKillY;
            if (voidYProp != null && finalVoidY > minSafeFloorY - 12f)
            {
                finalVoidY = Mathf.Min(-20f, minSafeFloorY - 15f);
                voidYProp.floatValue = finalVoidY;
            }

            so.ApplyModifiedProperties();
            EditorUtility.SetDirty(matchManager);

            wireSummary = $"MatchManager wired: arenaSpawnPoints=4, spawnPointA=SpawnPoint_1, spawnPointB=SpawnPoint_2, lobbyZoneRoot={(lobbyRoot != null ? lobbyRoot.name : "null")}, arenaZoneRoot={instance.name}, voidKillY={finalVoidY:F1} (Lobby Y={lobbyY:F2}, Arena Y={arenaFloorY:F2}).";
        }
        else
        {
            wireSummary = "WARNING: No MatchManager found in Game.unity; spawns were NOT wired automatically.";
        }

        // 7. Apply non-baking Lobby Terrain LOD clamps & static architectural flags so Game.unity stays fast.
        OptimizeLobbyTerrainAndStaticFlags(lobbyRoot, out int terrainsClamped, out int lobbyStaticsFlagged);

        Undo.CollapseUndoOperations(undoGroup);
        EditorSceneManager.MarkSceneDirty(activeScene);
        AssetDatabase.Refresh();

        Selection.activeGameObject = instance;
        if (SceneView.lastActiveSceneView != null)
        {
            SceneView.lastActiveSceneView.FrameSelected();
        }

        Debug.Log(
            $"[TownPlazaArenaBuilder] Swapped placeholder arena in '{GameScenePath}':\n" +
            $"  - Disabled old arena: {(oldArena != null ? oldArena.name : "(not found)")}\n" +
            $"  - Lobby intact: {(lobbyRoot != null ? $"Map/{lobbyRoot.name} (clamped {terrainsClamped} Terrain(s), flagged {lobbyStaticsFlagged} static shell objects)" : "unchanged")}\n" +
            $"  - Placed '{instance.name}' at world {instance.transform.position}\n" +
            $"  - {wireSummary}\n" +
            $"  - Tip: run 'Slinger > Optimize Game Scene & Bake Occlusion Culling' after saving to bake camera occlusion.\n" +
            $"  - Press Ctrl+S to save Game.unity (or Ctrl+Z to undo the entire swap).");
    }

    [MenuItem("Slinger/Optimize Game Scene & Bake Occlusion Culling", priority = 14)]
    public static void OptimizeGameSceneAndBakeOcclusion()
    {
        Scene activeScene = SceneManager.GetActiveScene();
        if (!activeScene.IsValid() || activeScene.path != GameScenePath)
        {
            if (!File.Exists(GameScenePath))
            {
                Debug.LogError($"[TownPlazaArenaBuilder] Game scene not found at '{GameScenePath}'.");
                return;
            }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return;
            }
            activeScene = EditorSceneManager.OpenScene(GameScenePath, OpenSceneMode.Single);
        }

        Undo.SetCurrentGroupName("Optimize Game Scene & Bake Occlusion Culling");
        int undoGroup = Undo.GetCurrentGroup();

        GameObject mapRoot = FindRootInActiveScene("Map");
        GameObject lobbyRoot = FindLobbyRoot(mapRoot);
        GameObject arenaRoot = FindArenaRoot(mapRoot);

        // 1. Optimize Lobby Terrains (detail/tree draw distances & pixel error) and static Lobby shell.
        OptimizeLobbyTerrainAndStaticFlags(lobbyRoot, out int terrainsClamped, out int lobbyStaticsFlagged);

        // 2. Ensure MatchManager zone culling roots are wired if present.
        MatchManager matchManager = Object.FindAnyObjectByType<MatchManager>(FindObjectsInactive.Include);
        bool wiredZones = false;
        if (matchManager != null && (lobbyRoot != null || arenaRoot != null))
        {
            Undo.RecordObject(matchManager, "Wire MatchManager Zone Culling Roots");
            SerializedObject so = new SerializedObject(matchManager);
            SerializedProperty lobbyProp = so.FindProperty("lobbyZoneRoot");
            SerializedProperty arenaProp = so.FindProperty("arenaZoneRoot");
            if (lobbyProp != null && lobbyRoot != null) lobbyProp.objectReferenceValue = lobbyRoot;
            if (arenaProp != null && arenaRoot != null) arenaProp.objectReferenceValue = arenaRoot;
            so.ApplyModifiedProperties();
            EditorUtility.SetDirty(matchManager);
            wiredZones = true;
        }

        Undo.CollapseUndoOperations(undoGroup);
        EditorSceneManager.MarkSceneDirty(activeScene);

        // 3. Configure & bake Static Occlusion Culling (Camera.useOcclusionCulling is enabled on Player 1).
        StaticOcclusionCulling.smallestOccluder = 2.0f;
        StaticOcclusionCulling.smallestHole = 0.25f;
        StaticOcclusionCulling.backfaceThreshold = 100f;
        bool baked = StaticOcclusionCulling.Compute();

        EditorSceneManager.MarkSceneDirty(activeScene);

        Debug.Log(
            $"[TownPlazaArenaBuilder] Game Scene Culling Optimization complete:\n" +
            $"  - Lobby Terrains clamped (Detail<=55, Tree<=120, PixelError>=12): {terrainsClamped}\n" +
            $"  - Lobby static shell objects flagged (Log Walls, Floor and Ceiling, Walls): {lobbyStaticsFlagged}\n" +
            $"  - MatchManager zone roots wired: {(wiredZones ? "yes" : "skipped")}\n" +
            $"  - Static Occlusion Culling bake (occluder=2.0, hole=0.25, backface=100): {(baked ? "SUCCEEDED" : "FAILED / CANCELLED")}\n" +
            $"  - Press Ctrl+S to save Game.unity.");
    }

    private static GameObject FindLobbyRoot(GameObject mapRoot)
    {
        if (mapRoot != null)
        {
            Transform t = mapRoot.transform.Find("Lobby");
            if (t != null) return t.gameObject;
        }
        return FindRootInActiveScene("Lobby");
    }

    private static GameObject FindArenaRoot(GameObject mapRoot)
    {
        if (mapRoot != null)
        {
            Transform t = mapRoot.transform.Find(RootName);
            if (t != null) return t.gameObject;
        }
        return FindRootInActiveScene(RootName);
    }

    private static void OptimizeLobbyTerrainAndStaticFlags(GameObject lobbyRoot, out int terrainsClamped, out int staticsFlagged)
    {
        terrainsClamped = 0;
        staticsFlagged = 0;
        if (lobbyRoot == null) return;

        // Clamp active Terrain draw distances under Map/Lobby (e.g. Lobby/WindowTrees/Terrain).
        Terrain[] terrains = lobbyRoot.GetComponentsInChildren<Terrain>(false);
        foreach (Terrain t in terrains)
        {
            if (t == null) continue;
            float newDetail = Mathf.Min(t.detailObjectDistance, 55f);
            float newTree = Mathf.Min(t.treeDistance, 120f);
            float newError = Mathf.Max(t.heightmapPixelError, 12f);

            if (!Mathf.Approximately(t.detailObjectDistance, newDetail)
                || !Mathf.Approximately(t.treeDistance, newTree)
                || !Mathf.Approximately(t.heightmapPixelError, newError))
            {
                Undo.RecordObject(t, "Optimize Lobby Terrain Distances");
                t.detailObjectDistance = newDetail;
                t.treeDistance = newTree;
                t.heightmapPixelError = newError;
                EditorUtility.SetDirty(t);
            }
            terrainsClamped++;
        }

        // Flag ONLY static architectural shell groups in Map/Lobby (never touch Luna, CardShop, Cards, LobbySpawn, WindowTrees).
        const StaticEditorFlags lobbyShellFlags =
            StaticEditorFlags.BatchingStatic |
            StaticEditorFlags.OccluderStatic |
            StaticEditorFlags.OccludeeStatic;

        string[] staticShellNames = { "Log Walls", "Floor and Ceiling", "Walls" };
        foreach (string groupName in staticShellNames)
        {
            Transform group = lobbyRoot.transform.Find(groupName);
            if (group == null) continue;
            staticsFlagged += SetStaticFlagsSubtreeWithUndo(group, lobbyShellFlags);
        }
    }

    private static int SetStaticFlagsSubtreeWithUndo(Transform node, StaticEditorFlags flags)
    {
        int count = 0;
        if (node == null) return 0;

        StaticEditorFlags current = GameObjectUtility.GetStaticEditorFlags(node.gameObject);
        if ((current & flags) != flags)
        {
            Undo.RecordObject(node.gameObject, "Set Static Occlusion Flags");
            GameObjectUtility.SetStaticEditorFlags(node.gameObject, current | flags);
            EditorUtility.SetDirty(node.gameObject);
        }
        count++;

        for (int i = 0; i < node.childCount; i++)
        {
            count += SetStaticFlagsSubtreeWithUndo(node.GetChild(i), flags);
        }
        return count;
    }

    // -------------------------------------------------------------------------
    // Core Hierarchy Assembly
    // -------------------------------------------------------------------------

    private static GameObject BuildArenaHierarchy(Palette p)
    {
        BeginBoxMeshCache();
        try
        {
            GameObject root = new GameObject(RootName);
            root.transform.position = Vector3.zero;
            root.transform.rotation = Quaternion.identity;

            BuildFloorAndPerimeter(root.transform, p);
            BuildCentralPlaza(root.transform, p);
            BuildNorthOverlookAndStairs(root.transform, p);
            BuildWestDistrict(root.transform, p);
            BuildEastDistrict(root.transform, p);
            BuildSouthEastMarket(root.transform, p);
            BuildSouthLane(root.transform, p);
            BuildMarkers(root.transform);

            // Combine all ~164 static visual meshes into ~13 per-material combined meshes
            // (persisted in TownPlazaCombinedVisuals.asset), strip redundant renderers/empty visual
            // nodes while keeping every Collider and Markers/ intact, and mark static flags.
            CombineStaticVisualsByMaterial(root);
            ApplyStaticFlagsExcludingMarkers(root);

            return root;
        }
        finally
        {
            EndBoxMeshCache();
        }
    }

    private static void CombineStaticVisualsByMaterial(GameObject root)
    {
        MeshRenderer[] renderers = root.GetComponentsInChildren<MeshRenderer>(true);
        Dictionary<Material, List<MeshFilter>> byMat = new Dictionary<Material, List<MeshFilter>>();
        List<MeshRenderer> toStrip = new List<MeshRenderer>();

        foreach (MeshRenderer mr in renderers)
        {
            if (mr == null) continue;
            MeshFilter mf = mr.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null || !mf.sharedMesh.isReadable) continue;
            Material mat = mr.sharedMaterial;
            if (mat == null) continue;

            if (!byMat.TryGetValue(mat, out List<MeshFilter> list))
            {
                list = new List<MeshFilter>();
                byMat[mat] = list;
            }
            list.Add(mf);
            toStrip.Add(mr);
        }

        // Load or create the persistent TownPlazaCombinedVisuals.asset sub-asset container.
        Mesh containerRoot = AssetDatabase.LoadAssetAtPath<Mesh>(CombinedVisualsAssetPath);
        Dictionary<string, Mesh> existingSubMeshes = new Dictionary<string, Mesh>();
        if (containerRoot == null)
        {
            containerRoot = new Mesh { name = "TownPlazaCombinedVisuals_Root" };
            AssetDatabase.CreateAsset(containerRoot, CombinedVisualsAssetPath);
        }
        else
        {
            Object[] all = AssetDatabase.LoadAllAssetsAtPath(CombinedVisualsAssetPath);
            foreach (Object obj in all)
            {
                if (obj is Mesh m && m != containerRoot && !string.IsNullOrEmpty(m.name))
                {
                    existingSubMeshes[m.name] = m;
                }
            }
        }

        // Sort materials deterministically by name so rebuilds always produce the exact same hierarchy order.
        List<Material> sortedMats = new List<Material>(byMat.Keys);
        sortedMats.Sort((a, b) => string.CompareOrdinal(a.name, b.name));

        Transform combinedGroup = CreateGroup("CombinedVisuals", root.transform);
        combinedGroup.SetAsFirstSibling();

        Matrix4x4 rootWorldToLocal = root.transform.worldToLocalMatrix;
        HashSet<string> usedNames = new HashSet<string>();

        foreach (Material mat in sortedMats)
        {
            List<MeshFilter> filters = byMat[mat];
            CombineInstance[] instances = new CombineInstance[filters.Count];
            int totalVerts = 0;

            for (int i = 0; i < filters.Count; i++)
            {
                MeshFilter mf = filters[i];
                instances[i] = new CombineInstance
                {
                    mesh = mf.sharedMesh,
                    transform = rootWorldToLocal * mf.transform.localToWorldMatrix
                };
                totalVerts += mf.sharedMesh.vertexCount;
            }

            Mesh tempCombined = new Mesh
            {
                indexFormat = totalVerts > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16
            };
            tempCombined.CombineMeshes(instances, mergeSubMeshes: true, useMatrices: true);
            tempCombined.RecalculateBounds();

            string subName = $"Combined_{mat.name}";
            usedNames.Add(subName);

            Mesh persistedMesh;
            if (existingSubMeshes.TryGetValue(subName, out Mesh existing) && existing != null)
            {
                existing.Clear();
                existing.indexFormat = tempCombined.indexFormat;
                existing.vertices = tempCombined.vertices;
                existing.normals = tempCombined.normals;
                existing.uv = tempCombined.uv;
                existing.triangles = tempCombined.triangles;
                existing.RecalculateBounds();
                EditorUtility.SetDirty(existing);
                Object.DestroyImmediate(tempCombined);
                persistedMesh = existing;
            }
            else
            {
                tempCombined.name = subName;
                AssetDatabase.AddObjectToAsset(tempCombined, containerRoot);
                EditorUtility.SetDirty(containerRoot);
                persistedMesh = tempCombined;
            }

            GameObject combinedObj = CreateMeshObject(subName, combinedGroup, persistedMesh, mat, addMeshCollider: false);
            MeshRenderer combinedMr = combinedObj.GetComponent<MeshRenderer>();
            bool noShadowCast = mat.name == "Mat_PlazaFloor"
                             || mat.name == "Mat_FloorAccent"
                             || mat.name == "Mat_StatueOrb";
            combinedMr.shadowCastingMode = noShadowCast ? ShadowCastingMode.Off : ShadowCastingMode.On;
            combinedMr.receiveShadows = mat.name != "Mat_StatueOrb";
        }

        // Prune any stale combined sub-assets from prior builds.
        bool prunedStale = false;
        foreach (var kv in existingSubMeshes)
        {
            if (!usedNames.Contains(kv.Key) && kv.Value != null)
            {
                Object.DestroyImmediate(kv.Value, allowDestroyingAssets: true);
                prunedStale = true;
            }
        }
        if (prunedStale)
        {
            EditorUtility.SetDirty(containerRoot);
        }
        AssetDatabase.SaveAssets();

        // Strip redundant MeshRenderer + MeshFilter from source objects (all Colliders stay untouched!).
        foreach (MeshRenderer mr in toStrip)
        {
            if (mr == null) continue;
            GameObject go = mr.gameObject;
            MeshFilter mf = go.GetComponent<MeshFilter>();
            Object.DestroyImmediate(mr);
            if (mf != null) Object.DestroyImmediate(mf);
        }

        // Prune now-empty visual-only GameObjects bottom-up (preserving Colliders, Lights, Renderers, and Markers).
        Transform markersRoot = root.transform.Find("Markers");
        PruneEmptyVisualNodes(root.transform, root.transform, combinedGroup, markersRoot);
    }

    private static void PruneEmptyVisualNodes(Transform node, Transform root, Transform combinedGroup, Transform markersRoot)
    {
        if (node == combinedGroup || node == markersRoot) return;

        for (int i = node.childCount - 1; i >= 0; i--)
        {
            PruneEmptyVisualNodes(node.GetChild(i), root, combinedGroup, markersRoot);
        }

        if (node == root) return;
        if (node.childCount > 0) return;

        GameObject go = node.gameObject;
        if (go.GetComponent<Collider>() != null) return;
        if (go.GetComponent<Renderer>() != null) return;
        if (go.GetComponent<Light>() != null) return;

        Object.DestroyImmediate(go);
    }

    private static void ApplyStaticFlagsExcludingMarkers(GameObject root)
    {
        const StaticEditorFlags staticFlags =
            StaticEditorFlags.BatchingStatic |
            StaticEditorFlags.OccluderStatic |
            StaticEditorFlags.OccludeeStatic;

        Transform markersRoot = root.transform.Find("Markers");
        ApplyStaticFlagsRecursive(root.transform, markersRoot, staticFlags);
    }

    private static void ApplyStaticFlagsRecursive(Transform node, Transform markersRoot, StaticEditorFlags flags)
    {
        if (node == markersRoot) return;
        GameObjectUtility.SetStaticEditorFlags(node.gameObject, flags);
        for (int i = 0; i < node.childCount; i++)
        {
            ApplyStaticFlagsRecursive(node.GetChild(i), markersRoot, flags);
        }
    }

    private static void SavePrefabAsset(GameObject root)
    {
        PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
    }

    private static GameObject FindRootInActiveScene(string name)
    {
        Scene active = SceneManager.GetActiveScene();
        if (!active.IsValid()) return null;
        foreach (GameObject go in active.GetRootGameObjects())
        {
            if (go.name == name) return go;
        }
        return null;
    }

    // -------------------------------------------------------------------------
    // 1. Circular Floor & Outer Perimeter Wall
    // -------------------------------------------------------------------------

    private static void BuildFloorAndPerimeter(Transform parent, Palette p)
    {
        Transform group = CreateGroup("FloorAndPerimeter", parent);

        // Main circular courtyard disc (top surface at Y = 0.0, thickness 1.0m).
        Mesh discMesh = SaveOrUpdateMesh("ArenaFloorDisc",
            CreateCylinderDiscMesh(ArenaRadius + PerimeterWallThickness, 1.0f, 64, TileCobble));
        GameObject floorObj = CreateMeshObject("ArenaFloor_Disc", group, discMesh, p.Floor, addMeshCollider: false);
        floorObj.transform.localPosition = new Vector3(0f, -0.5f, 0f);

        // Single flat seam-free BoxCollider covering the circular floor (top flush at Y = 0).
        BoxCollider floorCol = floorObj.AddComponent<BoxCollider>();
        floorCol.center = Vector3.zero;
        floorCol.size = new Vector3((ArenaRadius + PerimeterWallThickness) * 2f, 1.0f, (ArenaRadius + PerimeterWallThickness) * 2f);

        // Subtle visual plaza floor rings for spatial readability in first person.
        Mesh outerTrimMesh = SaveOrUpdateMesh("PlazaTrimOuter",
            CreateFlatRingMesh(ArenaRadius - 1.2f, ArenaRadius, 0.015f, 64, TileCobble));
        CreateMeshObject("PlazaRingTrim_Outer", group, outerTrimMesh, p.FloorAccent, addMeshCollider: false);

        Mesh midTrimMesh = SaveOrUpdateMesh("PlazaTrimMid",
            CreateFlatRingMesh(9.3f, 9.9f, 0.015f, 48, TileCobble));
        CreateMeshObject("PlazaRingTrim_Mid", group, midTrimMesh, p.FloorAccent, addMeshCollider: false);

        // Circular outer perimeter masonry wall (visual 64-seg ring + stone coping rim).
        Mesh wallMesh = SaveOrUpdateMesh("PerimeterWallRing",
            CreateArcWallMesh(ArenaRadius, ArenaRadius + PerimeterWallThickness, PerimeterWallHeight, 0f, 360f, 64, TileStone));
        CreateMeshObject("PerimeterWall_Visual", group, wallMesh, p.PerimeterWall, addMeshCollider: false);

        Mesh copingMesh = SaveOrUpdateMesh("PerimeterWallCoping",
            CreateArcWallMesh(ArenaRadius - 0.12f, ArenaRadius + PerimeterWallThickness + 0.12f, 0.24f, 0f, 360f, 64, TileStone));
        GameObject coping = CreateMeshObject("PerimeterWall_Coping", group, copingMesh, p.ViaductStone, addMeshCollider: false);
        coping.transform.localPosition = new Vector3(0f, PerimeterWallHeight, 0f);

        // Ring of 32 overlapping BoxColliders around the perimeter (extends to Y = 8.5m so even
        // Double Jump + ramp boost cannot escape into the void).
        Transform colGroup = CreateGroup("PerimeterWall_Colliders", group);
        const int segCount = 32;
        float colliderHeight = 8.5f;
        float segAngle = 360f / segCount;
        float chordLen = 2f * ArenaRadius * Mathf.Tan(Mathf.Deg2Rad * (segAngle * 0.5f)) + 0.35f;
        float midR = ArenaRadius + PerimeterWallThickness * 0.5f;

        for (int i = 0; i < segCount; i++)
        {
            float angleDeg = i * segAngle;
            float rad = angleDeg * Mathf.Deg2Rad;
            GameObject seg = new GameObject($"PerimeterCol_{i:00}");
            seg.transform.SetParent(colGroup, false);
            seg.transform.localPosition = new Vector3(Mathf.Cos(rad) * midR, colliderHeight * 0.5f, Mathf.Sin(rad) * midR);
            // Local +X points radially outward; +Z is tangent.
            seg.transform.localRotation = Quaternion.Euler(0f, -angleDeg, 0f);
            BoxCollider bc = seg.AddComponent<BoxCollider>();
            bc.size = new Vector3(PerimeterWallThickness, colliderHeight, chordLen);
        }
    }

    // -------------------------------------------------------------------------
    // 2. Central 3-Tier Circular Stepped Pedestal, Wizard Statue & 4 Benches
    // -------------------------------------------------------------------------

    private static void BuildCentralPlaza(Transform parent, Palette p)
    {
        Transform group = CreateGroup("CentralPlaza", parent);

        // Visual 3-tier circular stepped pedestal (no colliders on sharp visual edges).
        float[] radii = { 5.2f, 3.8f, 2.4f };
        float tierStep = 0.22f;
        for (int i = 0; i < 3; i++)
        {
            float topY = (i + 1) * tierStep;
            float h = tierStep;
            Material tierMat = i == 1 ? p.FloorAccent : p.ViaductStone;
            Mesh tierMesh = SaveOrUpdateMesh($"PedestalTier_{i + 1}",
                CreateCylinderDiscMesh(radii[i], h, 48, GetTileMeters(tierMat)));
            GameObject tierObj = CreateMeshObject($"SteppedPedestal_Tier{i + 1}", group, tierMesh,
                tierMat, addMeshCollider: false);
            tierObj.transform.localPosition = new Vector3(0f, topY - h * 0.5f, 0f);
        }

        // Smooth 26-degree beveled 3-tier walkable collider so PlayerMovement glides up with zero snagging.
        Mesh bevelColMesh = SaveOrUpdateMesh("PedestalWalkableCollider", CreateBeveledDaisColliderMesh(radii, tierStep, 48));
        GameObject daisColObj = new GameObject("SteppedPedestal_WalkableCollider");
        daisColObj.transform.SetParent(group, false);
        MeshCollider daisCol = daisColObj.AddComponent<MeshCollider>();
        daisCol.sharedMesh = bevelColMesh;

        // Central Wizard Statue (stands on Tier 3 at Y = 0.66m, facing South / -Z).
        BuildWizardStatue(group, new Vector3(0f, 3f * tierStep, 0f), p);

        // 4 Curved Low Cover Benches encircling the central dais (0.76m tall = crouch cover, standing peekable).
        Transform benches = CreateGroup("CentralBenches", group);
        const float benchInnerR = 8.0f;
        const float benchOuterR = 9.1f;
        const float benchHeight = 0.76f;

        CreateCurvedBench("Bench_NW", benches, benchInnerR, benchOuterR, benchHeight, 150f, 184f, 10, p.CoverStone);
        CreateCurvedBench("Bench_SW", benches, benchInnerR, benchOuterR, benchHeight, 206f, 248f, 12, p.CoverStone);
        CreateCurvedBench("Bench_NE", benches, benchInnerR, benchOuterR, benchHeight, -4f, 30f, 10, p.CoverStone);
        CreateCurvedBench("Bench_SE", benches, benchInnerR, benchOuterR, benchHeight, 296f, 334f, 11, p.CoverStone);

        // Small crate tucked against the outer-West end of the SW bench (as shown in mockup).
        CreateBoxProp("Crate_SWBench", benches, new Vector3(-8.55f, 0f, -4.95f),
            new Vector3(1.05f, 1.05f, 1.05f), 28f, p.WoodProp, collider: true);
    }

    private static void BuildWizardStatue(Transform parent, Vector3 basePos, Palette p)
    {
        Transform statue = CreateGroup("WizardStatue", parent);
        statue.localPosition = basePos;
        // Face South (-Z) toward the main courtyard, matching the mockup silhouette.
        statue.localRotation = Quaternion.Euler(0f, 180f, 0f);

        // Circular stone plinth
        Mesh plinthMesh = SaveOrUpdateMesh("StatuePlinth", CreateCylinderDiscMesh(1.22f, 0.34f, 24, TileStone));
        GameObject plinth = CreateMeshObject("Plinth", statue, plinthMesh, p.PerimeterWall, addMeshCollider: false);
        plinth.transform.localPosition = new Vector3(0f, 0.17f, 0f);

        // Flowing conical wizard robe
        Mesh robeMesh = SaveOrUpdateMesh("StatueRobe", CreateConeFrustumMesh(1.02f, 0.42f, 2.35f, 24, TileStatue));
        GameObject robe = CreateMeshObject("Robe", statue, robeMesh, p.StatueStone, addMeshCollider: false);
        robe.transform.localPosition = new Vector3(0f, 0.34f, 0f);

        // Shoulder mantle / cape
        Mesh capeMesh = SaveOrUpdateMesh("StatueCape", CreateConeFrustumMesh(0.72f, 0.38f, 0.65f, 20, TileStatue));
        GameObject cape = CreateMeshObject("ShoulderCape", statue, capeMesh, p.StatueStone, addMeshCollider: false);
        cape.transform.localPosition = new Vector3(0f, 2.25f, 0f);

        // Hooded head
        GameObject head = CreateVisualPrimitive("Head", PrimitiveType.Sphere, statue, p.StatueStone);
        head.transform.localPosition = new Vector3(0f, 3.05f, 0.04f);
        head.transform.localScale = new Vector3(0.62f, 0.68f, 0.64f);

        Mesh hoodMesh = SaveOrUpdateMesh("StatueHood", CreateConeFrustumMesh(0.46f, 0.06f, 0.72f, 16, TileStatue));
        GameObject hood = CreateMeshObject("HoodPoint", statue, hoodMesh, p.StatueStone, addMeshCollider: false);
        hood.transform.localPosition = new Vector3(0f, 3.08f, -0.04f);
        hood.transform.localRotation = Quaternion.Euler(-16f, 0f, 0f);

        // Outstretched casting arm (viewer's left = statue's right = +X when facing -Z)
        GameObject castArm = CreateVisualPrimitive("Arm_Cast", PrimitiveType.Capsule, statue, p.StatueStone);
        castArm.transform.localPosition = new Vector3(0.68f, 2.48f, 0.12f);
        castArm.transform.localRotation = Quaternion.Euler(10f, 0f, -52f);
        castArm.transform.localScale = new Vector3(0.32f, 0.52f, 0.32f);

        // Raised staff arm (viewer's right = statue's left = -X when facing -Z, matching mockup!)
        GameObject staffArm = CreateVisualPrimitive("Arm_Staff", PrimitiveType.Capsule, statue, p.StatueStone);
        staffArm.transform.localPosition = new Vector3(-0.62f, 2.68f, 0.14f);
        staffArm.transform.localRotation = Quaternion.Euler(-14f, 0f, 58f);
        staffArm.transform.localScale = new Vector3(0.30f, 0.54f, 0.30f);

        // Wizard Staff + Arcane Orb finial (held on viewer's right / East side of statue)
        Mesh staffMesh = SaveOrUpdateMesh("StatueStaffShaft", CreateCylinderDiscMesh(0.055f, 3.90f, 12, TileWood));
        GameObject staffShaft = CreateMeshObject("StaffShaft", statue, staffMesh, p.WoodDark, addMeshCollider: false);
        staffShaft.transform.localPosition = new Vector3(-0.96f, 2.15f, 0.12f);
        staffShaft.transform.localRotation = Quaternion.Euler(0f, 0f, 10f);

        GameObject staffOrb = CreateVisualPrimitive("StaffOrb", PrimitiveType.Sphere, statue, p.StatueOrb);
        staffOrb.transform.localPosition = new Vector3(-1.32f, 4.18f, 0.12f);
        staffOrb.transform.localScale = new Vector3(0.46f, 0.46f, 0.46f);

        // Solid clean CapsuleCollider for the statue body (blocks projectiles & players cleanly).
        CapsuleCollider col = statue.gameObject.AddComponent<CapsuleCollider>();
        col.center = new Vector3(0f, 1.95f, 0f);
        col.radius = 1.05f;
        col.height = 3.9f;
    }

    private static void CreateCurvedBench(
        string name, Transform parent,
        float innerR, float outerR, float height,
        float startAngleDeg, float endAngleDeg, int segments,
        Material mat)
    {
        Mesh mesh = SaveOrUpdateMesh(name + "_Mesh",
            CreateArcWallMesh(innerR, outerR, height, startAngleDeg, endAngleDeg, segments, GetTileMeters(mat)));
        GameObject bench = CreateMeshObject(name, parent, mesh, mat, addMeshCollider: false);

        // Add smooth tangent BoxColliders along the curve (4 segments keeps PhysX fast and gap-free).
        int colSegs = Mathf.Max(3, segments / 2);
        float totalDeg = endAngleDeg - startAngleDeg;
        float stepDeg = totalDeg / colSegs;
        float midR = (innerR + outerR) * 0.5f;
        float thickness = outerR - innerR;
        float chordLen = 2f * outerR * Mathf.Sin(Mathf.Deg2Rad * (stepDeg * 0.5f)) + 0.08f;

        for (int i = 0; i < colSegs; i++)
        {
            float a = startAngleDeg + (i + 0.5f) * stepDeg;
            float rad = a * Mathf.Deg2Rad;
            GameObject c = new GameObject($"Col_{i}");
            c.transform.SetParent(bench.transform, false);
            c.transform.localPosition = new Vector3(Mathf.Cos(rad) * midR, height * 0.5f, Mathf.Sin(rad) * midR);
            c.transform.localRotation = Quaternion.Euler(0f, -a, 0f);
            BoxCollider bc = c.AddComponent<BoxCollider>();
            bc.size = new Vector3(thickness, height, chordLen);
        }
    }

    // -------------------------------------------------------------------------
    // 3. Elevated North V-Overlook, Arched Viaducts & Symmetrical NW/NE Stairs
    // -------------------------------------------------------------------------

    private static void BuildNorthOverlookAndStairs(Transform parent, Palette p)
    {
        Transform group = CreateGroup("NorthOverlook", parent);

        Vector2 vTip = new Vector2(0f, 10.5f);
        Vector2 shoulderW = new Vector2(-11.6f, 18.8f);
        Vector2 shoulderE = new Vector2(11.6f, 18.8f);
        float shoulderR = shoulderW.magnitude; // ~22.09m
        float shoulderAngleE = Mathf.Atan2(shoulderE.y, shoulderE.x) * Mathf.Rad2Deg; // ~58.33 deg
        float shoulderAngleW = Mathf.Atan2(shoulderW.y, shoulderW.x) * Mathf.Rad2Deg; // ~121.67 deg
        float stairTopAngleE = 39.0f;
        float stairTopAngleW = 141.0f;
        // Pull OverlookDeck radial end-caps back by 1.5 deg so they never overhang the skewed
        // inner corner of the straight chord staircases; TopLanding_Bridge fills the crest flush.
        float deckEndAngleE = stairTopAngleE + 1.5f; // 40.5 deg
        float deckEndAngleW = stairTopAngleW - 1.5f; // 139.5 deg

        // 3A. Elevated V-shaped North Overlook Deck Slab (Y = 2.8m to 3.2m).
        Mesh deckMesh = SaveOrUpdateMesh("NorthOverlookDeck",
            CreateOverlookDeckMesh(
                ArenaRadius + 0.1f, shoulderR,
                deckEndAngleE, shoulderAngleE, shoulderAngleW, deckEndAngleW,
                vTip, OverlookHeight - OverlookSlabThickness, OverlookHeight, TileStone));
        CreateMeshObject("OverlookDeck", group, deckMesh, p.ViaductStone, addMeshCollider: true);

        // Low decorative trim curb (0.20m tall, non-colliding so players can jump off cleanly).
        BuildOverlookEdgeTrim(group, vTip, shoulderW, shoulderE, p.PerimeterWall);

        // 3B. Arched Viaduct Colonnades under both V-arms (4 arches per side, passable undercroft!).
        float deckUnderside = OverlookHeight - OverlookSlabThickness; // 2.8m
        BuildViaductArm("Viaduct_WestArm", group, shoulderW, vTip, 4, deckUnderside, 0.90f, p.ViaductStone);
        BuildViaductArm("Viaduct_EastArm", group, vTip, shoulderE, 4, deckUnderside, 0.90f, p.ViaductStone);

        // Prominent square corner pier supporting the central V-tip apex.
        CreateBoxProp("Viaduct_CenterApexPier", group, new Vector3(vTip.x, 0f, vTip.y),
            new Vector3(1.15f, OverlookHeight, 1.15f), 0f, p.PerimeterWall, collider: true);

        // Shoulder piers at the transition from straight V-arms to curved outer wings.
        CreateBoxProp("Viaduct_ShoulderPier_W", group, new Vector3(shoulderW.x, 0f, shoulderW.y),
            new Vector3(1.2f, OverlookHeight, 1.2f), 35f, p.PerimeterWall, collider: true);
        CreateBoxProp("Viaduct_ShoulderPier_E", group, new Vector3(shoulderE.x, 0f, shoulderE.y),
            new Vector3(1.2f, OverlookHeight, 1.2f), -35f, p.PerimeterWall, collider: true);

        // 3C. Solid curved retaining walls under the outer NW and NE wings (shoulder -> deck end)
        // plus radial end abutments cleanly sealing the deck underside next to each staircase.
        BuildCurvedRetainingWing("Viaduct_WestWingWall", group, shoulderR - 0.45f, shoulderR + 0.45f,
            deckUnderside, shoulderAngleW, deckEndAngleW, 10, p.ViaductStone);
        BuildCurvedRetainingWing("Viaduct_EastWingWall", group, shoulderR - 0.45f, shoulderR + 0.45f,
            deckUnderside, deckEndAngleE, shoulderAngleE, 10, p.ViaductStone);

        // Seal only the gap between the curved retaining wing (shoulderR) and the inner edge of
        // the staircase (ArenaRadius - stairWidth - 0.20m) so the abutment never intrudes into the ramp.
        const float stairWidth = 3.6f;
        float abutmentOuterR = ArenaRadius - stairWidth - 0.20f;
        BuildWingEndAbutment("Viaduct_WestWingEndWall", group, deckEndAngleW, shoulderR, abutmentOuterR, deckUnderside, p.ViaductStone);
        BuildWingEndAbutment("Viaduct_EastWingEndWall", group, deckEndAngleE, shoulderR, abutmentOuterR, deckUnderside, p.ViaductStone);

        // 3D. Undercroft back retaining walls (4.2m behind the V-arches -> playable flanking colonnade!).
        BuildUndercroftBackWalls(group, vTip, shoulderW, shoulderE, deckUnderside, p.PerimeterWall);

        // 3E. Symmetrical NW and NE Perimeter Staircases (single convex 25.3 deg wedge collider + 14 visual steps).
        BuildPerimeterStaircase("Stairs_NW", group, stairTopAngleW, 155.87f, ArenaRadius, stairWidth, OverlookHeight, p);
        BuildPerimeterStaircase("Stairs_NE", group, stairTopAngleE, 24.13f, ArenaRadius, stairWidth, OverlookHeight, p);
    }

    private static void BuildOverlookEdgeTrim(Transform parent, Vector2 vTip, Vector2 shoulderW, Vector2 shoulderE, Material mat)
    {
        Transform trimGroup = CreateGroup("OverlookEdgeTrim", parent);
        CreateBeamBetween("Trim_WestArm", trimGroup,
            new Vector3(shoulderW.x, OverlookHeight + 0.10f, shoulderW.y),
            new Vector3(vTip.x, OverlookHeight + 0.10f, vTip.y),
            0.30f, 0.20f, mat, collider: false);
        CreateBeamBetween("Trim_EastArm", trimGroup,
            new Vector3(vTip.x, OverlookHeight + 0.10f, vTip.y),
            new Vector3(shoulderE.x, OverlookHeight + 0.10f, shoulderE.y),
            0.30f, 0.20f, mat, collider: false);
    }

    private static void BuildViaductArm(
        string name, Transform parent, Vector2 start, Vector2 end,
        int archCount, float height, float thickness, Material mat)
    {
        Transform arm = CreateGroup(name, parent);
        Vector2 delta = end - start;
        float totalLen = delta.magnitude;
        float bayWidth = totalLen / archCount;
        float yaw = Mathf.Atan2(delta.x, delta.y) * Mathf.Rad2Deg; // +Z along delta

        // Build one reusable arch bay procedural mesh (local X = thickness, Z = bayWidth, Y = 0..height).
        float pierWidth = 0.66f;
        float openingWidth = bayWidth - pierWidth;
        float archRadius = openingWidth * 0.5f;
        float springHeight = Mathf.Min(height - archRadius - 0.28f, 1.38f);
        float archApexY = springHeight + archRadius; // ~2.45m -> generous clearance over 1.35m player!

        Mesh bayMesh = SaveOrUpdateMesh("ViaductArchBay",
            CreateArchBayMesh(bayWidth, height, thickness, openingWidth, springHeight, 12, GetTileMeters(mat)));

        Vector2 dir = delta.normalized;
        for (int i = 0; i < archCount; i++)
        {
            Vector2 center = start + dir * ((i + 0.5f) * bayWidth);
            GameObject bay = CreateMeshObject($"ArchBay_{i + 1}", arm, bayMesh, mat, addMeshCollider: false);
            bay.transform.localPosition = new Vector3(center.x, 0f, center.y);
            bay.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);

            // Clean BoxColliders for the two half-piers + overhead lintel (leaves archway 100% open!).
            float halfPier = pierWidth * 0.5f;
            AddChildBoxCollider(bay.transform, "PierCol_A",
                new Vector3(0f, height * 0.5f, -bayWidth * 0.5f + halfPier * 0.5f),
                new Vector3(thickness, height, halfPier));
            AddChildBoxCollider(bay.transform, "PierCol_B",
                new Vector3(0f, height * 0.5f, bayWidth * 0.5f - halfPier * 0.5f),
                new Vector3(thickness, height, halfPier));
            float lintelH = Mathf.Max(0.25f, height - archApexY);
            AddChildBoxCollider(bay.transform, "LintelCol",
                new Vector3(0f, height - lintelH * 0.5f, 0f),
                new Vector3(thickness, lintelH, openingWidth));
        }
    }

    private static void BuildCurvedRetainingWing(
        string name, Transform parent,
        float innerR, float outerR, float height,
        float startAngleDeg, float endAngleDeg, int segments, Material mat)
    {
        Mesh mesh = SaveOrUpdateMesh(name + "_Mesh",
            CreateArcWallMesh(innerR, outerR, height, startAngleDeg, endAngleDeg, segments, GetTileMeters(mat)));
        GameObject wing = CreateMeshObject(name, parent, mesh, mat, addMeshCollider: false);

        int colSegs = 5;
        float stepDeg = (endAngleDeg - startAngleDeg) / colSegs;
        float midR = (innerR + outerR) * 0.5f;
        float thick = outerR - innerR;
        float chordLen = 2f * outerR * Mathf.Sin(Mathf.Deg2Rad * (stepDeg * 0.5f)) + 0.15f;

        for (int i = 0; i < colSegs; i++)
        {
            float a = startAngleDeg + (i + 0.5f) * stepDeg;
            float rad = a * Mathf.Deg2Rad;
            GameObject c = new GameObject($"Col_{i}");
            c.transform.SetParent(wing.transform, false);
            c.transform.localPosition = new Vector3(Mathf.Cos(rad) * midR, height * 0.5f, Mathf.Sin(rad) * midR);
            c.transform.localRotation = Quaternion.Euler(0f, -a, 0f);
            BoxCollider bc = c.AddComponent<BoxCollider>();
            bc.size = new Vector3(thick, height, chordLen);
        }
    }

    private static void BuildUndercroftBackWalls(
        Transform parent, Vector2 vTip, Vector2 shoulderW, Vector2 shoulderE, float height, Material mat)
    {
        Transform backGroup = CreateGroup("Undercroft_BackRetainingWalls", parent);
        // Offset ~4.2m North behind the V-arches to form a spacious arched flanking gallery.
        Vector2 backTip = new Vector2(0f, vTip.y + 5.2f);          // (0, 15.7)
        Vector2 backW = new Vector2(shoulderW.x, shoulderW.y + 5.2f); // (-11.6, 24.0), R = 26.66m
        Vector2 backE = new Vector2(shoulderE.x, shoulderE.y + 5.2f); // (+11.6, 24.0), R = 26.66m

        CreateBeamBetween("BackWall_West", backGroup,
            new Vector3(backW.x, height * 0.5f, backW.y),
            new Vector3(backTip.x, height * 0.5f, backTip.y),
            0.9f, height, mat, collider: true);
        CreateBeamBetween("BackWall_East", backGroup,
            new Vector3(backTip.x, height * 0.5f, backTip.y),
            new Vector3(backE.x, height * 0.5f, backE.y),
            0.9f, height, mat, collider: true);

        // Close the East/West ends behind the viaduct shoulders so the undercroft is neatly sealed.
        CreateBeamBetween("EndWall_West", backGroup,
            new Vector3(shoulderW.x, height * 0.5f, shoulderW.y),
            new Vector3(backW.x, height * 0.5f, backW.y),
            0.9f, height, mat, collider: true);
        CreateBeamBetween("EndWall_East", backGroup,
            new Vector3(shoulderE.x, height * 0.5f, shoulderE.y),
            new Vector3(backE.x, height * 0.5f, backE.y),
            0.9f, height, mat, collider: true);
    }

    private static void BuildPerimeterStaircase(
        string name, Transform parent,
        float topAngleDeg, float bottomAngleDeg,
        float outerRadius, float stairWidth, float riseHeight, Palette p)
    {
        Transform stairGroup = CreateGroup(name, parent);

        float midR = outerRadius - stairWidth * 0.5f - 0.15f; // ~26.05m so outer edge stays inside R = 28m
        float topRad = topAngleDeg * Mathf.Deg2Rad;
        float botRad = bottomAngleDeg * Mathf.Deg2Rad;

        Vector3 topPt = new Vector3(Mathf.Cos(topRad) * midR, riseHeight, Mathf.Sin(topRad) * midR);
        Vector3 botPt = new Vector3(Mathf.Cos(botRad) * midR, 0f, Mathf.Sin(botRad) * midR);

        Vector3 flatDelta = new Vector3(topPt.x - botPt.x, 0f, topPt.z - botPt.z);
        float runLen = flatDelta.magnitude;
        float slopeLen = Mathf.Sqrt(runLen * runLen + riseHeight * riseHeight);
        float slopeAngleDeg = Mathf.Atan2(riseHeight, runLen) * Mathf.Rad2Deg; // ~25.3 deg!
        Quaternion yawRot = Quaternion.LookRotation(flatDelta.normalized, Vector3.up);

        // Visual steps (14 steps, NO colliders so PlayerMovement never snags on vertical risers).
        const int stepCount = 14;
        float stepRun = runLen / stepCount;
        float stepRise = riseHeight / stepCount;

        Transform stepsVisual = CreateGroup("VisualSteps", stairGroup);
        for (int i = 0; i < stepCount; i++)
        {
            float t = (i + 0.5f) / stepCount;
            float stepTopY = (i + 1) * stepRise;
            Vector3 flatPos = Vector3.Lerp(new Vector3(botPt.x, 0f, botPt.z), new Vector3(topPt.x, 0f, topPt.z), t);
            Material stepMat = i % 2 == 0 ? p.ViaductStone : p.FloorAccent;
            Vector3 stepSize = new Vector3(stairWidth, stepTopY, stepRun + 0.04f);
            GameObject step = CreateMetricBoxObject($"Step_{i + 1:00}", stepsVisual, stepSize, stepMat, collider: false);
            step.transform.localPosition = new Vector3(flatPos.x, stepTopY * 0.5f, flatPos.z);
            step.transform.localRotation = yawRot;
        }

        // Solid inner cheek/balustrade wall bordering the arena side of the staircase.
        // Determine which side (+/- right of yawRot) faces inward toward the origin.
        Vector3 midPos = (topPt + botPt) * 0.5f;
        Vector3 rightVec = yawRot * Vector3.right;
        float innerSign = Vector3.Dot(rightVec, -new Vector3(midPos.x, 0f, midPos.z)) >= 0f ? 1f : -1f;

        Vector3 cheekSize = new Vector3(0.45f, 0.95f, slopeLen);
        GameObject cheek = CreateMetricBoxObject("InnerCheekWall", stairGroup, cheekSize, p.PerimeterWall, collider: true);
        Vector3 cheekCenter = new Vector3(midPos.x, riseHeight * 0.5f + 0.35f, midPos.z)
                              + rightVec * (innerSign * (stairWidth * 0.5f + 0.24f));
        cheek.transform.localPosition = cheekCenter;
        cheek.transform.localRotation = yawRot * Quaternion.Euler(-slopeAngleDeg, 0f, 0f);

        // Single clean convex triangular-prism wedge MeshCollider spanning exactly from (botPt, Y = 0)
        // to (topPt, Y = riseHeight). Seals 100% of the underside with zero geometry poking through
        // the sloped ramp surface and zero bottom/top lip.
        Mesh wedgeMesh = SaveOrUpdateMesh("StairWedgeCollider", CreateStairWedgeColliderMesh(stairWidth, runLen, riseHeight));
        GameObject wedgeObj = new GameObject("StairRamp_WedgeCollider");
        wedgeObj.transform.SetParent(stairGroup, false);
        wedgeObj.transform.localPosition = botPt;
        wedgeObj.transform.localRotation = yawRot;
        MeshCollider wedgeCol = wedgeObj.AddComponent<MeshCollider>();
        wedgeCol.sharedMesh = wedgeMesh;
        wedgeCol.convex = true;

        // Flush visual + collider top landing bridge starting strictly AT topPt and extending
        // +1.8m forward into OverlookDeck. Visual mesh sits 4mm below deck top to avoid z-fighting
        // while its BoxCollider top stays flush at exact Y = riseHeight (zero lip, zero visual gap).
        const float bridgeLen = 1.8f;
        const float zFightDrop = 0.004f;
        Vector3 bridgeSize = new Vector3(stairWidth + 0.2f, OverlookSlabThickness, bridgeLen);
        GameObject topBridge = CreateMetricBoxObject("TopLanding_Bridge", stairGroup, bridgeSize, p.ViaductStone, collider: true);
        topBridge.transform.localPosition = topPt
                                            + (yawRot * Vector3.forward) * (bridgeLen * 0.5f)
                                            + Vector3.down * (OverlookSlabThickness * 0.5f + zFightDrop);
        topBridge.transform.localRotation = yawRot;
        BoxCollider topBridgeCol = topBridge.GetComponent<BoxCollider>();
        if (topBridgeCol != null) topBridgeCol.center = new Vector3(0f, zFightDrop, 0f);
    }

    private static void BuildWingEndAbutment(
        string name, Transform parent, float angleDeg, float innerR, float outerR, float height, Material mat)
    {
        float rad = angleDeg * Mathf.Deg2Rad;
        Vector3 a = new Vector3(Mathf.Cos(rad) * innerR, height * 0.5f, Mathf.Sin(rad) * innerR);
        Vector3 b = new Vector3(Mathf.Cos(rad) * outerR, height * 0.5f, Mathf.Sin(rad) * outerR);
        CreateBeamBetween(name, parent, a, b, 0.85f, height, mat, collider: true);
    }

    // -------------------------------------------------------------------------
    // 4. West District: Medieval House, Flanking Cover, Crates & Barrels
    // -------------------------------------------------------------------------

    private static void BuildWestDistrict(Transform parent, Palette p)
    {
        Transform group = CreateGroup("WestDistrict", parent);

        // Medieval House on West flank (ridge runs SSW -> NNE, long facade faces ESE toward center).
        BuildMedievalHouse(group, new Vector3(-19.6f, 0f, 1.2f), 24f, p);

        // NW flanking low cover walls (1.20m tall: breaks standing LOS, jump-peekable/vaultable).
        CreateBoxProp("CoverWall_NW_Outer", group, new Vector3(-11.4f, 0f, 12.2f),
            new Vector3(4.0f, 1.20f, 1.05f), 34f, p.CoverStone, collider: true);
        CreateBoxProp("CoverWall_NW_Inner", group, new Vector3(-6.8f, 0f, 7.6f),
            new Vector3(3.6f, 1.20f, 1.05f), -35f, p.CoverStone, collider: true);

        // Flanking wooden crates near House NE and SE corners.
        CreateBoxProp("Crate_HouseNE", group, new Vector3(-13.4f, 0f, 7.8f),
            new Vector3(1.20f, 1.15f, 1.20f), 15f, p.WoodProp, collider: true);
        CreateBoxProp("Crate_HouseSE", group, new Vector3(-14.6f, 0f, -3.5f),
            new Vector3(1.25f, 1.20f, 1.25f), 24f, p.WoodProp, collider: true);

        // SW upper barrel pair (south of the West House).
        Transform swBarrelsUpper = CreateGroup("Barrels_SW_Upper", group);
        CreateBarrel("Barrel_SW_1", swBarrelsUpper, new Vector3(-20.4f, 0f, -9.8f), p);
        CreateBarrel("Barrel_SW_2", swBarrelsUpper, new Vector3(-19.2f, 0f, -10.9f), p);

        // SW prominent tall cover wall (2.40m tall: true hard sightline breaker) + lower barrel pair.
        CreateBoxProp("CoverWall_SW_Tall", group, new Vector3(-14.4f, 0f, -16.8f),
            new Vector3(6.6f, 2.40f, 1.10f), 38f, p.CoverStone, collider: true);

        Transform swBarrelsLower = CreateGroup("Barrels_SW_Lower", group);
        CreateBarrel("Barrel_SW_3", swBarrelsLower, new Vector3(-10.5f, 0f, -19.6f), p);
        CreateBarrel("Barrel_SW_4", swBarrelsLower, new Vector3(-9.5f, 0f, -20.3f), p);
    }

    private static void BuildMedievalHouse(Transform parent, Vector3 pos, float yawDeg, Palette p)
    {
        Transform house = CreateGroup("MedievalHouse", parent);
        house.localPosition = pos;
        house.localRotation = Quaternion.Euler(0f, yawDeg, 0f);

        const float width = 5.4f;
        const float length = 9.0f;
        const float wallH = 3.8f;
        const float ridgeAdd = 2.2f; // roof peak at Y = 6.0m

        // Main stucco body + BoxCollider.
        CreateBoxProp("MainBody", house, Vector3.zero, new Vector3(width, wallH, length), 0f, p.HouseWall, collider: true);

        // Stone foundation trim.
        CreateBoxProp("FoundationTrim", house, Vector3.zero, new Vector3(width + 0.16f, 0.45f, length + 0.16f), 0f, p.PerimeterWall, collider: false);

        // Pitched gable roof with eave overhang + MeshCollider.
        Mesh roofMesh = SaveOrUpdateMesh("HouseGableRoof", CreateGableRoofMesh(width, length, ridgeAdd, 0.35f, TileRoof));
        GameObject roof = CreateMeshObject("PitchedRoof", house, roofMesh, p.HouseRoof, addMeshCollider: true);
        roof.transform.localPosition = new Vector3(0f, wallH, 0f);

        // Chimney on the back-North roof slope (upper-left slope in mockup!).
        CreateBoxProp("Chimney", house, new Vector3(-1.35f, wallH + 0.5f, 2.2f),
            new Vector3(0.95f, 2.65f, 1.10f), 0f, p.PerimeterWall, collider: true);
        CreateBoxProp("ChimneyCap", house, new Vector3(-1.35f, wallH + 3.15f, 2.2f),
            new Vector3(1.12f, 0.18f, 1.26f), 0f, p.ViaductStone, collider: false);

        // Plaza-facing East (+X) arched doorway + 2 flanking windows.
        float eastFaceX = width * 0.5f + 0.04f;
        CreateBoxProp("DoorFrame", house, new Vector3(eastFaceX, 0f, -0.6f),
            new Vector3(0.14f, 2.15f, 1.55f), 0f, p.WoodDark, collider: false);
        CreateBoxProp("Window_East_N", house, new Vector3(eastFaceX, 1.55f, 2.4f),
            new Vector3(0.12f, 1.15f, 0.85f), 0f, p.WoodDark, collider: false);
        CreateBoxProp("Window_East_S", house, new Vector3(eastFaceX, 1.55f, -3.1f),
            new Vector3(0.12f, 1.15f, 0.85f), 0f, p.WoodDark, collider: false);

        // South (-Z) gable end windows (2 windows matching mockup).
        float southFaceZ = -length * 0.5f - 0.04f;
        CreateBoxProp("Window_South_W", house, new Vector3(-1.35f, 1.55f, southFaceZ),
            new Vector3(0.85f, 1.10f, 0.12f), 0f, p.WoodDark, collider: false);
        CreateBoxProp("Window_South_E", house, new Vector3(1.35f, 1.55f, southFaceZ),
            new Vector3(0.85f, 1.10f, 0.12f), 0f, p.WoodDark, collider: false);
    }

    // -------------------------------------------------------------------------
    // 5. East District: Medieval Chapel, Bell Tower & Flanking Props
    // -------------------------------------------------------------------------

    private static void BuildEastDistrict(Transform parent, Palette p)
    {
        Transform group = CreateGroup("EastDistrict", parent);

        // Medieval Chapel + tall Bell Tower/Spire on East flank (faces WSW toward center).
        BuildMedievalChapel(group, new Vector3(19.0f, 0f, 1.6f), -26f, p);

        // NE upper-mid cover wall (tilts NW-SE perpendicular to NE viaduct arm, matching mockup).
        CreateBoxProp("CoverWall_NE_Outer", group, new Vector3(11.8f, 0f, 12.0f),
            new Vector3(4.0f, 1.20f, 1.05f), 38f, p.CoverStone, collider: true);

        // Barrel + Crate pair tucked below the NE viaduct arches.
        Transform neProps = CreateGroup("Props_NE_BarrelAndCrate", group);
        CreateBarrel("Barrel_NE", neProps, new Vector3(6.4f, 0f, 8.2f), p);
        CreateBoxProp("Crate_NE", neProps, new Vector3(8.0f, 0f, 7.9f),
            new Vector3(1.18f, 1.15f, 1.18f), -18f, p.WoodProp, collider: true);

        // Chapel flanking crates & front low cover barrier.
        CreateBoxProp("Crate_ChapelNW", group, new Vector3(13.8f, 0f, 4.2f),
            new Vector3(1.20f, 1.20f, 1.20f), -26f, p.WoodProp, collider: true);
        CreateBoxProp("CoverWall_ChapelFront", group, new Vector3(14.0f, 0f, -1.4f),
            new Vector3(3.8f, 1.20f, 1.05f), 64f, p.CoverStone, collider: true);
        CreateBoxProp("Crate_ChapelSW", group, new Vector3(16.2f, 0f, -4.4f),
            new Vector3(1.20f, 1.20f, 1.20f), -26f, p.WoodProp, collider: true);
    }

    private static void BuildMedievalChapel(Transform parent, Vector3 pos, float yawDeg, Palette p)
    {
        Transform chapel = CreateGroup("MedievalChapel", parent);
        chapel.localPosition = pos;
        chapel.localRotation = Quaternion.Euler(0f, yawDeg, 0f);

        const float naveW = 5.0f;
        const float naveL = 8.4f;
        const float naveH = 4.2f;
        const float roofAdd = 2.4f; // nave ridge at Y = 6.6m

        // Main chapel nave body + BoxCollider.
        CreateBoxProp("NaveBody", chapel, Vector3.zero, new Vector3(naveW, naveH, naveL), 0f, p.ChapelWall, collider: true);
        CreateBoxProp("NavePlinth", chapel, Vector3.zero, new Vector3(naveW + 0.18f, 0.45f, naveL + 0.18f), 0f, p.PerimeterWall, collider: false);

        // Steep pitched roof over nave.
        Mesh naveRoofMesh = SaveOrUpdateMesh("ChapelGableRoof", CreateGableRoofMesh(naveW, naveL, roofAdd, 0.30f, TileRoof));
        GameObject naveRoof = CreateMeshObject("NaveRoof", chapel, naveRoofMesh, p.ChapelRoof, addMeshCollider: true);
        naveRoof.transform.localPosition = new Vector3(0f, naveH, 0f);

        // Two tall arched Gothic-style windows on the West (-X) plaza-facing wall.
        float westFaceX = -naveW * 0.5f - 0.04f;
        CreateArchedWindowAccent("Window_West_N", chapel, new Vector3(westFaceX, 1.25f, 1.75f), 0f, p.WoodDark);
        CreateArchedWindowAccent("Window_West_S", chapel, new Vector3(westFaceX, 1.25f, -1.65f), 0f, p.WoodDark);

        // Tall SE Bell Tower & Pyramidal Spire (signature East landmark, apex at Y = 11.8m!).
        const float towerSize = 3.0f;
        const float towerH = 8.8f;
        const float spireH = 3.0f;
        Vector3 towerPos = new Vector3(1.55f, 0f, -3.25f);

        CreateBoxProp("BellTowerBody", chapel, towerPos, new Vector3(towerSize, towerH, towerSize), 0f, p.ChapelWall, collider: true);
        CreateBoxProp("BellTowerCornice", chapel, towerPos + new Vector3(0f, towerH - 0.25f, 0f),
            new Vector3(towerSize + 0.28f, 0.28f, towerSize + 0.28f), 0f, p.ViaductStone, collider: false);

        Mesh spireMesh = SaveOrUpdateMesh("ChapelBellSpire", CreatePyramidMesh(towerSize + 0.25f, towerSize + 0.25f, spireH, TileRoof));
        GameObject spire = CreateMeshObject("BellTowerSpire", chapel, spireMesh, p.ChapelRoof, addMeshCollider: true);
        spire.transform.localPosition = towerPos + new Vector3(0f, towerH, 0f);

        // Belfry arched openings on the 4 upper faces of the bell tower.
        float halfT = towerSize * 0.5f + 0.04f;
        CreateArchedWindowAccent("Belfry_W", chapel, towerPos + new Vector3(-halfT, 6.4f, 0f), 0f, p.WoodDark, scale: 0.78f);
        CreateArchedWindowAccent("Belfry_E", chapel, towerPos + new Vector3(halfT, 6.4f, 0f), 0f, p.WoodDark, scale: 0.78f);
        CreateArchedWindowAccent("Belfry_S", chapel, towerPos + new Vector3(0f, 6.4f, -halfT), 90f, p.WoodDark, scale: 0.78f);
        CreateArchedWindowAccent("Belfry_N", chapel, towerPos + new Vector3(0f, 6.4f, halfT), 90f, p.WoodDark, scale: 0.78f);
    }

    private static void CreateArchedWindowAccent(string name, Transform parent, Vector3 pos, float yawDeg, Material mat, float scale = 1.0f)
    {
        Transform win = CreateGroup(name, parent);
        win.localPosition = pos;
        win.localRotation = Quaternion.Euler(0f, yawDeg, 0f);

        float w = 0.85f * scale;
        float rectH = 1.25f * scale;
        CreateBoxProp("Rect", win, Vector3.zero, new Vector3(0.12f, rectH, w), 0f, mat, collider: false);

        GameObject arch = CreateVisualPrimitive("ArchTop", PrimitiveType.Cylinder, win, mat);
        arch.transform.localPosition = new Vector3(0f, rectH, 0f);
        arch.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
        arch.transform.localScale = new Vector3(w, 0.06f, w);
    }

    // -------------------------------------------------------------------------
    // 6. Southeast Market Courtyard (Posts, 3 Stalls, Benches, Crates, Divider)
    // -------------------------------------------------------------------------

    private static void BuildSouthEastMarket(Transform parent, Palette p)
    {
        Transform group = CreateGroup("SouthEastMarket", parent);

        // Subtle curved visual floor apron & border curb separating the SE market courtyard.
        BuildMarketBorder(group, p);

        // 3 Wooden Market Stalls / Tables with tucked benches & flanking crates.
        BuildMarketStall("MarketStall_NE", group, new Vector3(16.8f, 0f, -11.4f), 28f, p);
        CreateBoxProp("Crate_MarketNE", group, new Vector3(20.0f, 0f, -13.6f),
            new Vector3(1.10f, 1.05f, 1.10f), 28f, p.WoodProp, collider: true);

        BuildMarketStall("MarketStall_CW", group, new Vector3(10.4f, 0f, -15.4f), -36f, p);
        CreateBoxProp("Crate_MarketCW", group, new Vector3(8.8f, 0f, -17.6f),
            new Vector3(1.05f, 1.05f, 1.05f), -36f, p.WoodProp, collider: true);

        BuildMarketStall("MarketStall_SE", group, new Vector3(14.4f, 0f, -18.4f), -36f, p);
        CreateBoxProp("Crate_MarketSE", group, new Vector3(11.0f, 0f, -21.2f),
            new Vector3(1.12f, 1.05f, 1.12f), -36f, p.WoodProp, collider: true);

        // West Market Dividing Wall (2.35m tall hard cover) + outer crate.
        CreateBoxProp("MarketDividerWall", group, new Vector3(5.8f, 0f, -19.8f),
            new Vector3(4.6f, 2.35f, 1.00f), 58f, p.CoverStone, collider: true);
        CreateBoxProp("Crate_MarketDivider", group, new Vector3(4.4f, 0f, -22.2f),
            new Vector3(1.15f, 1.10f, 1.15f), 22f, p.WoodProp, collider: true);
    }

    private static void BuildMarketBorder(Transform parent, Palette p)
    {
        Transform border = CreateGroup("MarketBorder", parent);

        // Two vertical timber corner posts framing the inner entrance of the market courtyard.
        Vector3 postNE = new Vector3(14.4f, 0f, -8.4f);
        Vector3 postSW = new Vector3(6.4f, 0f, -16.8f);

        CreateBoxProp("MarketPost_NE", border, postNE, new Vector3(0.28f, 2.35f, 0.28f), 0f, p.WoodDark, collider: true);
        CreateBoxProp("MarketPost_SW", border, postSW, new Vector3(0.28f, 2.35f, 0.28f), 0f, p.WoodDark, collider: true);

        // Walkable flush stone curb line arcing gently between the two posts (visual only, zero snag!).
        const int arcSegs = 8;
        Vector3 ctrl = new Vector3(11.8f, 0f, -14.0f); // slight inward curve matching mockup
        Vector3 prev = postNE;
        for (int i = 1; i <= arcSegs; i++)
        {
            float t = i / (float)arcSegs;
            float u = 1f - t;
            Vector3 curr = u * u * postNE + 2f * u * t * ctrl + t * t * postSW;
            CreateBeamBetween($"MarketCurb_{i}", border,
                new Vector3(prev.x, 0.03f, prev.z),
                new Vector3(curr.x, 0.03f, curr.z),
                0.22f, 0.06f, p.FloorAccent, collider: false);
            prev = curr;
        }
    }

    private static void BuildMarketStall(string name, Transform parent, Vector3 pos, float yawDeg, Palette p)
    {
        Transform stall = CreateGroup(name, parent);
        stall.localPosition = pos;
        stall.localRotation = Quaternion.Euler(0f, yawDeg, 0f);

        const float tableL = 3.5f;
        const float tableW = 2.0f;
        const float tableTopY = 1.05f;
        const float topThick = 0.14f;
        const float legSize = 0.18f;

        // Tabletop (1.05m tall -> vaultable/jumpable platform, breaks crouching LOS).
        CreateBoxProp("TableTop", stall, new Vector3(0f, tableTopY - topThick, 0f),
            new Vector3(tableL, topThick, tableW), 0f, p.WoodProp, collider: false);

        // 4 sturdy corner legs.
        float lx = tableL * 0.5f - 0.20f;
        float lz = tableW * 0.5f - 0.20f;
        float legH = tableTopY - topThick;
        CreateBoxProp("Leg_FL", stall, new Vector3(-lx, 0f, -lz), new Vector3(legSize, legH, legSize), 0f, p.WoodDark, collider: false);
        CreateBoxProp("Leg_FR", stall, new Vector3(lx, 0f, -lz), new Vector3(legSize, legH, legSize), 0f, p.WoodDark, collider: false);
        CreateBoxProp("Leg_BL", stall, new Vector3(-lx, 0f, lz), new Vector3(legSize, legH, legSize), 0f, p.WoodDark, collider: false);
        CreateBoxProp("Leg_BR", stall, new Vector3(lx, 0f, lz), new Vector3(legSize, legH, legSize), 0f, p.WoodDark, collider: false);

        // Tucked wooden bench beneath the front side (as drawn under every stall in mockup).
        CreateBoxProp("Bench", stall, new Vector3(0f, 0f, -0.35f),
            new Vector3(tableL - 0.9f, 0.48f, 0.55f), 0f, p.WoodDark, collider: false);

        // Single clean BoxCollider encapsulating the table footprint so players jump onto it smoothly
        // without getting stuck under the legs.
        BoxCollider col = stall.gameObject.AddComponent<BoxCollider>();
        col.center = new Vector3(0f, tableTopY * 0.5f, 0f);
        col.size = new Vector3(tableL, tableTopY, tableW);
    }

    // -------------------------------------------------------------------------
    // 7. South Open Lane Cover Blocks
    // -------------------------------------------------------------------------

    private static void BuildSouthLane(Transform parent, Palette p)
    {
        Transform group = CreateGroup("SouthLane", parent);

        // South-central cover block breaking direct center-to-south sightline.
        CreateBoxProp("CoverBlock_SouthCenter", group, new Vector3(-0.3f, 0f, -12.5f),
            new Vector3(3.4f, 1.20f, 1.05f), 36f, p.CoverStone, collider: true);

        // South-outer cover block breaking direct SW-to-SE lane sightline.
        CreateBoxProp("CoverBlock_SouthOuter", group, new Vector3(-4.4f, 0f, -20.2f),
            new Vector3(4.2f, 1.20f, 1.05f), 8f, p.CoverStone, collider: true);
    }

    // -------------------------------------------------------------------------
    // 8. Gameplay Markers (Spawns & Contested Mana Pickups)
    // -------------------------------------------------------------------------

    private static void BuildMarkers(Transform parent)
    {
        Transform markers = CreateGroup("Markers", parent);

        // 4 distinct character spawns arranged as two symmetric opposing pairs across all 4 quadrants:
        //   Pair 0 (South Flanks):   SpawnPoint_1 (SW Courtyard) vs. SpawnPoint_2 (SE Courtyard) -> 38.0m apart, both 20.2m to center.
        //   Pair 1 (North Avenues):  SpawnPoint_3 (NW Avenue)    vs. SpawnPoint_4 (NE Avenue)    -> 36.0m apart, both 20.8m to center,
        //                            100% LOS-blocked by the Viaduct Center Apex Pier at (0, +10.5).
        // Y = 1.0m safely clears Player 1's capsule bottom (-0.80m world offset).
        Transform spawns = CreateGroup("Spawns", markers);
        CreateMarker("SpawnPoint_1", spawns, new Vector3(-19.0f, 1.0f, -6.8f),   68f);
        CreateMarker("SpawnPoint_2", spawns, new Vector3( 19.0f, 1.0f, -6.8f),  -68f);
        CreateMarker("SpawnPoint_3", spawns, new Vector3(-18.0f, 1.0f,  10.5f), 118f);
        CreateMarker("SpawnPoint_4", spawns, new Vector3( 18.0f, 1.0f,  10.5f),-118f);

        // Contested ManaRefillPickup anchor transforms (empty transforms ready for ManaRefillPickup).
        Transform pickups = CreateGroup("ManaPickups", markers);
        CreateMarker("ManaPickup_NorthOverlook", pickups, new Vector3(0.0f, OverlookHeight + 0.80f, 12.2f), 180f);
        CreateMarker("ManaPickup_CenterDais", pickups, new Vector3(0.0f, 0.66f + 0.80f, -3.1f), 0f);
        CreateMarker("ManaPickup_SouthLane", pickups, new Vector3(-1.8f, 0.80f, -17.2f), 0f);
        CreateMarker("ManaPickup_MarketCourtyard", pickups, new Vector3(13.5f, 0.80f, -14.2f), 0f);
        CreateMarker("ManaPickup_NorthUndercroft", pickups, new Vector3(0.0f, 0.80f, 13.4f), 180f);
    }

    private static void CreateMarker(string name, Transform parent, Vector3 pos, float yawDeg)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localRotation = Quaternion.Euler(0f, yawDeg, 0f);
    }

    // -------------------------------------------------------------------------
    // Reusable Prop & Primitive Helpers
    // -------------------------------------------------------------------------

    private static Transform CreateGroup(string name, Transform parent)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        return go.transform;
    }

    private static float GetTileMeters(Material mat)
    {
        if (mat == null) return 2.5f;
        switch (mat.name)
        {
            case "Mat_PlazaFloor":
            case "Mat_FloorAccent":
                return TileCobble;
            case "Mat_PerimeterWall":
            case "Mat_ViaductStone":
            case "Mat_CoverStone":
                return TileStone;
            case "Mat_HouseWall":
            case "Mat_ChapelWall":
                return TileStucco;
            case "Mat_HouseRoof":
            case "Mat_ChapelRoof":
                return TileRoof;
            case "Mat_WoodProp":
            case "Mat_WoodDark":
                return TileWood;
            case "Mat_StatueStone":
                return TileStatue;
            default:
                return 2.5f;
        }
    }

    private static GameObject CreateMetricBoxObject(
        string name, Transform parent, Vector3 size, Material mat, bool collider)
    {
        Mesh mesh = GetOrCreateBoxMesh(size, GetTileMeters(mat));
        GameObject go = CreateMeshObject(name, parent, mesh, mat, addMeshCollider: false);
        go.transform.localScale = Vector3.one;

        if (collider)
        {
            BoxCollider bc = go.AddComponent<BoxCollider>();
            bc.size = size;
        }
        return go;
    }

    private static GameObject CreateBoxProp(
        string name, Transform parent, Vector3 basePos, Vector3 size, float yawDeg, Material mat, bool collider)
    {
        GameObject go = CreateMetricBoxObject(name, parent, size, mat, collider);
        go.transform.localPosition = basePos + new Vector3(0f, size.y * 0.5f, 0f);
        go.transform.localRotation = Quaternion.Euler(0f, yawDeg, 0f);
        return go;
    }

    private static void CreateBarrel(string name, Transform parent, Vector3 basePos, Palette p)
    {
        const float diameter = 0.86f;
        const float height = 1.15f;

        Mesh bodyMesh = SaveOrUpdateMesh("BarrelBody_Mesh", CreateCylinderDiscMesh(diameter * 0.5f, height, 20, TileWood));
        GameObject go = CreateMeshObject(name, parent, bodyMesh, p.WoodProp, addMeshCollider: false);
        go.transform.localPosition = basePos + new Vector3(0f, height * 0.5f, 0f);

        CapsuleCollider col = go.AddComponent<CapsuleCollider>();
        col.radius = diameter * 0.5f;
        col.height = height;

        // Subtle dark iron/wood hoop rings for silhouette readability (visual only).
        Mesh hoopMesh = SaveOrUpdateMesh("BarrelHoop_Mesh", CreateCylinderDiscMesh(diameter * 0.52f, 0.09f, 20, TileWood));
        GameObject hoopLower = CreateMeshObject("Hoop_Lower", go.transform, hoopMesh, p.WoodDark, addMeshCollider: false);
        hoopLower.transform.localPosition = new Vector3(0f, -height * 0.23f, 0f);

        GameObject hoopUpper = CreateMeshObject("Hoop_Upper", go.transform, hoopMesh, p.WoodDark, addMeshCollider: false);
        hoopUpper.transform.localPosition = new Vector3(0f, height * 0.23f, 0f);
    }

    private static GameObject CreateVisualPrimitive(string name, PrimitiveType type, Transform parent, Material mat)
    {
        GameObject go = GameObject.CreatePrimitive(type);
        go.name = name;
        go.transform.SetParent(parent, false);
        Collider c = go.GetComponent<Collider>();
        if (c != null) Object.DestroyImmediate(c);
        MeshRenderer mr = go.GetComponent<MeshRenderer>();
        if (mr != null) mr.sharedMaterial = mat;
        return go;
    }

    private static void CreateBeamBetween(
        string name, Transform parent, Vector3 a, Vector3 b,
        float thickness, float height, Material mat, bool collider)
    {
        Vector3 delta = b - a;
        float len = new Vector2(delta.x, delta.z).magnitude;
        if (len < 0.001f) return;

        Vector3 beamSize = new Vector3(thickness, height, len + thickness * 0.5f);
        GameObject go = CreateMetricBoxObject(name, parent, beamSize, mat, collider);
        go.transform.localPosition = (a + b) * 0.5f;
        go.transform.localRotation = Quaternion.LookRotation(new Vector3(delta.x, 0f, delta.z).normalized, Vector3.up);
    }

    private static void AddChildBoxCollider(Transform parent, string name, Vector3 center, Vector3 size)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = center;
        BoxCollider bc = go.AddComponent<BoxCollider>();
        bc.size = size;
    }

    private static GameObject CreateMeshObject(string name, Transform parent, Mesh mesh, Material mat, bool addMeshCollider)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        MeshFilter mf = go.AddComponent<MeshFilter>();
        mf.sharedMesh = mesh;
        MeshRenderer mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = ShadowCastingMode.On;
        mr.receiveShadows = true;

        if (addMeshCollider)
        {
            MeshCollider mc = go.AddComponent<MeshCollider>();
            mc.sharedMesh = mesh;
        }
        return go;
    }

    // -------------------------------------------------------------------------
    // Transient Per-Build Metric-UV Box Cache (baked into TownPlazaCombinedVisuals.asset)
    // -------------------------------------------------------------------------

    private static void BeginBoxMeshCache()
    {
        tempBoxMeshCache = new Dictionary<string, Mesh>();
    }

    private static void EndBoxMeshCache()
    {
        if (tempBoxMeshCache != null)
        {
            foreach (var kv in tempBoxMeshCache)
            {
                if (kv.Value != null)
                {
                    Object.DestroyImmediate(kv.Value);
                }
            }
            tempBoxMeshCache = null;
        }
    }

    private static Mesh GetOrCreateBoxMesh(Vector3 size, float tileMeters)
    {
        int qx = Mathf.Max(1, Mathf.RoundToInt(size.x * 100f));
        int qy = Mathf.Max(1, Mathf.RoundToInt(size.y * 100f));
        int qz = Mathf.Max(1, Mathf.RoundToInt(size.z * 100f));
        int qt = Mathf.Max(10, Mathf.RoundToInt(tileMeters * 100f));
        string key = $"Box_{qx}x{qy}x{qz}_T{qt}";

        if (tempBoxMeshCache != null && tempBoxMeshCache.TryGetValue(key, out Mesh cached) && cached != null)
        {
            return cached;
        }

        Vector3 qSize = new Vector3(qx * 0.01f, qy * 0.01f, qz * 0.01f);
        float qTile = qt * 0.01f;
        Mesh built = CreateMetricBoxMesh(qSize, qTile);
        built.name = key;

        if (tempBoxMeshCache != null)
        {
            tempBoxMeshCache[key] = built;
        }
        return built;
    }

    /// <summary>
    /// Builds an axis-aligned box with exact dimensions baked into vertices (scale 1,1,1)
    /// and world-space metric UVs on all 6 faces so stone courses and wood planks never stretch.
    /// </summary>
    private static Mesh CreateMetricBoxMesh(Vector3 size, float tileMeters)
    {
        float hx = size.x * 0.5f;
        float hy = size.y * 0.5f;
        float hz = size.z * 0.5f;
        float inv = 1f / Mathf.Max(0.1f, tileMeters);
        float uX = size.x * inv;
        float uY = size.y * inv;
        float uZ = size.z * inv;

        Mesh mesh = new Mesh();
        List<Vector3> verts = new List<Vector3>(24);
        List<Vector2> uvs = new List<Vector2>(24);
        List<int> tris = new List<int>(36);

        void AddFace(Vector3 bl, Vector3 tl, Vector3 tr, Vector3 br, float uLen, float vLen)
        {
            int idx = verts.Count;
            verts.Add(bl); verts.Add(tl); verts.Add(tr); verts.Add(br);
            uvs.Add(new Vector2(0f, 0f));
            uvs.Add(new Vector2(0f, vLen));
            uvs.Add(new Vector2(uLen, vLen));
            uvs.Add(new Vector2(uLen, 0f));
            tris.Add(idx); tris.Add(idx + 1); tris.Add(idx + 2);
            tris.Add(idx); tris.Add(idx + 2); tris.Add(idx + 3);
        }

        // -Z face (horizontal U along X, vertical V along Y)
        AddFace(new Vector3(-hx, -hy, -hz), new Vector3(-hx, hy, -hz), new Vector3(hx, hy, -hz), new Vector3(hx, -hy, -hz), uX, uY);
        // +Z face
        AddFace(new Vector3(hx, -hy, hz), new Vector3(hx, hy, hz), new Vector3(-hx, hy, hz), new Vector3(-hx, -hy, hz), uX, uY);
        // -X face (horizontal U along Z, vertical V along Y)
        AddFace(new Vector3(-hx, -hy, hz), new Vector3(-hx, hy, hz), new Vector3(-hx, hy, -hz), new Vector3(-hx, -hy, -hz), uZ, uY);
        // +X face
        AddFace(new Vector3(hx, -hy, -hz), new Vector3(hx, hy, -hz), new Vector3(hx, hy, hz), new Vector3(hx, -hy, hz), uZ, uY);
        // +Y top face (U along X, V along Z)
        AddFace(new Vector3(-hx, hy, -hz), new Vector3(-hx, hy, hz), new Vector3(hx, hy, hz), new Vector3(hx, hy, -hz), uX, uZ);
        // -Y bottom face
        AddFace(new Vector3(-hx, -hy, hz), new Vector3(-hx, -hy, -hz), new Vector3(hx, -hy, -hz), new Vector3(hx, -hy, hz), uX, uZ);

        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    // -------------------------------------------------------------------------
    // Procedural Mesh Builders (Persisted as Assets with Metric World-Space UVs)
    // -------------------------------------------------------------------------

    private static Mesh SaveOrUpdateMesh(string assetName, Mesh source)
    {
        string path = $"{MeshFolder}/{assetName}.asset";
        Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (existing != null)
        {
            existing.Clear();
            existing.vertices = source.vertices;
            existing.normals = source.normals;
            existing.uv = source.uv;
            existing.triangles = source.triangles;
            existing.RecalculateBounds();
            EditorUtility.SetDirty(existing);
            Object.DestroyImmediate(source);
            return existing;
        }

        source.name = assetName;
        AssetDatabase.CreateAsset(source, path);
        return source;
    }

    private static Mesh CreateCylinderDiscMesh(float radius, float height, int segments, float tileMeters)
    {
        Mesh mesh = new Mesh();
        List<Vector3> verts = new List<Vector3>();
        List<Vector2> uvs = new List<Vector2>();
        List<int> tris = new List<int>();

        float halfH = height * 0.5f;
        float inv = 1f / Mathf.Max(0.1f, tileMeters);

        // Top cap (planar world-space XZ UVs -> zero radial stretching)
        int topCenter = verts.Count;
        verts.Add(new Vector3(0f, halfH, 0f));
        uvs.Add(Vector2.zero);
        int topStart = verts.Count;
        for (int i = 0; i <= segments; i++)
        {
            float a = (i / (float)segments) * Mathf.PI * 2f;
            float x = Mathf.Cos(a) * radius;
            float z = Mathf.Sin(a) * radius;
            verts.Add(new Vector3(x, halfH, z));
            uvs.Add(new Vector2(x * inv, z * inv));
        }
        for (int i = 0; i < segments; i++)
        {
            tris.Add(topCenter);
            tris.Add(topStart + i + 1);
            tris.Add(topStart + i);
        }

        // Bottom cap
        int botCenter = verts.Count;
        verts.Add(new Vector3(0f, -halfH, 0f));
        uvs.Add(Vector2.zero);
        int botStart = verts.Count;
        for (int i = 0; i <= segments; i++)
        {
            float a = (i / (float)segments) * Mathf.PI * 2f;
            float x = Mathf.Cos(a) * radius;
            float z = Mathf.Sin(a) * radius;
            verts.Add(new Vector3(x, -halfH, z));
            uvs.Add(new Vector2(x * inv, z * inv));
        }
        for (int i = 0; i < segments; i++)
        {
            tris.Add(botCenter);
            tris.Add(botStart + i);
            tris.Add(botStart + i + 1);
        }

        // Side wall (integer-snapped circumference tiling for seamless loop wrap)
        float wrapTiles = Mathf.Max(1f, Mathf.Round((2f * Mathf.PI * radius) * inv));
        float vH = height * inv;
        int sideStart = verts.Count;
        for (int i = 0; i <= segments; i++)
        {
            float u = (i / (float)segments) * wrapTiles;
            float a = (i / (float)segments) * Mathf.PI * 2f;
            float x = Mathf.Cos(a) * radius;
            float z = Mathf.Sin(a) * radius;
            verts.Add(new Vector3(x, -halfH, z));
            uvs.Add(new Vector2(u, 0f));
            verts.Add(new Vector3(x, halfH, z));
            uvs.Add(new Vector2(u, vH));
        }
        for (int i = 0; i < segments; i++)
        {
            int idx = sideStart + i * 2;
            tris.Add(idx);
            tris.Add(idx + 1);
            tris.Add(idx + 3);
            tris.Add(idx);
            tris.Add(idx + 3);
            tris.Add(idx + 2);
        }

        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Mesh CreateFlatRingMesh(float innerR, float outerR, float yOffset, int segments, float tileMeters)
    {
        Mesh mesh = new Mesh();
        List<Vector3> verts = new List<Vector3>();
        List<Vector2> uvs = new List<Vector2>();
        List<int> tris = new List<int>();
        float inv = 1f / Mathf.Max(0.1f, tileMeters);

        for (int i = 0; i <= segments; i++)
        {
            float a = (i / (float)segments) * Mathf.PI * 2f;
            float c = Mathf.Cos(a);
            float s = Mathf.Sin(a);
            float ix = c * innerR, iz = s * innerR;
            float ox = c * outerR, oz = s * outerR;
            verts.Add(new Vector3(ix, yOffset, iz));
            uvs.Add(new Vector2(ix * inv, iz * inv));
            verts.Add(new Vector3(ox, yOffset, oz));
            uvs.Add(new Vector2(ox * inv, oz * inv));
        }
        for (int i = 0; i < segments; i++)
        {
            int idx = i * 2;
            tris.Add(idx);
            tris.Add(idx + 3);
            tris.Add(idx + 1);
            tris.Add(idx);
            tris.Add(idx + 2);
            tris.Add(idx + 3);
        }

        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Mesh CreateArcWallMesh(
        float innerR, float outerR, float height,
        float startAngleDeg, float endAngleDeg, int segments, float tileMeters)
    {
        Mesh mesh = new Mesh();
        List<Vector3> verts = new List<Vector3>();
        List<Vector2> uvs = new List<Vector2>();
        List<int> tris = new List<int>();

        bool isClosed = Mathf.Abs((endAngleDeg - startAngleDeg) - 360f) < 0.01f;
        float inv = 1f / Mathf.Max(0.1f, tileMeters);
        float totalRad = Mathf.Abs(endAngleDeg - startAngleDeg) * Mathf.Deg2Rad;
        float innerTotalTiles = isClosed ? Mathf.Max(1f, Mathf.Round((totalRad * innerR) * inv)) : (totalRad * innerR) * inv;
        float outerTotalTiles = isClosed ? Mathf.Max(1f, Mathf.Round((totalRad * outerR) * inv)) : (totalRad * outerR) * inv;
        float vH = height * inv;
        float capU = (outerR - innerR) * inv;

        void AddQuadUV(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 uvA, Vector2 uvB, Vector2 uvC, Vector2 uvD)
        {
            int idx = verts.Count;
            verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
            uvs.Add(uvA); uvs.Add(uvB); uvs.Add(uvC); uvs.Add(uvD);
            tris.Add(idx); tris.Add(idx + 2); tris.Add(idx + 1);
            tris.Add(idx); tris.Add(idx + 3); tris.Add(idx + 2);
        }

        for (int i = 0; i < segments; i++)
        {
            float t0 = i / (float)segments;
            float t1 = (i + 1) / (float)segments;
            float a0 = Mathf.Lerp(startAngleDeg, endAngleDeg, t0) * Mathf.Deg2Rad;
            float a1 = Mathf.Lerp(startAngleDeg, endAngleDeg, t1) * Mathf.Deg2Rad;

            float c0 = Mathf.Cos(a0), s0 = Mathf.Sin(a0);
            float c1 = Mathf.Cos(a1), s1 = Mathf.Sin(a1);

            Vector3 inB0 = new Vector3(c0 * innerR, 0f, s0 * innerR);
            Vector3 inT0 = new Vector3(c0 * innerR, height, s0 * innerR);
            Vector3 inB1 = new Vector3(c1 * innerR, 0f, s1 * innerR);
            Vector3 inT1 = new Vector3(c1 * innerR, height, s1 * innerR);

            Vector3 outB0 = new Vector3(c0 * outerR, 0f, s0 * outerR);
            Vector3 outT0 = new Vector3(c0 * outerR, height, s0 * outerR);
            Vector3 outB1 = new Vector3(c1 * outerR, 0f, s1 * outerR);
            Vector3 outT1 = new Vector3(c1 * outerR, height, s1 * outerR);

            // Top face (+Y) - planar world-space XZ UVs
            AddQuadUV(inT0, outT0, outT1, inT1,
                new Vector2(inT0.x * inv, inT0.z * inv), new Vector2(outT0.x * inv, outT0.z * inv),
                new Vector2(outT1.x * inv, outT1.z * inv), new Vector2(inT1.x * inv, inT1.z * inv));

            // Bottom face (-Y)
            AddQuadUV(outB0, inB0, inB1, outB1,
                new Vector2(outB0.x * inv, outB0.z * inv), new Vector2(inB0.x * inv, inB0.z * inv),
                new Vector2(inB1.x * inv, inB1.z * inv), new Vector2(outB1.x * inv, outB1.z * inv));

            // Outer face (radially outward) - metric arc-length U, height V
            float ou0 = t0 * outerTotalTiles;
            float ou1 = t1 * outerTotalTiles;
            AddQuadUV(outB0, outB1, outT1, outT0,
                new Vector2(ou0, 0f), new Vector2(ou1, 0f), new Vector2(ou1, vH), new Vector2(ou0, vH));

            // Inner face (radially inward) - metric arc-length U, height V
            float iu0 = t0 * innerTotalTiles;
            float iu1 = t1 * innerTotalTiles;
            AddQuadUV(inB1, inB0, inT0, inT1,
                new Vector2(iu1, 0f), new Vector2(iu0, 0f), new Vector2(iu0, vH), new Vector2(iu1, vH));

            if (!isClosed && i == 0)
            {
                AddQuadUV(inB0, outB0, outT0, inT0,
                    new Vector2(0f, 0f), new Vector2(capU, 0f), new Vector2(capU, vH), new Vector2(0f, vH));
            }
            if (!isClosed && i == segments - 1)
            {
                AddQuadUV(outB1, inB1, inT1, outT1,
                    new Vector2(0f, 0f), new Vector2(capU, 0f), new Vector2(capU, vH), new Vector2(0f, vH));
            }
        }

        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    /// <summary>
    /// Creates a smooth lathe collider for the 3-tier circular pedestal where every step riser
    /// is beveled at ~26 deg (0.45m horizontal run per 0.22m rise) so PlayerMovement never hits
    /// maxSlopeAngle = 50 deg while still giving flat landings on each tier.
    /// </summary>
    private static Mesh CreateBeveledDaisColliderMesh(float[] radii, float stepH, int segments)
    {
        const float bevelRun = 0.45f; // atan(0.22 / 0.45) = 26.05 deg
        List<Vector2> profile = new List<Vector2>
        {
            new Vector2(radii[0] + bevelRun * 0.5f, 0f),
            new Vector2(radii[0] - bevelRun * 0.5f, stepH),
            new Vector2(radii[1] + bevelRun * 0.5f, stepH),
            new Vector2(radii[1] - bevelRun * 0.5f, stepH * 2f),
            new Vector2(radii[2] + bevelRun * 0.5f, stepH * 2f),
            new Vector2(radii[2] - bevelRun * 0.5f, stepH * 3f),
            new Vector2(0f, stepH * 3f)
        };

        Mesh mesh = new Mesh();
        List<Vector3> verts = new List<Vector3>();
        List<int> tris = new List<int>();

        int ringCount = profile.Count;
        for (int r = 0; r < ringCount; r++)
        {
            for (int s = 0; s <= segments; s++)
            {
                float a = (s / (float)segments) * Mathf.PI * 2f;
                verts.Add(new Vector3(Mathf.Cos(a) * profile[r].x, profile[r].y, Mathf.Sin(a) * profile[r].x));
            }
        }

        int stride = segments + 1;
        for (int r = 0; r < ringCount - 1; r++)
        {
            bool nextIsApex = profile[r + 1].x <= 0.0001f;
            for (int s = 0; s < segments; s++)
            {
                int i0 = r * stride + s;
                int i1 = i0 + 1;
                int i2 = (r + 1) * stride + s;
                int i3 = i2 + 1;

                // Outward & upward winding (+R, +Y). Skip degenerate fan tri at center apex.
                if (!nextIsApex)
                {
                    tris.Add(i0); tris.Add(i2); tris.Add(i3);
                }
                tris.Add(i0); tris.Add(i3); tris.Add(i1);
            }
        }

        mesh.SetVertices(verts);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    /// <summary>
    /// Creates a closed right-triangular prism wedge (local Z = 0..runLen, Y = 0..riseHeight,
    /// X = -width/2..+width/2) with outward normals for use as a convex stair ramp MeshCollider.
    /// </summary>
    private static Mesh CreateStairWedgeColliderMesh(float width, float runLen, float riseHeight)
    {
        float hw = width * 0.5f;
        Vector3 bfL = new Vector3(-hw, 0f, 0f);
        Vector3 bfR = new Vector3( hw, 0f, 0f);
        Vector3 bbL = new Vector3(-hw, 0f, runLen);
        Vector3 bbR = new Vector3( hw, 0f, runLen);
        Vector3 tbL = new Vector3(-hw, riseHeight, runLen);
        Vector3 tbR = new Vector3( hw, riseHeight, runLen);

        Mesh mesh = new Mesh();
        List<Vector3> verts = new List<Vector3>();
        List<int> tris = new List<int>();

        void AddTri(Vector3 a, Vector3 b, Vector3 c)
        {
            int idx = verts.Count;
            verts.Add(a); verts.Add(b); verts.Add(c);
            tris.Add(idx); tris.Add(idx + 1); tris.Add(idx + 2);
        }

        // Sloped top ramp (+Y, -Z)
        AddTri(bfL, tbL, tbR);
        AddTri(bfL, tbR, bfR);

        // Vertical back face (+Z)
        AddTri(bbL, bbR, tbR);
        AddTri(bbL, tbR, tbL);

        // Flat bottom face (-Y)
        AddTri(bfL, bfR, bbR);
        AddTri(bfL, bbR, bbL);

        // Left vertical side (-X)
        AddTri(bfL, bbL, tbL);

        // Right vertical side (+X)
        AddTri(bfR, tbR, bbR);

        mesh.SetVertices(verts);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Mesh CreateConeFrustumMesh(float bottomR, float topR, float height, int segments, float tileMeters)
    {
        Mesh mesh = new Mesh();
        List<Vector3> verts = new List<Vector3>();
        List<Vector2> uvs = new List<Vector2>();
        List<int> tris = new List<int>();

        float inv = 1f / Mathf.Max(0.1f, tileMeters);
        float avgR = (bottomR + topR) * 0.5f;
        float wrapTiles = Mathf.Max(1f, Mathf.Round((2f * Mathf.PI * avgR) * inv));
        float slantLen = Mathf.Sqrt((bottomR - topR) * (bottomR - topR) + height * height);
        float vSlant = slantLen * inv;

        // Side surface
        for (int i = 0; i <= segments; i++)
        {
            float frac = i / (float)segments;
            float a = frac * Mathf.PI * 2f;
            float c = Mathf.Cos(a);
            float s = Mathf.Sin(a);
            verts.Add(new Vector3(c * bottomR, 0f, s * bottomR));
            uvs.Add(new Vector2(frac * wrapTiles, 0f));
            verts.Add(new Vector3(c * topR, height, s * topR));
            uvs.Add(new Vector2(frac * wrapTiles, vSlant));
        }
        for (int i = 0; i < segments; i++)
        {
            int idx = i * 2;
            tris.Add(idx); tris.Add(idx + 1); tris.Add(idx + 3);
            tris.Add(idx); tris.Add(idx + 3); tris.Add(idx + 2);
        }

        // Top cap
        int topCenter = verts.Count;
        verts.Add(new Vector3(0f, height, 0f));
        uvs.Add(Vector2.zero);
        int topStart = verts.Count;
        for (int i = 0; i <= segments; i++)
        {
            float a = (i / (float)segments) * Mathf.PI * 2f;
            float x = Mathf.Cos(a) * topR;
            float z = Mathf.Sin(a) * topR;
            verts.Add(new Vector3(x, height, z));
            uvs.Add(new Vector2(x * inv, z * inv));
        }
        for (int i = 0; i < segments; i++)
        {
            tris.Add(topCenter); tris.Add(topStart + i + 1); tris.Add(topStart + i);
        }

        // Bottom cap
        int botCenter = verts.Count;
        verts.Add(new Vector3(0f, 0f, 0f));
        uvs.Add(Vector2.zero);
        int botStart = verts.Count;
        for (int i = 0; i <= segments; i++)
        {
            float a = (i / (float)segments) * Mathf.PI * 2f;
            float x = Mathf.Cos(a) * bottomR;
            float z = Mathf.Sin(a) * bottomR;
            verts.Add(new Vector3(x, 0f, z));
            uvs.Add(new Vector2(x * inv, z * inv));
        }
        for (int i = 0; i < segments; i++)
        {
            tris.Add(botCenter); tris.Add(botStart + i); tris.Add(botStart + i + 1);
        }

        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    /// <summary>
    /// Builds the elevated North V-overlook deck slab spanning from the circular outer perimeter arc
    /// forward to the two curved shoulders and central V-tip prow with planar metric UVs.
    /// </summary>
    private static Mesh CreateOverlookDeckMesh(
        float outerR, float shoulderR,
        float startAngleE, float shoulderAngleE, float shoulderAngleW, float endAngleW,
        Vector2 vTip, float yBottom, float yTop, float tileMeters)
    {
        const int wingSegs = 8;
        const int vSegs = 12;

        List<Vector2> innerPts = new List<Vector2>();
        List<Vector2> outerPts = new List<Vector2>();

        for (int i = 0; i <= wingSegs; i++)
        {
            float a = Mathf.Lerp(startAngleE, shoulderAngleE, i / (float)wingSegs) * Mathf.Deg2Rad;
            innerPts.Add(new Vector2(Mathf.Cos(a) * shoulderR, Mathf.Sin(a) * shoulderR));
            outerPts.Add(new Vector2(Mathf.Cos(a) * outerR, Mathf.Sin(a) * outerR));
        }

        Vector2 shE = new Vector2(Mathf.Cos(shoulderAngleE * Mathf.Deg2Rad) * shoulderR,
                                  Mathf.Sin(shoulderAngleE * Mathf.Deg2Rad) * shoulderR);
        for (int i = 1; i <= vSegs; i++)
        {
            float t = i / (float)vSegs;
            float a = Mathf.Lerp(shoulderAngleE, 90f, t) * Mathf.Deg2Rad;
            innerPts.Add(Vector2.Lerp(shE, vTip, t));
            outerPts.Add(new Vector2(Mathf.Cos(a) * outerR, Mathf.Sin(a) * outerR));
        }

        Vector2 shW = new Vector2(Mathf.Cos(shoulderAngleW * Mathf.Deg2Rad) * shoulderR,
                                  Mathf.Sin(shoulderAngleW * Mathf.Deg2Rad) * shoulderR);
        for (int i = 1; i <= vSegs; i++)
        {
            float t = i / (float)vSegs;
            float a = Mathf.Lerp(90f, shoulderAngleW, t) * Mathf.Deg2Rad;
            innerPts.Add(Vector2.Lerp(vTip, shW, t));
            outerPts.Add(new Vector2(Mathf.Cos(a) * outerR, Mathf.Sin(a) * outerR));
        }

        for (int i = 1; i <= wingSegs; i++)
        {
            float a = Mathf.Lerp(shoulderAngleW, endAngleW, i / (float)wingSegs) * Mathf.Deg2Rad;
            innerPts.Add(new Vector2(Mathf.Cos(a) * shoulderR, Mathf.Sin(a) * shoulderR));
            outerPts.Add(new Vector2(Mathf.Cos(a) * outerR, Mathf.Sin(a) * outerR));
        }

        Mesh mesh = new Mesh();
        List<Vector3> verts = new List<Vector3>();
        List<Vector2> uvs = new List<Vector2>();
        List<int> tris = new List<int>();
        float inv = 1f / Mathf.Max(0.1f, tileMeters);
        float vSlab = (yTop - yBottom) * inv;

        void AddQuadUV(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 uvA, Vector2 uvB, Vector2 uvC, Vector2 uvD)
        {
            int idx = verts.Count;
            verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
            uvs.Add(uvA); uvs.Add(uvB); uvs.Add(uvC); uvs.Add(uvD);
            tris.Add(idx); tris.Add(idx + 2); tris.Add(idx + 1);
            tris.Add(idx); tris.Add(idx + 3); tris.Add(idx + 2);
        }

        int count = innerPts.Count;
        float innerAccum = 0f;
        float outerAccum = 0f;

        for (int i = 0; i < count - 1; i++)
        {
            Vector3 inT0 = new Vector3(innerPts[i].x, yTop, innerPts[i].y);
            Vector3 inT1 = new Vector3(innerPts[i + 1].x, yTop, innerPts[i + 1].y);
            Vector3 outT0 = new Vector3(outerPts[i].x, yTop, outerPts[i].y);
            Vector3 outT1 = new Vector3(outerPts[i + 1].x, yTop, outerPts[i + 1].y);

            Vector3 inB0 = new Vector3(innerPts[i].x, yBottom, innerPts[i].y);
            Vector3 inB1 = new Vector3(innerPts[i + 1].x, yBottom, innerPts[i + 1].y);
            Vector3 outB0 = new Vector3(outerPts[i].x, yBottom, outerPts[i].y);
            Vector3 outB1 = new Vector3(outerPts[i + 1].x, yBottom, outerPts[i + 1].y);

            float inSeg = Vector2.Distance(innerPts[i], innerPts[i + 1]) * inv;
            float outSeg = Vector2.Distance(outerPts[i], outerPts[i + 1]) * inv;

            // Top walkable surface (+Y) - planar world-space XZ UVs
            AddQuadUV(inT0, outT0, outT1, inT1,
                new Vector2(inT0.x * inv, inT0.z * inv), new Vector2(outT0.x * inv, outT0.z * inv),
                new Vector2(outT1.x * inv, outT1.z * inv), new Vector2(inT1.x * inv, inT1.z * inv));

            // Underside (-Y)
            AddQuadUV(outB0, inB0, inB1, outB1,
                new Vector2(outB0.x * inv, outB0.z * inv), new Vector2(inB0.x * inv, inB0.z * inv),
                new Vector2(inB1.x * inv, inB1.z * inv), new Vector2(outB1.x * inv, outB1.z * inv));

            // Inner South-facing slab edge
            AddQuadUV(inB1, inB0, inT0, inT1,
                new Vector2(innerAccum + inSeg, 0f), new Vector2(innerAccum, 0f),
                new Vector2(innerAccum, vSlab), new Vector2(innerAccum + inSeg, vSlab));

            // Outer North-facing slab edge
            AddQuadUV(outB0, outB1, outT1, outT0,
                new Vector2(outerAccum, 0f), new Vector2(outerAccum + outSeg, 0f),
                new Vector2(outerAccum + outSeg, vSlab), new Vector2(outerAccum, vSlab));

            if (i == 0)
            {
                float capW = Vector2.Distance(innerPts[0], outerPts[0]) * inv;
                AddQuadUV(inB0, outB0, outT0, inT0,
                    new Vector2(0f, 0f), new Vector2(capW, 0f), new Vector2(capW, vSlab), new Vector2(0f, vSlab));
            }
            if (i == count - 2)
            {
                float capW = Vector2.Distance(innerPts[count - 1], outerPts[count - 1]) * inv;
                AddQuadUV(outB1, inB1, inT1, outT1,
                    new Vector2(0f, 0f), new Vector2(capW, 0f), new Vector2(capW, vSlab), new Vector2(0f, vSlab));
            }

            innerAccum += inSeg;
            outerAccum += outSeg;
        }

        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    /// <summary>
    /// Builds one single extruded Romanesque arch bay (local Z = -bayW/2..+bayW/2, X = -thick/2..+thick/2, Y = 0..height)
    /// with seamless metric masonry UVs across piers and spandrels.
    /// </summary>
    private static Mesh CreateArchBayMesh(
        float bayW, float height, float thick, float openingW, float springH, int archSegs, float tileMeters)
    {
        Mesh mesh = new Mesh();
        List<Vector3> verts = new List<Vector3>();
        List<Vector2> uvs = new List<Vector2>();
        List<int> tris = new List<int>();

        float halfW = bayW * 0.5f;
        float halfOpen = openingW * 0.5f;
        float halfT = thick * 0.5f;
        float inv = 1f / Mathf.Max(0.1f, tileMeters);

        void AddQuadUV(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 uvA, Vector2 uvB, Vector2 uvC, Vector2 uvD)
        {
            int idx = verts.Count;
            verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
            uvs.Add(uvA); uvs.Add(uvB); uvs.Add(uvC); uvs.Add(uvD);
            tris.Add(idx); tris.Add(idx + 2); tris.Add(idx + 1);
            tris.Add(idx); tris.Add(idx + 3); tris.Add(idx + 2);
        }

        Vector2 SideUV(Vector3 p) => new Vector2((p.z + halfW) * inv, p.y * inv);
        Vector2 EndUV(Vector3 p)  => new Vector2((p.x + halfT) * inv, p.y * inv);
        Vector2 CapUV(Vector3 p)  => new Vector2((p.z + halfW) * inv, (p.x + halfT) * inv);

        void AddBox(float zMin, float zMax, float yMin, float yMax)
        {
            Vector3 p000 = new Vector3(-halfT, yMin, zMin);
            Vector3 p100 = new Vector3(halfT, yMin, zMin);
            Vector3 p110 = new Vector3(halfT, yMax, zMin);
            Vector3 p010 = new Vector3(-halfT, yMax, zMin);

            Vector3 p001 = new Vector3(-halfT, yMin, zMax);
            Vector3 p101 = new Vector3(halfT, yMin, zMax);
            Vector3 p111 = new Vector3(halfT, yMax, zMax);
            Vector3 p011 = new Vector3(-halfT, yMax, zMax);

            // -X face
            AddQuadUV(p001, p000, p010, p011, SideUV(p001), SideUV(p000), SideUV(p010), SideUV(p011));
            // +X face
            AddQuadUV(p100, p101, p111, p110, SideUV(p100), SideUV(p101), SideUV(p111), SideUV(p110));
            // -Z face
            AddQuadUV(p000, p100, p110, p010, EndUV(p000), EndUV(p100), EndUV(p110), EndUV(p010));
            // +Z face
            AddQuadUV(p101, p001, p011, p111, EndUV(p101), EndUV(p001), EndUV(p011), EndUV(p111));
            // +Y face
            AddQuadUV(p010, p110, p111, p011, CapUV(p010), CapUV(p110), CapUV(p111), CapUV(p011));
            // -Y face
            AddQuadUV(p001, p101, p100, p000, CapUV(p001), CapUV(p101), CapUV(p100), CapUV(p000));
        }

        // Left & right piers from Y = 0 to height
        AddBox(-halfW, -halfOpen, 0f, height);
        AddBox(halfOpen, halfW, 0f, height);

        // Semicircular arch spandrel above the opening (from z = -halfOpen to +halfOpen).
        float soffitArcTotal = Mathf.PI * halfOpen * inv;
        float soffitThickU = thick * inv;
        for (int i = 0; i < archSegs; i++)
        {
            float t0 = i / (float)archSegs;
            float t1 = (i + 1) / (float)archSegs;
            float a0 = Mathf.Lerp(Mathf.PI, 0f, t0);
            float a1 = Mathf.Lerp(Mathf.PI, 0f, t1);

            float z0 = Mathf.Cos(a0) * halfOpen;
            float y0 = springH + Mathf.Sin(a0) * halfOpen;
            float z1 = Mathf.Cos(a1) * halfOpen;
            float y1 = springH + Mathf.Sin(a1) * halfOpen;

            Vector3 lB0 = new Vector3(-halfT, y0, z0);
            Vector3 lB1 = new Vector3(-halfT, y1, z1);
            Vector3 lT0 = new Vector3(-halfT, height, z0);
            Vector3 lT1 = new Vector3(-halfT, height, z1);

            Vector3 rB0 = new Vector3(halfT, y0, z0);
            Vector3 rB1 = new Vector3(halfT, y1, z1);
            Vector3 rT0 = new Vector3(halfT, height, z0);
            Vector3 rT1 = new Vector3(halfT, height, z1);

            // -X spandrel face (aligns seamlessly with pier masonry courses)
            AddQuadUV(lB1, lB0, lT0, lT1, SideUV(lB1), SideUV(lB0), SideUV(lT0), SideUV(lT1));
            // +X spandrel face
            AddQuadUV(rB0, rB1, rT1, rT0, SideUV(rB0), SideUV(rB1), SideUV(rT1), SideUV(rT0));
            // Arch soffit (underside facing downward into archway)
            AddQuadUV(lB0, lB1, rB1, rB0,
                new Vector2(0f, t0 * soffitArcTotal), new Vector2(0f, t1 * soffitArcTotal),
                new Vector2(soffitThickU, t1 * soffitArcTotal), new Vector2(soffitThickU, t0 * soffitArcTotal));
            // Top cap (+Y)
            AddQuadUV(lT0, rT0, rT1, lT1, CapUV(lT0), CapUV(rT0), CapUV(rT1), CapUV(lT1));
        }

        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Mesh CreateGableRoofMesh(float width, float length, float ridgeHeight, float overhang, float tileMeters)
    {
        Mesh mesh = new Mesh();
        List<Vector3> verts = new List<Vector3>();
        List<Vector2> uvs = new List<Vector2>();
        List<int> tris = new List<int>();

        float hw = width * 0.5f + overhang;
        float hl = length * 0.5f + overhang;
        float inv = 1f / Mathf.Max(0.1f, tileMeters);
        float ridgeU = (2f * hl) * inv;
        float slopeV = Mathf.Sqrt(hw * hw + ridgeHeight * ridgeHeight) * inv;
        float gableW = (2f * hw) * inv;
        float gableH = ridgeHeight * inv;

        Vector3 fl = new Vector3(-hw, 0f, -hl);
        Vector3 fr = new Vector3(hw, 0f, -hl);
        Vector3 bl = new Vector3(-hw, 0f, hl);
        Vector3 br = new Vector3(hw, 0f, hl);
        Vector3 fTop = new Vector3(0f, ridgeHeight, -hl);
        Vector3 bTop = new Vector3(0f, ridgeHeight, hl);

        void AddTriUV(Vector3 a, Vector3 b, Vector3 c, Vector2 uvA, Vector2 uvB, Vector2 uvC)
        {
            int idx = verts.Count;
            verts.Add(a); verts.Add(b); verts.Add(c);
            uvs.Add(uvA); uvs.Add(uvB); uvs.Add(uvC);
            tris.Add(idx); tris.Add(idx + 1); tris.Add(idx + 2);
        }

        void AddQuadUV(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 uvA, Vector2 uvB, Vector2 uvC, Vector2 uvD)
        {
            int idx = verts.Count;
            verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
            uvs.Add(uvA); uvs.Add(uvB); uvs.Add(uvC); uvs.Add(uvD);
            tris.Add(idx); tris.Add(idx + 2); tris.Add(idx + 1);
            tris.Add(idx); tris.Add(idx + 3); tris.Add(idx + 2);
        }

        // Left slope (-X facing): horizontal tile rows run along ridge U, pitch climbs from eave V=0 to ridge V=slopeV
        AddQuadUV(bl, fl, fTop, bTop,
            new Vector2(0f, 0f), new Vector2(ridgeU, 0f), new Vector2(ridgeU, slopeV), new Vector2(0f, slopeV));
        // Right slope (+X facing)
        AddQuadUV(fr, br, bTop, fTop,
            new Vector2(0f, 0f), new Vector2(ridgeU, 0f), new Vector2(ridgeU, slopeV), new Vector2(0f, slopeV));
        // Front gable (-Z facing)
        AddTriUV(fl, fTop, fr, new Vector2(0f, 0f), new Vector2(gableW * 0.5f, gableH), new Vector2(gableW, 0f));
        // Back gable (+Z facing)
        AddTriUV(br, bTop, bl, new Vector2(0f, 0f), new Vector2(gableW * 0.5f, gableH), new Vector2(gableW, 0f));
        // Underside soffit (-Y facing)
        AddQuadUV(bl, br, fr, fl,
            new Vector2(0f, ridgeU), new Vector2(gableW, ridgeU), new Vector2(gableW, 0f), new Vector2(0f, 0f));

        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Mesh CreatePyramidMesh(float baseW, float baseD, float height, float tileMeters)
    {
        Mesh mesh = new Mesh();
        List<Vector3> verts = new List<Vector3>();
        List<Vector2> uvs = new List<Vector2>();
        List<int> tris = new List<int>();

        float hw = baseW * 0.5f;
        float hd = baseD * 0.5f;
        float inv = 1f / Mathf.Max(0.1f, tileMeters);
        float uW = baseW * inv;
        float uD = baseD * inv;
        float slantW = Mathf.Sqrt(hd * hd + height * height) * inv;
        float slantD = Mathf.Sqrt(hw * hw + height * height) * inv;

        Vector3 fl = new Vector3(-hw, 0f, -hd);
        Vector3 fr = new Vector3(hw, 0f, -hd);
        Vector3 br = new Vector3(hw, 0f, hd);
        Vector3 bl = new Vector3(-hw, 0f, hd);
        Vector3 apex = new Vector3(0f, height, 0f);

        void AddTriUV(Vector3 a, Vector3 b, Vector3 c, Vector2 uvA, Vector2 uvB, Vector2 uvC)
        {
            int idx = verts.Count;
            verts.Add(a); verts.Add(b); verts.Add(c);
            uvs.Add(uvA); uvs.Add(uvB); uvs.Add(uvC);
            tris.Add(idx); tris.Add(idx + 1); tris.Add(idx + 2);
        }

        // 4 sloped spire faces: horizontal shingle rows run along base edge U, pitch climbs to apex V
        AddTriUV(fl, apex, fr, new Vector2(0f, 0f), new Vector2(uW * 0.5f, slantW), new Vector2(uW, 0f));
        AddTriUV(fr, apex, br, new Vector2(0f, 0f), new Vector2(uD * 0.5f, slantD), new Vector2(uD, 0f));
        AddTriUV(br, apex, bl, new Vector2(0f, 0f), new Vector2(uW * 0.5f, slantW), new Vector2(uW, 0f));
        AddTriUV(bl, apex, fl, new Vector2(0f, 0f), new Vector2(uD * 0.5f, slantD), new Vector2(uD, 0f));

        // Base cap (-Y)
        AddTriUV(fl, fr, br, new Vector2(0f, 0f), new Vector2(uW, 0f), new Vector2(uW, uD));
        AddTriUV(fl, br, bl, new Vector2(0f, 0f), new Vector2(uW, uD), new Vector2(0f, uD));

        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    // -------------------------------------------------------------------------
    // Folder, Texture Importer & URP Material Management
    // -------------------------------------------------------------------------

    private static void EnsureFolders()
    {
        EnsureFolderPath("Assets/Objects");
        EnsureFolderPath(ArenaFolder);
        EnsureFolderPath(MeshFolder);
        EnsureFolderPath("Assets/Materials");
        EnsureFolderPath(MaterialFolder);
    }

    private static void EnsureFolderPath(string folderPath)
    {
        string normalized = folderPath.Replace('\\', '/').TrimEnd('/');
        if (AssetDatabase.IsValidFolder(normalized)) return;

        string parent = Path.GetDirectoryName(normalized).Replace('\\', '/');
        string leaf = Path.GetFileName(normalized);
        EnsureFolderPath(parent);
        AssetDatabase.CreateFolder(parent, leaf);
    }

    private static Texture2D LoadAndConfigureTexture(string fileName)
    {
        string path = $"{TextureFolder}/{fileName}";
        TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (importer != null)
        {
            bool changed = false;
            if (importer.wrapMode != TextureWrapMode.Repeat) { importer.wrapMode = TextureWrapMode.Repeat; changed = true; }
            if (!importer.mipmapEnabled)                     { importer.mipmapEnabled = true; changed = true; }
            if (!importer.sRGBTexture)                       { importer.sRGBTexture = true; changed = true; }
            if (importer.filterMode != FilterMode.Bilinear)  { importer.filterMode = FilterMode.Bilinear; changed = true; }
            if (importer.anisoLevel != 8)                    { importer.anisoLevel = 8; changed = true; }
            if (importer.maxTextureSize != 512)              { importer.maxTextureSize = 512; changed = true; }

            if (changed)
            {
                importer.SaveAndReimport();
            }
        }

        Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        if (tex == null)
        {
            Debug.LogWarning($"[TownPlazaArenaBuilder] Texture not found at '{path}'. Material will use fallback base color.");
        }
        return tex;
    }

    private static Palette CreateOrUpdateMaterials()
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Universal Render Pipeline/Simple Lit");
        if (shader == null) shader = Shader.Find("Standard");

        Texture2D texCobble     = LoadAndConfigureTexture("Tex_PlazaCobble.jpg");
        Texture2D texStone      = LoadAndConfigureTexture("Tex_MedievalStone.jpg");
        Texture2D texStucco     = LoadAndConfigureTexture("Tex_WarmStucco.jpg");
        Texture2D texTerracotta = LoadAndConfigureTexture("Tex_TerracottaRoof.jpg");
        Texture2D texSlate      = LoadAndConfigureTexture("Tex_SlateRoof.jpg");
        Texture2D texWood       = LoadAndConfigureTexture("Tex_WoodPlanks.jpg");
        Texture2D texStatue     = LoadAndConfigureTexture("Tex_StatueStone.jpg");

        // Whimsical Adventure Time (Land of Ooo) storybook matte calibration:
        // Low-noise monochromatic textures + distinct cohesive color tint per surface/object so
        // architectural layers (floor, trim, outer wall, viaduct, gameplay cover, house, chapel) read cleanly.
        return new Palette
        {
            Floor         = GetOrCreateMaterial("Mat_PlazaFloor",    shader, texCobble,     new Color(1.00f, 0.97f, 0.90f), 0.06f, 0.0f),
            FloorAccent   = GetOrCreateMaterial("Mat_FloorAccent",   shader, texCobble,     new Color(0.76f, 0.82f, 0.88f), 0.08f, 0.0f),
            PerimeterWall = GetOrCreateMaterial("Mat_PerimeterWall", shader, texStone,      new Color(0.82f, 0.85f, 0.90f), 0.06f, 0.0f),
            ViaductStone  = GetOrCreateMaterial("Mat_ViaductStone",  shader, texStone,      new Color(0.99f, 0.93f, 0.82f), 0.08f, 0.0f),
            CoverStone    = GetOrCreateMaterial("Mat_CoverStone",    shader, texStone,      new Color(0.76f, 0.72f, 0.74f), 0.08f, 0.0f),
            HouseWall     = GetOrCreateMaterial("Mat_HouseWall",     shader, texStucco,     new Color(1.00f, 0.97f, 0.90f), 0.05f, 0.0f),
            HouseRoof     = GetOrCreateMaterial("Mat_HouseRoof",     shader, texTerracotta, new Color(1.00f, 0.98f, 0.96f), 0.10f, 0.0f),
            ChapelWall    = GetOrCreateMaterial("Mat_ChapelWall",    shader, texStucco,     new Color(0.90f, 0.93f, 0.99f), 0.06f, 0.0f),
            ChapelRoof    = GetOrCreateMaterial("Mat_ChapelRoof",    shader, texSlate,      new Color(0.98f, 0.99f, 1.00f), 0.12f, 0.0f),
            WoodProp      = GetOrCreateMaterial("Mat_WoodProp",      shader, texWood,       new Color(1.00f, 0.98f, 0.94f), 0.08f, 0.0f),
            WoodDark      = GetOrCreateMaterial("Mat_WoodDark",      shader, texWood,       new Color(0.64f, 0.50f, 0.40f), 0.10f, 0.0f),
            StatueStone   = GetOrCreateMaterial("Mat_StatueStone",   shader, texStatue,     new Color(0.95f, 1.00f, 0.96f), 0.12f, 0.0f),
            StatueOrb     = GetOrCreateMaterial("Mat_StatueOrb",     shader, null,          new Color(0.30f, 0.82f, 0.96f), 0.55f, 0.05f,
                                                emission: new Color(0.22f, 0.65f, 0.85f))
        };
    }

    private static Material GetOrCreateMaterial(
        string name, Shader shader, Texture2D baseMap, Color color, float smoothness, float metallic, Color? emission = null)
    {
        string path = $"{MaterialFolder}/{name}.mat";
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, path);
        }
        else if (mat.shader != shader)
        {
            mat.shader = shader;
        }

        if (mat.HasProperty("_BaseMap"))
        {
            mat.SetTexture("_BaseMap", baseMap);
            mat.SetTextureScale("_BaseMap", Vector2.one);
            mat.SetTextureOffset("_BaseMap", Vector2.zero);
        }
        if (mat.HasProperty("_MainTex"))
        {
            mat.SetTexture("_MainTex", baseMap);
            mat.SetTextureScale("_MainTex", Vector2.one);
            mat.SetTextureOffset("_MainTex", Vector2.zero);
        }
        mat.mainTexture = baseMap;

        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
        if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", smoothness);
        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);

        if (emission.HasValue && mat.HasProperty("_EmissionColor"))
        {
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", emission.Value);
        }

        EditorUtility.SetDirty(mat);
        return mat;
    }
}
#endif
