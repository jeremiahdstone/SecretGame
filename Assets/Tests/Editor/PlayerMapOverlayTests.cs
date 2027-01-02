using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.DualShock;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.Tilemaps;
using UnityEngine.UI;

public class LevelMapRasterTests
{
    [Test]
    public void RasterCombinesTerrainObstacleLayersAndPropFootprints()
    {
        var grid = new GameObject("Map Raster Test", typeof(Grid));
        var land = ScriptableObject.CreateInstance<Tile>();
        var path = ScriptableObject.CreateInstance<Tile>();
        Texture2D texture = null;
        try
        {
            grid.transform.position = new Vector3(10f, -20f, 0f);
            var ground = MakeTilemap(grid, "Ground", 0f);
            var water = MakeTilemap(grid, "Water", 2f);
            var bridges = MakeTilemap(grid, "Bridges", -1f);
            var fences = MakeTilemap(grid, "Fence", 3f);
            var obstacles = MakeTilemap(grid, "TallObstacles", 4f);
            for (int x = -2; x <= 5; x++) ground.SetTile(new Vector3Int(x, -1, 0), land);
            ground.SetTile(new Vector3Int(-1, -1, 0), path);
            water.SetTile(new Vector3Int(0, -1, 0), land);
            water.SetTile(new Vector3Int(1, -1, 0), land);
            bridges.SetTile(new Vector3Int(1, -1, 0), land);
            fences.SetTile(new Vector3Int(2, -1, 0), land);
            obstacles.SetTile(new Vector3Int(2, -1, 0), land);
            obstacles.SetTile(new Vector3Int(3, -1, 0), land);
            var prop = new GameObject("Log", typeof(SpriteRenderer), typeof(BoxCollider2D));
            prop.layer = LayerMask.NameToLayer("LowObstacle");
            prop.transform.SetParent(grid.transform, false);
            prop.transform.localPosition = new Vector3(5f, -.5f);
            prop.GetComponent<BoxCollider2D>().size = new Vector2(1.5f, .5f);
            Physics2D.SyncTransforms();
            ground.CompressBounds();
            var raster = typeof(PlayerMapOverlay).Assembly.GetType("LevelMapRaster");
            var args = new object[] { ground, water, bridges, new TileBase[] { path },
                Color.green, Color.cyan, Color.yellow, fences, obstacles, Color.red, Color.blue, null };
            texture = (Texture2D)raster.GetMethod("Build", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, args);
            Assert.That(texture.width, Is.EqualTo(32));
            Assert.That(texture.height, Is.EqualTo(4));
            var pixels = texture.GetPixels32();
            CollectionAssert.AreEqual(new Color32[]
            {
                Color.green, Color.yellow, Color.cyan, Color.red, Color.red, Color.blue, Color.blue, Color.blue
            }, Enumerable.Range(0, 8).Select(x => pixels[texture.width + x * 4 + 1]).ToArray());
            var outline = new Color32(14, 7, 27, 255);
            Assert.That(pixels[texture.width + 3], Is.EqualTo((Color32)Color.green));
            Assert.That(pixels[texture.width + 4], Is.EqualTo(outline), "Path has a single pixel against ground.");
            Assert.That(pixels[texture.width + 15], Is.EqualTo((Color32)Color.red));
            Assert.That(pixels[texture.width + 16], Is.EqualTo(outline), "Fence and bridge meet even with identical fills.");
            Assert.That(pixels[texture.width + 23], Is.EqualTo((Color32)Color.blue));
            Assert.That(pixels[texture.width + 24], Is.EqualTo((Color32)Color.blue), "Adjacent obstacle cells have no seam.");
            var bounds = (Bounds)args[11];
            Assert.That(bounds.min.x, Is.EqualTo(8f));
            Assert.That(bounds.max.x, Is.EqualTo(16f));
            Assert.That(bounds.min.y, Is.EqualTo(-21f));
            Assert.That(bounds.max.y, Is.EqualTo(-20f));
            Assert.That(texture.filterMode, Is.EqualTo(FilterMode.Point));
        }
        finally
        {
            if (texture != null) Object.DestroyImmediate(texture);
            Object.DestroyImmediate(grid);
            Object.DestroyImmediate(land);
            Object.DestroyImmediate(path);
        }
    }

    private static Tilemap MakeTilemap(GameObject grid, string name, float depth)
    {
        var instance = new GameObject(name, typeof(Tilemap));
        instance.transform.SetParent(grid.transform, false);
        instance.transform.localPosition = new Vector3(0f, 0f, depth);
        return instance.GetComponent<Tilemap>();
    }
}

public class PlayerMapClampTests
{
    [TestCase(100f, -100f, 20f, 10f, 5f, -2.5f)]
    [TestCase(-100f, 100f, 20f, 10f, -5f, 2.5f)]
    [TestCase(100f, 100f, 100f, 100f, 0f, 0f)]
    public void PanStopsAtMapEdgesOrCentersWhenWholeMapFits(float x, float y, float width, float height, float expectedX, float expectedY)
    {
        var method = typeof(PlayerMapOverlay).GetMethod("ClampCenter", BindingFlags.Static | BindingFlags.NonPublic);
        var actual = (Vector2)method.Invoke(null, new object[] { new Vector2(x, y),
            new Bounds(Vector3.zero, new Vector3(20f, 10f, 1f)), new Vector2(width, height), 2f });
        Assert.That(actual.x, Is.EqualTo(expectedX).Within(0.001f));
        Assert.That(actual.y, Is.EqualTo(expectedY).Within(0.001f));
    }
}

public class PlayerMapOverlayTests
{
    private Gamepad firstPad, secondPad;
    private PlayerInput first, second;
    private PlayerMapOverlay map;
    private InputSettings.BackgroundBehavior previousBackground;
    private InputSettings.EditorInputBehaviorInPlayMode previousRouting;
    private bool previousRunInBackground;
    private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic;

    [UnitySetUp]
    public IEnumerator SetUp()
    {
        yield return new EnterPlayMode();
        previousBackground = InputSystem.settings.backgroundBehavior;
        previousRouting = InputSystem.settings.editorInputBehaviorInPlayMode;
        previousRunInBackground = Application.runInBackground;
        Application.runInBackground = true;
        InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
        InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
        firstPad = InputSystem.AddDevice<Gamepad>();
        secondPad = InputSystem.AddDevice<Gamepad>();
        yield return SceneManager.LoadSceneAsync("SampleScene");
        yield return null;
        GameSession.instance.BeginRun(300f);
        first = PlayerInputManager.instance.JoinPlayer(pairWithDevice: firstPad);
        second = PlayerInputManager.instance.JoinPlayer(pairWithDevice: secondPad);
        map = Object.FindFirstObjectByType<PlayerMapOverlay>();
        Assert.That(map, Is.Not.Null);
        // These checks isolate map input from enemies and world collisions.
        foreach (var enemy in Object.FindObjectsByType<StealthEnemyAI>(FindObjectsSortMode.None)) enemy.enabled = false;
        yield return null;
    }

    [UnityTearDown]
    public IEnumerator TearDown()
    {
        if (map != null) map.enabled = false;
        if (firstPad != null && firstPad.added) InputSystem.RemoveDevice(firstPad);
        if (secondPad != null && secondPad.added) InputSystem.RemoveDevice(secondPad);
        InputSystem.settings.backgroundBehavior = previousBackground;
        InputSystem.settings.editorInputBehaviorInPlayMode = previousRouting;
        Application.runInBackground = previousRunInBackground;
        yield return new ExitPlayMode();
    }

    [UnityTest]
    public IEnumerator MapsHaveSeparateViewportsPanAndZoomWithoutPausingOtherPlayerOrTimer()
    {
        float timeScale = Time.timeScale;
        var run = GameSession.instance.CurrentRun;
        float remaining = run.remainingTime;
        yield return Press(first, "Player/Map", firstPad);
        Assert.That(PlayerMapOverlay.IsOpen(first), Is.True);
        Assert.That(PlayerMapOverlay.IsOpen(second), Is.False);
        var firstView = View(0);
        var firstRoot = Field<RectTransform>(firstView, "Root");
        var rig = map.GetComponent<LevelCameraRig>();
        var secondCamera = Field<Camera>(rig, "secondaryCamera");
        var firstCamera = Field<Camera>(rig, "primaryCamera");
        Assert.That(firstRoot.anchorMin, Is.EqualTo(firstCamera.rect.min));
        Assert.That(firstRoot.anchorMax, Is.EqualTo(firstCamera.rect.max));
        Assert.That(firstCamera.rect.Overlaps(secondCamera.rect), Is.False);
        var pan = first.actions.FindAction("Player/Move").controls.OfType<StickControl>().First(c => c.device == firstPad);
        var otherMove = second.actions.FindAction("Player/Move").controls.OfType<StickControl>().First(c => c.device == secondPad);
        var zoom = BoundButton(first, "Player/ZoomIn", firstPad);
        Vector2 center = Field<Vector2>(firstView, "Center");
        float mapZoom = Field<float>(firstView, "Zoom");
        float cameraZoom = firstCamera.orthographicSize;
        Write(pan, Vector2.right);
        yield return null;
        yield return null;
        Assert.That(first.GetComponent<Movement>().MoveInput.x, Is.GreaterThan(0f));
        WriteTogether(pan, Vector2.right, zoom, 1f);
        Write(otherMove, Vector2.up);
        for (int i = 0; i < 8; i++) yield return null;
        Assert.That(first.GetComponent<Movement>().MoveInput, Is.EqualTo(Vector2.zero));
        Assert.That(second.GetComponent<Movement>().MoveInput.y, Is.GreaterThan(0f));
        Assert.That(Field<Vector2>(firstView, "Center"), Is.Not.EqualTo(center));
        Assert.That(Field<float>(firstView, "Zoom"), Is.GreaterThan(mapZoom));
        Assert.That(firstCamera.orthographicSize, Is.EqualTo(cameraZoom).Within(0.001f));
        Assert.That(run.remainingTime, Is.LessThan(remaining));
        Assert.That(Time.timeScale, Is.EqualTo(timeScale));
        WriteTogether(pan, Vector2.zero, zoom, 0f);
        Write(otherMove, Vector2.zero);
        yield return Press(second, "Player/Map", secondPad);
        Assert.That(PlayerMapOverlay.IsOpen(first) && PlayerMapOverlay.IsOpen(second), Is.True);
        var secondRoot = Field<RectTransform>(View(1), "Root");
        Assert.That(secondRoot.anchorMin, Is.EqualTo(secondCamera.rect.min));
        Assert.That(secondRoot.anchorMax, Is.EqualTo(secondCamera.rect.max));
        yield return Press(first, "Player/Map", firstPad);
        Assert.That(PlayerMapOverlay.IsOpen(first), Is.False);
        Assert.That(PlayerMapOverlay.IsOpen(second), Is.True);
    }

    [UnityTest]
    public IEnumerator MapIconsAndOffscreenWaypointsShareTheirPlayersPalette()
    {
        var position = (Vector2)first.transform.position + Vector2.right * 100f;
        second.GetComponent<Rigidbody2D>().position = position;
        second.transform.position = position;
        Physics2D.SyncTransforms();
        yield return null;
        yield return null;

        var hud = Field<Canvas>(map.GetComponent<LevelCameraRig>(), "sharedHud");
        var waypoints = hud.transform.Find("Player 1 Waypoints");
        Assert.That(waypoints, Is.Not.Null);
        var secondCharacter = second.GetComponent<PlayerCharacter>();
        var waypoint = waypoints.GetComponentsInChildren<Image>().Single(image => image.sprite == secondCharacter.MapIcon);
        Assert.That(waypoint.material.shader.name, Is.EqualTo("SecretGame/UI/Sprite Color Replacer"));

        yield return Press(first, "Player/Map", firstPad);
        Assert.That(PlayerMapOverlay.IsOpen(first), Is.True);
        var markers = Field<RectTransform>(View(0), "Clip").GetComponentsInChildren<Image>();
        foreach (var player in new[] { first, second })
        {
            var character = player.GetComponent<PlayerCharacter>();
            var icon = markers.Single(image => image.sprite == character.MapIcon);
            Assert.That(icon.material.shader, Is.SameAs(waypoint.material.shader));
            Assert.That(icon.material.GetColor("_GreenReplacement"),
                Is.EqualTo(player.GetComponent<SpriteRenderer>().sharedMaterial.GetColor("_GreenReplacement")));
        }
        Assert.That(markers.Single(image => image.sprite == secondCharacter.MapIcon).material, Is.SameAs(waypoint.material));
    }

    [UnityTest]
    public IEnumerator ClosingRestoresActionsAndCancelDoesNotTriggerBoundGameplayAction()
    {
        var frogObject = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Frogs/SmallFrog.prefab"),
            first.transform.position, Quaternion.identity);
        var frog = frogObject.GetComponent<FrogWander>();
        var carry = first.GetComponent<PlayerCarry>();
        Assert.That(carry.TryPickUpNearest(), Is.True);
        Assert.That(carry.Items, Does.Contain(frog.Carry));
        var enabledBefore = first.actions.Where(action => action.enabled).ToArray();
        yield return Press(first, "Player/Map", firstPad);
        var zoom = BoundButton(first, "Player/ZoomIn", firstPad);
        Write(zoom, 1f);
        yield return null;
        yield return null;
        Write(zoom, 0f);
        Assert.That(PlayerMapOverlay.BlocksGameplay(first), Is.True);
        var cancel = BoundButton(first, "UI/Cancel", firstPad);
        Write(cancel, 1f);
        yield return null;
        Assert.That(PlayerMapOverlay.IsOpen(first), Is.False);
        Assert.That(carry.Items, Does.Contain(frog.Carry), "Closing with Cancel must not drop a held frog.");
        Assert.That(first.GetComponent<Movement>().IsAttacking, Is.False);
        Write(cancel, 0f);
        yield return null;
        yield return null;
        CollectionAssert.AreEquivalent(enabledBefore, first.actions.Where(action => action.enabled).ToArray());
        yield return Press(first, "Player/Map", firstPad);
        yield return Press(first, "Player/Drop", firstPad);
        Assert.That(PlayerMapOverlay.IsOpen(first), Is.True);
        Assert.That(carry.Items.Contains(frog.Carry), Is.False);
        InputSystem.RemoveDevice(firstPad);
        yield return null;
        yield return null;
        Assert.That(PlayerMapOverlay.IsOpen(first), Is.False);
        Assert.That(second.inputIsActive, Is.True);
    }

    [UnityTest]
    public IEnumerator KeyboardMapBindingAffectsOnlyItsPairedPlayerAndDisablingRestoresActions()
    {
        var keyboard = InputSystem.AddDevice<Keyboard>();
        var mouse = InputSystem.AddDevice<Mouse>();
        try
        {
            first.SwitchCurrentControlScheme("Keyboard&Mouse", keyboard, mouse);
            yield return null;
            var enabledBefore = first.actions.Where(action => action.enabled).ToArray();
            yield return Press(first, "Player/Map", keyboard);
            Assert.That(PlayerMapOverlay.IsOpen(first), Is.True);
            Assert.That(PlayerMapOverlay.IsOpen(second), Is.False);
            map.enabled = false;
            Assert.That(PlayerMapOverlay.IsOpen(first), Is.False);
            CollectionAssert.AreEquivalent(enabledBefore, first.actions.Where(action => action.enabled).ToArray());
        }
        finally
        {
            InputSystem.RemoveDevice(keyboard);
            InputSystem.RemoveDevice(mouse);
        }
    }

    [UnityTest]
    public IEnumerator TouchpadClicksToggleOnlyItsPlayerMapAndReleaseKeepsItOpen()
    {
        var controller = InputSystem.AddDevice<DualShock4GamepadHID>();
        try
        {
            first.SwitchCurrentControlScheme("Gamepad", controller);
            yield return null;
            var action = first.actions.FindAction("Player/Map");
            int binding = action.bindings.ToList().FindIndex(entry => entry.effectivePath.EndsWith("/touchpadButton"));
            Assert.That(binding, Is.GreaterThanOrEqualTo(0));
            var button = action.controls.OfType<ButtonControl>().First(control => control.device == controller &&
                InputControlPath.Matches(action.bindings[binding].effectivePath, control));
            Write(button, 1f);
            yield return null;
            yield return null;
            Assert.That(PlayerMapOverlay.IsOpen(first), Is.True);
            Assert.That(PlayerMapOverlay.IsOpen(second), Is.False);
            Write(button, 0f);
            yield return null;
            yield return null;
            Assert.That(PlayerMapOverlay.IsOpen(first), Is.True, "Releasing the touchpad must not close a toggled map.");
            Write(button, 1f);
            yield return null;
            yield return null;
            Assert.That(PlayerMapOverlay.IsOpen(first), Is.False);
            Assert.That(PlayerMapOverlay.IsOpen(second), Is.False);
            Write(button, 0f);
        }
        finally { InputSystem.RemoveDevice(controller); }
    }

    private object View(int index) => ((System.Array)typeof(PlayerMapOverlay).GetField("views", Fields).GetValue(map)).GetValue(index);
    private static T Field<T>(object instance, string name) => (T)instance.GetType().GetField(name, Fields).GetValue(instance);
    private static ButtonControl BoundButton(PlayerInput player, string action, InputDevice device) =>
        player.actions.FindAction(action).controls.OfType<ButtonControl>().First(control => control.device == device);

    private static IEnumerator Press(PlayerInput player, string action, InputDevice device)
    {
        var button = BoundButton(player, action, device);
        Write(button, 1f);
        yield return null;
        yield return null;
        Write(button, 0f);
        yield return null;
        yield return null;
    }

    private static void Write<T>(InputControl<T> control, T value) where T : struct
    {
        using (StateEvent.From(control.device, out var inputEvent))
        {
            control.WriteValueIntoEvent(value, inputEvent);
            InputSystem.QueueEvent(inputEvent);
        }
    }

    private static void WriteTogether(InputControl<Vector2> pan, Vector2 direction, ButtonControl zoom, float value)
    {
        using (StateEvent.From(pan.device, out var inputEvent))
        {
            pan.WriteValueIntoEvent(direction, inputEvent);
            zoom.WriteValueIntoEvent(value, inputEvent);
            InputSystem.QueueEvent(inputEvent);
        }
    }
}
