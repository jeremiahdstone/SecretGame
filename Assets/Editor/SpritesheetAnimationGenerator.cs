using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

public sealed class SpritesheetAnimationGenerator : EditorWindow
{
    private const string PlayerControllerPath = "Assets/Player/TopDownPlayer.controller";

    private static readonly (string Name, int First, int Last, bool Loop)[] PlayerClips =
    {
        ("WalkFront", 3, 8, true),
        ("CarryWalkForward", 10, 15, true),
        ("WalkRight", 17, 22, true),
        ("CarryWalkRight", 24, 29, true),
        ("WalkBack", 31, 36, true),
        ("CarryWalkBack", 38, 43, true),
        ("WalkLeft", 45, 50, true),
        ("CarryWalkLeft", 52, 57, true),
        ("Jump", 59, 60, false),
        ("AttackFront", 62, 63, false),
        ("AttackRight", 65, 66, false),
        ("AttackBack", 68, 69, false),
        ("AttackLeft", 71, 72, false),
        ("IdleFront", 3, 3, false),
        ("CarryIdleForward", 10, 10, false),
        ("IdleRight", 17, 17, false),
        ("CarryIdleRight", 24, 24, false),
        ("IdleBack", 31, 31, false),
        ("CarryIdleBack", 38, 38, false),
        ("IdleLeft", 45, 45, false),
        ("CarryIdleLeft", 52, 52, false)
    };

    private enum SheetLayout { PlayerOutfit, StealthEnemy }

    [SerializeField] private Texture2D sheet;
    [SerializeField] private SheetLayout layout;
    [SerializeField] private int framesPerSecond = 12;
    private string error;

    [MenuItem("Tools/Animation/Generate From Spritesheet")]
    private static void Open() => ShowWindow(Selection.activeObject);

    [MenuItem("Assets/Generate Spritesheet Animations", true)]
    private static bool CanOpenFromAsset()
    {
        string path = AssetDatabase.GetAssetPath(Selection.activeObject);
        return !string.IsNullOrEmpty(path) && AssetImporter.GetAtPath(path) is TextureImporter
            { spriteImportMode: SpriteImportMode.Multiple };
    }

    [MenuItem("Assets/Generate Spritesheet Animations")]
    private static void OpenFromAsset() => ShowWindow(Selection.activeObject);

    private static void ShowWindow(UnityEngine.Object selection)
    {
        var window = GetWindow<SpritesheetAnimationGenerator>("Spritesheet Animations");
        string path = AssetDatabase.GetAssetPath(selection);
        if (!string.IsNullOrEmpty(path) && AssetDatabase.LoadMainAssetAtPath(path) is Texture2D texture)
        {
            window.sheet = texture;
            window.layout = path.StartsWith("Assets/Enemies/", StringComparison.Ordinal)
                ? SheetLayout.StealthEnemy : SheetLayout.PlayerOutfit;
        }
        window.error = null;
    }

    private void OnGUI()
    {
        sheet = (Texture2D)EditorGUILayout.ObjectField("Sliced Spritesheet", sheet, typeof(Texture2D), false);
        layout = (SheetLayout)EditorGUILayout.EnumPopup("Layout", layout);
        if (layout == SheetLayout.PlayerOutfit)
        {
            framesPerSecond = Mathf.Clamp(EditorGUILayout.IntField("Frames Per Second", framesPerSecond), 1, 120);
            EditorGUILayout.HelpBox("Uses Nina-style numbered slices. Idle poses use the first frame of each walk range.", MessageType.Info);
        }
        else
        {
            EditorGUILayout.HelpBox("Uses the TempRPGPlayer enemy sheet’s numbered slices and the StealthEnemy Animator’s timing.", MessageType.Info);
        }
        EditorGUILayout.LabelField("Clips and controller will be saved in a new folder beside the sheet.", EditorStyles.wordWrappedLabel);
        if (!string.IsNullOrEmpty(error))
            EditorGUILayout.HelpBox(error, MessageType.Error);

        using (new EditorGUI.DisabledScope(sheet == null || EditorApplication.isPlayingOrWillChangePlaymode))
        {
            if (!GUILayout.Button("Generate Animations"))
                return;
        }

        try
        {
            var controller = Generate(sheet, layout == SheetLayout.StealthEnemy, framesPerSecond);
            error = null;
            Selection.activeObject = controller;
            EditorGUIUtility.PingObject(controller);
        }
        catch (InvalidOperationException exception)
        {
            error = exception.Message;
        }
    }

    internal static AnimatorOverrideController Generate(Texture2D sheet, bool enemy, int frameRate)
    {
        string sheetPath = AssetDatabase.GetAssetPath(sheet);
        if (string.IsNullOrEmpty(sheetPath) || !sheetPath.StartsWith("Assets/", StringComparison.Ordinal) ||
            AssetImporter.GetAtPath(sheetPath) is not TextureImporter { spriteImportMode: SpriteImportMode.Multiple })
            throw new InvalidOperationException("Select a sliced texture under Assets with Sprite Mode set to Multiple.");
        if (!enemy && frameRate < 1)
            throw new InvalidOperationException("Frames per second must be at least 1.");

        string templatePath = enemy ? StealthEnemySetup.ControllerPath : PlayerControllerPath;
        var template = AssetDatabase.LoadAssetAtPath<AnimatorController>(templatePath);
        if (template == null)
            throw new InvalidOperationException($"The base Animator Controller is missing at {templatePath}.");

        var sprites = new Dictionary<int, Sprite>();
        foreach (var sprite in AssetDatabase.LoadAllAssetsAtPath(sheetPath).OfType<Sprite>())
        {
            if (TryGetIndex(sprite, out int index) && !sprites.TryAdd(index, sprite))
                throw new InvalidOperationException($"Multiple sprites end in _{index}. Numbered suffixes must be unique.");
        }

        var controller = new AnimatorOverrideController(template);
        var overrides = new List<KeyValuePair<AnimationClip, AnimationClip>>(controller.overridesCount);
        controller.GetOverrides(overrides);
        var clips = new List<KeyValuePair<AnimationClip, AnimationClip>>(overrides.Count);
        string outputFolder = null;
        try
        {
            if (enemy)
                BuildEnemyClips(overrides, sprites, clips);
            else
                BuildPlayerClips(overrides, sprites, frameRate, clips);
            string parent = sheetPath.Substring(0, sheetPath.LastIndexOf('/'));
            string setName = Path.GetFileNameWithoutExtension(sheetPath) + (enemy ? " Enemy" : " Outfit");
            string folderName = Path.GetFileName(AssetDatabase.GenerateUniqueAssetPath($"{parent}/{setName}"));
            string folderGuid = AssetDatabase.CreateFolder(parent, folderName);
            if (string.IsNullOrEmpty(folderGuid))
                throw new InvalidOperationException($"Could not create an output folder under {parent}.");
            outputFolder = AssetDatabase.GUIDToAssetPath(folderGuid);

            foreach (var pair in clips)
                AssetDatabase.CreateAsset(pair.Value, $"{outputFolder}/{pair.Value.name}.anim");

            controller.name = setName;
            controller.ApplyOverrides(clips);
            AssetDatabase.CreateAsset(controller, $"{outputFolder}/{setName}.overrideController");
            return controller;
        }
        catch
        {
            foreach (var pair in clips)
                if (pair.Value != null && !EditorUtility.IsPersistent(pair.Value))
                    DestroyImmediate(pair.Value);
            if (outputFolder != null)
                AssetDatabase.DeleteAsset(outputFolder);
            if (controller != null && !EditorUtility.IsPersistent(controller))
                DestroyImmediate(controller);
            throw;
        }
    }

    private static void BuildPlayerClips(List<KeyValuePair<AnimationClip, AnimationClip>> overrides,
        Dictionary<int, Sprite> sprites, int frameRate, List<KeyValuePair<AnimationClip, AnimationClip>> clips)
    {
        var slots = overrides.ToDictionary(pair => pair.Key.name, pair => pair.Key, StringComparer.Ordinal);
        foreach (var spec in PlayerClips)
        {
            if (!slots.ContainsKey(spec.Name))
                throw new InvalidOperationException($"The player Animator Controller is missing the {spec.Name} clip.");
            for (int index = spec.First; index <= spec.Last; index++)
                GetSprite(sprites, index, spec.Name);
        }

        var binding = EditorCurveBinding.PPtrCurve(string.Empty, typeof(SpriteRenderer), "m_Sprite");
        foreach (var spec in PlayerClips)
        {
            var clip = new AnimationClip { name = spec.Name, frameRate = frameRate };
            clips.Add(new KeyValuePair<AnimationClip, AnimationClip>(slots[spec.Name], clip));
            var keys = new ObjectReferenceKeyframe[spec.Last - spec.First + 1];
            for (int frame = 0; frame < keys.Length; frame++)
                keys[frame] = new ObjectReferenceKeyframe { time = (float)frame / frameRate, value = sprites[spec.First + frame] };
            AnimationUtility.SetObjectReferenceCurve(clip, binding, keys);
            var settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.stopTime = (float)keys.Length / frameRate;
            settings.loopTime = spec.Loop;
            AnimationUtility.SetAnimationClipSettings(clip, settings);
            if (spec.Loop && spec.Name.Contains("Walk", StringComparison.Ordinal))
            {
                AnimationUtility.SetAnimationEvents(clip, new[]
                {
                    new AnimationEvent { functionName = "OnFootstep", time = keys[2].time, intParameter = 0 },
                    new AnimationEvent { functionName = "OnFootstep", time = keys[5].time, intParameter = 1 }
                });
            }
            else if (spec.Name.StartsWith("Attack", StringComparison.Ordinal))
            {
                AnimationUtility.SetAnimationEvents(clip, new[]
                {
                    new AnimationEvent
                    {
                        functionName = "OnAttackAnimationLastFrame",
                        time = keys[keys.Length - 1].time
                    }
                });
            }
        }
    }

    private static void BuildEnemyClips(List<KeyValuePair<AnimationClip, AnimationClip>> overrides,
        Dictionary<int, Sprite> sprites, List<KeyValuePair<AnimationClip, AnimationClip>> clips)
    {
        foreach (var pair in overrides)
        {
            var original = pair.Key;
            var curves = new List<(EditorCurveBinding Binding, ObjectReferenceKeyframe[] Keys)>();
            foreach (var binding in AnimationUtility.GetObjectReferenceCurveBindings(original))
            {
                if (binding.type != typeof(SpriteRenderer) || binding.propertyName != "m_Sprite")
                    continue;
                var keys = AnimationUtility.GetObjectReferenceCurve(original, binding);
                for (int frame = 0; frame < keys.Length; frame++)
                {
                    if (keys[frame].value is not Sprite sprite || AssetDatabase.GetAssetPath(sprite) != StealthEnemySetup.SpriteSheetPath ||
                        !TryGetIndex(sprite, out int index))
                        throw new InvalidOperationException($"{original.name} must reference numbered slices from {StealthEnemySetup.SpriteSheetPath}.");
                    keys[frame].value = GetSprite(sprites, index, original.name);
                }
                curves.Add((binding, keys));
            }
            if (curves.Count == 0)
                throw new InvalidOperationException($"{original.name} has no sprite frames to replace.");

            var clip = Instantiate(original);
            clip.name = original.name;
            clips.Add(new KeyValuePair<AnimationClip, AnimationClip>(original, clip));
            foreach (var curve in curves)
                AnimationUtility.SetObjectReferenceCurve(clip, curve.Binding, curve.Keys);
            AnimationUtility.SetAnimationClipSettings(clip, AnimationUtility.GetAnimationClipSettings(original));
        }
    }

    private static bool TryGetIndex(Sprite sprite, out int index)
    {
        int separator = sprite.name.LastIndexOf('_');
        index = -1;
        return separator >= 0 && int.TryParse(sprite.name.AsSpan(separator + 1), NumberStyles.None, CultureInfo.InvariantCulture, out index);
    }

    private static Sprite GetSprite(Dictionary<int, Sprite> sprites, int index, string clip)
    {
        if (sprites.TryGetValue(index, out var sprite))
            return sprite;
        throw new InvalidOperationException($"{clip} needs a sprite ending in _{index}. Check the sheet’s slice names and layout.");
    }
}
