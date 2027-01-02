using System;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class FrogSetup
{
    private const string Folder = "Assets/Frogs";

    [MenuItem("Tools/Frogs/Create Frogs in Current Scene")]
    public static void Create()
    {
        if (EditorApplication.isPlaying)
            throw new InvalidOperationException("Exit Play Mode before setting up frogs.");
        if (!AssetDatabase.IsValidFolder(Folder))
            AssetDatabase.CreateFolder("Assets", "Frogs");

        var small = CreatePrefab("SmallFrog", "smallFrog", false);
        var large = CreatePrefab("LargeFrog", "bigFrog", true);
        var area = UnityEngine.Object.FindFirstObjectByType<FrogWanderArea>();
        if (area == null)
        {
            var habitat = new GameObject("Frog Habitat");
            Undo.RegisterCreatedObjectUndo(habitat, "Create frog habitat");
            area = habitat.AddComponent<FrogWanderArea>();
            var camera = Camera.main;
            if (camera != null && camera.orthographic)
            {
                habitat.transform.position = new Vector3(camera.transform.position.x, camera.transform.position.y, 0f);
                var settings = new SerializedObject(area);
                settings.FindProperty("size").vector2Value = new Vector2(
                    Mathf.Max(3f, camera.orthographicSize * camera.aspect * 2f - 2f),
                    Mathf.Max(3f, camera.orthographicSize * 2f - 2f));
                settings.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        // Repeatable setup: reuse existing scene frogs and preserve their tuning.
        if (UnityEngine.Object.FindObjectsByType<FrogWander>(FindObjectsSortMode.None).Length == 0)
        {
            Spawn(small, area, new Vector2(-2.5f, 1f));
            Spawn(small, area, new Vector2(2f, -1.5f));
            Spawn(large, area, new Vector2(2.5f, 1.5f));
            Spawn(large, area, new Vector2(-2f, -1.5f));
        }
        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(area.gameObject.scene);
        Selection.activeGameObject = area.gameObject;
        Debug.Log("Frogs ready. Enter Play Mode to see them hop. Select Frog Habitat to adjust their area.");
    }

    private static GameObject CreatePrefab(string name, string clipPrefix, bool large)
    {
        string prefabPath = $"{Folder}/{name}.prefab";
        var existing = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        if (existing != null) return existing;
        var idleClip = AssetDatabase.LoadAssetAtPath<AnimationClip>($"{Folder}/{clipPrefix}Idle.anim")
            ?? AssetDatabase.LoadAssetAtPath<AnimationClip>($"Assets/Art/{clipPrefix}Idle.anim");
        var hopClip = AssetDatabase.LoadAssetAtPath<AnimationClip>($"{Folder}/{clipPrefix}Jump.anim")
            ?? AssetDatabase.LoadAssetAtPath<AnimationClip>($"Assets/Art/{clipPrefix}Jump.anim");
        if (idleClip == null || hopClip == null)
            throw new InvalidOperationException($"Missing {clipPrefix} Idle/Jump animation clips.");

        string controllerPath = $"{Folder}/{name}.controller";
        var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath);
        if (controller == null)
        {
            controller = AnimatorController.CreateAnimatorControllerAtPath(controllerPath);
            controller.AddParameter("IsHopping", AnimatorControllerParameterType.Bool);
            controller.AddParameter("HopAnimationSpeed", AnimatorControllerParameterType.Float);
            var parameters = controller.parameters;
            parameters[1].defaultFloat = 1f;
            controller.parameters = parameters;
            var machine = controller.layers[0].stateMachine;
            var idle = machine.AddState("Idle", new Vector3(250, 50));
            var hop = machine.AddState("Hop", new Vector3(500, 50));
            idle.motion = idleClip;
            hop.motion = hopClip;
            hop.speedParameter = "HopAnimationSpeed";
            hop.speedParameterActive = true;
            machine.defaultState = idle;
            AddTransition(idle, hop, AnimatorConditionMode.If);
            AddTransition(hop, idle, AnimatorConditionMode.IfNot);
        }

        var frog = new GameObject(name);
        frog.SetActive(false);
        try
        {
            var body = frog.AddComponent<Rigidbody2D>();
            body.gravityScale = 0f;
            body.constraints = RigidbodyConstraints2D.FreezeRotation;
            body.interpolation = RigidbodyInterpolation2D.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
            var collider = frog.AddComponent<CircleCollider2D>();
            collider.radius = large ? 0.32f : 0.17f;
            var visual = new GameObject("Visual");
            visual.transform.SetParent(frog.transform, false);
            var renderer = visual.AddComponent<SpriteRenderer>();
            renderer.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>($"{Folder}/Frog.mat");
            foreach (var binding in AnimationUtility.GetObjectReferenceCurveBindings(idleClip))
            {
                var keys = AnimationUtility.GetObjectReferenceCurve(idleClip, binding);
                if (keys.Length > 0 && keys[0].value is Sprite sprite)
                    renderer.sprite = sprite;
            }
            visual.AddComponent<Animator>().runtimeAnimatorController = controller;
            var wander = frog.AddComponent<FrogWander>();
            var settings = new SerializedObject(wander);
            settings.FindProperty("visual").objectReferenceValue = visual.transform;
            settings.FindProperty("hopDistance").vector2Value = large ? new Vector2(0.8f, 1.5f) : new Vector2(0.4f, 0.9f);
            settings.FindProperty("hopDuration").vector2Value = large ? new Vector2(0.4f, 0.6f) : new Vector2(0.25f, 0.4f);
            settings.FindProperty("idleDuration").vector2Value = large ? new Vector2(1.2f, 2.5f) : new Vector2(0.5f, 1.5f);
            settings.FindProperty("hopHeight").floatValue = large ? 0.3f : 0.2f;
            settings.FindProperty("footstepSounds").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<FootstepSounds>("Assets/Audio/FootstepSounds.asset");
            settings.FindProperty("ribbitSound").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Art/SFX/Frog Sound Effect Ribbit.wav");
            settings.FindProperty("ribbitReaction").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/Art/RibbitReaction.anim");
            settings.FindProperty("ribbitPitch").vector2Value = large ? new Vector2(0.9f, 1.1f) : new Vector2(1.3f, 1.5f);
            settings.ApplyModifiedPropertiesWithoutUndo();

            var appearance = new SerializedObject(frog.AddComponent<Frog>());
            appearance.FindProperty("data").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<FrogData>("Assets/Data/Green Frog.asset");
            appearance.FindProperty("size").enumValueIndex = (int)(large ? FrogSize.Large : FrogSize.Small);
            appearance.FindProperty("spriteRenderer").objectReferenceValue = renderer;
            appearance.ApplyModifiedPropertiesWithoutUndo();

            var carryable = new SerializedObject(frog.GetComponent<Carryable>());
            carryable.FindProperty("visual").objectReferenceValue = renderer;
            carryable.FindProperty("weightAffectedByToadBonus").boolValue = true;
            carryable.FindProperty("footstepSounds").objectReferenceValue = settings.FindProperty("footstepSounds").objectReferenceValue;
            carryable.FindProperty("carryPose").stringValue = "Hop";
            carryable.FindProperty("idlePose").stringValue = "Idle";
            carryable.FindProperty("hopParameter").stringValue = "IsHopping";
            carryable.ApplyModifiedPropertiesWithoutUndo();
            var deposit = new SerializedObject(frog.AddComponent<MailboxDeposit>());
            deposit.FindProperty("frog").objectReferenceValue = appearance.targetObject;
            deposit.ApplyModifiedPropertiesWithoutUndo();
            frog.SetActive(true);
            return PrefabUtility.SaveAsPrefabAsset(frog, prefabPath);
        }
        finally { UnityEngine.Object.DestroyImmediate(frog); }
    }

    private static void Spawn(GameObject prefab, FrogWanderArea area, Vector2 offset)
    {
        var frog = (GameObject)PrefabUtility.InstantiatePrefab(prefab, area.gameObject.scene);
        Undo.RegisterCreatedObjectUndo(frog, "Add wandering frog");
        frog.transform.position = area.transform.position + (Vector3)offset;
        frog.transform.SetParent(area.transform, true);
        frog.GetComponent<FrogWander>().WanderArea = area;
        PrefabUtility.RecordPrefabInstancePropertyModifications(frog.GetComponent<FrogWander>());
    }

    private static void AddTransition(AnimatorState from, AnimatorState to, AnimatorConditionMode mode)
    {
        var transition = from.AddTransition(to);
        transition.hasExitTime = false;
        transition.duration = 0f;
        transition.AddCondition(mode, 0f, "IsHopping");
    }
}
