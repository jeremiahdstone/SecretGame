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

    [TestCase("3")]
    [TestCase("GO!")]
    [TestCase("TIMES UP!")]
    [TestCase("0:09")]
    public void ScreenSnappedCountdownsKeepWholePixelGlyphsAndOutlineDuringSquash(string message)
    {
        UseArtGrid(false);
        label.font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/Art/Fonts/Roundberly.asset");
        label.fontSize = 80f;
        label.text = message;
        label.alignment = TextAlignmentOptions.Center;
        label.rectTransform.anchoredPosition = new Vector2(0.25f, 0.75f);
        var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        typeof(PixelTextOutline).GetMethod("UseScreenPixelGrid", flags).Invoke(outline, new object[] { null });

        var (restSize, restOutline) = MeasureScreenGlyph();
        typeof(PixelTextOutline).GetMethod("SetGlyphStretch", flags).Invoke(outline, new object[] { new Vector2(1.4f, 0.6f) });
        var (squashedSize, squashedOutline) = MeasureScreenGlyph();

        Assert.That(squashedSize.x, Is.GreaterThan(restSize.x));
        Assert.That(squashedSize.y, Is.LessThan(restSize.y));
        Assert.That(Vector2.Distance(squashedOutline, restOutline), Is.LessThan(0.001f));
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

    private (Vector2 size, Vector2 outlineRadius) MeasureScreenGlyph()
    {
        label.ForceMeshUpdate();
        var info = label.textInfo;
        for (int i = 0; i < info.characterCount; i++)
        {
            var glyph = info.characterInfo[i];
            if (!glyph.isVisible) continue;
            var vertices = info.meshInfo[glyph.materialReferenceIndex].vertices;
            for (int corner = 0; corner < 4; corner++)
            {
                Vector2 pixel = label.rectTransform.TransformPoint(vertices[glyph.vertexIndex + corner]);
                Assert.That(pixel.x, Is.EqualTo(Mathf.Round(pixel.x)).Within(0.001f));
                Assert.That(pixel.y, Is.EqualTo(Mathf.Round(pixel.y)).Within(0.001f));
            }
        }

        var first = info.characterInfo[0];
        var mesh = info.meshInfo[first.materialReferenceIndex];
        Vector2 fill = label.rectTransform.TransformPoint(mesh.vertices[first.vertexIndex]);
        Vector2 topRight = label.rectTransform.TransformPoint(mesh.vertices[first.vertexIndex + 2]);
        Vector2 outlineCorner = label.rectTransform.TransformPoint(mesh.vertices[0]);
        Vector2 radius = fill - outlineCorner;
        Assert.That(radius.x, Is.GreaterThan(0f));
        Assert.That(radius.y, Is.EqualTo(Mathf.Round(radius.x)).Within(0.001f));
        return (topRight - fill, radius);
    }
}
