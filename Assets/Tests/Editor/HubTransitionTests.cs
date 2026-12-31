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
            var ninaPalette = AssetDatabase.LoadAssetAtPath<Material>("Assets/Player/Nina/NinaPalette.mat");
            var jeremiahPalette = AssetDatabase.LoadAssetAtPath<Material>("Assets/Player/Jeremiah/JeremiahPalette.mat");
            Assert.That(ninaPalette.shader.name, Is.EqualTo("SecretGame/2D/Sprite Color Replacer"));
            Assert.That(jeremiahPalette.shader, Is.SameAs(ninaPalette.shader));
            Assert.That(first.GetComponent<SpriteRenderer>().sharedMaterial, Is.SameAs(ninaPalette));
            Assert.That(second.GetComponent<SpriteRenderer>().sharedMaterial, Is.SameAs(jeremiahPalette));
            var picker = Object.FindFirstObjectByType<CharacterPicker>();
            Assert.That(picker, Is.Not.Null);
            var choices = picker.GetComponentsInChildren<Button>(true);
            foreach (var (name, palette) in new[] { ("Nina", ninaPalette), ("Jeremiah", jeremiahPalette) })
            {
                var preview = choices.Single(choice => choice.name == name).image.material;
                Assert.That(preview.shader.name, Is.EqualTo("SecretGame/UI/Sprite Color Replacer"));
                foreach (var color in new[] { "Red", "Green", "Blue", "Yellow", "White", "Black", "Purple" })
                {
                    Assert.That(preview.GetColor("_" + color + "Replacement"),
                        Is.EqualTo(palette.GetColor("_" + color + "Replacement")));
                }
            }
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
            Vector3 signRestScale = sign.transform.localScale;
            SendButton(keyboard, interact, 1f);
            yield return null;
            bool signBounced = sign.transform.localScale != signRestScale;
            yield return null;
            signBounced |= sign.transform.localScale != signRestScale;
            SendButton(keyboard, interact, 0f);
            var menu = Object.FindFirstObjectByType<GameMenu>();
            Assert.That(menu, Is.Not.Null);
            float menuDeadline = Time.realtimeSinceStartup + 3f;
            while (EventSystem.current.currentSelectedGameObject == null && Time.realtimeSinceStartup < menuDeadline)
            {
                signBounced |= sign.transform.localScale != signRestScale;
                yield return null;
            }
            Assert.That(GameMenu.IsOpen, Is.True, "Interacting with the sign opens the settings first.");
            Assert.That(signBounced, Is.True, "The sign bounces before Start Game is pressed.");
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
            Assert.That(EventSystem.current.currentSelectedGameObject, Is.SameAs(start.gameObject));
            var submit = first.actions.FindAction("UI/Submit").controls.OfType<ButtonControl>()
                .First(control => control.device == keyboard);
            SendButton(keyboard, submit, 1f);
            float deadline = Time.realtimeSinceStartup + 5f;
            while (!FadeHandler.IsTransitioning && Time.realtimeSinceStartup < deadline)
                yield return null;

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
            Assert.That(Object.FindFirstObjectByType<ProceduralLevel>().Preset, Is.EqualTo(LevelPreset.Islands));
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
            Assert.That(PlayerInput.GetPlayerByIndex(firstIndex).GetComponent<SpriteRenderer>().sharedMaterial,
                Is.SameAs(ninaPalette));
            Assert.That(PlayerInput.GetPlayerByIndex(secondIndex).GetComponent<SpriteRenderer>().sharedMaterial,
                Is.SameAs(jeremiahPalette));
        }
        finally
        {
            InputSystem.RemoveDevice(keyboard);
            InputSystem.RemoveDevice(mouse);
            InputSystem.RemoveDevice(secondPad);
        }
    }

    [UnityTest]
    public IEnumerator CustomizeMenuUsesOwnerActionsAndSavesTheEquippedLook()
    {
        string[] keys = { "characters.nina.outfit", "characters.nina.outfit.hairPreset", "characters.nina.outfit.skinPreset",
            "outfits.unlocked.nina-greg", "outfits.unlocked.nina-concert", "outfits.unlocked.nina-hogwarts",
            "outfits.unlocked.nina-piggy" };
        var saved = keys.Select(key => (Exists: PlayerPrefs.HasKey(key), Outfit: PlayerPrefs.GetString(key),
            Color: PlayerPrefs.GetInt(key))).ToArray();
        var pad = InputSystem.AddDevice<Gamepad>();
        var secondPad = InputSystem.AddDevice<Gamepad>();
        try
        {
            foreach (var key in keys) PlayerPrefs.DeleteKey(key);
            yield return SceneManager.LoadSceneAsync("Hub");
            yield return null;
            var menu = Object.FindFirstObjectByType<CustomizeMenu>();
            Assert.That(menu, Is.Not.Null);
            var backButton = menu.GetComponentsInChildren<Button>(true).Single(button => button.name == "Back");
            Assert.That(backButton.gameObject.activeSelf, Is.False);
            var player = PlayerInputManager.instance.JoinPlayer(pairWithDevice: pad);
            PlayerInputManager.instance.JoinPlayer(pairWithDevice: secondPad);
            var character = player.GetComponent<PlayerCharacter>();
            var settings = new SerializedObject(menu);
            var wardrobe = (Collider2D)settings.FindProperty("wardrobe").objectReferenceValue;
            Assert.That(wardrobe.name, Is.EqualTo("Wardrobe"));
            var preview = (Image)settings.FindProperty("preview").objectReferenceValue;
            var group = ((UITween)settings.FindProperty("panel").objectReferenceValue).GetComponent<CanvasGroup>();
            var bounds = wardrobe.bounds;
            var position = new Vector2(bounds.center.x, bounds.min.y - 0.25f);
            player.GetComponent<Rigidbody2D>().position = position;
            player.transform.position = position;
            Physics2D.SyncTransforms();
            yield return null;

            yield return PressCustomizationAction(player, pad, "Player/Interact");
            float deadline = Time.realtimeSinceStartup + 3f;
            while (!group.interactable && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(group.interactable, Is.True);
            yield return null;
            Assert.That(player.currentActionMap.name, Is.EqualTo("UI"));
            var viewport = Camera.main.pixelRect;
            Assert.That(viewport.width, Is.LessThan(Screen.width));
            var corners = new Vector3[4];
            ((RectTransform)group.transform).GetWorldCorners(corners);
            foreach (var corner in corners)
            {
                var pixel = RectTransformUtility.WorldToScreenPoint(null, corner);
                Assert.That(pixel.x, Is.InRange(viewport.xMin, viewport.xMax));
                Assert.That(pixel.y, Is.InRange(viewport.yMin, viewport.yMax));
            }
            var views = new System.Collections.Generic.HashSet<Sprite> { preview.sprite };
            for (int i = 0; i < 3; i++)
            {
                yield return PressCustomizationAction(player, pad, "UI/CustomizeRotateRight");
                views.Add(preview.sprite);
            }
            Assert.That(views.Count, Is.EqualTo(4));

            Assert.That(menu.GetComponentsInChildren<Button>().Count(button => button.name.StartsWith("Item ")), Is.EqualTo(1));
            Assert.That(character.UnlockOutfit("nina-greg"), Is.True);
            menu.GetComponentsInChildren<Button>().Single(button => button.name == "Outfits").onClick.Invoke();
            menu.GetComponentsInChildren<Button>().Single(button => button.name == "Item 2").onClick.Invoke();
            Assert.That(character.Data.equippedOutfitId, Is.EqualTo("nina-greg"));
            Assert.That(AssetDatabase.GetAssetPath(preview.sprite), Is.EqualTo("Assets/Player/Nina/Nina-Greg.png"));
            Assert.That(AssetDatabase.GetAssetPath(player.GetComponent<Animator>().runtimeAnimatorController),
                Does.Contain("Nina-Greg Outfit.overrideController"));
            yield return PressCustomizationAction(player, pad, "UI/CustomizeNextTab");
            menu.GetComponentsInChildren<Button>().Single(button => button.name == "Item 3").onClick.Invoke();
            menu.GetComponentsInChildren<Button>().Single(button => button.name == "Skin").onClick.Invoke();
            menu.GetComponentsInChildren<Button>().Single(button => button.name == "Item 4").onClick.Invoke();
            var palette = player.GetComponent<SpriteRenderer>().sharedMaterial;
            Assert.That((Color32)palette.GetColor("_GreenReplacement"), Is.EqualTo(new Color32(205, 104, 61, 255)));
            Assert.That((Color32)palette.GetColor("_YellowReplacement"), Is.EqualTo(new Color32(204, 130, 80, 255)));
            Assert.That((Color32)preview.material.GetColor("_GreenReplacement"), Is.EqualTo((Color32)palette.GetColor("_GreenReplacement")));
            var reopened = CharacterData.Load(CharacterId.Nina);
            Assert.That(reopened.equippedOutfitId, Is.EqualTo(character.Data.equippedOutfitId));
            Assert.That(reopened.hairColor, Is.EqualTo(character.Data.hairColor));
            Assert.That(reopened.skinColor, Is.EqualTo(character.Data.skinColor));

            yield return PressCustomizationAction(player, pad, "UI/CustomizePreviousTab");
            Assert.That(menu.GetComponentsInChildren<Button>().Count(button => button.name.StartsWith("Item ")), Is.EqualTo(16));
            yield return PressCustomizationAction(player, pad, "UI/Cancel");
            Assert.That(player.currentActionMap.name, Is.EqualTo("Player"));
        }
        finally
        {
            InputSystem.RemoveDevice(secondPad);
            InputSystem.RemoveDevice(pad);
            for (int i = 0; i < keys.Length; i++)
            {
                if (!saved[i].Exists) PlayerPrefs.DeleteKey(keys[i]);
                else if (i == 0) PlayerPrefs.SetString(keys[i], saved[i].Outfit);
                else PlayerPrefs.SetInt(keys[i], saved[i].Color);
            }
            PlayerPrefs.Save();
        }
    }

    [UnityTest]
    public IEnumerator OtherPlayersCustomizationIgnoresInputUntilPauseCloses()
    {
        var pad = InputSystem.AddDevice<Gamepad>();
        var pausePad = InputSystem.AddDevice<Gamepad>();
        PauseMenu pause = null;
        try
        {
            yield return SceneManager.LoadSceneAsync("Hub");
            yield return null;
            var player = PlayerInputManager.instance.JoinPlayer(pairWithDevice: pad);
            var pauseOwner = PlayerInputManager.instance.JoinPlayer(pairWithDevice: pausePad);
            var hub = Object.FindFirstObjectByType<CustomizeMenu>();
            const System.Reflection.BindingFlags fields = System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic;
            typeof(CustomizeMenu).GetMethod("Open", fields, null, new[] { typeof(PlayerInput) }, null)
                .Invoke(hub, new object[] { player });
            var menu = Object.FindObjectsByType<CustomizeMenu>(FindObjectsSortMode.None)
                .Single(candidate => (PlayerInput)typeof(CustomizeMenu).GetField("owner", fields).GetValue(candidate) == player);
            var events = (EventSystem)typeof(CustomizeMenu).GetField("events", fields).GetValue(menu);
            var deadline = Time.realtimeSinceStartup + 3f;
            while (events.currentSelectedGameObject == null && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(events.currentSelectedGameObject, Is.Not.Null);
            var selection = events.currentSelectedGameObject;
            var tab = typeof(CustomizeMenu).GetField("tab", fields);
            var originalTab = tab.GetValue(menu);
            var preview = (Image)typeof(CustomizeMenu).GetField("preview", fields).GetValue(menu);
            var originalSprite = preview.sprite;
            var character = player.GetComponent<PlayerCharacter>();
            var originalOutfit = character.Data.equippedOutfitId;
            int originalHair = character.Data.hairColor, originalSkin = character.Data.skinColor;

            pause = Object.FindObjectsByType<PauseMenu>(FindObjectsSortMode.None).Single(candidate => !candidate.IsExtractionMenu);
            yield return PressCustomizationAction(pauseOwner, pausePad, "Player/Pause");
            Assert.That(PauseMenu.IsOpen, Is.True);
            Assert.That(Time.timeScale, Is.Zero);
            Assert.That(events.enabled, Is.False, "Suspend the wardrobe's pointer event processing too.");

            var navigation = player.actions.FindAction("UI/Navigate", true).controls.OfType<Vector2Control>()
                .First(control => control.device == pad);
            InputSystem.QueueDeltaStateEvent(navigation, Vector2.down);
            yield return null;
            yield return null;
            InputSystem.QueueDeltaStateEvent(navigation, Vector2.zero);
            foreach (var action in new[] { "UI/Submit", "UI/CustomizeNextTab", "UI/CustomizePreviousTab",
                "UI/CustomizeRotateLeft", "UI/CustomizeRotateRight", "UI/Cancel" })
                yield return PressCustomizationAction(player, pad, action);
            foreach (var button in menu.GetComponentsInChildren<Button>()) button.onClick.Invoke();

            Assert.That(PauseMenu.IsOpen, Is.True, "The other player cannot dismiss the shared pause menu.");
            Assert.That(player.currentActionMap.name, Is.EqualTo("UI"), "Cancel must leave customization open.");
            Assert.That(events.currentSelectedGameObject, Is.SameAs(selection));
            Assert.That(tab.GetValue(menu), Is.EqualTo(originalTab));
            Assert.That(preview.sprite, Is.SameAs(originalSprite));
            Assert.That(character.Data.equippedOutfitId, Is.EqualTo(originalOutfit));
            Assert.That(character.Data.hairColor, Is.EqualTo(originalHair));
            Assert.That(character.Data.skinColor, Is.EqualTo(originalSkin));

            yield return PressCustomizationAction(pauseOwner, pausePad, "UI/Cancel");
            Assert.That(PauseMenu.IsOpen, Is.False);
            Assert.That(events.enabled, Is.True);
            yield return PressCustomizationAction(player, pad, "UI/CustomizeNextTab");
            Assert.That(tab.GetValue(menu), Is.Not.EqualTo(originalTab), "Customization works again after resume.");
            yield return PressCustomizationAction(player, pad, "UI/CustomizeRotateRight");
            Assert.That(preview.sprite, Is.Not.SameAs(originalSprite));
            yield return PressCustomizationAction(player, pad, "UI/Cancel");
            Assert.That(player.currentActionMap.name, Is.EqualTo("Player"));
        }
        finally
        {
            if (pause != null) pause.Close();
            InputSystem.RemoveDevice(pausePad);
            InputSystem.RemoveDevice(pad);
        }
    }

    private static IEnumerator PressCustomizationAction(PlayerInput player, InputDevice device, string action)
    {
        var button = player.actions.FindAction(action, true).controls.OfType<ButtonControl>()
            .First(control => control.device == device);
        SendButton(device, button, 1f);
        yield return null;
        yield return null;
        SendButton(device, button, 0f);
        yield return null;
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
            Vector3 exitRestScale = exit.transform.localScale;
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
            Assert.That(PauseMenu.IsOpen, Is.False);
            Assert.That(player.inputIsActive, Is.True);
            SendButton(pad, button, 0f);
            Object.Destroy(frog);
            while (carry.Count != 0 && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.That(carry.Count, Is.Zero);
            yield return new WaitForSecondsRealtime(0.32f);
            Assert.That(exit.transform.localScale, Is.EqualTo(exitRestScale));
            Vector3 playerScale = player.transform.localScale;
            string gameplayMap = player.currentActionMap.name;
            var enabledActions = player.actions.Where(action => action.enabled).ToArray();
            SendButton(pad, button, 1f);

            var pause = Object.FindObjectsByType<PauseMenu>(FindObjectsSortMode.None).First(menu => menu.IsExtractionMenu);
            deadline = Time.realtimeSinceStartup + 3f;
            while (!PauseMenu.IsOpen && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(pause.IsConfirmingExtraction, Is.True);
            Assert.That(Time.timeScale, Is.Zero);
            while (exit.transform.localScale == exitRestScale && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.That(exit.transform.localScale, Is.Not.EqualTo(exitRestScale), "The manhole bounces while extraction is paused.");
            Assert.That(lid.localPosition, Is.EqualTo(closedPosition));
            Assert.That(pause.GetComponentsInChildren<TMP_Text>().Any(label => label.text == "Extract?"), Is.True);
            Assert.That(pause.GetComponentsInChildren<PauseMenuItem>().Select(row => row.GetComponentInChildren<TMP_Text>().text),
                Is.EquivalentTo(new[] { "Yes", "No" }));
            SendButton(pad, button, 0f);
            var run = GameSession.instance.CurrentRun;
            float remaining = run.remainingTime;
            yield return new WaitForSecondsRealtime(0.4f);
            Assert.That(run.remainingTime, Is.EqualTo(remaining));
            Assert.That(exit.transform.localScale, Is.EqualTo(exitRestScale));
            Assert.That(player.currentActionMap.name, Is.EqualTo("UI"));
            Assert.That(EventSystem.current.currentSelectedGameObject.GetComponent<PauseMenuItem>().Option,
                Is.EqualTo(PauseMenuOption.Resume), "Default to No.");
            var submit = player.actions.FindAction("UI/Submit").controls.OfType<ButtonControl>()
                .First(control => control.device == pad);
            SendButton(pad, submit, 1f);
            yield return null;
            SendButton(pad, submit, 0f);
            yield return new WaitForSecondsRealtime(0.25f);
            Assert.That(PauseMenu.IsOpen, Is.False);
            Assert.That(Time.timeScale, Is.EqualTo(1f));
            Assert.That(player.currentActionMap.name, Is.EqualTo(gameplayMap));
            Assert.That(player.actions.Where(action => action.enabled), Is.EquivalentTo(enabledActions));
            Assert.That(GameSession.instance.CurrentRun, Is.SameAs(run));
            Assert.That(lid.localPosition, Is.EqualTo(closedPosition));

            SendButton(pad, button, 1f);
            deadline = Time.realtimeSinceStartup + 3f;
            while (!PauseMenu.IsOpen && Time.realtimeSinceStartup < deadline) yield return null;
            SendButton(pad, button, 0f);
            yield return new WaitForSecondsRealtime(0.4f);
            var navigation = player.actions.FindAction("UI/Navigate").controls.OfType<DpadControl>()
                .First(control => control.device == pad);
            SendButton(pad, navigation.up, 1f);
            yield return null;
            yield return null;
            SendButton(pad, navigation.up, 0f);
            yield return null;
            Assert.That(EventSystem.current.currentSelectedGameObject.GetComponent<PauseMenuItem>().Option,
                Is.EqualTo(PauseMenuOption.EndRun));
            SendButton(pad, submit, 1f);
            yield return null;
            SendButton(pad, submit, 0f);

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
    public IEnumerator ResultsKeepFourSlotsAndSkipToTiedWinnersUsingPlayerSubmit()
    {
        var pads = new Gamepad[4];
        try
        {
            yield return SceneManager.LoadSceneAsync("LevelLoader");
            yield return null;
            var session = GameSession.instance;
            session.BeginRun(5f);
            var run = session.CurrentRun;
            var players = new PlayerInput[4];
            for (int i = 0; i < pads.Length; i++)
            {
                pads[i] = InputSystem.AddDevice<Gamepad>();
                players[i] = PlayerInputManager.instance.JoinPlayer(pairWithDevice: pads[i]);
            }
            var frog = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Frogs/SmallFrog.prefab").GetComponent<Frog>();
            run.RecordDetection(players[0].playerIndex);
            run.RecordTackle(0, players[1].playerIndex);
            run.RecordDeposit(frog, players[3].playerIndex);
            run.RecordDeposit(frog, players[1].playerIndex);
            run.remainingTime = 0f;
            float deadline = Time.realtimeSinceStartup + 5f;
            while (run.Result == null && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(run.Result, Is.Not.Null);
            Assert.That(run.Result.Players.Select(p => p.Toads), Is.EqualTo(new[] { 0, 1, 0, 1 }));
            var panel = Object.FindFirstObjectByType<RunResultsPanel>();
            Assert.That(panel, Is.Not.Null);
            var card = panel.transform.Find("ResultsPanel");
            var breakdown = card.Find("BreakdownViewport/BreakdownPanel");
            Assert.That(card.Find("CurrentPlayersRow").gameObject.activeSelf, Is.True);
            var totals = card.Find("TeamTotalsRow");
            var button = card.Find("ContinueButton").GetComponent<Button>();
            foreach (Transform row in breakdown)
            {
                Assert.That(row.gameObject.activeSelf, Is.False);
                if (row.GetSiblingIndex() >= 7) continue;
                Assert.That(row.childCount, Is.EqualTo(5));
                foreach (Transform slot in row) Assert.That(slot.gameObject.activeSelf, Is.True);
            }
            Assert.That(totals.gameObject.activeSelf, Is.False);
            Assert.That(button.gameObject.activeSelf, Is.False);

            var submit = players[3].actions.FindAction("UI/Submit").controls.OfType<ButtonControl>().First(c => c.device == pads[3]);
            yield return null;
            SendButton(pads[3], submit, 1f);
            deadline = Time.realtimeSinceStartup + 1f;
            while (!totals.gameObject.activeSelf && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(totals.gameObject.activeSelf, Is.True);
            Assert.That(button.gameObject.activeSelf, Is.True);
            Assert.That(panel.GetComponentInParent<Canvas>().GetComponentsInChildren<TMP_Text>()
                .Any(label => label.text == "TIMES UP!"), Is.False);
            Assert.That(totals.Find("TimeLeft").GetComponent<TMP_Text>().text, Is.EqualTo("0:00 Left"));
            Assert.That(totals.Find("TotalTeamEarnings").GetComponent<TMP_Text>().text,
                Does.Contain($"${run.Result.FinalEarnings}</color>"));
            yield return new WaitForSecondsRealtime(0.25f);
            Assert.That(FadeHandler.IsTransitioning, Is.False);
            Assert.That(breakdown.Find("QuotaMetRow/QuotaStatus").GetComponent<TMP_Text>().text, Is.EqualTo("Missed Quota"));
            Assert.That(breakdown.Find("OutOfTimeRow").gameObject.activeSelf, Is.True);
            Assert.That(breakdown.Find("UndetectedRow").gameObject.activeSelf, Is.False);
            Assert.That(breakdown.Find("NoTacklesRow").gameObject.activeSelf, Is.False);
            Assert.That(breakdown.GetComponentInParent<ScrollRect>().verticalNormalizedPosition, Is.EqualTo(0f).Within(0.01f));
            for (int i = 0; i < players.Length; i++)
            {
                var head = card.Find($"CurrentPlayersRow/Player{i + 1}").GetComponent<Image>();
                Assert.That(head.sprite, Is.SameAs(players[i].GetComponent<PlayerCharacter>().MapIcon));
                bool won = i == 1 || i == 3;
                var amount = breakdown.Find($"EarningsRowPerPlayer/TotalEarnings{i + 1}/Value").GetComponent<TMP_Text>();
                Assert.That(amount.text, Is.EqualTo(won ? $"${frog.SellValue}" : "$0"));
                Assert.That(amount.rectTransform.anchoredPosition.y > 0f, Is.EqualTo(won));
                var detected = breakdown.Find($"TimesDetectedRowPerPlayer/TimesDetected{i + 1}/Value").GetComponent<TMP_Text>();
                Assert.That(detected.text, Is.EqualTo(i == 0 ? "1" : "0"));
                Assert.That(detected.rectTransform.anchoredPosition.y > 0f, Is.EqualTo(i != 0));
                var tackled = breakdown.Find("TimesTackledPerPlayer").GetChild(i + 1).GetComponentInChildren<TMP_Text>();
                Assert.That(tackled.text, Is.EqualTo(i == 1 ? "1" : "0"));
                Assert.That(tackled.rectTransform.anchoredPosition.y > 0f, Is.EqualTo(i != 1));
                foreach (FrogRarity rarity in System.Enum.GetValues(typeof(FrogRarity)))
                {
                    var number = breakdown.Find($"{rarity}FrogsCollectedRowPerPlayer/FrogsCollected{i + 1}/Value").GetComponent<TMP_Text>();
                    bool deposited = won && rarity == frog.Data.rarity;
                    Assert.That(number.text, Is.EqualTo(deposited ? "1" : "0"));
                    Assert.That(number.rectTransform.anchoredPosition.y > 0f, Is.EqualTo(deposited));
                    Assert.That(number.transform.parent.position.x, Is.EqualTo(head.transform.position.x).Within(0.1f));
                }
            }
        }
        finally
        {
            foreach (var pad in pads) if (pad != null) InputSystem.RemoveDevice(pad);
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
                float expectedWidth = size switch { LevelSize.Small => 51f, LevelSize.Large => 63f, _ => 57f };
                Assert.That(bounds.size.x, Is.EqualTo(expectedWidth));
                Assert.That(bounds.size.y, Is.EqualTo(expectedWidth));
                var serializedLevel = new SerializedObject(level);
                var groundMap = (Tilemap)serializedLevel.FindProperty("ground").objectReferenceValue;
                var waterMap = (Tilemap)serializedLevel.FindProperty("water").objectReferenceValue;
                var cells = groundMap.cellBounds;
                for (int x = cells.xMin - 1; x <= cells.xMax; x++)
                    for (int y = cells.yMin - 1; y <= cells.yMax; y++)
                    {
                        var cell = new Vector3Int(x, y, 0);
                        if (cells.Contains(cell)) continue;
                        var edge = new Vector3Int(Mathf.Clamp(x, cells.xMin, cells.xMax - 1),
                            Mathf.Clamp(y, cells.yMin, cells.yMax - 1), 0);
                        Assert.That(waterMap.GetTile(cell), Is.SameAs(waterMap.GetTile(edge)),
                            $"Water should continue one tile beyond {preset} {size} at {cell}.");
                    }
                Assert.That(area, Is.GreaterThan(previousArea));
                previousArea = area;
            }
        }
    }

    [UnityTest]
    public IEnumerator GeneratedRunsHaveConnectedHabitatsAndOpenCrossings()
    {
        foreach (var (preset, habitats, posts, exits, crossings) in new[]
        {
            (LevelPreset.Riverbend, 4, 2, 2, 2),
            (LevelPreset.DenseForest, 4, 2, 2, 0),
            (LevelPreset.Islands, 4, 2, 2, 0)
        })
        {
            ProceduralLevel.SelectNextPreset(preset);
            yield return SceneManager.LoadSceneAsync(ProceduralLevel.ScenePath);
            yield return null;
            var level = Object.FindFirstObjectByType<ProceduralLevel>();
            Assert.That(level.Preset, Is.EqualTo(preset));
            Assert.That(level.RoutesConnected, Is.True, $"{preset}, seed {level.Seed}");
            var levelSettings = new SerializedObject(level);
            var hedgeMap = (Tilemap)levelSettings.FindProperty("hedges").objectReferenceValue;
            var fenceMap = (Tilemap)levelSettings.FindProperty("fences").objectReferenceValue;
            int hedgeCells = hedgeMap.GetTilesBlock(hedgeMap.cellBounds).Count(tile => tile != null);
            int fenceCells = fenceMap.GetTilesBlock(fenceMap.cellBounds).Count(tile => tile != null);
            Assert.That(hedgeCells, Is.GreaterThan(fenceCells), "Hedges remain the main maze walls, with fence details along paths.");
            var areas = Object.FindObjectsByType<FrogWanderArea>(FindObjectsSortMode.None);
            Assert.That(areas.Length, Is.EqualTo(habitats));
            Assert.That(areas.Count(a => a.Rarity == FrogRarity.Common), Is.GreaterThanOrEqualTo((habitats + 1) / 2));
            Assert.That(areas.Select(a => a.Bounds.size).Distinct().Count(), Is.GreaterThan(1));
            Assert.That(StealthEnemyAI.ActiveEnemies.Count, Is.GreaterThanOrEqualTo(habitats * 2 + crossings));
            foreach (var area in areas)
            {
                Assert.That(area.Bounds.size.x, Is.InRange(2f, 4f));
                Assert.That(area.Bounds.size.y, Is.InRange(2f, 4f));
                var population = FrogWander.ActiveFrogs.Where(f => f.WanderArea == area)
                    .Select(f => f.GetComponent<Frog>()).ToArray();
                var range = FrogWanderArea.PopulationRange(area.Rarity);
                Assert.That(population.Length, Is.InRange(range.Min, range.Max));
                Assert.That(population.Any(f => f.Data.rarity == area.Rarity), Is.True);
                Assert.That(population.Sum(f => f.SellValue), Is.EqualTo(area.PopulationValue));
                foreach (var frog in population)
                {
                    var wanderer = frog.GetComponent<FrogWander>();
                    var body = frog.GetComponent<Rigidbody2D>();
                    var hits = Physics2D.OverlapBoxAll(body.position + wanderer.GroundColliderOffset,
                        wanderer.GroundExtents * 2f - Vector2.one * 0.02f, 0f);
                    Assert.That(hits.Any(c => c is CompositeCollider2D || c is TilemapCollider2D), Is.False,
                        $"Frog spawned inside habitat scenery in {level.Seed}");
                }
            }
            Assert.That(Object.FindObjectsByType<Mailbox>(FindObjectsSortMode.None).Length, Is.EqualTo(posts));
            Assert.That(Object.FindObjectsByType<ManholeExit>(FindObjectsSortMode.None).Length, Is.EqualTo(exits));
            Assert.That(FrogWander.ActiveFrogs.Count, Is.InRange(habitats * 3, habitats * 8));
            int expectedSentries = areas.Sum(a => (int)a.Rarity + 1);
            Assert.That(StealthEnemyAI.ActiveEnemies.Count(e => e.CurrentState == StealthEnemyAI.State.Guarding),
                Is.EqualTo(expectedSentries));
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
            var waterMap = (Tilemap)levelSettings.FindProperty("water").objectReferenceValue;
            if (preset == LevelPreset.DenseForest)
            {
                Assert.That(centers, Is.Zero);
                Assert.That(waterMap.GetUsedTilesCount(), Is.Zero);
                Assert.That(deck.GetUsedTilesCount(), Is.Zero);
            }
            else if (preset == LevelPreset.Islands)
            {
                Assert.That(centers, Is.GreaterThan(0));
                Assert.That(waterMap.GetUsedTilesCount(), Is.GreaterThan(0));
                Assert.That(deck.GetTilesBlock(deck.cellBounds).Where(tile => tile != null)
                    .All(tile => tile.name == "HorizontalBridgeTiles" || tile.name == "VerticalBridgeTiles"), Is.True);
            }
            else Assert.That(centers, Is.EqualTo(crossings * 7));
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
            PlayerPrefs.SetInt(keys[2], 3);
            yield return SceneManager.LoadSceneAsync("Hub");
            yield return null;
            var expected = new[]
            {
                (species[0].id, FrogSize.Small), (species[1].id, FrogSize.Large),
                (species[2].id, FrogSize.Small), (species[2].id, FrogSize.Large)
            };
            Assert.That(FrogWander.ActiveFrogs.Select(f => (f.GetComponent<Frog>().Data.id, f.GetComponent<Frog>().Size)),
                Is.EquivalentTo(expected));
            yield return SceneManager.LoadSceneAsync("Hub");
            yield return null;
            Assert.That(FrogWander.ActiveFrogs.Select(f => (f.GetComponent<Frog>().Data.id, f.GetComponent<Frog>().Size)),
                Is.EquivalentTo(expected), "Both variants must survive reloading without duplicates.");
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
    public IEnumerator HubRetainsBothSizesRegardlessOfCaptureOrder()
    {
        var smallPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Frogs/SmallFrog.prefab");
        var largePrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Frogs/LargeFrog.prefab");
        var species = smallPrefab.GetComponent<Frog>().Data;
        string key = "CollectedFrog." + species.id;
        bool hadSaved = PlayerPrefs.HasKey(key);
        int previous = PlayerPrefs.GetInt(key);
        var record = typeof(GameSession).GetMethod("RecordFrogCapture",
            System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
        try
        {
            foreach (bool largeFirst in new[] { false, true })
            {
                PlayerPrefs.DeleteKey(key);
                yield return SceneManager.LoadSceneAsync("Hub");
                yield return null;
                GameSession.instance.BeginRun(300f);
                var small = Object.Instantiate(smallPrefab).GetComponent<Frog>();
                var large = Object.Instantiate(largePrefab).GetComponent<Frog>();
                large.Data = species;
                record.Invoke(null, new object[] { largeFirst ? large : small });
                Assert.That(PlayerPrefs.GetInt(key), Is.EqualTo(largeFirst ? 2 : 1));
                record.Invoke(null, new object[] { largeFirst ? small : large });
                record.Invoke(null, new object[] { small });
                record.Invoke(null, new object[] { large });
                Assert.That(PlayerPrefs.GetInt(key), Is.EqualTo(3));
                Object.Destroy(small.gameObject);
                Object.Destroy(large.gameObject);
                yield return SceneManager.LoadSceneAsync("Hub");
                yield return null;
                Assert.That(FrogWander.ActiveFrogs.Select(f => f.GetComponent<Frog>())
                    .Where(f => f.Data.id == species.id).Select(f => f.Size),
                    Is.EquivalentTo(new[] { FrogSize.Small, FrogSize.Large }));
            }
        }
        finally
        {
            if (hadSaved) PlayerPrefs.SetInt(key, previous);
            else PlayerPrefs.DeleteKey(key);
            PlayerPrefs.Save();
        }
    }

    [UnityTest]
    public IEnumerator TimeoutBanksMailboxEarningsAndReturnsToHub()
    {
        var pad = InputSystem.AddDevice<Gamepad>();
        const string key = "BankedMoney";
        bool hadBalance = PlayerPrefs.HasKey(key);
        int balance = PlayerPrefs.GetInt(key);
        try
        {
            PlayerPrefs.SetInt(key, 20);
            var load = SceneManager.LoadSceneAsync("LevelLoader");
            while (!load.isDone) yield return null;
            var session = GameSession.instance;
            session.BeginRun(300f);
            yield return null;
            var player = PlayerInputManager.instance.JoinPlayer(pairWithDevice: pad);
            var carrier = player.GetComponent<PlayerFrogCarry>();
            var frog = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Frogs/SmallFrog.prefab"));
            var wander = frog.GetComponent<FrogWander>();
            var data = frog.GetComponent<Frog>();
            int sale = data.SellValue;
            var run = session.CurrentRun;
            Assert.That(run.Quota, Is.GreaterThan(sale));
            var mailbox = Object.FindFirstObjectByType<Mailbox>();
            Assert.That(mailbox, Is.Not.Null);
            Assert.That(wander.TryCarry(player.transform, carrier), Is.True);
            var tryDeposit = typeof(FrogWander).GetMethod("TryDeposit",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            Assert.That(tryDeposit.Invoke(wander, new object[] { mailbox, carrier }), Is.True);
            Assert.That(run.MoneyEarned, Is.Zero);
            run.remainingTime = 0.01f;

            float deadline = Time.realtimeSinceStartup + 8f;
            var hud = Object.FindFirstObjectByType<RunUIManager>();
            Assert.That(hud, Is.Not.Null);
            while (!FadeHandler.IsTransitioning && Time.realtimeSinceStartup < deadline &&
                !hud.GetComponentsInChildren<TMP_Text>().Any(label => label.text == "TIMES UP!"))
                yield return null;
            Assert.That(FadeHandler.IsTransitioning, Is.False);
            Assert.That(hud.GetComponentsInChildren<TMP_Text>().Any(label => label.text == "TIMES UP!"), Is.True);
            Assert.That(hud.GetComponentsInChildren<TMP_Text>().Any(label => label.text == "0:00"), Is.True);

            while (run.Result == null && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(run.Result, Is.Not.Null);
            Assert.That(run.Result.Players.Single().Coins, Is.EqualTo(sale));
            var scroll = Object.FindFirstObjectByType<RunResultsPanel>().GetComponentInChildren<ScrollRect>();
            deadline = Time.realtimeSinceStartup + 15f;
            while (!scroll.enabled && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(scroll.content.anchoredPosition.y, Is.GreaterThan(0f));
            Assert.That(scroll.verticalNormalizedPosition, Is.EqualTo(0f).Within(0.01f));
            Assert.That(scroll.content.Find("UndetectedRow/StatusText").GetComponent<TMP_Text>().text, Is.EqualTo("Undetected!"));
            Assert.That(scroll.content.Find("NoTacklesRow").gameObject.activeSelf, Is.True);
            var submit = player.actions.FindAction("UI/Submit").controls.OfType<ButtonControl>().First(c => c.device == pad);
            yield return null;
            SendButton(pad, submit, 1f);
            yield return null;
            SendButton(pad, submit, 0f);
            yield return null;
            Assert.That(GameSession.BankedMoney, Is.EqualTo(20));
            Assert.That(FadeHandler.IsTransitioning, Is.False);
            SendButton(pad, submit, 1f);
            yield return null;
            SendButton(pad, submit, 0f);

            while ((SceneManager.GetActiveScene().name != "Hub" || FadeHandler.IsTransitioning) &&
                Time.realtimeSinceStartup < deadline)
                yield return null;

            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo("Hub"));
            Assert.That(GameSession.instance.CurrentRun, Is.Null);
            Assert.That(run.Result.TimedOut, Is.True);
            Assert.That(run.Result.QuotaPenaltyPercent, Is.EqualTo(25));
            Assert.That(run.Result.TimePenaltyPercent, Is.EqualTo(25));
            Assert.That(run.Result.PayoutPercent, Is.EqualTo(100));
            Assert.That(run.Result.FinalEarnings, Is.EqualTo(sale));
            Assert.That(GameSession.BankedMoney, Is.EqualTo(20 + sale));
            Assert.That(GameSession.instance.LastRunResult, Is.SameAs(run.Result));
            Assert.That(run.MoneyEarned, Is.EqualTo(sale));
            Assert.That(run.frogsCaught, Is.EqualTo(1));
            Assert.That(run.remainingTime, Is.GreaterThan(0f), "A pending frog's time bonus must not undo the timeout penalty.");
            var complete = typeof(GameSession).GetMethod("CompleteRun",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            complete.Invoke(session, new object[] { run, false });
            Assert.That(GameSession.BankedMoney, Is.EqualTo(20 + sale), "Repeated completion must not pay twice.");
        }
        finally
        {
            InputSystem.RemoveDevice(pad);
            if (hadBalance) PlayerPrefs.SetInt(key, balance);
            else PlayerPrefs.DeleteKey(key);
            PlayerPrefs.Save();
        }
    }
}

public class PathFenceShapeTests
{
    [Test]
    public void ExtractionPrefabHasOnlyYesAndNoWithMatchingTypography()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/ExtractionMenu.prefab");
        Assert.That(prefab, Is.Not.Null);
        Assert.That(prefab.GetComponent<PauseMenu>().IsExtractionMenu, Is.True);
        var rows = prefab.GetComponentsInChildren<PauseMenuItem>(true);
        Assert.That(rows.Select(row => row.Option), Is.EquivalentTo(new[] { PauseMenuOption.EndRun, PauseMenuOption.Resume }));
        var yes = rows.First(row => row.Option == PauseMenuOption.EndRun).GetComponent<TMP_Text>();
        var no = rows.First(row => row.Option == PauseMenuOption.Resume).GetComponent<TMP_Text>();
        Assert.That(yes.text, Is.EqualTo("Yes"));
        Assert.That(no.text, Is.EqualTo("No"));
        Assert.That(yes.font, Is.SameAs(no.font));
        Assert.That(yes.fontSharedMaterial, Is.SameAs(no.fontSharedMaterial));
        Assert.That(yes.fontSize, Is.EqualTo(no.fontSize));
        Assert.That(yes.rectTransform.sizeDelta.y, Is.EqualTo(no.rectTransform.sizeDelta.y));
        Assert.That(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/PauseMenu.prefab")
            .GetComponent<PauseMenu>().IsExtractionMenu, Is.False);
    }

    [Test]
    public void PathWidthPassNarrowsOverlapsWhileKeepingEntrancesAndJunctionsConnected()
    {
        var paths = new System.Collections.Generic.HashSet<(int, int)>();
        for (int along = -14; along <= 14; along++)
            for (int across = -4; across <= 4; across++)
            {
                paths.Add((along, across));
                paths.Add((across, along));
            }
        var original = new System.Collections.Generic.HashSet<(int, int)>(paths);
        var anchors = new System.Collections.Generic.HashSet<(int, int)>
            { (-14, 0), (14, 0), (0, -14), (0, 14) };
        var planner = typeof(ProceduralLevel).Assembly.GetType("RiverLevelPlan");
        planner.GetMethod("NarrowPaths", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)
            .Invoke(null, new object[] { paths, anchors });
        Assert.That(paths.IsSubsetOf(original), Is.True);
        Assert.That(anchors.IsSubsetOf(paths), Is.True);
        Assert.That(paths.Count(p => p.Item1 == 10), Is.LessThanOrEqualTo(4));
        Assert.That(paths.Count(p => p.Item2 == 10), Is.LessThanOrEqualTo(4));
        var visited = new System.Collections.Generic.HashSet<(int, int)> { (-14, 0) };
        var queue = new System.Collections.Generic.Queue<(int x, int y)>();
        queue.Enqueue((-14, 0));
        while (queue.Count > 0)
        {
            var p = queue.Dequeue();
            foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
            {
                var next = (p.x + dx, p.y + dy);
                if (paths.Contains(next) && visited.Add(next)) queue.Enqueue(next);
            }
        }
        Assert.That(visited.SetEquals(paths), Is.True, "The narrowed paths must retain every branch.");
    }

    [TestCase(0f, false)]
    [TestCase(1f, true)]
    public void LegendaryZonesCanSpawnAtEverySizeAndPreset(float chance, bool expected)
    {
        var planner = typeof(ProceduralLevel).Assembly.GetType("RiverLevelPlan");
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        foreach (LevelSize size in System.Enum.GetValues(typeof(LevelSize)))
            foreach (LevelPreset preset in System.Enum.GetValues(typeof(LevelPreset)))
                for (int seed = 0; seed < 10; seed++)
                {
                    var settings = new RiverSettings { legendaryZoneChance = chance };
                    var plan = System.Activator.CreateInstance(planner, flags, null,
                        new object[] { settings, seed, size, preset }, null);
                    var habitats = (System.Collections.Generic.List<((int, int), FrogRarity rarity, (int, int))>)
                        planner.GetField("Habitats", flags).GetValue(plan);
                    Assert.That(habitats.Any(h => h.rarity == FrogRarity.Legendary), Is.EqualTo(expected),
                        $"{preset}, {size}, seed {seed}");
                }
    }

    [Test]
    public void ProceduralMailboxesAndManholesKeepTheirDistance()
    {
        var planner = typeof(ProceduralLevel).Assembly.GetType("RiverLevelPlan");
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        foreach (LevelSize size in System.Enum.GetValues(typeof(LevelSize)))
            foreach (LevelPreset preset in System.Enum.GetValues(typeof(LevelPreset)))
                foreach (int count in new[] { 2, 4 })
                    for (int seed = 0; seed < 8; seed++)
                    {
                        var settings = new RiverSettings { mailboxes = count, manholes = count };
                        var plan = System.Activator.CreateInstance(planner, flags, null,
                            new object[] { settings, seed, size, preset }, null);
                        int minimum = count == 4 ? 12 : size switch { LevelSize.Small => 18, LevelSize.Large => 23, _ => 21 };
                        foreach (string kind in new[] { "Mailboxes", "Manholes" })
                        {
                            var points = (System.Collections.Generic.List<(int x, int y)>)planner.GetField(kind, flags).GetValue(plan);
                            string scenario = $"{kind}, {size} {preset}, seed {seed}, requested {count}";
                            Assert.That(points.Count, Is.EqualTo(count), scenario);
                            for (int i = 0; i < points.Count; i++)
                                for (int j = 0; j < i; j++)
                                {
                                    int dx = points[i].x - points[j].x;
                                    int dy = points[i].y - points[j].y;
                                    Assert.That(dx * dx + dy * dy, Is.GreaterThanOrEqualTo(minimum * minimum), scenario);
                                }
                        }
                    }
    }

    [Test]
    public void CompactPresetsShareBoundsAndIslandNoiseProducesTwoOrThreeConnectedBodies()
    {
        var planner = typeof(ProceduralLevel).Assembly.GetType("RiverLevelPlan");
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        object Field(object plan, string name) => planner.GetField(name, flags).GetValue(plan);
        foreach (LevelSize size in System.Enum.GetValues(typeof(LevelSize)))
            foreach (LevelPreset preset in System.Enum.GetValues(typeof(LevelPreset)))
                for (int seed = 0; seed < 20; seed++)
                {
                    var plan = System.Activator.CreateInstance(planner, flags, null,
                        new object[] { new RiverSettings(), seed, size, preset }, null);
                    int expectedHalf = size switch { LevelSize.Small => 25, LevelSize.Large => 31, _ => 28 };
                    Assert.That(Field(plan, "HalfWidth"), Is.EqualTo(expectedHalf));
                    Assert.That(Field(plan, "HalfLength"), Is.EqualTo(expectedHalf));
                    var water = (System.Collections.Generic.HashSet<(int, int)>)Field(plan, "Water");
                    var deck = (System.Collections.Generic.HashSet<(int, int)>)Field(plan, "Deck");
                    if (preset == LevelPreset.DenseForest)
                    {
                        Assert.That(water, Is.Empty);
                        Assert.That(deck, Is.Empty);
                        var links = (System.Collections.ICollection)Field(plan, "PathLinks");
                        Assert.That(links.Count, Is.GreaterThan(size == LevelSize.Small ? 3 : 5), "The forest needs alternate paths between clearings.");
                    }
                    if (preset != LevelPreset.Islands) continue;
                    var remaining = new System.Collections.Generic.HashSet<(int, int)>(
                        (System.Collections.Generic.HashSet<(int, int)>)Field(plan, "IslandLand"));
                    int bodies = 0;
                    while (remaining.Count > 0)
                    {
                        bodies++;
                        var queue = new System.Collections.Generic.Queue<(int x, int y)>();
                        var first = remaining.First();
                        remaining.Remove(first);
                        queue.Enqueue(first);
                        int area = 0;
                        while (queue.Count > 0)
                        {
                            var p = queue.Dequeue();
                            area++;
                            foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                            {
                                var next = (p.x + dx, p.y + dy);
                                if (remaining.Remove(next)) queue.Enqueue(next);
                            }
                        }
                        Assert.That(area, Is.GreaterThan(150), $"Tiny island: {size}, seed {seed}");
                    }
                    Assert.That(bodies, Is.InRange(2, 3), $"{size}, seed {seed}");
                    Assert.That(deck, Is.Not.Empty);
                }
    }

    private static bool Accepts(params (int, int)[] chain)
    {
        var planner = typeof(ProceduralLevel).Assembly.GetType("RiverLevelPlan");
        var method = planner.GetMethod("MostlyStraightFence",
            System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
        return (bool)method.Invoke(null, new object[] { chain });
    }

    [Test]
    public void PathFencesAllowStraightEdgesAndGentleStepsButRejectCornersAndHairpins()
    {
        Assert.That(Accepts((0, 0), (1, 0), (2, 0), (3, 0), (4, 0), (5, 0), (6, 0), (7, 0)), Is.True);
        Assert.That(Accepts((0, 0), (1, 0), (2, 0), (3, 0), (4, 0), (4, 1), (5, 1), (6, 1), (7, 1)), Is.True);
        Assert.That(Accepts((0, 0), (1, 0), (2, 0), (3, 0), (3, 1), (3, 2), (3, 3)), Is.False);
        Assert.That(Accepts((0, 0), (1, 0), (2, 0), (3, 0), (3, 1), (2, 1), (1, 1), (0, 1)), Is.False);
    }
}
