using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.U2D.Sprites;
using UnityEngine;

public sealed class SpritesheetAnimationGenerator : EditorWindow
{
    private const string PlayerControllerPath = "Assets/Player/TopDownPlayer.controller";
    private const string PlayerPrefabPath = "Assets/Player/TopDownPlayer.prefab";
    private const string SliceTemplatePath = "Assets/Player/Nina/Nina-standard.png";
    private const string OutfitFolder = "Assets/Data/Outfits";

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
    [SerializeField] private CharacterId character;
    [SerializeField] private OutfitData existingOutfit;
    private string error;

    [MenuItem("Tools/Animation/Generate From Spritesheet")]
    private static void Open() => ShowWindow(Selection.activeObject);

    [MenuItem("Assets/Generate Spritesheet Animations", true)]
    private static bool CanOpenFromAsset()
    {
        string path = AssetDatabase.GetAssetPath(Selection.activeObject);
        return path.StartsWith("Assets/", StringComparison.Ordinal) && AssetImporter.GetAtPath(path) is TextureImporter;
    }

    [MenuItem("Assets/Generate Spritesheet Animations")]
    private static void OpenFromAsset() => ShowWindow(Selection.activeObject);

    private static void ShowWindow(UnityEngine.Object selection)
    {
        var window = GetWindow<SpritesheetAnimationGenerator>("Spritesheet Animations");
        string path = AssetDatabase.GetAssetPath(selection);
        if (!string.IsNullOrEmpty(path) && AssetDatabase.LoadMainAssetAtPath(path) is Texture2D texture)
        {
            window.SelectSheet(texture);
        }
        else if (selection is OutfitData outfit)
        {
            window.SelectSheet(outfit.sourceSheet);
            window.existingOutfit = outfit;
        }
        window.error = null;
    }

    private void OnGUI()
    {
        var selected = (Texture2D)EditorGUILayout.ObjectField("Spritesheet", sheet, typeof(Texture2D), false);
        if (selected != sheet) SelectSheet(selected);
        layout = (SheetLayout)EditorGUILayout.EnumPopup("Layout", layout);
        if (layout == SheetLayout.PlayerOutfit)
        {
            framesPerSecond = Mathf.Clamp(EditorGUILayout.IntField("Frames Per Second", framesPerSecond), 1, 120);
            existingOutfit = (OutfitData)EditorGUILayout.ObjectField("Update Outfit", existingOutfit, typeof(OutfitData), false);
            using (new EditorGUI.DisabledScope(existingOutfit != null))
                character = (CharacterId)EditorGUILayout.EnumPopup("Character", existingOutfit != null ? existingOutfit.character : character);
            EditorGUILayout.HelpBox("Slices unsliced player sheets using the standard layout. Creates or updates the outfit data and registers it on the player prefab.", MessageType.Info);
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
            if (!GUILayout.Button(layout == SheetLayout.PlayerOutfit ? "Generate Outfit" : "Generate Animations"))
                return;
        }

        try
        {
            UnityEngine.Object result;
            if (layout == SheetLayout.StealthEnemy) result = Generate(sheet, true, framesPerSecond);
            else result = existingOutfit = GenerateOutfit(sheet, character, framesPerSecond, existingOutfit);
            error = null;
            Selection.activeObject = result;
            EditorGUIUtility.PingObject(result);
        }
        catch (InvalidOperationException exception)
        {
            error = exception.Message;
        }
    }

    private void SelectSheet(Texture2D texture)
    {
        sheet = texture;
        var path = texture != null ? AssetDatabase.GetAssetPath(texture) : string.Empty;
        layout = path.StartsWith("Assets/Enemies/", StringComparison.Ordinal) ? SheetLayout.StealthEnemy : SheetLayout.PlayerOutfit;
        existingOutfit = texture != null ? FindOutfits().FirstOrDefault(outfit => outfit.sourceSheet == texture) : null;
        character = path.StartsWith("Assets/Player/Jeremiah/", StringComparison.OrdinalIgnoreCase) ||
            Path.GetFileNameWithoutExtension(path).StartsWith("Jeremiah", StringComparison.OrdinalIgnoreCase)
            ? CharacterId.Jeremiah : CharacterId.Nina;
        error = null;
    }

    internal static OutfitData GenerateOutfit(Texture2D sheet, CharacterId character, int frameRate, OutfitData existing = null)
    {
        string path = AssetDatabase.GetAssetPath(sheet);
        if (string.IsNullOrEmpty(path) || !path.StartsWith("Assets/", StringComparison.Ordinal) ||
            AssetImporter.GetAtPath(path) is not TextureImporter importer)
            throw new InvalidOperationException("Select a player spritesheet under Assets.");
        if (AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath)?.GetComponent<PlayerCharacter>() == null)
            throw new InvalidOperationException($"The player prefab is missing at {PlayerPrefabPath}.");
        if (frameRate < 1) throw new InvalidOperationException("Frames per second must be at least 1.");

        var catalog = FindOutfits().ToArray();
        existing ??= catalog.FirstOrDefault(outfit => outfit.sourceSheet == sheet);
        if (importer.spriteImportMode != SpriteImportMode.Multiple || !AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>().Any())
            SlicePlayerSheet(importer, path);

        var sprites = ReadNumberedSprites(path);
        foreach (int index in new[] { 0, 1, 3, 17, 31, 45 }) GetSprite(sprites, index, "Outfit artwork");
        var controller = Generate(AssetDatabase.LoadAssetAtPath<Texture2D>(path), false, frameRate);
        var outfit = existing;
        if (outfit == null)
        {
            outfit = CreateInstance<OutfitData>();
            outfit.character = character;
            outfit.headAnchorOffset = character == CharacterId.Nina ? -1f / 16f : 0f;
        }
        if (string.IsNullOrWhiteSpace(outfit.displayName))
            outfit.displayName = Path.GetFileNameWithoutExtension(path).Replace('-', ' ').Replace('_', ' ');
        if (string.IsNullOrWhiteSpace(outfit.outfitId))
        {
            string id = Regex.Replace(Path.GetFileNameWithoutExtension(path).ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');
            string prefix = outfit.character.ToString().ToLowerInvariant() + "-";
            if (!id.StartsWith(prefix, StringComparison.Ordinal)) id = prefix + id;
            outfit.outfitId = id;
            int suffix = 2;
            while (catalog.Any(entry => entry.outfitId == outfit.outfitId)) outfit.outfitId = $"{id}-{suffix++}";
        }

        outfit.sourceSheet = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        outfit.controller = controller;
        outfit.mapIcon = sprites[0];
        outfit.podiumSprite = sprites[1];
        outfit.preview = sprites[3];
        outfit.right = sprites[17];
        outfit.back = sprites[31];
        outfit.left = sprites[45];
        // Generated clips reference the new sheet directly.
        outfit.spriteFrames = Array.Empty<Sprite>();

        if (existing == null)
        {
            if (!AssetDatabase.IsValidFolder(OutfitFolder)) AssetDatabase.CreateFolder("Assets/Data", "Outfits");
            AssetDatabase.CreateAsset(outfit, AssetDatabase.GenerateUniqueAssetPath($"{OutfitFolder}/{outfit.displayName}.asset"));
        }
        else
        {
            EditorUtility.SetDirty(outfit);
            AssetDatabase.SaveAssetIfDirty(outfit);
        }
        RegisterOutfit(outfit);
        return outfit;
    }

    private static IEnumerable<OutfitData> FindOutfits() => AssetDatabase.FindAssets("t:OutfitData")
        .Select(id => AssetDatabase.LoadAssetAtPath<OutfitData>(AssetDatabase.GUIDToAssetPath(id)))
        .Where(outfit => outfit != null);

    private static void RegisterOutfit(OutfitData outfit)
    {
        var prefab = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
        try
        {
            var settings = new SerializedObject(prefab.GetComponent<PlayerCharacter>());
            var outfits = settings.FindProperty("outfits");
            for (int i = 0; i < outfits.arraySize; i++)
                if (outfits.GetArrayElementAtIndex(i).objectReferenceValue == outfit) return;
            outfits.InsertArrayElementAtIndex(outfits.arraySize);
            outfits.GetArrayElementAtIndex(outfits.arraySize - 1).objectReferenceValue = outfit;
            settings.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(prefab, PlayerPrefabPath);
        }
        finally { PrefabUtility.UnloadPrefabContents(prefab); }
    }

    private static void SlicePlayerSheet(TextureImporter importer, string path)
    {
        var template = AssetImporter.GetAtPath(SliceTemplatePath) as TextureImporter;
        if (template == null) throw new InvalidOperationException($"The slice template is missing at {SliceTemplatePath}.");
        template.GetSourceTextureWidthAndHeight(out int width, out int height);
        importer.GetSourceTextureWidthAndHeight(out int sourceWidth, out int sourceHeight);
        if (width != sourceWidth || height != sourceHeight)
            throw new InvalidOperationException($"Automatic slicing needs the standard {width} × {height} player layout. Slice other layouts in the Sprite Editor first.");

        var factories = new SpriteDataProviderFactories();
        factories.Init();
        var source = factories.GetSpriteEditorDataProviderFromObject(template);
        source.InitSpriteEditorDataProvider();
        string sheetName = Path.GetFileNameWithoutExtension(path);
        var slices = source.GetSpriteRects().Select(slice => new SpriteRect
        {
            name = sheetName + slice.name.Substring(slice.name.LastIndexOf('_')),
            rect = slice.rect,
            alignment = slice.alignment,
            pivot = slice.pivot,
            border = slice.border,
            spriteID = GUID.Generate()
        }).ToArray();

        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Multiple;
        importer.spritePixelsPerUnit = template.spritePixelsPerUnit;
        importer.filterMode = FilterMode.Point;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.mipmapEnabled = false;
        importer.npotScale = TextureImporterNPOTScale.None;
        var target = factories.GetSpriteEditorDataProviderFromObject(importer);
        target.InitSpriteEditorDataProvider();
        target.SetSpriteRects(slices);
        target.GetDataProvider<ISpriteNameFileIdDataProvider>()?.SetNameFileIdPairs(
            slices.Select(slice => new SpriteNameFileIdPair(slice.name, slice.spriteID)));
        target.Apply();
        importer.SaveAndReimport();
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

        var sprites = ReadNumberedSprites(sheetPath);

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

    private static Dictionary<int, Sprite> ReadNumberedSprites(string path)
    {
        var sprites = new Dictionary<int, Sprite>();
        foreach (var sprite in AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>())
            if (TryGetIndex(sprite, out int index) && !sprites.TryAdd(index, sprite))
                throw new InvalidOperationException($"Multiple sprites end in _{index}. Numbered suffixes must be unique.");
        return sprites;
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
