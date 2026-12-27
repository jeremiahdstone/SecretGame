using System.Collections;
using System.Linq;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.Tilemaps;

public class HubTransitionTests
{
    private InputSettings.BackgroundBehavior previousBackground;
    private InputSettings.EditorInputBehaviorInPlayMode previousRouting;
    private bool previousRunInBackground;

    [UnitySetUp]
    public IEnumerator EnterGame()
    {
        yield return new EnterPlayMode();
        previousBackground = InputSystem.settings.backgroundBehavior;
        previousRouting = InputSystem.settings.editorInputBehaviorInPlayMode;
        previousRunInBackground = Application.runInBackground;
        Application.runInBackground = true;
        InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
        InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
    }

    [UnityTearDown]
    public IEnumerator ExitGame()
    {
        InputSystem.settings.backgroundBehavior = previousBackground;
        InputSystem.settings.editorInputBehaviorInPlayMode = previousRouting;
        Application.runInBackground = previousRunInBackground;
        yield return new ExitPlayMode();
    }

    [UnityTest]
    public IEnumerator PlaySignLoadsLevelWithFreshRunAndKeepsJoinedDevices()
    {
        var keyboard = InputSystem.AddDevice<Keyboard>();
        var mouse = InputSystem.AddDevice<Mouse>();
        var secondPad = InputSystem.AddDevice<Gamepad>();
        try
        {
            var loadHub = SceneManager.LoadSceneAsync("Hub");
            while (!loadHub.isDone)
                yield return null;
            Assert.That(GameSession.instance, Is.Not.Null);
            Assert.That(GameSession.instance.CurrentRun, Is.Null);
            var hubSession = GameSession.instance;

            var manager = PlayerInputManager.instance;
            Assert.That(manager, Is.Not.Null);
            var hubPrimary = Camera.main;
            var hubSecondary = GameObject.Find("Second Player Camera").GetComponent<Camera>();
            var first = manager.JoinPlayer(controlScheme: "Keyboard&Mouse",
                pairWithDevices: new InputDevice[] { keyboard, mouse });
            Assert.That(hubPrimary.rect, Is.EqualTo(new Rect(0f, 0f, 1f, 1f)));
            Assert.That(hubSecondary.enabled, Is.False);
            var second = manager.JoinPlayer(pairWithDevice: secondPad);
            Assert.That(hubPrimary.rect, Is.EqualTo(new Rect(0f, 0f, 0.5f, 1f)));
            Assert.That(hubSecondary.rect, Is.EqualTo(new Rect(0.5f, 0f, 0.5f, 1f)));
            Assert.That(hubSecondary.enabled, Is.True);
            Assert.That(GameObject.Find("Canvas").transform.Find("Split Screen Divider").gameObject.activeSelf, Is.True);
            Assert.That(first, Is.Not.Null);
            Assert.That(second, Is.Not.Null);
            var ninaOutfit = first.GetComponent<Animator>().runtimeAnimatorController;
            var jeremiahOutfit = second.GetComponent<Animator>().runtimeAnimatorController;
            Assert.That(AssetDatabase.GetAssetPath(ninaOutfit), Does.Contain("Assets/Player/Nina/"));
            Assert.That(AssetDatabase.GetAssetPath(jeremiahOutfit), Does.Contain("Assets/Player/Jeremiah/"));
            var ninaSprite = first.GetComponent<SpriteRenderer>().sprite;
            var jeremiahSprite = second.GetComponent<SpriteRenderer>().sprite;
            Assert.That(ninaSprite.pivot, Is.EqualTo(new Vector2(8f, 2f)));
            Assert.That(jeremiahSprite.pivot, Is.EqualTo(new Vector2(8f, 2f)));
            float ninaAnchorY = first.transform.Find("anchorPoint").localPosition.y;
            float jeremiahAnchorY = second.transform.Find("anchorPoint").localPosition.y;
            Assert.That(jeremiahAnchorY - ninaAnchorY, Is.EqualTo(1f / jeremiahSprite.pixelsPerUnit));
            int firstIndex = first.playerIndex;
            int secondIndex = second.playerIndex;
            var handler = FadeHandler.Instance;
            var overlay = handler.GetComponent<CanvasGroup>();
            var sign = Object.FindFirstObjectByType<HubPlaySign>();
            Assert.That(sign, Is.Not.Null);
            Assert.That(overlay, Is.Not.Null);
            var collider = sign.GetComponent<Collider2D>();
            Assert.That(collider, Is.Not.Null);
            var signBounds = collider.bounds;
            Vector2 nearSign = new Vector2(signBounds.center.x, signBounds.min.y - 0.5f);
            var body = first.GetComponent<Rigidbody2D>();
            body.position = nearSign;
            first.transform.position = nearSign;
            yield return null;

            var interact = first.actions.FindAction("Player/Interact").controls.OfType<ButtonControl>()
                .First(control => control.device == keyboard);
            SendButton(keyboard, interact, 1f);
            yield return null;
            yield return null;
            SendButton(keyboard, interact, 0f);
            var menu = Object.FindFirstObjectByType<GameMenu>();
            Assert.That(menu, Is.Not.Null);
            float menuDeadline = Time.realtimeSinceStartup + 3f;
            while (EventSystem.current.currentSelectedGameObject == null && Time.realtimeSinceStartup < menuDeadline)
                yield return null;
            Assert.That(GameMenu.IsOpen, Is.True, "Interacting with the sign opens the settings first.");
            Assert.That(GameSession.instance.CurrentRun, Is.Null);
            Assert.That(FadeHandler.IsTransitioning, Is.False);
            menu.Adjust(GameMenuOption.Time, 1);
            menu.Adjust(GameMenuOption.Quota, 1);
            menu.Adjust(GameMenuOption.MapSize, -1);
            menu.Adjust(GameMenuOption.Preset, 1);
            menu.Adjust(GameMenuOption.Preset, 1);
            menu.Adjust(GameMenuOption.FrogBonus, 1);
            menu.Adjust(GameMenuOption.FrogBonus, 1);
            menu.Adjust(GameMenuOption.TacklePenalty, 1);
            menu.Adjust(GameMenuOption.TacklePenalty, 1);
            menu.Adjust(GameMenuOption.TacklePenalty, 1);
            var start = menu.GetComponentsInChildren<Button>(true).Single(button => button.name == "Start Game");
            EventSystem.current.SetSelectedGameObject(start.gameObject);
            var submit = first.actions.FindAction("UI/Submit").controls.OfType<ButtonControl>()
                .First(control => control.device == keyboard);
            SendButton(keyboard, submit, 1f);
            float deadline = Time.realtimeSinceStartup + 5f;
            Vector3 signRestScale = sign.transform.localScale;
            bool signBounced = false;
            while (!FadeHandler.IsTransitioning && Time.realtimeSinceStartup < deadline)
            {
                signBounced |= sign.transform.localScale != signRestScale;
                yield return null;
            }

            Assert.That(signBounced, Is.True);
            Assert.That(FadeHandler.IsTransitioning, Is.True);
            Assert.That(handler.TryLoadScene("Assets/Scenes/Hub.unity"), Is.False);
            var screen = handler.GetComponent<Canvas>();
            Assert.That(screen.enabled, Is.True);
            bool sawLevelUnderBlack = false;
            int fadeInSteps = 0;
            float previousAlpha = 1f;
            while (FadeHandler.IsTransitioning && Time.realtimeSinceStartup < deadline)
            {
                if (SceneManager.GetActiveScene().path == ProceduralLevel.ScenePath)
                {
                    Assert.That(screen.enabled, Is.True);
                    float alpha = overlay.alpha;
                    sawLevelUnderBlack |= alpha == 1f;
                    Assert.That(alpha, Is.LessThanOrEqualTo(previousAlpha));
                    if (alpha > 0f && alpha < previousAlpha)
                        fadeInSteps++;
                    previousAlpha = alpha;
                }
                yield return null;
            }

            Assert.That(SceneManager.GetActiveScene().path, Is.EqualTo(ProceduralLevel.ScenePath));
            Assert.That(Object.FindFirstObjectByType<ProceduralLevel>().Preset, Is.EqualTo(LevelPreset.BriarKeep));
            Assert.That(Object.FindFirstObjectByType<ProceduralLevel>().MapSize, Is.EqualTo(LevelSize.Small));
            Assert.That(sawLevelUnderBlack, Is.True);
            Assert.That(fadeInSteps, Is.GreaterThanOrEqualTo(5));
            Assert.That(FadeHandler.IsTransitioning, Is.False);
            Assert.That(FadeHandler.Instance, Is.SameAs(handler));
            Assert.That(overlay.alpha, Is.Zero);
            Assert.That(GameSession.instance, Is.SameAs(hubSession));
            Assert.That(GameSession.instance.CurrentRun.remainingTime, Is.GreaterThan(325f));
            var run = GameSession.instance.CurrentRun;
            int levelValue = FrogWander.ActiveFrogs.Where(frog => frog.gameObject.scene == SceneManager.GetActiveScene())
                .Sum(frog => frog.GetComponent<Frog>().SellValue);
            Assert.That(run.QuotaPercent, Is.EqualTo(80));
            Assert.That(run.AvailableFrogValue, Is.EqualTo(levelValue), "Use the final randomized species and actual frog sizes.");
            Assert.That(run.Quota, Is.EqualTo(RunResult.CalculateQuota(levelValue, 80)));
            var deposited = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Frogs/SmallFrog.prefab"));
            run.RecordDeposit(deposited.GetComponent<Frog>());
            Assert.That(run.DepositTimeEarned, Is.EqualTo(7));
            GameSession.instance.SendMessage("RecordTackle");
            Assert.That(run.TackleTimeLost, Is.EqualTo(8));
            Assert.That(run.AvailableFrogValue, Is.EqualTo(levelValue), "Deposits and later spawns must not move the quota.");
            Object.Destroy(deposited);
            Assert.That(PlayerInput.GetPlayerByIndex(firstIndex).devices.Contains(keyboard), Is.True);
            Assert.That(PlayerInput.GetPlayerByIndex(firstIndex).devices.Contains(mouse), Is.True);
            Assert.That(PlayerInput.GetPlayerByIndex(secondIndex).devices.Contains(secondPad), Is.True);
            Assert.That(PlayerInput.GetPlayerByIndex(firstIndex).GetComponent<Animator>().runtimeAnimatorController,
                Is.EqualTo(ninaOutfit));
            Assert.That(PlayerInput.GetPlayerByIndex(secondIndex).GetComponent<Animator>().runtimeAnimatorController,
                Is.EqualTo(jeremiahOutfit));
        }
        finally
        {
            InputSystem.RemoveDevice(keyboard);
            InputSystem.RemoveDevice(mouse);
            InputSystem.RemoveDevice(secondPad);
        }
    }

    [UnityTest]
    public IEnumerator ManholeRefusesCarriedFrogsThenAnimatesAndReturnsToHub()
    {
        var pad = InputSystem.AddDevice<Gamepad>();
        try
        {
            var load = SceneManager.LoadSceneAsync("SampleScene");
            while (!load.isDone) yield return null;

            GameSession.instance.BeginRun(300f);

            var exit = Object.FindFirstObjectByType<ManholeExit>();
            Assert.That(exit, Is.Not.Null);
            var lid = exit.transform.Find("Lid");
            var opening = exit.transform.Find("Opening");
            var closedPosition = lid.localPosition;
            Vector3 nearExit = exit.transform.position + Vector3.down * 0.6f;
            var player = PlayerInputManager.instance.JoinPlayer(pairWithDevice: pad);
            int playerIndex = player.playerIndex;
            player.transform.position = nearExit;
            player.GetComponent<Rigidbody2D>().position = nearExit;
            var frog = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Frogs/SmallFrog.prefab"),
                nearExit + Vector3.right * 0.3f, Quaternion.identity);
            Physics2D.SyncTransforms();
            yield return null;
            var carry = player.GetComponent<PlayerFrogCarry>();
            Assert.That(carry.TryPickUpNearest(), Is.True);
            var button = player.actions.FindAction("Player/Interact").controls.OfType<ButtonControl>()
                .First(control => control.device == pad);

            SendButton(pad, button, 1f);
            float deadline = Time.realtimeSinceStartup + 5f;
            while (exit.transform.localScale == Vector3.one && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.That(exit.transform.localScale, Is.Not.EqualTo(Vector3.one));
            Assert.That(lid.localPosition, Is.EqualTo(closedPosition));
            Assert.That(carry.Count, Is.EqualTo(1));
            Assert.That(FadeHandler.IsTransitioning, Is.False);
            Assert.That(player.inputIsActive, Is.True);
            SendButton(pad, button, 0f);
            Object.Destroy(frog);
            while (carry.Count != 0 && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.That(carry.Count, Is.Zero);
            Vector3 playerScale = player.transform.localScale;
            SendButton(pad, button, 1f);

            bool lidSlid = false;
            bool playerJumped = false;
            bool holeSquashed = false;
            bool playerDisappeared = false;
            bool jumpClipPlayed = false;
            var animator = player.GetComponent<Animator>();
            deadline = Time.realtimeSinceStartup + 8f;
            while (SceneManager.GetActiveScene().name == "SampleScene" && Time.realtimeSinceStartup < deadline)
            {
                Assert.That(player.transform.localScale, Is.EqualTo(playerScale));
                lidSlid |= lid.localPosition != closedPosition;
                playerJumped |= player.transform.position.y > exit.transform.position.y + 0.15f;
                holeSquashed |= opening.localScale.y < 0.99f;
                playerDisappeared |= player.GetComponent<SpriteRenderer>().forceRenderingOff;
                jumpClipPlayed |= animator.GetCurrentAnimatorStateInfo(0).IsName("Base Layer.Jump");
                yield return null;
            }
            while (FadeHandler.IsTransitioning && Time.realtimeSinceStartup < deadline)
                yield return null;

            Assert.That(lidSlid && playerJumped && holeSquashed, Is.True);
            Assert.That(playerDisappeared, Is.True);
            Assert.That(jumpClipPlayed, Is.True);
            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo("Hub"));
            Assert.That(GameSession.instance.CurrentRun, Is.Null);
            Assert.That(GameSession.instance.LastRunResult.TimedOut, Is.False);
            Assert.That(GameSession.instance.LastRunResult.TimePenaltyPercent, Is.Zero);
            Assert.That(PlayerInput.GetPlayerByIndex(playerIndex).devices.Contains(pad), Is.True);
        }
        finally
        {
            InputSystem.RemoveDevice(pad);
        }
    }

    private static void SendButton(InputDevice device, ButtonControl button, float value)
    {
        using (StateEvent.From(device, out var inputEvent))
        {
            button.WriteValueIntoEvent(value, inputEvent);
            InputSystem.QueueEvent(inputEvent);
        }
    }

    [UnityTest]
    public IEnumerator LevelCamerasFollowEachPlayerAndReturnToASoloView()
    {
        var keyboard = InputSystem.AddDevice<Keyboard>();
        var mouse = InputSystem.AddDevice<Mouse>();
        var secondPad = InputSystem.AddDevice<Gamepad>();
        try
        {
            var load = SceneManager.LoadSceneAsync("SampleScene");
            while (!load.isDone) yield return null;
            var manager = PlayerInputManager.instance;
            var primary = Camera.main;
            var secondary = GameObject.Find("Second Player Camera").GetComponent<Camera>();
            var first = manager.JoinPlayer(controlScheme: "Keyboard&Mouse",
                pairWithDevices: new InputDevice[] { keyboard, mouse });
            Assert.That(primary.rect, Is.EqualTo(new Rect(0f, 0f, 1f, 1f)));
            Assert.That(secondary.enabled, Is.False);
            float soloSize = primary.orthographicSize;

            var second = manager.JoinPlayer(pairWithDevice: secondPad);
            Assert.That(primary.rect, Is.EqualTo(new Rect(0f, 0f, 0.5f, 1f)));
            Assert.That(secondary.rect, Is.EqualTo(new Rect(0.5f, 0f, 0.5f, 1f)));
            Assert.That(secondary.enabled, Is.True);
            Assert.That(GameObject.Find("Canvas").GetComponent<Canvas>().renderMode, Is.EqualTo(RenderMode.ScreenSpaceOverlay));

            first.GetComponent<Rigidbody2D>().simulated = false;
            second.GetComponent<Rigidbody2D>().simulated = false;
            first.transform.position = new Vector3(-4f, 0f, 0f);
            second.transform.position = new Vector3(4f, 0f, 0f);
            float deadline = Time.realtimeSinceStartup + 3f;
            while ((primary.transform.position.x >= -0.5f || secondary.transform.position.x <= 0.5f) &&
                   Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.That(primary.transform.position.x, Is.LessThan(-0.5f));
            Assert.That(secondary.transform.position.x, Is.GreaterThan(0.5f));

            var settings = new SerializedObject(Object.FindFirstObjectByType<LevelCameraRig>());
            settings.FindProperty("layout").enumValueIndex = (int)LevelCameraRig.SplitLayout.TopAndBottom;
            settings.ApplyModifiedPropertiesWithoutUndo();
            yield return null;
            yield return null;
            Assert.That(primary.rect, Is.EqualTo(new Rect(0f, 0.5f, 1f, 0.5f)));
            Assert.That(secondary.rect, Is.EqualTo(new Rect(0f, 0f, 1f, 0.5f)));

            float firstSize = primary.orthographicSize;
            float secondSize = secondary.orthographicSize;
            float minimumScale = settings.FindProperty("minimumZoomScale").floatValue;
            float maximumScale = settings.FindProperty("maximumZoomScale").floatValue;
            var zoomIn = second.actions.FindAction("Player/ZoomIn").controls.OfType<ButtonControl>()
                .First(control => control.device == secondPad);
            var zoomOut = second.actions.FindAction("Player/ZoomOut").controls.OfType<ButtonControl>()
                .First(control => control.device == secondPad);
            SendButton(secondPad, zoomIn, 1f);
            yield return null;
            yield return null;
            Assert.That(secondary.orthographicSize, Is.LessThan(secondSize));
            Assert.That(primary.orthographicSize, Is.EqualTo(firstSize));
            Assert.That(second.actions.FindAction("Player/Move").ReadValue<Vector2>(), Is.EqualTo(Vector2.zero));

            float closestSize = secondSize * minimumScale;
            deadline = Time.realtimeSinceStartup + 3f;
            while (secondary.orthographicSize > closestSize && Time.realtimeSinceStartup < deadline)
                yield return null;
            yield return new WaitForSecondsRealtime(0.1f);
            Assert.That(secondary.orthographicSize, Is.EqualTo(closestSize).Within(0.001f));
            Assert.That(primary.orthographicSize, Is.EqualTo(firstSize));
            SendButton(secondPad, zoomIn, 0f);
            yield return null;

            var exit = Object.FindFirstObjectByType<ManholeExit>();
            Vector3 nearExit = exit.transform.position + Vector3.down * 0.6f;
            foreach (var player in new[] { first, second })
            {
                player.GetComponent<Rigidbody2D>().position = nearExit;
                player.transform.position = nearExit;
            }
            Physics2D.SyncTransforms();
            yield return null;
            yield return null;

            var firstPrompt = first.transform.Find("Pickup Prompt").gameObject;
            var secondPrompt = second.transform.Find("Pickup Prompt").gameObject;
            Assert.That(firstPrompt.activeInHierarchy && secondPrompt.activeInHierarchy, Is.True);
            var firstLabel = firstPrompt.GetComponentInChildren<TextMeshPro>();
            Assert.That(firstLabel, Is.Not.Null);
            Assert.That(firstLabel.gameObject.layer, Is.EqualTo(firstPrompt.layer));
            Assert.That(secondPrompt.GetComponent<SpriteRenderer>().sprite.texture.name, Is.EqualTo("controller_xbox"));
            Assert.That(primary.cullingMask & (1 << firstPrompt.layer), Is.Not.Zero);
            Assert.That(primary.cullingMask & (1 << secondPrompt.layer), Is.Zero);
            Assert.That(secondary.cullingMask & (1 << firstPrompt.layer), Is.Zero);
            Assert.That(secondary.cullingMask & (1 << secondPrompt.layer), Is.Not.Zero);

            Object.Destroy(first.gameObject);
            yield return null;
            Assert.That(primary.rect, Is.EqualTo(new Rect(0f, 0f, 1f, 1f)));
            Assert.That(secondary.enabled, Is.False);
            Assert.That(primary.cullingMask & (1 << secondPrompt.layer), Is.Not.Zero);
            Assert.That(primary.orthographicSize, Is.EqualTo(soloSize * minimumScale).Within(0.001f));
            SendButton(secondPad, zoomOut, 1f);
            float farthestSize = soloSize * maximumScale;
            deadline = Time.realtimeSinceStartup + 3f;
            while (primary.orthographicSize < farthestSize && Time.realtimeSinceStartup < deadline)
                yield return null;
            yield return new WaitForSecondsRealtime(0.1f);
            Assert.That(primary.orthographicSize, Is.EqualTo(farthestSize).Within(0.001f));
            var move = second.actions.FindAction("Player/Move");
            Assert.That(move.ReadValue<Vector2>(), Is.EqualTo(Vector2.zero));
            SendButton(secondPad, zoomOut, 0f);
            yield return null;

            var dpad = move.controls.OfType<DpadControl>().First(control => control.device == secondPad);
            SendButton(secondPad, dpad.up, 1f);
            yield return null;
            yield return null;
            Assert.That(move.ReadValue<Vector2>(), Is.EqualTo(Vector2.up));
            Assert.That(primary.orthographicSize, Is.EqualTo(farthestSize).Within(0.001f));
        }
        finally
        {
            InputSystem.RemoveDevice(keyboard);
            InputSystem.RemoveDevice(mouse);
            InputSystem.RemoveDevice(secondPad);
        }
    }

    [UnityTest]
    public IEnumerator BothBridgeOrientationsCutPassagesThroughWaterInEachScene()
    {
        var waterTile = ScriptableObject.CreateInstance<Tile>();
        waterTile.colliderType = Tile.ColliderType.Grid;
        var horizontal = AssetDatabase.LoadAssetAtPath<TileBase>("Assets/Art/Tilesets/HorizontalBridgeTiles.asset");
        var vertical = AssetDatabase.LoadAssetAtPath<TileBase>("Assets/Art/Tilesets/VerticalBridgeTiles.asset");
        try
        {
            foreach (string scene in new[] { "Hub", "SampleScene" })
            {
                yield return SceneManager.LoadSceneAsync(scene);
                var water = GameObject.Find("Water").GetComponent<Tilemap>();
                var bridges = water.transform.Find("Bridges").GetComponent<Tilemap>();
                var composite = water.GetComponent<CompositeCollider2D>();
                var waterCollider = water.GetComponent<TilemapCollider2D>();
                var bridgeCollider = bridges.GetComponent<TilemapCollider2D>();
                var cutout = bridges.GetComponent<PolygonCollider2D>();
                Assert.That(bridges.layoutGrid, Is.SameAs(water.layoutGrid));
                Assert.That(bridgeCollider.compositeOperation, Is.EqualTo(Collider2D.CompositeOperation.None));
                Assert.That(cutout.attachedRigidbody, Is.SameAs(waterCollider.attachedRigidbody));
                Assert.That(cutout.composite, Is.SameAs(composite));

                var pond = new BoundsInt(40, 40, 0, 6, 6, 1);
                foreach (var cell in pond.allPositionsWithin)
                    water.SetTile(cell, waterTile);
                waterCollider.ProcessTilemapChanges();
                composite.GenerateGeometry();

                var horizontalDeck = new BoundsInt(39, 41, 0, 8, 3, 1);
                var verticalDeck = new BoundsInt(41, 39, 0, 3, 8, 1);
                foreach (var (deck, tile, bankToBank) in new[]
                {
                    (horizontalDeck, horizontal, new BoundsInt(39, 42, 0, 8, 1, 1)),
                    (verticalDeck, vertical, new BoundsInt(42, 39, 0, 1, 8, 1))
                })
                {
                    foreach (var cell in deck.allPositionsWithin)
                        bridges.SetTile(cell, tile);
                    bridgeCollider.ProcessTilemapChanges();
                    yield return null;
                    yield return null;
                    composite.GenerateGeometry();
                    Physics2D.SyncTransforms();
                    Assert.That(bridgeCollider.shapeCount, Is.GreaterThan(0), $"{scene} bridge rails");

                    foreach (var cell in pond.allPositionsWithin)
                    {
                        Assert.That(water.GetTile(cell), Is.SameAs(waterTile));
                        Assert.That(composite.OverlapPoint(water.GetCellCenterWorld(cell)),
                            Is.EqualTo(!deck.Contains(cell)), $"{scene} water collision at {cell}");
                    }
                    foreach (var cell in bankToBank.allPositionsWithin)
                    {
                        Vector3 position = bridges.GetCellCenterWorld(cell);
                        Assert.That(composite.OverlapPoint(position), Is.False);
                        Assert.That(bridgeCollider.OverlapPoint(position), Is.False, $"{scene} bridge deck at {cell}");
                    }
                    bridges.ClearAllTiles();
                    bridgeCollider.ProcessTilemapChanges();
                    yield return null;
                    yield return null;
                    composite.GenerateGeometry();
                    Assert.That(composite.OverlapPoint(water.GetCellCenterWorld(new Vector3Int(42, 42, 0))), Is.True);
                }
            }
        }
        finally
        {
            Object.Destroy(waterTile);
        }
    }

    [UnityTest]
    public IEnumerator MapSizesChangePlayableAreaAcrossPresets()
    {
        foreach (LevelPreset preset in System.Enum.GetValues(typeof(LevelPreset)))
        {
            float previousArea = 0;
            foreach (var size in new[] { LevelSize.Small, LevelSize.Medium, LevelSize.Large })
            {
                ProceduralLevel.SelectNextPreset(preset, size);
                yield return SceneManager.LoadSceneAsync(ProceduralLevel.ScenePath);
                yield return null;
                var level = Object.FindFirstObjectByType<ProceduralLevel>();
                Assert.That(level.MapSize, Is.EqualTo(size));
                Assert.That(level.RoutesConnected, Is.True, $"{preset} {size}, seed {level.Seed}");
                var bounds = level.GetComponent<LevelLayout>().WorldBounds;
                float area = bounds.size.x * bounds.size.y;
                Assert.That(area, Is.GreaterThan(previousArea));
                previousArea = area;
            }
        }
    }

    [UnityTest]
    public IEnumerator GeneratedRunsHaveConnectedHabitatsAndOpenCrossings()
    {
        foreach (var (preset, habitats, posts, exits, crossings, frogs) in new[]
        {
            (LevelPreset.Riverbend, 3, 2, 2, 2, 9),
            (LevelPreset.WillowMarsh, 5, 3, 3, 3, 20),
            (LevelPreset.BriarKeep, 3, 2, 1, 2, 9)
        })
        {
            ProceduralLevel.SelectNextPreset(preset);
            yield return SceneManager.LoadSceneAsync(ProceduralLevel.ScenePath);
            yield return null;
            var level = Object.FindFirstObjectByType<ProceduralLevel>();
            Assert.That(level.Preset, Is.EqualTo(preset));
            Assert.That(level.RoutesConnected, Is.True, $"{preset}, seed {level.Seed}");
            var areas = Object.FindObjectsByType<FrogWanderArea>(FindObjectsSortMode.None);
            Assert.That(areas.Length, Is.EqualTo(habitats));
            Assert.That(areas.Select(a => a.Bounds.size).Distinct().Count(), Is.GreaterThan(1));
            Assert.That(StealthEnemyAI.ActiveEnemies.Count, Is.GreaterThanOrEqualTo(habitats * 2 + crossings));
            foreach (var area in areas)
            {
                Assert.That(area.Bounds.size.x, Is.InRange(3f, 5f));
                Assert.That(area.Bounds.size.y, Is.InRange(3f, 5f));
                var hits = Physics2D.OverlapBoxAll(area.Bounds.center, area.Bounds.size, 0f);
                Assert.That(hits.Any(c => c is CompositeCollider2D), Is.False, $"Blocked clearing in {level.Seed}");
            }
            Assert.That(Object.FindObjectsByType<Mailbox>(FindObjectsSortMode.None).Length, Is.EqualTo(posts));
            Assert.That(Object.FindObjectsByType<ManholeExit>(FindObjectsSortMode.None).Length, Is.EqualTo(exits));
            Assert.That(FrogWander.ActiveFrogs.Count, Is.EqualTo(frogs));
            Assert.That(FrogWander.ActiveFrogs.All(f => f.WanderArea.Contains(f.transform.position)), Is.True);
            var deck = GameObject.Find("Bridges").GetComponent<Tilemap>();
            Assert.That(deck.GetComponent<ForestMaterialBinding>(), Is.Not.Null);
            Assert.That(deck.GetComponent<TilemapRenderer>().sharedMaterial, Is.SameAs(GameSession.instance.ForestMaterial));
            var rails = deck.GetComponent<TilemapCollider2D>();
            var pond = deck.GetComponentInParent<CompositeCollider2D>();
            int centers = 0;
            foreach (var cell in deck.cellBounds.allPositionsWithin)
            {
                if (!deck.HasTile(cell)) continue;
                var across = deck.GetTile(cell).name == "HorizontalBridgeTiles" ? Vector3Int.up : Vector3Int.right;
                if (!deck.HasTile(cell + across) || !deck.HasTile(cell - across)) continue;
                var point = deck.GetCellCenterWorld(cell);
                Assert.That(pond.OverlapPoint(point), Is.False, $"{preset} water at {cell}, seed {level.Seed}");
                Assert.That(rails.OverlapPoint(point), Is.False, $"{preset} rail at {cell}, seed {level.Seed}");
                centers++;
            }
            Assert.That(centers, Is.EqualTo(crossings * (preset == LevelPreset.WillowMarsh ? 9 : 7)));
        }
    }

    [UnityTest]
    public IEnumerator HubDisplaysOnlyCollectedFrogSpecies()
    {
        var species = AssetDatabase.FindAssets("t:FrogData", new[] { "Assets/Data" })
            .Select(guid => AssetDatabase.LoadAssetAtPath<FrogData>(AssetDatabase.GUIDToAssetPath(guid)))
            .ToArray();
        var keys = species.Select(frog => "CollectedFrog." + frog.id).ToArray();
        var previous = keys.Where(PlayerPrefs.HasKey).ToDictionary(key => key, key => PlayerPrefs.GetInt(key));
        try
        {
            foreach (string key in keys)
                PlayerPrefs.DeleteKey(key);

            yield return SceneManager.LoadSceneAsync("Hub");
            yield return null;
            Assert.That(FrogWander.ActiveFrogs, Is.Empty);

            PlayerPrefs.SetInt(keys[0], 1);
            PlayerPrefs.SetInt(keys[1], 2);
            yield return SceneManager.LoadSceneAsync("Hub");
            yield return null;
            Assert.That(FrogWander.ActiveFrogs.Select(frog => frog.GetComponent<Frog>().Data.id),
                Is.EquivalentTo(new[] { species[0].id, species[1].id }));
            var sizes = FrogWander.ActiveFrogs.Select(frog => frog.GetComponent<Frog>())
                .ToDictionary(frog => frog.Data.id, frog => frog.Size);
            Assert.That(sizes[species[0].id], Is.EqualTo(FrogSize.Small));
            Assert.That(sizes[species[1].id], Is.EqualTo(FrogSize.Large));
        }
        finally
        {
            foreach (string key in keys)
                PlayerPrefs.DeleteKey(key);
            foreach (var entry in previous)
                PlayerPrefs.SetInt(entry.Key, entry.Value);
            PlayerPrefs.Save();
        }
    }

    [UnityTest]
    public IEnumerator TimeoutBanksMailboxEarningsAndReturnsToHub()
    {
        const string key = "BankedMoney";
        bool hadBalance = PlayerPrefs.HasKey(key);
        int balance = PlayerPrefs.GetInt(key);
        try
        {
            PlayerPrefs.SetInt(key, 20);
            var load = SceneManager.LoadSceneAsync("SampleScene");
            while (!load.isDone) yield return null;
            var session = GameSession.instance;
            session.BeginRun(300f);
            yield return null;
            var frog = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Frogs/SmallFrog.prefab"));
            var wander = frog.GetComponent<FrogWander>();
            var data = frog.GetComponent<Frog>();
            int sale = data.SellValue;
            var run = session.CurrentRun;
            Assert.That(run.Quota, Is.GreaterThan(sale));
            var mailbox = Object.FindFirstObjectByType<Mailbox>();
            Assert.That(mailbox, Is.Not.Null);
            Assert.That(wander.TryCarry(session.transform, session), Is.True);
            var tryDeposit = typeof(FrogWander).GetMethod("TryDeposit",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            Assert.That(tryDeposit.Invoke(wander, new object[] { mailbox, session }), Is.True);
            Assert.That(run.MoneyEarned, Is.Zero);
            run.remainingTime = 0.01f;

            float deadline = Time.realtimeSinceStartup + 8f;
            while ((SceneManager.GetActiveScene().name != "Hub" || FadeHandler.IsTransitioning) &&
                Time.realtimeSinceStartup < deadline)
                yield return null;

            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo("Hub"));
            Assert.That(GameSession.instance.CurrentRun, Is.Null);
            Assert.That(run.Result.TimedOut, Is.True);
            Assert.That(run.Result.QuotaPenaltyPercent, Is.EqualTo(25));
            Assert.That(run.Result.TimePenaltyPercent, Is.EqualTo(25));
            Assert.That(run.Result.PayoutPercent, Is.EqualTo(50));
            Assert.That(run.Result.FinalEarnings, Is.EqualTo(sale / 2));
            Assert.That(GameSession.BankedMoney, Is.EqualTo(20 + sale / 2));
            Assert.That(GameSession.instance.LastRunResult, Is.SameAs(run.Result));
            Assert.That(run.MoneyEarned, Is.EqualTo(sale));
            Assert.That(run.frogsCaught, Is.EqualTo(1));
            Assert.That(run.remainingTime, Is.GreaterThan(0f), "A pending frog's time bonus must not undo the timeout penalty.");
            var complete = typeof(GameSession).GetMethod("CompleteRun",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            complete.Invoke(session, new object[] { run, false });
            Assert.That(GameSession.BankedMoney, Is.EqualTo(20 + sale / 2), "Repeated completion must not pay twice.");
        }
        finally
        {
            if (hadBalance) PlayerPrefs.SetInt(key, balance);
            else PlayerPrefs.DeleteKey(key);
            PlayerPrefs.Save();
        }
    }
}
