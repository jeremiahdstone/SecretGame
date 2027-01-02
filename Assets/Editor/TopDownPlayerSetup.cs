using System;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;

public static class TopDownPlayerSetup
{
    private const string Root = "Assets/Player";

    [MenuItem("Tools/Top Down Player/Create Player Assets and Add Multiplayer")]
    public static void Create()
    {
        if (EditorApplication.isPlaying)
            throw new InvalidOperationException("Exit Play Mode before creating player assets.");
        var actions = AssetDatabase.LoadAssetAtPath<InputActionAsset>("Assets/InputSystem_Actions.inputactions");
        string spritePath = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Player/TempRPGPlayer.png") != null
            ? "Assets/Player/TempRPGPlayer.png" : "Assets/TempRPGPlayer.png";
        if (AssetDatabase.LoadAssetAtPath<Texture2D>(spritePath) == null)
            spritePath = StealthEnemySetup.SpriteSheetPath;
        var sprites = AssetDatabase.LoadAllAssetsAtPath(spritePath)
            .OfType<Sprite>().ToDictionary(sprite => sprite.name);
        if (actions == null || sprites.Count < 24)
            throw new InvalidOperationException("The player input asset and 24 sliced character sprites are required.");

        EnsureFolder(Root);
        EnsureFolder(Root + "/Animations");
        string controllerPath = Root + "/TopDownPlayer.controller";
        var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath);
        if (controller == null)
        {
            controller = AnimatorController.CreateAnimatorControllerAtPath(controllerPath);
            controller.AddParameter("FacingX", AnimatorControllerParameterType.Float);
            controller.AddParameter("FacingY", AnimatorControllerParameterType.Float);
            controller.AddParameter("IsMoving", AnimatorControllerParameterType.Bool);
            controller.AddParameter("AnimationSpeed", AnimatorControllerParameterType.Float);
            var parameters = controller.parameters;
            parameters.Single(parameter => parameter.name == "FacingY").defaultFloat = -1f;
            parameters.Single(parameter => parameter.name == "AnimationSpeed").defaultFloat = 1f;
            controller.parameters = parameters;

            var machine = controller.layers[0].stateMachine;
            var idle = machine.AddState("Idle", new Vector3(250f, 50f));
            var walk = machine.AddState("Walk", new Vector3(500f, 50f));
            machine.defaultState = idle;
            idle.motion = CreateTree(controller, sprites, false);
            walk.motion = CreateTree(controller, sprites, true);
            walk.speedParameter = "AnimationSpeed";
            walk.speedParameterActive = true;
            AddTransition(idle, walk, AnimatorConditionMode.If);
            AddTransition(walk, idle, AnimatorConditionMode.IfNot);
            EditorUtility.SetDirty(controller);
        }

        FrogInteractionSetup.UpgradeAnimator(controller);
        string prefabPath = Root + "/TopDownPlayer.prefab";
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        if (prefab == null)
        {
            var player = new GameObject("TopDownPlayer");
            try
            {
                var renderer = player.AddComponent<SpriteRenderer>();
                renderer.sprite = sprites["TempRPGPlayer_0"];
                var animator = player.AddComponent<Animator>();
                animator.runtimeAnimatorController = controller;
                var body = player.AddComponent<Rigidbody2D>();
                body.gravityScale = 0f;
                body.constraints = RigidbodyConstraints2D.FreezeRotation;
                body.interpolation = RigidbodyInterpolation2D.Interpolate;
                body.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
                var collider = player.AddComponent<CapsuleCollider2D>();
                collider.size = new Vector2(0.6f, 0.7f);
                collider.offset = new Vector2(0f, -0.1f);
                var input = player.AddComponent<PlayerInput>();
                input.actions = actions;
                input.defaultActionMap = "Player";
                input.defaultControlScheme = "Keyboard&Mouse";
                input.neverAutoSwitchControlSchemes = false;
                input.notificationBehavior = PlayerNotifications.InvokeCSharpEvents;
                player.AddComponent<Movement>();
                prefab = PrefabUtility.SaveAsPrefabAsset(player, prefabPath);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(player);
            }
        }

        // Repair existing generated assets as well as creating new ones.
        var prefabContents = PrefabUtility.LoadPrefabContents(prefabPath);
        try
        {
            var input = prefabContents.GetComponent<PlayerInput>();
            if (prefabContents.GetComponent<PlayerCarry>() == null)
                prefabContents.AddComponent<PlayerCarry>();
            if (prefabContents.GetComponent<Carryable>() == null)
            {
                var carryable = new SerializedObject(prefabContents.AddComponent<Carryable>());
                carryable.FindProperty("avoidCharactersOnLanding").boolValue = true;
                carryable.FindProperty("footstepSounds").objectReferenceValue =
                    AssetDatabase.LoadAssetAtPath<FootstepSounds>("Assets/Audio/FootstepSounds.asset");
                carryable.ApplyModifiedPropertiesWithoutUndo();
            }
            if (prefabContents.GetComponent<PlayerThrow>() == null)
                prefabContents.AddComponent<PlayerThrow>();
            input.defaultActionMap = "Player";
            input.defaultControlScheme = "Keyboard&Mouse";
            var movement = prefabContents.GetComponent<Movement>();
            if (movement != null)
            {
                var movementSettings = new SerializedObject(movement);
                movementSettings.FindProperty("gameplaySounds").objectReferenceValue =
                    AssetDatabase.LoadAssetAtPath<GameplaySounds>("Assets/Audio/GameplaySounds.asset");
                movementSettings.ApplyModifiedPropertiesWithoutUndo();
            }
            // Unity automatically restricts switching when multiplayer joining is enabled.
            input.neverAutoSwitchControlSchemes = false;
            prefab = PrefabUtility.SaveAsPrefabAsset(prefabContents, prefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(prefabContents);
        }

        var manager = UnityEngine.Object.FindFirstObjectByType<PlayerInputManager>();
        if (manager == null)
        {
            var lobby = new GameObject("Local Multiplayer");
            Undo.RegisterCreatedObjectUndo(lobby, "Add local multiplayer");
            manager = lobby.AddComponent<PlayerInputManager>();
        }

        Undo.RecordObject(manager, "Configure multiplayer input");
        manager.playerPrefab = prefab;
        manager.joinBehavior = PlayerJoinBehavior.JoinPlayersWhenJoinActionIsTriggered;
        // An action inside a map has no inline bindings. Clone it into a standalone
        // action so its bindings survive scene saves, reloads, and player device filters.
        manager.joinAction = new InputActionProperty(actions.FindAction("Player/Join", true).Clone());
        manager.notificationBehavior = PlayerNotifications.InvokeCSharpEvents;
        if (manager.GetComponent<LocalMultiplayer>() == null)
            Undo.AddComponent<LocalMultiplayer>(manager.gameObject);
        EditorSceneManager.MarkSceneDirty(manager.gameObject.scene);

        foreach (var movement in UnityEngine.Object.FindObjectsByType<Movement>(FindObjectsSortMode.None))
        {
            var input = movement.GetComponent<PlayerInput>();
            Undo.RecordObject(input, "Configure player input");
            input.defaultActionMap = "Player";
            input.defaultControlScheme = "Keyboard&Mouse";
            input.neverAutoSwitchControlSchemes = false;
            PrefabUtility.RecordPrefabInstancePropertyModifications(input);
        }

        AssetDatabase.SaveAssets();
        Selection.activeGameObject = manager.gameObject;
        Debug.Log("Top-down player ready. Enter Play Mode and press gamepad Start or keyboard Enter to join.");
    }

    private static BlendTree CreateTree(AnimatorController controller,
        System.Collections.Generic.Dictionary<string, Sprite> sprites, bool moving)
    {
        var tree = new BlendTree
        {
            name = moving ? "Walk Directions" : "Idle Directions",
            blendType = BlendTreeType.SimpleDirectional2D,
            blendParameter = "FacingX",
            blendParameterY = "FacingY",
            useAutomaticThresholds = false
        };
        AssetDatabase.AddObjectToAsset(tree, controller);
        // Sprite sheet rows: down, right, up, left. First two frames idle, last four walk.
        string[] names = { "Down", "Right", "Up", "Left" };
        Vector2[] directions = { Vector2.down, Vector2.right, Vector2.up, Vector2.left };
        for (int row = 0; row < names.Length; row++)
        {
            string name = (moving ? "Walk" : "Idle") + names[row];
            string path = Root + "/Animations/" + name + ".anim";
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            if (clip == null)
            {
                clip = new AnimationClip { name = name, frameRate = moving ? 8f : 2f };
                int count = moving ? 4 : 2;
                int start = row * 6 + (moving ? 2 : 0);
                var keys = new ObjectReferenceKeyframe[count + 1];
                for (int i = 0; i <= count; i++)
                    keys[i] = new ObjectReferenceKeyframe
                    {
                        time = i / clip.frameRate,
                        value = sprites["TempRPGPlayer_" + (start + i % count)]
                    };
                AnimationUtility.SetObjectReferenceCurve(clip,
                    EditorCurveBinding.PPtrCurve("", typeof(SpriteRenderer), "m_Sprite"), keys);
                var settings = AnimationUtility.GetAnimationClipSettings(clip);
                settings.loopTime = true;
                AnimationUtility.SetAnimationClipSettings(clip, settings);
                AssetDatabase.CreateAsset(clip, path);
            }
            tree.AddChild(clip, directions[row]);
        }
        return tree;
    }

    private static void AddTransition(AnimatorState from, AnimatorState to, AnimatorConditionMode mode)
    {
        var transition = from.AddTransition(to);
        transition.hasExitTime = false;
        transition.duration = 0f;
        transition.AddCondition(mode, 0f, "IsMoving");
    }

    private static void EnsureFolder(string path)
    {
        if (!AssetDatabase.IsValidFolder(path))
            AssetDatabase.CreateFolder(System.IO.Path.GetDirectoryName(path).Replace('\\', '/'),
                System.IO.Path.GetFileName(path));
    }
}
