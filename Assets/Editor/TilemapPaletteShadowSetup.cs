using UnityEditor;
using UnityEngine;
using UnityEngine.Tilemaps;

public static class TilemapPaletteShadowSetup
{
    private const string Menu = "Tools/Forest Shadows/Add Shadows to Selected Tilemap";

    [MenuItem(Menu)]
    private static void AddShadows()
    {
        var selected = Selection.activeGameObject;
        var component = selected.GetComponent<TilemapPaletteShadow>();
        bool created = component == null;
        if (created) component = Undo.AddComponent<TilemapPaletteShadow>(selected);
        Undo.RecordObject(component, "Configure tilemap palette shadows");
        var settings = new SerializedObject(component);
        var palette = settings.FindProperty("darkPalette");
        if (palette.objectReferenceValue == null)
            palette.objectReferenceValue = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/DarkGreenForestColors 1.mat");
        if (created)
        {
            var exclusions = settings.FindProperty("excludedRenderers");
            exclusions.arraySize = 1;
            exclusions.GetArrayElementAtIndex(0).objectReferenceValue = selected.GetComponent<TilemapRenderer>();
        }
        settings.ApplyModifiedProperties();
        PrefabUtility.RecordPrefabInstancePropertyModifications(component);
        component.RebuildShadowMask();
    }

    [MenuItem(Menu, true)]
    private static bool CanAddShadows() => Selection.activeGameObject != null &&
        Selection.activeGameObject.GetComponent<Tilemap>() != null;

    [MenuItem("Tools/Forest Shadows/Add Fade to Selected Tilemap")]
    private static void AddFade()
    {
        var selected = Selection.activeGameObject;
        if (selected.GetComponent<TilemapFoliageFade>() == null)
            Undo.AddComponent<TilemapFoliageFade>(selected);
    }

    [MenuItem("Tools/Forest Shadows/Add Fade to Selected Tilemap", true)]
    private static bool CanAddFade() => CanAddShadows();

    [MenuItem("Tools/Forest Shadows/Add Shadow Maker to Selected Sprite")]
    private static void AddShadowMaker()
    {
        var selected = Selection.activeGameObject;
        if (selected.GetComponent<ShadowMaker>() == null) Undo.AddComponent<ShadowMaker>(selected);
    }

    [MenuItem("Tools/Forest Shadows/Add Shadow Maker to Selected Sprite", true)]
    private static bool CanAddShadowMaker() => Selection.activeGameObject != null &&
        Selection.activeGameObject.GetComponent<SpriteRenderer>() != null;
}
