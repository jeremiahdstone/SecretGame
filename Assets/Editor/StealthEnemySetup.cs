using System;
using System.Linq;
using Pathfinding;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;

public static class StealthEnemySetup
{
    public const string PrefabPath = "Assets/Enemies/StealthEnemy.prefab";
    public const string ControllerPath = "Assets/Enemies/StealthEnemy.controller";
    public const string SpriteSheetPath = "Assets/Enemies/TempRPGPlayer.png";

    [MenuItem("Tools/Stealth Enemies/Create Guard")]
    public static void CreateGuard() => Create(false);

    [MenuItem("Tools/Stealth Enemies/Create Patroller")]
    public static void CreatePatroller() => Create(true);

    public static GameObject EnsurePrefab()
    {
        var existing = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        if (existing != null)
        {
            // Upgrade prefabs made before A* navigation was added, preserving their tuning.
            if (existing.GetComponent<Seeker>() == null)
            {
                var contents = PrefabUtility.LoadPrefabContents(PrefabPath);
                try
                {
                    contents.AddComponent<Seeker>();
                    existing = PrefabUtility.SaveAsPrefabAsset(contents, PrefabPath);
                }
                finally { PrefabUtility.UnloadPrefabContents(contents); }
            }
            return existing;
        }
        var player = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Player/TopDownPlayer.prefab");
        if (player == null)
            throw new InvalidOperationException("Create the top-down player assets first.");
        var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
        var defaultSprite = AssetDatabase.LoadAllAssetsAtPath(SpriteSheetPath).OfType<Sprite>()
            .FirstOrDefault(sprite => sprite.name == "TempRPGPlayer_0");
        if (controller == null || defaultSprite == null)
            throw new InvalidOperationException("The stealth enemy controller and its sliced spritesheet are required.");
        var enemy = UnityEngine.Object.Instantiate(player);
        enemy.name = "StealthEnemy";
        try
        {
            UnityEngine.Object.DestroyImmediate(enemy.GetComponent<PlayerThrow>());
            UnityEngine.Object.DestroyImmediate(enemy.GetComponent<PlayerInteractionPrompts>());
            UnityEngine.Object.DestroyImmediate(enemy.GetComponent<Movement>());
            UnityEngine.Object.DestroyImmediate(enemy.GetComponent<PlayerCarry>());
            UnityEngine.Object.DestroyImmediate(enemy.GetComponent<Carryable>());
            UnityEngine.Object.DestroyImmediate(enemy.GetComponent<PlayerInput>());
            UnityEngine.Object.DestroyImmediate(enemy.GetComponent<PlayerCharacter>());
            enemy.GetComponent<Rigidbody2D>().bodyType = RigidbodyType2D.Kinematic;
            enemy.GetComponent<Animator>().runtimeAnimatorController = controller;
            var renderer = enemy.GetComponent<SpriteRenderer>();
            renderer.sprite = defaultSprite;
            renderer.color = new Color(1f, 0.55f, 0.55f);
            var ai = enemy.AddComponent<StealthEnemyAI>();
            var reactionSettings = new SerializedObject(ai);
            reactionSettings.FindProperty("footstepSounds").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<FootstepSounds>("Assets/Audio/FootstepSounds.asset");
            reactionSettings.FindProperty("gameplaySounds").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<GameplaySounds>("Assets/Audio/GameplaySounds.asset");
            reactionSettings.FindProperty("shockedReaction").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/Art/ShockedReaction.anim");
            reactionSettings.FindProperty("questionReaction").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/Art/QuestionReaction.anim");
            reactionSettings.ApplyModifiedPropertiesWithoutUndo();
            return PrefabUtility.SaveAsPrefabAsset(enemy, PrefabPath);
        }
        finally { UnityEngine.Object.DestroyImmediate(enemy); }
    }

    [MenuItem("Tools/Stealth Enemies/Configure 2D Navigation")]
    public static void ConfigureNavigation()
    {
        if (EditorApplication.isPlaying)
            throw new InvalidOperationException("Exit Play Mode before configuring navigation.");
        int obstacleMask = LayerMask.GetMask("Obstacle");
        if (obstacleMask == 0)
            throw new InvalidOperationException("Create a layer named Obstacle first.");
        int lowObstacleMask = LayerMask.GetMask("LowObstacle");
        if (lowObstacleMask == 0)
            throw new InvalidOperationException("Create a layer named LowObstacle first.");
        int navigationObstacleMask = obstacleMask | lowObstacleMask;

        EnsurePrefab();
        var astar = UnityEngine.Object.FindFirstObjectByType<AstarPath>();
        if (astar == null)
        {
            var instance = new GameObject("Enemy Navigation");
            Undo.RegisterCreatedObjectUndo(instance, "Create enemy navigation");
            astar = Undo.AddComponent<AstarPath>(instance);
        }
        astar.ConfigureReferencesInternal();
        astar.data.FindGraphTypes();
        AstarPath.FindAstarPath();
        Undo.RecordObject(astar, "Configure enemy navigation");
        GridGraph grid = null;
        foreach (var graph in astar.data.graphs)
            if (graph is GridGraph candidate && candidate.name == "Stealth Enemy Navigation")
                grid = candidate;
        // Reuse a single existing grid rather than adding a competing graph over it.
        if (grid == null && astar.data.graphs.Length == 1)
            grid = astar.data.graphs[0] as GridGraph;
        if (grid == null)
            grid = (GridGraph)astar.data.AddGraph(typeof(GridGraph));

        var camera = Camera.main;
        Vector3 center = camera != null ? camera.transform.position : Vector3.zero;
        center.z = 0f;
        Vector3 size = camera != null && camera.orthographic
            ? new Vector3(camera.orthographicSize * camera.aspect * 2f, camera.orthographicSize * 2f, 1f)
            : new Vector3(20f, 20f, 1f);
        var bounds = new Bounds(center, size);
        var footprint = new Bounds();
        bool hasFootprint = false;
        float clearancePadding = 0f;
        Physics2D.SyncTransforms();
        foreach (var collider in UnityEngine.Object.FindObjectsByType<Collider2D>(FindObjectsSortMode.None))
        {
            if ((navigationObstacleMask & (1 << collider.gameObject.layer)) != 0)
                bounds.Encapsulate(collider.bounds);
        }
        foreach (var enemy in UnityEngine.Object.FindObjectsByType<StealthEnemyAI>(FindObjectsSortMode.None))
        {
            Undo.RecordObject(enemy, "Configure enemy obstacle layers");
            var settings = new SerializedObject(enemy);
            settings.FindProperty("obstacleLayers").intValue |= navigationObstacleMask;
            var visionBlockingLayers = settings.FindProperty("visionBlockingLayers");
            visionBlockingLayers.intValue = (visionBlockingLayers.intValue | obstacleMask) & ~lowObstacleMask;
            settings.ApplyModifiedPropertiesWithoutUndo();
            if (enemy.GetComponent<Seeker>() == null)
                Undo.AddComponent<Seeker>(enemy.gameObject);
            PrefabUtility.RecordPrefabInstancePropertyModifications(enemy);
            bounds.Encapsulate(enemy.transform.position);
            var collider = enemy.GetComponent<Collider2D>();
            if (collider != null)
            {
                var relativeBounds = new Bounds(collider.bounds.center - enemy.transform.position, collider.bounds.size);
                if (hasFootprint)
                    footprint.Encapsulate(relativeBounds);
                else
                    footprint = relativeBounds;
                hasFootprint = true;
                clearancePadding = Mathf.Max(clearancePadding, settings.FindProperty("obstaclePadding").floatValue);
            }
            var points = settings.FindProperty("patrolPoints");
            for (int i = 0; i < points.arraySize; i++)
                if (points.GetArrayElementAtIndex(i).objectReferenceValue is Transform point)
                    bounds.Encapsulate(point.position);
        }
        foreach (var habitat in UnityEngine.Object.FindObjectsByType<FrogWanderArea>(FindObjectsSortMode.None))
            bounds.Encapsulate(habitat.Bounds);
        var layout = astar.GetComponent<LevelLayout>();
        if (layout != null)
            bounds = layout.WorldBounds;
        else
            bounds.Expand(new Vector3(10f, 10f, 0f));
        const float nodeSize = StealthNavigationClearance.NodeSize;
        grid.name = "Stealth Enemy Navigation";
        grid.center = new Vector3(bounds.center.x, bounds.center.y, 0f);
        grid.rotation = new Vector3(-90f, 0f, 0f);
        grid.SetDimensions(Mathf.CeilToInt(bounds.size.x / nodeSize), Mathf.CeilToInt(bounds.size.y / nodeSize), nodeSize);
        grid.neighbours = NumNeighbours.Eight;
        grid.cutCorners = false;
        grid.erodeIterations = 0;
        grid.collision.use2D = true;
        grid.collision.heightCheck = false;
        // The enemy navigation helper checks the footprint and offset, including edges.
        grid.collision.collisionCheck = false;
        grid.collision.type = Pathfinding.ColliderType.Sphere;
        grid.collision.mask = navigationObstacleMask;
        grid.collision.diameter = 1f;
        var clearance = new StealthNavigationClearance();
        if (!hasFootprint)
        {
            // With no scene enemies, use the prefab's authored capsule footprint.
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            var capsule = prefab.GetComponent<CapsuleCollider2D>();
            Vector2 scale = prefab.transform.lossyScale;
            scale = new Vector2(Mathf.Abs(scale.x), Mathf.Abs(scale.y));
            footprint = new Bounds(Vector2.Scale(capsule.offset, scale), Vector2.Scale(capsule.size, scale));
            clearancePadding = new SerializedObject(prefab.GetComponent<StealthEnemyAI>()).FindProperty("obstaclePadding").floatValue;
        }
        clearance.Configure(footprint.size, footprint.center, clearancePadding, navigationObstacleMask);
        StealthNavigationClearance.RegisterCallbacks();
        astar.scanOnStartup = layout == null;
        astar.data.cacheStartup = false;
        astar.Scan();
        astar.AddWorkItem(context =>
        {
            clearance.RebuildGrid(grid);
            context.EnsureValidFloodFill();
        });
        astar.FlushWorkItems();
        astar.data.SetData(astar.data.SerializeGraphs());
        EditorUtility.SetDirty(astar);
        EditorSceneManager.MarkSceneDirty(astar.gameObject.scene);
        AssetDatabase.SaveAssets();
        Selection.activeGameObject = astar.gameObject;
        Debug.Log("Dense 2D navigation scanned with enemy collider footprints. Save the scene; rerun after changing walls, enemy colliders, or patrol bounds.");
        ValidatePatrolRoutes(astar, grid);
    }

    private static void ValidatePatrolRoutes(AstarPath astar, GridGraph grid)
    {
        var constraint = NNConstraint.Default;
        constraint.graphMask = GraphMask.FromGraph(grid);
        int checkedPoints = 0;
        int blockedPoints = 0;
        foreach (var enemy in UnityEngine.Object.FindObjectsByType<StealthEnemyAI>(FindObjectsSortMode.None))
        {
            var settings = new SerializedObject(enemy);
            var points = settings.FindProperty("patrolPoints");
            float snap = settings.FindProperty("destinationSnapDistance").floatValue;
            var start = astar.GetNearest(enemy.transform.position, constraint);
            for (int i = 0; i < points.arraySize; i++)
            {
                var point = points.GetArrayElementAtIndex(i).objectReferenceValue as Transform;
                if (point == null)
                    continue;
                checkedPoints++;
                var end = astar.GetNearest(point.position, constraint);
                if (start.node != null && end.node != null &&
                    Vector2.Distance(start.position, enemy.transform.position) <= snap + 0.001f &&
                    Vector2.Distance(end.position, point.position) <= snap + 0.001f &&
                    PathUtilities.IsPathPossible(start.node, end.node))
                    continue;
                blockedPoints++;
                Debug.LogWarning($"{enemy.name} cannot reach {point.name}: check this waypoint and corridor width against the enemy's ground collider.", point);
            }
        }
        Debug.Log($"Patrol route check: {checkedPoints - blockedPoints}/{checkedPoints} waypoints reachable on the scanned grid.");
    }

    private static void Create(bool patrol)
    {
        if (EditorApplication.isPlaying)
            throw new InvalidOperationException("Exit Play Mode before creating enemies.");
        var prefab = EnsurePrefab();
        var enemy = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        Undo.RegisterCreatedObjectUndo(enemy, "Create stealth enemy");
        enemy.name = patrol ? "Patrolling Enemy" : "Guarding Enemy";
        var camera = Camera.main;
        Vector3 center = camera != null
            ? new Vector3(camera.transform.position.x, camera.transform.position.y, 0f) : Vector3.zero;
        enemy.transform.position = center + Vector3.up * 2.5f;
        if (patrol)
        {
            // Waypoints are siblings, so moving the enemy never moves its route.
            var route = new GameObject("Enemy Patrol Route");
            Undo.RegisterCreatedObjectUndo(route, "Create patrol route");
            var settings = new SerializedObject(enemy.GetComponent<StealthEnemyAI>());
            settings.FindProperty("routine").enumValueIndex = (int)StealthEnemyAI.Routine.Patrolling;
            var points = settings.FindProperty("patrolPoints");
            points.arraySize = 4;
            Vector3[] offsets = { new Vector3(-3f, 2.5f), new Vector3(3f, 2.5f),
                new Vector3(3f, -2.5f), new Vector3(-3f, -2.5f) };
            for (int i = 0; i < offsets.Length; i++)
            {
                var point = new GameObject($"Waypoint {i + 1}");
                Undo.RegisterCreatedObjectUndo(point, "Create patrol waypoint");
                point.transform.SetParent(route.transform);
                point.transform.position = center + offsets[i];
                points.GetArrayElementAtIndex(i).objectReferenceValue = point.transform;
            }
            enemy.transform.position = points.GetArrayElementAtIndex(0).objectReferenceValue is Transform first
                ? first.position : enemy.transform.position;
            settings.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.RecordPrefabInstancePropertyModifications(enemy.GetComponent<StealthEnemyAI>());
        }
        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(enemy.scene);
        Selection.activeGameObject = enemy;
    }
}

[CustomEditor(typeof(StealthEnemyAI))]
public class StealthEnemyInspector : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        if (!Application.isPlaying)
            return;
        var enemy = (StealthEnemyAI)target;
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Current State", enemy.CurrentState.ToString());
        if (enemy.CurrentState == StealthEnemyAI.State.Suspicious)
            EditorGUILayout.LabelField("Investigating", enemy.LastKnownPlayerPosition.ToString());
        if (enemy.HasTeamAlert)
        {
            EditorGUILayout.ObjectField("Reported Player", enemy.TeamReportedPlayer, typeof(Transform), true);
            EditorGUILayout.LabelField("Reported Position", enemy.TeamReportedPosition.ToString());
        }
        if (enemy.CurrentState == StealthEnemyAI.State.Incapacitated)
            EditorGUILayout.LabelField("Recovery In", $"{enemy.IncapacitationTimeRemaining:0.0} s");
        if (enemy.CurrentState == StealthEnemyAI.State.InvestigatingBush)
            EditorGUILayout.ObjectField("Investigating Bush", enemy.InvestigatedBush, typeof(BushHideout), true);
        if (enemy.IsRetrievingFrog)
        {
            EditorGUILayout.LabelField("Frog Task", enemy.FrogPhase.ToString());
            EditorGUILayout.ObjectField("Frog", enemy.FrogTarget, typeof(FrogWander), true);
            if (enemy.HasInterruptedPursuit)
            {
                EditorGUILayout.ObjectField("Remembered Player", enemy.TrackedPlayer, typeof(Transform), true);
                EditorGUILayout.LabelField("Last Seen Position", enemy.LastKnownPlayerPosition.ToString());
            }
        }
        if (enemy.CurrentState == StealthEnemyAI.State.InvestigatingSound)
            EditorGUILayout.LabelField("Sound Task", enemy.ReachedSound ? "Looking around" : "Approaching sound");
        EditorGUILayout.Toggle("Alerted", enemy.IsAlerted);
        if (enemy.CurrentState == StealthEnemyAI.State.Chasing)
            EditorGUILayout.LabelField("Lost Sight Grace Remaining", $"{enemy.LostSightGraceRemaining:0.0} s");
        if (enemy.CurrentState == StealthEnemyAI.State.Searching)
        {
            EditorGUILayout.LabelField("Search Phase", enemy.SearchTimerStarted ? "Sweeping nearby locations" : "Approaching last known position");
            EditorGUILayout.LabelField("Search Time Remaining", $"{enemy.SearchTimeRemaining:0.0} s");
        }
        if (enemy.IsAlerted)
            EditorGUILayout.LabelField("Alert Cooldown Remaining", $"{enemy.AlertTimeRemaining:0.0} s");
        EditorGUI.ProgressBar(EditorGUILayout.GetControlRect(false, 20f), enemy.Suspicion,
            $"Suspicion {enemy.Suspicion:P0}");
        Repaint();
    }
}
