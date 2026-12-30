using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

public class OutfitPodiumTests
{
    private PlayerInput first, second;
    private Gamepad firstPad, secondPad;
    private OutfitPodium podium;
    private Camera firstCamera, secondCamera;
    private InputSettings.BackgroundBehavior previousBackground;
    private InputSettings.EditorInputBehaviorInPlayMode previousRouting;
    private bool previousRunInBackground;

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
        foreach (var enemy in Object.FindObjectsByType<StealthEnemyAI>(FindObjectsSortMode.None)) enemy.enabled = false;
        first = PlayerInputManager.instance.JoinPlayer(pairWithDevice: firstPad);
        second = PlayerInputManager.instance.JoinPlayer(pairWithDevice: secondPad);
        first.transform.position = new Vector3(100f, 99.25f);
        second.transform.position = new Vector3(105f, 99.25f);
        // An empty area isolates the podium from level scenery and other interaction priorities.
        podium = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/OutfitPodium.prefab"),
            new Vector3(100f, 100f), Quaternion.identity).GetComponent<OutfitPodium>();
        Assert.That(podium, Is.Not.Null, "The actual podium prefab must carry its interaction component.");
        var rig = Object.FindFirstObjectByType<LevelCameraRig>();
        const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
        firstCamera = (Camera)typeof(LevelCameraRig).GetField("primaryCamera", fields).GetValue(rig);
        secondCamera = (Camera)typeof(LevelCameraRig).GetField("secondaryCamera", fields).GetValue(rig);
        Physics2D.SyncTransforms();
        yield return null;
        yield return null;
    }

    [UnityTearDown]
    public IEnumerator TearDown()
    {
        if (podium != null) podium.enabled = false;
        if (firstPad != null && firstPad.added) InputSystem.RemoveDevice(firstPad);
        if (secondPad != null && secondPad.added) InputSystem.RemoveDevice(secondPad);
        InputSystem.settings.backgroundBehavior = previousBackground;
        InputSystem.settings.editorInputBehaviorInPlayMode = previousRouting;
        Application.runInBackground = previousRunInBackground;
        yield return new ExitPlayMode();
    }

    [UnityTest]
    public IEnumerator InspectionFocusAndCancelBelongToTheInteractingPlayer()
    {
        var enabledBefore = first.actions.Where(action => action.enabled).ToArray();
        float originalZoom = firstCamera.orthographicSize;
        float otherZoom = secondCamera.orthographicSize;
        Vector3 start = first.transform.position;
        yield return Press(first, "Player/Interact", firstPad);
        Assert.That(OutfitPodium.IsInspecting(first), Is.True);
        Assert.That(OutfitPodium.IsInspecting(second), Is.False);
        yield return Wait(2.2f);
        Assert.That(firstCamera.orthographicSize, Is.LessThan(originalZoom));
        Assert.That(secondCamera.orthographicSize, Is.EqualTo(otherZoom).Within(0.01f));
        var outfit = podium.transform.Find("Outfit").GetComponent<SpriteRenderer>();
        Assert.That(Vector2.Distance(firstCamera.transform.position, outfit.bounds.center), Is.LessThan(0.3f));
        Assert.That(Vector2.Distance(start, first.transform.position), Is.GreaterThan(0.1f), "The player should walk clear of the outfit.");
        Assert.That(Time.timeScale, Is.EqualTo(1f));

        yield return Press(second, "UI/Cancel", secondPad);
        Assert.That(OutfitPodium.IsInspecting(first), Is.True, "Another controller cannot close this view.");
        var cancel = BoundButton(first, "UI/Cancel", firstPad);
        Write(cancel, 1f);
        yield return null;
        yield return null;
        Assert.That(OutfitPodium.IsInspecting(first), Is.False);
        Assert.That(first.GetComponent<Movement>().IsAttacking, Is.False);
        Assert.That(PauseMenu.IsOpen, Is.False, "Cancel must not also open Pause.");
        Assert.That(PlayerMapOverlay.IsOpen(first), Is.False);
        Write(cancel, 0f);
        yield return Wait(1.6f);
        Assert.That(firstCamera.orthographicSize, Is.EqualTo(originalZoom).Within(0.01f));
        CollectionAssert.AreEquivalent(enabledBefore, first.actions.Where(action => action.enabled).ToArray());
    }

    [UnityTest]
    public IEnumerator BothPlayersCanInspectAndRemovingPodiumRestoresTheirCameras()
    {
        second.transform.position = new Vector3(100.7f, 100f);
        Physics2D.SyncTransforms();
        float originalFirst = firstCamera.orthographicSize;
        float originalSecond = secondCamera.orthographicSize;
        yield return Press(first, "Player/Interact", firstPad);
        yield return Press(second, "Player/Interact", secondPad);
        Assert.That(OutfitPodium.IsInspecting(first) && OutfitPodium.IsInspecting(second), Is.True);
        yield return Wait(0.5f);
        Assert.That(secondCamera.orthographicSize, Is.LessThan(originalSecond));
        podium.enabled = false;
        yield return Wait(1.6f);
        Assert.That(OutfitPodium.IsInspecting(first) || OutfitPodium.IsInspecting(second), Is.False);
        Assert.That(firstCamera.orthographicSize, Is.EqualTo(originalFirst).Within(0.01f));
        Assert.That(secondCamera.orthographicSize, Is.EqualTo(originalSecond).Within(0.01f));
    }

    [UnityTest]
    public IEnumerator WallBlocksInteractionAndSideApproachDoesNotForceAStepBack()
    {
        var wall = new GameObject("Podium Test Wall", typeof(BoxCollider2D));
        wall.transform.position = new Vector3(100f, 99.6f);
        wall.GetComponent<BoxCollider2D>().size = new Vector2(2f, 0.1f);
        Physics2D.SyncTransforms();
        yield return Press(first, "Player/Interact", firstPad);
        Assert.That(OutfitPodium.IsInspecting(first), Is.False);
        Object.Destroy(wall);
        first.transform.position = new Vector3(101.15f, 100f);
        Physics2D.SyncTransforms();
        yield return null;
        Vector3 start = first.transform.position;
        yield return Press(first, "Player/Interact", firstPad);
        Assert.That(OutfitPodium.IsInspecting(first), Is.True);
        var move = first.actions.FindAction("Player/Move").controls.OfType<StickControl>().First(control => control.device == firstPad);
        Write(move, Vector2.up);
        yield return Wait(0.5f);
        Assert.That(Vector2.Distance(start, first.transform.position), Is.LessThan(0.04f));
        Write(move, Vector2.zero);
        InputSystem.RemoveDevice(firstPad);
        yield return null;
        yield return null;
        Assert.That(OutfitPodium.IsInspecting(first), Is.False);
    }

    [UnityTest]
    public IEnumerator BuyingSpendsHubMoneyAndRestocksWithoutEndingInspection()
    {
        const string moneyKey = "BankedMoney";
        var character = first.GetComponent<PlayerCharacter>();
        var outfits = new SerializedObject(character).FindProperty("outfits");
        var shopOutfits = Enumerable.Range(0, outfits.arraySize)
            .Select(i => (OutfitData)outfits.GetArrayElementAtIndex(i).objectReferenceValue)
            .Where(outfit => outfit != null && outfit.character == character.Data.characterId &&
                outfit.controller != null && outfit.podiumSprite != null &&
                outfit.outfitId != "nina-standard" && outfit.outfitId != "jeremiah-standard").ToArray();
        var keys = shopOutfits.Select(outfit => "outfits.unlocked." + outfit.outfitId).ToArray();
        Assert.That(keys.Length, Is.GreaterThanOrEqualTo(2));
        var original = keys.Append(moneyKey).ToDictionary(key => key,
            key => PlayerPrefs.HasKey(key) ? (int?)PlayerPrefs.GetInt(key) : null);
        int firstOriginalPrice = shopOutfits[0].price;
        int secondOriginalPrice = shopOutfits[1].price;

        try
        {
            shopOutfits[0].price = 350;
            shopOutfits[1].price = 650;
            for (int i = 0; i < keys.Length; i++)
                if (i < 2) PlayerPrefs.DeleteKey(keys[i]);
                else PlayerPrefs.SetInt(keys[i], 1);

            var position = podium.transform.position;
            podium.gameObject.SetActive(false);
            Object.Destroy(podium.gameObject);
            podium = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/OutfitPodium.prefab"),
                position, Quaternion.identity).GetComponent<OutfitPodium>();
            var podiumSettings = new SerializedObject(podium);
            podiumSettings.FindProperty("showLockedOutfit").boolValue = true;
            podiumSettings.FindProperty("displayCharacter").enumValueIndex = (int)character.Data.characterId;
            podiumSettings.ApplyModifiedPropertiesWithoutUndo();
            Physics2D.SyncTransforms();
            yield return null;

            var display = podium.transform.Find("Outfit").GetComponent<SpriteRenderer>();
            var firstOutfit = display.sprite;
            Assert.That(firstOutfit, Is.Not.Null);
            int total = shopOutfits[0].price + shopOutfits[1].price;
            int price = shopOutfits.Single(outfit => outfit.podiumSprite == firstOutfit).price;
            PlayerPrefs.SetInt(moneyKey, price - 1);
            float originalZoom = firstCamera.orthographicSize;
            yield return Press(first, "Player/Interact", firstPad);
            yield return Wait(0.6f);
            Assert.That(OutfitPodium.IsInspecting(first), Is.True);
            var popup = Object.FindFirstObjectByType<OutfitPurchasePopup>();
            Assert.That(popup, Is.Not.Null);
            var cost = popup.GetComponentsInChildren<TMPro.TMP_Text>().Single(text => text.text == $"${price}");
            Assert.That((Color32)cost.color, Is.EqualTo(new Color32(0xe8, 0x3b, 0x3b, 255)));

            yield return Press(first, "Player/Jump", firstPad);
            Assert.That(GameSession.BankedMoney, Is.EqualTo(price - 1));
            Assert.That(display.sprite, Is.SameAs(firstOutfit));
            Assert.That(keys.Take(2).Count(PlayerPrefs.HasKey), Is.Zero);

            PlayerPrefs.SetInt(moneyKey, total);
            yield return null;
            Assert.That((Color32)cost.color, Is.EqualTo(new Color32(0xfb, 0xb9, 0x54, 255)));
            yield return Press(first, "Player/Jump", firstPad);
            Assert.That(GameSession.BankedMoney, Is.EqualTo(total - price));
            Assert.That(keys.Take(2).Count(PlayerPrefs.HasKey), Is.EqualTo(1));
            var smoke = podium.transform.Find("Big Smoke Puff");
            Assert.That(smoke, Is.Not.Null);
            Vector3 smokeSize = smoke.lossyScale;
            yield return Wait(1.1f);
            Assert.That(display.sprite, Is.Not.Null.And.Not.SameAs(firstOutfit));
            Assert.That(cost.text, Is.EqualTo($"${total - price}"));
            Assert.That(popup.GetComponent<CanvasGroup>().alpha, Is.EqualTo(1f));
            Assert.That(OutfitPodium.IsInspecting(first), Is.True);
            Assert.That(firstCamera.orthographicSize, Is.LessThan(originalZoom));

            yield return Press(first, "Player/Jump", firstPad);
            Assert.That(podium.transform.Find("Big Smoke Puff").lossyScale, Is.EqualTo(smokeSize));
            yield return Wait(2.0f);
            Assert.That(GameSession.BankedMoney, Is.Zero);
            Assert.That(keys.Take(2).Count(PlayerPrefs.HasKey), Is.EqualTo(2));
            Assert.That(display.sprite, Is.Null);
            Assert.That(popup == null, Is.True);
            Assert.That(OutfitPodium.IsInspecting(first), Is.False);
            Assert.That(firstCamera.orthographicSize, Is.EqualTo(originalZoom).Within(0.01f));
        }
        finally
        {
            shopOutfits[0].price = firstOriginalPrice;
            shopOutfits[1].price = secondOriginalPrice;
            foreach (var (key, value) in original)
                if (value.HasValue) PlayerPrefs.SetInt(key, value.Value);
                else PlayerPrefs.DeleteKey(key);
            PlayerPrefs.Save();
        }
    }

    private static IEnumerator Wait(float duration)
    {
        float until = Time.realtimeSinceStartup + duration;
        while (Time.realtimeSinceStartup < until) yield return null;
    }

    private static ButtonControl BoundButton(PlayerInput player, string action, InputDevice device) =>
        player.actions.FindAction(action).controls.OfType<ButtonControl>().First(control => control.device == device);

    private static IEnumerator Press(PlayerInput player, string action, InputDevice device)
    {
        var button = BoundButton(player, action, device);
        bool enabled = player.actions.FindAction(action).enabled;
        player.actions.FindAction(action).Enable();
        Write(button, 1f);
        yield return null;
        yield return null;
        Write(button, 0f);
        yield return null;
        yield return null;
        if (!enabled) player.actions.FindAction(action).Disable();
    }

    private static void Write<T>(InputControl<T> control, T value) where T : struct
    {
        using (StateEvent.From(control.device, out var inputEvent))
        {
            control.WriteValueIntoEvent(value, inputEvent);
            InputSystem.QueueEvent(inputEvent);
        }
    }
}
