using System.Linq;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;

public class PixelTextOutlineTests
{
    private GameObject canvasObject;
    private TextMeshProUGUI label;
    private PixelTextOutline outline;

    [SetUp]
    public void SetUp()
    {
        canvasObject = new GameObject("Outline Test Canvas", typeof(Canvas));
        canvasObject.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
        var textObject = new GameObject("Text", typeof(RectTransform));
        textObject.transform.SetParent(canvasObject.transform, false);
        label = textObject.AddComponent<TextMeshProUGUI>();
        label.font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/Art/Fonts/magofonts/mago3.asset");
        label.rectTransform.sizeDelta = new Vector2(4000f, 200f);
        label.text = ".";
        outline = textObject.AddComponent<PixelTextOutline>();
        SetRadius(3);
    }

    [TearDown]
    public void TearDown() => Object.DestroyImmediate(canvasObject);

    [TestCase(8f)]
    [TestCase(16f)]
    public void SmallBitmapGlyphsHaveOutlineSamplesBetweenTheOuterCopies(float fontSize)
    {
        label.fontSize = fontSize;
        label.ForceMeshUpdate();
        var character = label.textInfo.characterInfo[0];
        var mesh = label.textInfo.meshInfo[character.materialReferenceIndex];
        Vector3 fill = mesh.vertices[character.vertexIndex];
        var offsets = Enumerable.Range(0, character.vertexIndex / 4)
            .Select(quad => mesh.vertices[quad * 4] - fill).ToArray();
        Assert.That(offsets.Any(offset => Vector3.Distance(offset, new Vector3(1f, 0f)) < 0.001f), Is.True);
        Assert.That(offsets.Any(offset => Vector3.Distance(offset, new Vector3(1f, 2f)) < 0.001f), Is.True,
            "Only stamping the outer eight directions leaves gaps around narrow strokes.");
    }

    [TestCase(false)]
    [TestCase(true)]
    public void RebuildingSquashedTextKeepsTheBorderAttachedToTheLettering(bool useArtGrid)
    {
        if (useArtGrid) UseArtGrid(true);
        label.fontSize = 16f;
        label.ForceMeshUpdate();
        var character = label.textInfo.characterInfo[0];
        Vector3 before = label.textInfo.meshInfo[0].vertices[0] - label.textInfo.meshInfo[0].vertices[character.vertexIndex];
        label.rectTransform.localScale = new Vector3(1.2f, 0.75f, 1f);
        label.ForceMeshUpdate();
        character = label.textInfo.characterInfo[0];
        Vector3 after = label.textInfo.meshInfo[0].vertices[0] - label.textInfo.meshInfo[0].vertices[character.vertexIndex];
        Assert.That(Vector3.Distance(before, after), Is.LessThan(0.001f),
            "A value refresh during squash/stretch must keep the same local outline offsets.");
    }

    [TestCase(52f)]
    [TestCase(80f)]
    public void AnimatedMenuTextMatchesTheExistingHudPixelSize(float menuFontSize)
    {
        UseArtGrid(false);
        label.fontSize = 80f;
        label.ForceMeshUpdate();
        Vector2 hudSize = GlyphSize();

        UseArtGrid(true);
        label.fontSize = menuFontSize;
        label.ForceMeshUpdate();
        Assert.That(Vector2.Distance(GlyphSize(), hudSize), Is.LessThan(0.001f));

        label.rectTransform.localScale = new Vector3(1.2f, 0.75f, 1f);
        label.ForceMeshUpdate();
        Assert.That(Vector2.Distance(GlyphSize(), hudSize), Is.LessThan(0.001f),
            "Refreshing a setting must preserve its base mesh size so the transform can animate it.");
    }

    [Test]
    public void LongTextWithLargeOutlineStaysWithinTheMeshVertexLimit()
    {
        SetRadius(40);
        label.fontSize = 8f;
        label.text = new string('i', 200);
        label.ForceMeshUpdate();
        Assert.That(label.textInfo.characterInfo[0].vertexIndex, Is.GreaterThan(0), "The outline should remain visible.");
        Assert.That(label.textInfo.meshInfo[0].vertexCount, Is.LessThanOrEqualTo(65532));
    }

    private void SetRadius(int radius)
    {
        var settings = new SerializedObject(outline);
        settings.FindProperty("thickness").intValue = radius;
        settings.FindProperty("worldPixelsPerUnit").intValue = 0;
        settings.FindProperty("overlayReferenceOrthographicSize").floatValue = 0f;
        settings.ApplyModifiedPropertiesWithoutUndo();
    }

    private void UseArtGrid(bool preserveScale)
    {
        var settings = new SerializedObject(outline);
        settings.FindProperty("worldPixelsPerUnit").intValue = 16;
        settings.FindProperty("overlayReferenceOrthographicSize").floatValue = 5f;
        settings.FindProperty("snapToPixelGrid").boolValue = true;
        settings.FindProperty("preserveTransformScale").boolValue = preserveScale;
        settings.ApplyModifiedPropertiesWithoutUndo();
    }

    private Vector2 GlyphSize()
    {
        var character = label.textInfo.characterInfo[0];
        var vertices = label.textInfo.meshInfo[character.materialReferenceIndex].vertices;
        return vertices[character.vertexIndex + 2] - vertices[character.vertexIndex];
    }
}
