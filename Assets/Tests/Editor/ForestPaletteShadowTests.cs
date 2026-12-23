using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.Tilemaps;

public class ForestPaletteShadowTests
{
    [TestCase(false)]
    [TestCase(true)]
    public void SlicedShadowMaskUsesRendererSizeAndKeepsBordersUnstretched(bool vertical)
    {
        var texture = new Texture2D(4, 4, TextureFormat.RGBA32, false);
        var pixels = new Color32[16];
        for (int y = 0; y < 4; y++)
            for (int x = 0; x < 4; x++)
                pixels[y * 4 + x] = new Color32(255, 255, 255, (byte)((vertical ? y : x) * 85));
        texture.SetPixels32(pixels);
        texture.Apply();
        var sprite = Sprite.Create(texture, new Rect(0, 0, 4, 4), Vector2.zero, 1f,
            0, SpriteMeshType.FullRect, Vector4.one);
        var instance = new GameObject("Sliced Shadow", typeof(SpriteRenderer));
        try
        {
            var renderer = instance.GetComponent<SpriteRenderer>();
            renderer.sprite = sprite;
            renderer.drawMode = SpriteDrawMode.Sliced;
            renderer.size = vertical ? new Vector2(4, 8) : new Vector2(8, 4);
            var maker = instance.AddComponent<ShadowMaker>();
            var capture = typeof(ShadowMaker).GetMethod("CaptureChanges", BindingFlags.NonPublic | BindingFlags.Instance);
            capture.Invoke(maker, null);
            Assert.That(capture.Invoke(maker, null), Is.False);
            renderer.size *= 2f;
            Assert.That(capture.Invoke(maker, null), Is.True, "Changing Size must rebuild the mask.");
            renderer.size *= 0.5f;
            object stamp = typeof(ShadowMaker).GetProperty("Stamp", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(maker);
            var type = stamp.GetType();
            var size = (Vector2)type.GetField("RendererSize", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(stamp);
            int width = (int)size.x;
            int height = (int)size.y;
            var destination = new byte[width * height];
            typeof(ForestPaletteShadow).GetMethod("StampSprite", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null,
                new object[] { sprite, Matrix4x4.identity, 1f, destination, width, height, Vector2.zero, size,
                    new Dictionary<Texture2D, Color32[]>(), SpriteDrawMode.Sliced, size });
            byte[] expected = { 0, 85, 85, 85, 170, 170, 170, 255 };
            for (int i = 0; i < expected.Length; i++)
                Assert.That(destination[vertical ? i * width + 2 : 2 * width + i], Is.EqualTo(expected[i]),
                    "Only the center should stretch; each outer border stays one pixel wide.");
        }
        finally
        {
            Object.DestroyImmediate(instance);
            Object.DestroyImmediate(sprite);
            Object.DestroyImmediate(texture);
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public void ShadowMakerHidesItsSourceAndRestoresPreviousRenderingState(bool initiallyHidden)
    {
        var instance = new GameObject("Shadow Maker Test", typeof(SpriteRenderer));
        var renderer = instance.GetComponent<SpriteRenderer>();
        renderer.forceRenderingOff = initiallyHidden;
        try
        {
            var maker = instance.AddComponent<ShadowMaker>();
            Assert.That(renderer.forceRenderingOff, Is.True);
            maker.enabled = false;
            Assert.That(renderer.forceRenderingOff, Is.EqualTo(initiallyHidden));
        }
        finally { Object.DestroyImmediate(instance); }
    }

    [Test]
    public void ShadowMakerUsesSourcePivotTransformFlipsAndAlpha()
    {
        var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        texture.SetPixels(Enumerable.Repeat(Color.white, 4).ToArray());
        texture.Apply();
        var sprite = Sprite.Create(texture, new Rect(0, 0, 2, 2), Vector2.zero, 1f, 0, SpriteMeshType.FullRect);
        var instance = new GameObject("Placed Shadow", typeof(SpriteRenderer));
        try
        {
            instance.transform.position = new Vector3(4f, 2f);
            instance.transform.localScale = new Vector3(2f, 1f, 1f);
            var renderer = instance.GetComponent<SpriteRenderer>();
            renderer.sprite = sprite;
            renderer.flipX = true;
            renderer.color = new Color(1f, 1f, 1f, 0.5f);
            var maker = instance.AddComponent<ShadowMaker>();
            var property = typeof(ShadowMaker).GetProperty("Stamp", BindingFlags.Instance | BindingFlags.NonPublic);
            object stamp = property.GetValue(maker);
            var type = stamp.GetType();
            var matrix = (Matrix4x4)type.GetField("Matrix", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(stamp);
            Assert.That(Vector3.Distance(matrix.MultiplyPoint3x4(Vector3.zero), new Vector3(4f, 2f)), Is.LessThan(0.001f));
            Assert.That(Vector3.Distance(matrix.MultiplyPoint3x4(new Vector3(2f, 2f)), new Vector3(0f, 4f)), Is.LessThan(0.001f));
            Assert.That(type.GetField("Strength", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(stamp), Is.EqualTo(0.5f));
        }
        finally
        {
            Object.DestroyImmediate(instance);
            Object.DestroyImmediate(sprite);
            Object.DestroyImmediate(texture);
        }
    }

    [TestCase(true)]
    [TestCase(false)]
    public void ShadowMakerUsesColoredPixelsAndTransparencyWithOrWithoutReadWrite(bool readable)
    {
        if (!readable && SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
            Assert.Ignore("Texture readback requires a graphics device.");

        var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        texture.SetPixels32(new[]
        {
            new Color32(0, 0, 0, 255), new Color32(10, 80, 165, 255),
            new Color32(41, 199, 40, 128), new Color32(255, 51, 33, 0)
        });
        texture.Apply(false, !readable);
        var sprite = Sprite.Create(texture, new Rect(0, 0, 2, 2), Vector2.zero, 1f, 0, SpriteMeshType.FullRect);
        var instance = new GameObject("Colored Shadow", typeof(SpriteRenderer));
        var settings = BindingFlags.Instance | BindingFlags.NonPublic;
        try
        {
            instance.GetComponent<SpriteRenderer>().sprite = sprite;
            var maker = instance.AddComponent<ShadowMaker>();
            var stamp = typeof(ShadowMaker).GetProperty("Stamp", settings).GetValue(maker);
            var stampType = stamp.GetType();
            Assert.That(stampType.GetProperty("IsUsable", settings).GetValue(stamp), Is.True);
            var destination = new byte[4];
            typeof(ForestPaletteShadow).GetMethod("StampSprite", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null,
                new object[] { sprite, Matrix4x4.identity, 1f, destination, 2, 2, Vector2.zero, Vector2.one * 2,
                    new Dictionary<Texture2D, Color32[]>(), SpriteDrawMode.Simple, Vector2.zero });
            Assert.That(destination, Is.EqualTo(new byte[] { 255, 255, 128, 0 }));
        }
        finally
        {
            Object.DestroyImmediate(instance);
            Object.DestroyImmediate(sprite);
            Object.DestroyImmediate(texture);
        }
    }

    [Test]
    public void FoliageFadeOverlapIgnoresTransparentPaddingAndSupportsFlippedTiles()
    {
        var texture = new Texture2D(4, 4, TextureFormat.RGBA32, false);
        var pixels = new Color32[16];
        pixels[10] = new Color32(255, 255, 255, 255);
        texture.SetPixels32(pixels);
        texture.Apply();
        var sprite = Sprite.Create(texture, new Rect(0, 0, 4, 4), Vector2.one * 0.5f,
            2f, 0, SpriteMeshType.FullRect);
        try
        {
            var overlap = typeof(TreeFoliageFade).GetMethod("VisibleSpriteOverlaps", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.That(overlap.Invoke(null, new object[] { sprite, Matrix4x4.identity,
                new Bounds(new Vector3(-0.5f, -0.5f), Vector3.one * 0.2f) }), Is.False);
            Assert.That(overlap.Invoke(null, new object[] { sprite, Matrix4x4.identity,
                new Bounds(new Vector3(0.25f, 0.25f), Vector3.one * 0.2f) }), Is.True);
            Assert.That(overlap.Invoke(null, new object[] { sprite, Matrix4x4.Scale(new Vector3(-1, 1, 1)),
                new Bounds(new Vector3(-0.25f, 0.25f), Vector3.one * 0.2f) }), Is.True);
        }
        finally
        {
            Object.DestroyImmediate(sprite);
            Object.DestroyImmediate(texture);
        }
    }

    [Test]
    public void ProjectTilesetsAreReadableForShadows()
    {
        foreach (string file in new[] { "HedgesTileset", "GroundTileset" })
        {
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>($"Assets/Art/Tilesets/{file}.png");
            Assert.That(texture.isReadable, Is.True, $"{file} must support palette shadow mask generation.");
        }
    }

    [Test]
    public void TilemapShadowsReusePaintedSpritesRespectOffsetAndRemoveErasedTiles()
    {
        var grid = new GameObject("Shadow Test Grid", typeof(Grid));
        var instance = new GameObject("Shadow Test Tilemap", typeof(Tilemap), typeof(TilemapRenderer));
        instance.transform.SetParent(grid.transform, false);
        grid.transform.position = new Vector3(10f, 20f);
        var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        texture.SetPixels(Enumerable.Repeat(Color.white, 4).ToArray());
        texture.Apply();
        var sprite = Sprite.Create(texture, new Rect(0, 0, 2, 2), Vector2.one * 0.5f, 1f);
        var tile = ScriptableObject.CreateInstance<Tile>();
        tile.sprite = sprite;
        try
        {
            var tilemap = instance.GetComponent<Tilemap>();
            tilemap.tileAnchor = new Vector3(0.5f, 0.5f);
            var cell = new Vector3Int(2, 3, 0);
            tilemap.SetTile(cell, tile);
            tilemap.SetTileFlags(cell, TileFlags.None);
            tilemap.SetColor(cell, new Color(1f, 1f, 1f, 0.5f));
            tilemap.SetTransformMatrix(cell, Matrix4x4.Scale(new Vector3(-1f, 1f, 1f)));
            instance.AddComponent<TilemapFoliageFade>();
            var caster = instance.AddComponent<TilemapPaletteShadow>();
            var settings = new SerializedObject(caster);
            settings.FindProperty("localOffset").vector2Value = new Vector2(1f, -0.5f);
            settings.FindProperty("flipVertical").boolValue = true;
            settings.ApplyModifiedPropertiesWithoutUndo();
            var collect = typeof(TilemapPaletteShadow).GetMethod("CollectStamps", BindingFlags.Instance | BindingFlags.NonPublic);
            var stamps = (System.Collections.IList)System.Activator.CreateInstance(collect.GetParameters()[0].ParameterType);
            collect.Invoke(caster, new object[] { stamps });
            Assert.That(stamps.Count, Is.EqualTo(1));
            object stamp = stamps[0];
            var stampType = stamp.GetType();
            Assert.That(stampType.GetField("Sprite", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(stamp), Is.SameAs(sprite));
            Assert.That(stampType.GetField("Strength", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(stamp),
                Is.EqualTo(0.5f), "Edit Mode shadows use the painted alpha before runtime fading initializes.");
            var matrix = (Matrix4x4)stampType.GetField("Matrix", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(stamp);
            Assert.That(Vector3.Distance(matrix.MultiplyPoint3x4(Vector3.zero), new Vector3(13.5f, 23f)), Is.LessThan(0.001f));
            Assert.That(matrix.MultiplyVector(Vector3.right).x, Is.EqualTo(-1f));
            Assert.That(matrix.MultiplyVector(Vector3.up).y, Is.EqualTo(-1f));
            tilemap.SetTile(cell, null);
            stamps.Clear();
            collect.Invoke(caster, new object[] { stamps });
            Assert.That(stamps.Count, Is.Zero);
        }
        finally
        {
            Object.DestroyImmediate(grid);
            Object.DestroyImmediate(tile);
            Object.DestroyImmediate(sprite);
            Object.DestroyImmediate(texture);
        }
    }

    [Test]
    public void SharedRendererExclusionsRemainUntilAllCastersReleaseThem()
    {
        var target = new GameObject("Excluded Sprite", typeof(SpriteRenderer));
        var tileTarget = new GameObject("Excluded Tilemap", typeof(Tilemap), typeof(TilemapRenderer));
        var first = new GameObject("First Exclusion");
        var second = new GameObject("Second Exclusion");
        first.SetActive(false);
        second.SetActive(false);
        var renderer = target.GetComponent<SpriteRenderer>();
        var tileRenderer = tileTarget.GetComponent<TilemapRenderer>();
        var properties = new MaterialPropertyBlock();
        properties.SetFloat("_ReceivePaletteShadows", 1f);
        properties.SetFloat("_TestPreservedValue", 0.5f);
        renderer.SetPropertyBlock(properties);
        tileRenderer.SetPropertyBlock(properties);
        try
        {
            foreach (var instance in new[] { first, second })
            {
                var settings = new SerializedObject(instance.AddComponent<ForestPaletteShadow>());
                var list = settings.FindProperty("excludedRenderers");
                list.arraySize = 2;
                list.GetArrayElementAtIndex(0).objectReferenceValue = renderer;
                list.GetArrayElementAtIndex(1).objectReferenceValue = tileRenderer;
                settings.ApplyModifiedPropertiesWithoutUndo();
                instance.SetActive(true);
            }
            first.SetActive(false);
            foreach (Renderer excluded in new Renderer[] { renderer, tileRenderer })
            {
                excluded.GetPropertyBlock(properties);
                Assert.That(properties.GetFloat("_ReceivePaletteShadows"), Is.Zero);
                Assert.That(properties.GetFloat("_TestPreservedValue"), Is.EqualTo(0.5f));
            }
            second.SetActive(false);
            foreach (Renderer excluded in new Renderer[] { renderer, tileRenderer })
            {
                excluded.GetPropertyBlock(properties);
                Assert.That(properties.GetFloat("_ReceivePaletteShadows"), Is.EqualTo(1f));
                Assert.That(properties.GetFloat("_TestPreservedValue"), Is.EqualTo(0.5f));
            }
        }
        finally
        {
            Object.DestroyImmediate(first);
            Object.DestroyImmediate(second);
            Object.DestroyImmediate(target);
            Object.DestroyImmediate(tileTarget);
        }
    }

    [Test]
    public void ShadowMaskUsesSliceAlphaMovesWithTreeAndUnionsOverlaps()
    {
        var texture = new Texture2D(4, 2, TextureFormat.RGBA32, false);
        var pixels = Enumerable.Repeat(new Color32(255, 255, 255, 255), 8).ToArray();
        pixels[2].a = pixels[6].a = pixels[7].a = 0;
        texture.SetPixels32(pixels);
        texture.Apply();
        var sprite = Sprite.Create(texture, new Rect(2, 0, 2, 2), Vector2.zero, 1f, 0, SpriteMeshType.FullRect);
        var instance = new GameObject("Shadow Mask Test");
        instance.SetActive(false);
        var shadow = instance.AddComponent<ForestPaletteShadow>();
        try
        {
            var settings = new SerializedObject(shadow);
            settings.FindProperty("shadowSprite").objectReferenceValue = sprite;
            settings.FindProperty("strength").floatValue = 0.5f;
            settings.ApplyModifiedPropertiesWithoutUndo();
            var stamp = typeof(ForestPaletteShadow).GetMethod("Stamp", BindingFlags.NonPublic | BindingFlags.Instance);
            var destination = new byte[16];
            var sources = new Dictionary<Texture2D, Color32[]>();
            object[] arguments = { destination, 4, 4, new Vector2(-2, -2), new Vector2(4, 4), sources };
            stamp.Invoke(shadow, arguments);
            Assert.That(destination[6], Is.EqualTo(128));
            Assert.That(destination.Count(alpha => alpha > 0), Is.EqualTo(1),
                "Transparent pixels and other sprites in the sheet must not cast shadows.");
            stamp.Invoke(shadow, arguments);
            Assert.That(destination[6], Is.EqualTo(128), "Overlaps must not darken twice.");
            System.Array.Clear(destination, 0, destination.Length);
            instance.transform.position = Vector3.right;
            stamp.Invoke(shadow, arguments);
            Assert.That(destination[7], Is.EqualTo(128));
            Assert.That(destination[6], Is.Zero);
        }
        finally
        {
            Object.DestroyImmediate(instance);
            Object.DestroyImmediate(sprite);
            Object.DestroyImmediate(texture);
        }
    }

    [TestCase("SpriteColorReplacer")]
    [TestCase("PondColorReplacer")]
    public void PaletteShaderCompilesLitNormalsAndForwardPasses(string shaderName)
    {
        var shader = AssetDatabase.LoadAssetAtPath<Shader>($"Assets/Shaders/{shaderName}.shader");
        Assert.That(shader, Is.Not.Null);
        var material = new Material(shader);
        try
        {
            for (int pass = 0; pass < material.passCount; pass++)
                ShaderUtil.CompilePass(material, pass, true);
            material.EnableKeyword("USE_SHAPE_LIGHT_TYPE_0");
            ShaderUtil.CompilePass(material, 0, true);
            material.EnableKeyword("DEBUG_DISPLAY");
            ShaderUtil.CompilePass(material, 0, true);
            ShaderUtil.CompilePass(material, material.FindPass("SpriteForward"), true);
            Assert.That(ShaderUtil.ShaderHasError(shader), Is.False,
                string.Join("\n", ShaderUtil.GetShaderMessages(shader).Select(message => message.message)));
        }
        finally { Object.DestroyImmediate(material); }
    }

    [TestCase("BigTree", "ForestProps-Spritesheet_18")]
    [TestCase("LittleTree", "ForestProps-Spritesheet_19")]
    public void TreePrefabsUseTheirShadowSpritesAndBindBothRenderers(string tree, string sprite)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Prefabs/{tree}.prefab");
        var settings = new SerializedObject(prefab.GetComponent<ForestPaletteShadow>());
        Assert.That(settings.FindProperty("shadowSprite").objectReferenceValue.name, Is.EqualTo(sprite));
        Assert.That(settings.FindProperty("excludedRenderers").arraySize, Is.GreaterThan(0));
        Assert.That(settings.FindProperty("excludedRenderers").GetArrayElementAtIndex(0).objectReferenceValue, Is.Not.Null);
        var normal = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Spring.mat");
        Assert.That(normal.GetFloat("_ReceivePaletteShadows"), Is.EqualTo(1f));
        var binding = new SerializedObject(prefab.GetComponent<ForestMaterialBinding>());
        var renderers = binding.FindProperty("renderers");
        Assert.That(renderers.arraySize, Is.EqualTo(2));
        Assert.That(renderers.GetArrayElementAtIndex(0).objectReferenceValue, Is.SameAs(prefab.GetComponent<SpriteRenderer>()));
        Assert.That(renderers.GetArrayElementAtIndex(1).objectReferenceValue,
            Is.SameAs(prefab.transform.Find("Foliage").GetComponent<SpriteRenderer>()));
        var dark = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/DarkSpring.mat");
        Assert.That(dark.GetFloat("_ReceivePaletteShadows"), Is.Zero,
            "Already-dark materials must not receive a second palette change.");
    }

    [UnityTest]
    public IEnumerator ChangingSessionMaterialsUpdatesActiveSceneryAndShadows()
    {
        yield return new EnterPlayMode();
        var session = GameSession.instance;
        GameObject testSession = null;
        if (session == null)
        {
            testSession = new GameObject("Forest Material Test Session");
            session = testSession.AddComponent<GameSession>();
        }

        var originalForest = session.ForestMaterial;
        var originalDarkForest = session.DarkForestMaterial;
        var forest = new Material(AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Spring.mat"));
        var darkForest = new Material(AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/DarkSpring.mat"));
        var tree = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/BigTree.prefab"));
        try
        {
            var shadowColor = new Color(0.3f, 0.2f, 0.6f);
            darkForest.SetColor("_GreenReplacement", shadowColor);
            session.SetForestMaterials(forest, darkForest);
            ForestPaletteShadow.RefreshShadows();

            Assert.That(session.CurrentRun.forestMaterial, Is.SameAs(forest));
            Assert.That(session.CurrentRun.darkForestMaterial, Is.SameAs(darkForest));
            Assert.That(tree.GetComponent<SpriteRenderer>().sharedMaterial, Is.SameAs(forest));
            var canopy = tree.transform.Find("Foliage").GetComponent<SpriteRenderer>();
            Assert.That(canopy.sharedMaterial, Is.SameAs(forest));
            var properties = new MaterialPropertyBlock();
            canopy.GetPropertyBlock(properties);
            Assert.That(properties.HasFloat("_ReceivePaletteShadows"), Is.True);
            Assert.That(properties.GetFloat("_ReceivePaletteShadows"), Is.Zero);
            Assert.That(Shader.GetGlobalFloat("_ForestShadowEnabled"), Is.EqualTo(1f));
            var expected = QualitySettings.activeColorSpace == ColorSpace.Linear ? shadowColor.linear : shadowColor;
            Assert.That(Shader.GetGlobalVector("_ForestShadowGreen"), Is.EqualTo((Vector4)expected));
        }
        finally
        {
            session.SetForestMaterials(originalForest, originalDarkForest);
            Object.Destroy(tree);
            Object.Destroy(forest);
            Object.Destroy(darkForest);
            if (testSession != null) Object.Destroy(testSession);
        }
        yield return new ExitPlayMode();
    }

    [UnityTest]
    public IEnumerator HubLevelEdgesFollowTheSelectedDarkMaterial()
    {
        yield return new EnterPlayMode();
        var load = UnityEngine.SceneManagement.SceneManager.LoadSceneAsync("Hub");
        while (!load.isDone) yield return null;
        var grid = GameObject.Find("Grid").transform;
        var edges = grid.Find("LevelEdges").GetComponent<TilemapRenderer>();
        var ground = grid.Find("Ground").GetComponent<TilemapRenderer>();
        var session = GameSession.instance;
        Assert.That(edges.sharedMaterial, Is.SameAs(session.DarkForestMaterial));
        foreach (string season in new[] { "Snow", "Spring", "Fall" })
        {
            var light = AssetDatabase.LoadAssetAtPath<Material>($"Assets/Art/{season}.mat");
            var dark = AssetDatabase.LoadAssetAtPath<Material>($"Assets/Art/Dark{season}.mat");
            session.SetForestMaterials(light, dark);
            Assert.That(edges.sharedMaterial, Is.SameAs(dark));
            Assert.That(ground.sharedMaterial, Is.SameAs(light));
        }
        yield return new ExitPlayMode();
    }

    [UnityTest]
    public IEnumerator SeasonalTilemapsUseRunColorsAndPreservePondSettings()
    {
        yield return new EnterPlayMode();
        yield return UnityEngine.SceneManagement.SceneManager.LoadSceneAsync("SampleScene");
        var grid = GameObject.Find("Grid");
        var tall = grid.transform.Find("TallObstacles").GetComponent<TilemapRenderer>();
        var water = grid.transform.Find("Water").GetComponent<TilemapRenderer>();
        var pond = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Pond.mat");
        var obstacles = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/TallObstacles.mat");
        var session = GameSession.instance;
        var previousForest = session.ForestMaterial;
        var previousDark = session.DarkForestMaterial;
        try
        {
            foreach (string season in new[] { "Fall", "Snow" })
            {
                var forest = AssetDatabase.LoadAssetAtPath<Material>($"Assets/Art/{season}.mat");
                var dark = AssetDatabase.LoadAssetAtPath<Material>($"Assets/Art/Dark{season}.mat");
                session.SetForestMaterials(forest, dark);
                foreach (string key in new[] { "Red", "Green", "Blue", "Yellow", "White", "Black", "Purple" })
                {
                    string property = "_" + key + "Replacement";
                    Color32 expected = forest.GetColor(property);
                    Assert.That((Color32)tall.sharedMaterial.GetColor(property), Is.EqualTo(expected));
                    Assert.That((Color32)water.sharedMaterial.GetColor(property), Is.EqualTo(expected));
                }
                Assert.That(tall.sharedMaterial.GetFloat("_ReceivePaletteShadows"), Is.Zero);
                Assert.That(water.sharedMaterial.shader, Is.SameAs(pond.shader));
                Assert.That(water.sharedMaterial.GetColor("_WaterBaseColor"), Is.EqualTo(pond.GetColor("_WaterBaseColor")));
                Assert.That(water.sharedMaterial.GetFloat("_WaterSpeed"), Is.EqualTo(pond.GetFloat("_WaterSpeed")));
            }
            grid.GetComponent<ForestMaterialBinding>().enabled = false;
            Assert.That(tall.sharedMaterial, Is.SameAs(obstacles));
            Assert.That(water.sharedMaterial, Is.SameAs(pond));
        }
        finally
        {
            session.SetForestMaterials(previousForest, previousDark);
        }
        yield return new ExitPlayMode();
    }
}
