using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

public class NewToadPopupTests
{
    [TestCase(FrogRarity.Common, "#c7dcd0")]
    [TestCase(FrogRarity.Uncommon, "#91db69")]
    [TestCase(FrogRarity.Rare, "#8fd3ff")]
    [TestCase(FrogRarity.Legendary, "#fbb954")]
    public void NamesUseTheRequestedRarityColor(FrogRarity rarity, string hex)
    {
        var template = Resources.Load<NewToadPopup>("NewToadPopup");
        Assert.That(template, Is.Not.Null);
        var canvas = new GameObject("Popup test canvas", typeof(Canvas));
        var popup = Object.Instantiate(template, canvas.transform);
        var data = ScriptableObject.CreateInstance<FrogData>();
        try
        {
            data.displayName = "Green Frog";
            data.rarity = rarity;
            typeof(NewToadPopup).GetMethod("Populate", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(popup, new object[] { data, FrogSize.Small, null });
            var label = popup.GetComponentInChildren<TMP_Text>();
            ColorUtility.TryParseHtmlString(hex, out var expected);
            Assert.That((Color32)label.color, Is.EqualTo((Color32)expected));
            Assert.That(label.text, Is.EqualTo("Small Green Toad"));
            Assert.That(popup.GetComponent<RectTransform>().rect.width, Is.GreaterThan(200f));
            var audio = new SerializedObject(Resources.Load<UIAudio>("UIAudio"));
            Assert.That(audio.FindProperty("success").objectReferenceValue.name, Is.EqualTo("Success"));
        }
        finally
        {
            Object.DestroyImmediate(canvas);
            Object.DestroyImmediate(data);
        }
    }
}

public class NewToadDiscoveryTests
{
    private readonly List<FrogData> data = new();
    private Gamepad firstPad, secondPad;
    private PlayerInput first, second;
    private GameObject root;
    private bool previousRunInBackground;
    private InputSettings.BackgroundBehavior previousBackground;
    private InputSettings.EditorInputBehaviorInPlayMode previousRouting;

    [UnitySetUp]
    public IEnumerator SetUp()
    {
        yield return new EnterPlayMode();
        previousRunInBackground = Application.runInBackground;
        previousBackground = InputSystem.settings.backgroundBehavior;
        previousRouting = InputSystem.settings.editorInputBehaviorInPlayMode;
        Application.runInBackground = true;
        InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
        InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
        firstPad = InputSystem.AddDevice<Gamepad>();
        secondPad = InputSystem.AddDevice<Gamepad>();
        yield return SceneManager.LoadSceneAsync("LevelLoader");
        yield return null;
        GameSession.instance.BeginRun(300f);
        first = PlayerInputManager.instance.JoinPlayer(pairWithDevice: firstPad);
        second = PlayerInputManager.instance.JoinPlayer(pairWithDevice: secondPad);
        foreach (var enemy in Object.FindObjectsByType<StealthEnemyAI>(FindObjectsSortMode.None)) enemy.enabled = false;
        root = new GameObject("Toad discovery test objects");
        SetPosition(first, new Vector2(1000f, 1000f));
        SetPosition(second, new Vector2(1010f, 1000f));
        yield return null;
    }

    [UnityTearDown]
    public IEnumerator TearDown()
    {
        foreach (var variety in data)
        {
            PlayerPrefs.DeleteKey("CollectedFrog." + variety.id);
            Object.Destroy(variety);
        }
        data.Clear();
        PlayerPrefs.Save();
        Object.Destroy(root);
        if (firstPad != null && firstPad.added) InputSystem.RemoveDevice(firstPad);
        if (secondPad != null && secondPad.added) InputSystem.RemoveDevice(secondPad);
        Application.runInBackground = previousRunInBackground;
        InputSystem.settings.backgroundBehavior = previousBackground;
        InputSystem.settings.editorInputBehaviorInPlayMode = previousRouting;
        yield return new ExitPlayMode();
    }

    [UnityTest]
    public IEnumerator MailboxDiscoversOnLandingStacksOnlyForDepositorAndDismisses()
    {
        var common = MakeData(FrogRarity.Common);
        var legendary = MakeData(FrogRarity.Legendary);
        var small = MakeFrog(common, "SmallFrog", first);
        var large = MakeFrog(common, "LargeFrog", first);
        var rare = MakeFrog(legendary, "SmallFrog", first);
        yield return null;
        var carry = first.GetComponent<PlayerFrogCarry>();
        for (int i = 0; i < 3; i++) Assert.That(carry.TryPickUpNearest(), Is.True);
        Assert.That(PlayerPrefs.HasKey("CollectedFrog." + common.id), Is.False, "Pickup must not consume the discovery.");
        yield return new WaitForSeconds(0.4f);
        var mailbox = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Mailbox.prefab"),
            first.transform.position + Vector3.down * .75f, Quaternion.identity, root.transform);
        Physics2D.SyncTransforms();
        yield return PressInteract(first, firstPad);
        Assert.That(carry.Count, Is.Zero);
        Assert.That(PlayerPrefs.HasKey("CollectedFrog." + common.id), Is.False, "The throw must land first.");
        foreach (var frog in new[] { small, large, rare })
            frog.transform.Find("Visual").GetComponent<SpriteRenderer>().flipX = true;
        var smallIdle = IdleSprite("smallFrogIdle");
        var largeIdle = IdleSprite("bigFrogIdle");
        yield return new WaitForSecondsRealtime(1.2f);
        Assert.That(PlayerPrefs.GetInt("CollectedFrog." + common.id), Is.EqualTo(3), "Small and large have independent discoveries.");
        var stack = FindStack(first);
        Assert.That(stack, Is.Not.Null);
        var popups = stack.GetComponentsInChildren<NewToadPopup>();
        Assert.That(popups.Length, Is.EqualTo(3));
        var portraits = popups.Select(popup => popup.GetComponentsInChildren<UnityEngine.UI.Image>()
            .Single(image => image.name == "ToadImage")).ToArray();
        Assert.That(portraits.Select(image => image.sprite), Is.EquivalentTo(new[] { smallIdle, largeIdle, smallIdle }));
        Assert.That(portraits.All(image => image.rectTransform.localScale.x > 0f), Is.True);
        Assert.That(FindStack(second), Is.Null);
        var positions = popups.Select(p => ((RectTransform)p.transform.parent).anchoredPosition.y).ToArray();
        Assert.That(positions[1], Is.GreaterThan(positions[0]));
        Assert.That(positions[2], Is.GreaterThan(positions[1]));
        Assert.That(popups.All(p => Vector3.Distance(p.transform.localScale, Vector3.one) < 0.01f), Is.True);
        var rig = Object.FindFirstObjectByType<LevelCameraRig>();
        var getView = typeof(LevelCameraRig).GetMethod("TryGetPlayerView", BindingFlags.Instance | BindingFlags.NonPublic);
        Camera camera = null;
        for (int i = 0; i < 4; i++)
        {
            var args = new object[] { i, null, null };
            if ((bool)getView.Invoke(rig, args) && (PlayerInput)args[2] == first) camera = (Camera)args[1];
        }
        Assert.That(camera, Is.Not.Null);
        Assert.That(((RectTransform)stack).anchorMin, Is.EqualTo(camera.rect.min));
        Assert.That(((RectTransform)stack).anchorMax, Is.EqualTo(camera.rect.max));

        // A different player mailing the same discovered size gets no notification.
        MakeFrog(common, "SmallFrog", second);
        yield return null;
        Assert.That(second.GetComponent<PlayerFrogCarry>().TryPickUpNearest(), Is.True);
        SetPosition(second, (Vector2)mailbox.transform.position + Vector2.up * .75f);
        yield return new WaitForSeconds(0.4f);
        yield return PressInteract(second, secondPad);
        yield return new WaitForSecondsRealtime(0.7f);
        Assert.That(FindStack(second), Is.Null);
        yield return new WaitForSecondsRealtime(3.8f);
        Assert.That(stack.GetComponentsInChildren<NewToadPopup>().Length, Is.Zero);
        var results = GameSession.instance.CurrentRun.Complete(false);
        Assert.That(results.NewSpecies.Count, Is.EqualTo(2), "Each new species appears once, across both sizes and players.");
        Assert.That(results.Players[0].Count(FrogRarity.Common), Is.EqualTo(2));
        Assert.That(results.Players[0].Count(FrogRarity.Legendary), Is.EqualTo(1));
        Assert.That(results.Players[1].Toads, Is.EqualTo(1));
        Assert.That(results.TotalToads, Is.EqualTo(4));
        Assert.That(results.Players.Sum(player => player.Seconds), Is.EqualTo(results.BonusSeconds));
    }

    private static Sprite IdleSprite(string clipName)
    {
        var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>($"Assets/Frogs/{clipName}.anim");
        var binding = AnimationUtility.GetObjectReferenceCurveBindings(clip).Single(curve => curve.propertyName == "m_Sprite");
        return (Sprite)AnimationUtility.GetObjectReferenceCurve(clip, binding)[0].value;
    }

    private FrogData MakeData(FrogRarity rarity)
    {
        var variety = ScriptableObject.CreateInstance<FrogData>();
        variety.id = "popup-test-" + Guid.NewGuid().ToString("N");
        variety.displayName = "Test Frog";
        variety.rarity = rarity;
        data.Add(variety);
        return variety;
    }

    private Frog MakeFrog(FrogData variety, string prefabName, PlayerInput player)
    {
        var frog = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Frogs/{prefabName}.prefab"),
            player.transform.position + Vector3.right * 0.6f, Quaternion.identity, root.transform).GetComponent<Frog>();
        frog.Data = variety;
        Physics2D.SyncTransforms();
        return frog;
    }

    private static Transform FindStack(PlayerInput player) => Object.FindObjectsByType<RectTransform>(FindObjectsSortMode.None)
        .FirstOrDefault(t => t.name == $"New Toad Notifications - Player {player.playerIndex + 1}");

    private static void SetPosition(PlayerInput player, Vector2 position)
    {
        player.transform.position = position;
        player.GetComponent<Rigidbody2D>().position = position;
        Physics2D.SyncTransforms();
    }

    private static IEnumerator PressInteract(PlayerInput player, Gamepad pad)
    {
        var action = player.actions.FindAction("Player/Interact", true);
        var button = action.controls.OfType<ButtonControl>().First(c => c.device == pad);
        QueueButton(button, 1f);
        yield return null;
        yield return null;
        QueueButton(button, 0f);
        yield return null;
    }

    private static void QueueButton(ButtonControl button, float value)
    {
        using (StateEvent.From(button.device, out var inputEvent))
        {
            button.WriteValueIntoEvent(value, inputEvent);
            InputSystem.QueueEvent(inputEvent);
        }
    }
}
