using NUnit.Framework;
using System.Linq;
using UnityEditor;
using UnityEngine;

public class FrogTests
{
    [Test]
    public void MarigoldFrogsAreLegendary()
    {
        var data = AssetDatabase.LoadAssetAtPath<FrogData>("Assets/Data/Marigold Frog.asset");
        Assert.That(data, Is.Not.Null);
        Assert.That(data.rarity, Is.EqualTo(FrogRarity.Legendary));
    }

    [TestCase(FrogRarity.Common, 3, 4)]
    [TestCase(FrogRarity.Uncommon, 4, 5)]
    [TestCase(FrogRarity.Rare, 5, 7)]
    [TestCase(FrogRarity.Legendary, 7, 8)]
    public void HabitatPopulationHasItsRarityCountAndGuaranteedFrog(FrogRarity tier, int minimum, int maximum)
    {
        var pool = AssetDatabase.FindAssets("t:FrogData", new[] { "Assets/Data" })
            .Select(guid => AssetDatabase.LoadAssetAtPath<FrogData>(AssetDatabase.GUIDToAssetPath(guid))).ToArray();
        for (int seed = 0; seed < 100; seed++)
        {
            var population = FrogWanderArea.PlanPopulation(tier, pool, 0.25f, seed);
            Assert.That(population[0].Data.rarity, Is.EqualTo(tier));
            Assert.That(population.Count, Is.InRange(minimum, maximum));
            var repeated = FrogWanderArea.PlanPopulation(tier, pool, 0.25f, seed);
            CollectionAssert.AreEqual(population.Select(f => (f.Data, f.Size)), repeated.Select(f => (f.Data, f.Size)));
        }
    }

    [Test]
    public void HabitatGuaranteeRequiresMatchingSpeciesAndCountDoesNotDependOnSellValue()
    {
        var data = ScriptableObject.CreateInstance<FrogData>();
        try
        {
            data.rarity = FrogRarity.Legendary;
            data.sellValue = 20;
            Assert.Throws<System.InvalidOperationException>(() =>
                FrogWanderArea.PlanPopulation(FrogRarity.Rare, new[] { data }, 0.25f, 1));
            var expensive = FrogWanderArea.PlanPopulation(FrogRarity.Legendary, new[] { data }, 0.25f, 1);
            data.sellValue = 0;
            var free = FrogWanderArea.PlanPopulation(FrogRarity.Legendary, new[] { data }, 0.25f, 1);
            Assert.That(free.Count, Is.InRange(7, 8));
            Assert.That(free.Count, Is.EqualTo(expensive.Count));
            Assert.That(free.All(f => f.Data.rarity == FrogRarity.Legendary), Is.True);
        }
        finally { Object.DestroyImmediate(data); }
    }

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
