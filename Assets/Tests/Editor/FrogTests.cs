using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public class FrogTests
{
    [Test]
    public void BothSizesUseOneVarietyAndCalculateTheirOwnSellValues()
    {
        var smallPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Frogs/SmallFrog.prefab").GetComponent<Frog>();
        var largePrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Frogs/LargeFrog.prefab").GetComponent<Frog>();
        Assert.That(smallPrefab, Is.Not.Null);
        Assert.That(largePrefab, Is.Not.Null);
        Assert.That(smallPrefab.Data, Is.Not.Null);
        Assert.That(largePrefab.Data, Is.SameAs(smallPrefab.Data));

        var small = Object.Instantiate(smallPrefab);
        var large = Object.Instantiate(largePrefab);
        var variety = Object.Instantiate(smallPrefab.Data);
        try
        {
            variety.sellValue = 11;
            small.Data = variety;
            large.Data = variety;

            Assert.That(small.Size, Is.EqualTo(FrogSize.Small));
            Assert.That(large.Size, Is.EqualTo(FrogSize.Large));
            Assert.That(small.SellValue, Is.EqualTo(8));
            Assert.That(large.SellValue, Is.EqualTo(11));
        }
        finally
        {
            Object.DestroyImmediate(small.gameObject);
            Object.DestroyImmediate(large.gameObject);
            Object.DestroyImmediate(variety);
        }
    }

    [Test]
    public void ChangingAnInstancePalettePreservesOtherFrogsAndRendererOverrides()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Frogs/SmallFrog.prefab").GetComponent<Frog>();
        var orange = AssetDatabase.LoadAssetAtPath<FrogData>("Assets/Data/Orange Frog.asset");
        var first = Object.Instantiate(prefab);
        var second = Object.Instantiate(prefab);
        try
        {
            var firstRenderer = first.transform.Find("Visual").GetComponent<SpriteRenderer>();
            var secondRenderer = second.transform.Find("Visual").GetComponent<SpriteRenderer>();
            var material = firstRenderer.sharedMaterial;
            AssertPalette(firstRenderer, prefab.Data.palette);

            var properties = new MaterialPropertyBlock();
            firstRenderer.GetPropertyBlock(properties);
            properties.SetFloat("_ReceivePaletteShadows", 0.25f);
            firstRenderer.SetPropertyBlock(properties);

            first.Data = orange;

            AssertPalette(firstRenderer, orange.palette);
            AssertPalette(secondRenderer, prefab.Data.palette);
            Assert.That(firstRenderer.sharedMaterial, Is.SameAs(material));
            Assert.That(secondRenderer.sharedMaterial, Is.SameAs(material));

            first.Data = null;
            firstRenderer.GetPropertyBlock(properties);
            Assert.That((Color32)properties.GetColor("_GreenReplacement"),
                Is.EqualTo((Color32)material.GetColor("_GreenReplacement")));
            Assert.That(properties.GetFloat("_ReceivePaletteShadows"), Is.EqualTo(0.25f));
            Assert.That(first.SellValue, Is.Zero);
        }
        finally
        {
            Object.DestroyImmediate(first.gameObject);
            Object.DestroyImmediate(second.gameObject);
        }
    }

    private static void AssertPalette(SpriteRenderer renderer, FrogPalette expected)
    {
        var properties = new MaterialPropertyBlock();
        renderer.GetPropertyBlock(properties);
        Assert.That((Color32)properties.GetColor("_GreenReplacement"), Is.EqualTo(expected.body));
        Assert.That((Color32)properties.GetColor("_BlueReplacement"), Is.EqualTo(expected.bodyDetail));
        Assert.That((Color32)properties.GetColor("_YellowReplacement"), Is.EqualTo(expected.belly));
        Assert.That((Color32)properties.GetColor("_WhiteReplacement"), Is.EqualTo(expected.eyes));
        Assert.That((Color32)properties.GetColor("_RedReplacement"), Is.EqualTo(expected.pupils));
        Assert.That((Color32)properties.GetColor("_BlackReplacement"), Is.EqualTo(expected.outline));
    }
}
