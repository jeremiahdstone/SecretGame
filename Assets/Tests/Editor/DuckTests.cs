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
using UnityEngine.UI;

public sealed class DuckTests
{
    [Test]
    public void CatalogReferencesSevenCompletePrefabVariants()
    {
        var catalog = DuckCatalog.Load();
        Assert.That(catalog, Is.Not.Null);
        Assert.That(catalog.Ducks.Count, Is.EqualTo(7));
        var ids = new HashSet<string>();
        foreach (var duck in catalog.Ducks)
        {
            Assert.That(duck != null, Is.True, "The catalog contains a missing duck prefab reference.");
            Assert.That(PrefabUtility.GetPrefabAssetType(duck.gameObject), Is.EqualTo(PrefabAssetType.Variant));
            Assert.That(duck.Id, Is.Not.Empty);
            Assert.That(ids.Add(duck.Id), Is.True, duck.Id);
            Assert.That(duck.DisplayName, Is.Not.Empty);
            Assert.That(duck.Description, Is.Not.Empty);
            Assert.That(duck.Price, Is.Positive);
            Assert.That(System.Enum.IsDefined(typeof(DuckAppearance), duck.Appearance), Is.True);
            Assert.That(duck.Icon, Is.Not.Null);
            Assert.That(duck.Ability, Is.Not.Null);
            Assert.That(duck.GetComponent<Frog>(), Is.Null);
            Assert.That(duck.GetComponent<FrogWander>(), Is.Not.Null);
            Assert.That(duck.GetComponent<Carryable>(), Is.Not.Null);
            Assert.That(duck.GetComponent<MailboxDeposit>(), Is.Not.Null);
            var animated = duck.GetComponentInChildren<Animator>();
            Assert.That(animated.runtimeAnimatorController.animationClips.Any(clip => clip.name.EndsWith("DuckWalk")), Is.True);
            Assert.That(animated.GetComponent<SpriteRenderer>().sprite, Is.Not.Null);
        }
    }

    [Test]
    public void DuckPopupUsesThePrefabIconAndPalette()
    {
        var duck = DuckCatalog.Load().Ducks.Single(item => item.Id == "silver-goose");
        var template = Resources.Load<NewToadPopup>("NewDuckPopup");
        Assert.That(template, Is.Not.Null);
        var canvas = new GameObject("Duck popup test canvas", typeof(Canvas));
        try
        {
            var popup = Object.Instantiate(template, canvas.transform);
            var palette = typeof(Duck).GetProperty("Palette", BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(duck);
            typeof(NewToadPopup).GetMethod("PopulateDuck", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(popup, new[] { duck.DisplayName, (object)duck.Icon, palette });
            Assert.That(popup.GetComponentInChildren<TMP_Text>().text, Does.Contain("New Duck!").And.Contain("Silver Goose"));
            var portrait = popup.GetComponentsInChildren<Image>().Single(image => image.name == "ToadImage");
            Assert.That(portrait.sprite, Is.EqualTo(duck.Icon));
            Assert.That((Color32)portrait.material.GetColor("_GreenReplacement"),
                Is.EqualTo(new Color32(0xc7, 0xdc, 0xd0, 0xff)));
        }
        finally
        {
            Object.DestroyImmediate(canvas);
        }
    }

    [Test]
    public void CompatibleAbilitiesAffectOnlyTheRunTheyAreAppliedTo()
    {
        var ducks = DuckCatalog.Load().Ducks.ToDictionary(duck => duck.Id);
        var modified = new RunData(60f, null, null);
        var next = new RunData(60f, null, null);
        foreach (string id in new[] { "silver-goose", "golden-goose", "winter-duck", "superspy-duck", "speedy-duck", "evil-duck" })
            ducks[id].Ability.Apply(modified);

        Assert.That(modified.ToadPayoutMultiplier, Is.EqualTo(8));
        Assert.That(modified.forestMaterial.name, Is.EqualTo("Snow"));
        Assert.That(modified.darkForestMaterial.name, Is.EqualTo("DarkSnow"));
        Assert.That(modified.IgnoreToadCarrySlowdown, Is.True);
        Assert.That(modified.EnemySpeedMultiplier, Is.EqualTo(1.25f));
        Assert.That(modified.EnemyDetectionTimeMultiplier, Is.EqualTo(1.125f));
        Assert.That(next.ToadPayoutMultiplier, Is.EqualTo(1));
        Assert.That(next.forestMaterial, Is.Null);
        Assert.That(next.IgnoreToadCarrySlowdown, Is.False);
        Assert.That(next.EnemySpeedMultiplier, Is.EqualTo(1f));
        Assert.That(next.EnemyDetectionTimeMultiplier, Is.EqualTo(1f));
        Assert.That(ducks["winter-duck"].Ability.ExclusiveGroup, Is.EqualTo(ducks["autumn-duck"].Ability.ExclusiveGroup));
        Assert.That(ducks["golden-goose"].Ability.ExclusiveGroup, Is.Null);
        Assert.That(ducks["silver-goose"].Ability.ExclusiveGroup, Is.Null);
    }

    [Test]
    public void ExistingSavesStartWithNoDucksAndNewStatesRoundTrip()
    {
        var oldSave = JsonUtility.FromJson<GameData>("{\"money\":12}");
        Assert.That(oldSave.money, Is.EqualTo(12));
        var save = JsonUtility.FromJson<GameData>("{\"ducks\":{\"entries\":[{\"id\":\"silver-goose\"," +
            "\"discovered\":true,\"purchased\":true,\"enabled\":false}]}}");
        string serialized = JsonUtility.ToJson(save);

        Assert.That(JsonUtility.ToJson(oldSave), Does.Not.Contain("silver-goose"));
        Assert.That(serialized, Does.Contain("\"id\":\"silver-goose\""));
        Assert.That(serialized, Does.Contain("\"discovered\":true"));
        Assert.That(serialized, Does.Contain("\"purchased\":true"));
        Assert.That(serialized, Does.Contain("\"enabled\":false"));
        Assert.That(serialized, Does.Contain("\"discoveryUnviewed\":false"));
        var newDiscovery = JsonUtility.FromJson<GameData>(serialized.Replace(
            "\"discoveryUnviewed\":false", "\"discoveryUnviewed\":true"));
        Assert.That(JsonUtility.ToJson(newDiscovery), Does.Contain("\"discoveryUnviewed\":true"));
    }

    [Test]
    public void ShopDescriptionFitsEveryDuckAndTheHiddenLabel()
    {
        var canvas = new GameObject("Shop sizing test", typeof(Canvas));
        try
        {
            ((RectTransform)canvas.transform).sizeDelta = new Vector2(1920f, 1080f);
            var shop = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/DuckShop.prefab").GetComponent<DuckShop>(),
                canvas.transform);
            var description = (TMP_Text)new SerializedObject(shop).FindProperty("description").objectReferenceValue;
            var panel = (GameObject)new SerializedObject(shop).FindProperty("panel").objectReferenceValue;
            panel.SetActive(true);
            foreach (string text in DuckCatalog.Load().Ducks.Select(duck => duck.Description).Append("???"))
            {
                description.text = text;
                LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)panel.transform);
                Canvas.ForceUpdateCanvases();
                description.ForceMeshUpdate();
                Assert.That(description.rectTransform.rect.height, Is.Positive);
                Assert.That(description.isTextOverflowing, Is.False, text);
            }
        }
        finally { Object.DestroyImmediate(canvas); }
    }
}

public sealed class DuckLevelTests
{
    private static readonly string[] PlayableScenes = { "LevelLoader", "SampleScene" };

    [UnitySetUp]
    public IEnumerator EnterGame()
    {
        yield return new EnterPlayMode();
    }

    [UnityTearDown]
    public IEnumerator ExitGame()
    {
        yield return new ExitPlayMode();
    }

    [UnityTest]
    public IEnumerator HubRestoresEquippedDuckAndReconcilesAfterTheShopCloses()
    {
        const string key = "saves.legacyDucks";
        const string checkpoint = "saves.legacyCheckpoint";
        const string wallet = "BankedMoney";
        bool hadSave = PlayerPrefs.HasKey(key);
        string oldSave = PlayerPrefs.GetString(key);
        bool hadCheckpoint = PlayerPrefs.HasKey(checkpoint);
        int oldCheckpoint = PlayerPrefs.GetInt(checkpoint);
        bool hadWallet = PlayerPrefs.HasKey(wallet);
        int oldWallet = PlayerPrefs.GetInt(wallet);
        var pad = InputSystem.AddDevice<Gamepad>();
        try
        {
            PlayerPrefs.SetString(key, "{\"entries\":["
                + "{\"id\":\"winter-duck\",\"discovered\":true,\"purchased\":true,\"enabled\":true},"
                + "{\"id\":\"autumn-duck\",\"discovered\":true,\"purchased\":true},"
                + "{\"id\":\"silver-goose\",\"discovered\":true,\"discoveryUnviewed\":true}]}");
            PlayerPrefs.SetInt(wallet, 1500);
            yield return SceneManager.LoadSceneAsync("Hub");
            yield return new WaitForSecondsRealtime(.65f);
            var original = Object.FindObjectsByType<Duck>(FindObjectsSortMode.None).Single();
            Assert.That(original.Id, Is.EqualTo("winter-duck"));
            Assert.That(GameSession.instance.ForestMaterial.name, Is.EqualTo("Snow"));
            var shop = Object.FindFirstObjectByType<DuckShop>();
            var owner = PlayerInputManager.instance.JoinPlayer(pairWithDevice: pad);
            yield return null;
            original.transform.position = owner.transform.position;
            original.GetComponent<Rigidbody2D>().position = owner.transform.position;
            Physics2D.SyncTransforms();
            var carry = owner.GetComponent<PlayerCarry>();
            Assert.That(carry.TryPickUpNearest(), Is.True);
            Assert.That(original.GetComponent<Carryable>().IsHeld, Is.True);
            var open = typeof(DuckShop).GetMethod("Open", BindingFlags.Instance | BindingFlags.NonPublic);
            var close = typeof(DuckShop).GetMethod("BeginClose", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(open.Invoke(shop, new object[] { owner }), Is.True);
            yield return new WaitForSecondsRealtime(.45f);
            var catalog = DuckCatalog.Load();
            var money = (TMP_Text)new SerializedObject(shop).FindProperty("moneyText").objectReferenceValue;
            Assert.That(money.text, Is.EqualTo("$1500"));
            Assert.That(PlayerPrefs.GetString(key), Does.Contain("\"discoveryUnviewed\":true"));
            typeof(DuckShop).GetMethod("Activate", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(shop, null);
            var silver = catalog.Ducks.Single(duck => duck.Id == "silver-goose");
            int newBalance = 1500 - silver.Price;
            Assert.That(GameSession.BankedMoney, Is.EqualTo(newBalance));
            Assert.That(money.text, Is.EqualTo("$1500"));
            Assert.That(PlayerPrefs.GetString(key), Does.Not.Contain("\"discoveryUnviewed\":true"));
            yield return new WaitForSecondsRealtime(.6f);
            Assert.That(money.text, Is.EqualTo($"${newBalance}"));
            Assert.That(catalog.TrySetEnabled("autumn-duck", true), Is.True);
            Assert.That(GameSession.instance.ForestMaterial.name, Is.EqualTo("Fall"));
            Assert.That(Object.FindObjectsByType<Duck>(FindObjectsSortMode.None).Single(), Is.SameAs(original));
            close.Invoke(shop, null);
            yield return new WaitForSecondsRealtime(.55f);
            var replacement = Object.FindObjectsByType<Duck>(FindObjectsSortMode.None).Single();
            Assert.That(replacement.Id, Is.EqualTo("autumn-duck"));
            Assert.That(carry.Count, Is.Zero);
            Assert.That(open.Invoke(shop, new object[] { owner }), Is.True);
            yield return new WaitForSecondsRealtime(.45f);
            close.Invoke(shop, null);
            yield return new WaitForSecondsRealtime(.55f);
            Assert.That(Object.FindObjectsByType<Duck>(FindObjectsSortMode.None).Single(), Is.SameAs(replacement));
        }
        finally
        {
            if (pad.added) InputSystem.RemoveDevice(pad);
            if (hadSave) PlayerPrefs.SetString(key, oldSave); else PlayerPrefs.DeleteKey(key);
            if (hadCheckpoint) PlayerPrefs.SetInt(checkpoint, oldCheckpoint); else PlayerPrefs.DeleteKey(checkpoint);
            if (hadWallet) PlayerPrefs.SetInt(wallet, oldWallet); else PlayerPrefs.DeleteKey(wallet);
            PlayerPrefs.Save();
        }
    }

    [UnityTest]
    public IEnumerator ALevelDuckCanBeStackedDroppedAndDiscoveredWithoutAffectingTheRun(
        [ValueSource(nameof(PlayableScenes))] string sceneName)
    {
        const string duckKey = "saves.legacyDucks";
        const string checkpointKey = "saves.legacyCheckpoint";
        bool hadDucks = PlayerPrefs.HasKey(duckKey);
        string previousDucks = PlayerPrefs.GetString(duckKey);
        bool hadCheckpoint = PlayerPrefs.HasKey(checkpointKey);
        int previousCheckpoint = PlayerPrefs.GetInt(checkpointKey);
        bool background = Application.runInBackground;
        var previousRouting = InputSystem.settings.editorInputBehaviorInPlayMode;
        var previousBehavior = InputSystem.settings.backgroundBehavior;
        var gamepad = InputSystem.AddDevice<Gamepad>();
        try
        {
            Application.runInBackground = true;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            PlayerPrefs.DeleteKey(duckKey);
            yield return SceneManager.LoadSceneAsync(sceneName);
            yield return null;
            var duck = Object.FindObjectsByType<Duck>(FindObjectsSortMode.None).Single();
            var wanderer = duck.GetComponent<FrogWander>();
            var player = PlayerInputManager.instance.JoinPlayer(pairWithDevice: gamepad);
            Assert.That(player, Is.Not.Null);
            var carry = player.GetComponent<PlayerCarry>();
            GameSession.instance?.BeginRun(300f);

            // Exercise pickup, drop, and deposit with clear ground away from other level interactions.
            Vector2 position = new Vector2(1000f, 1000f);
            player.transform.position = position;
            player.GetComponent<Rigidbody2D>().position = position;
            PlaceNearPlayer(wanderer, position);
            yield return Press(player, gamepad, "Player/Interact");
            Assert.That(carry.Items, Is.EqualTo(new[] { wanderer.Carry }));
            Assert.That(duck.Discovered, Is.False);
            yield return Press(player, gamepad, "Player/Drop");
            Assert.That(carry.Count, Is.Zero);
            float dropDeadline = Time.realtimeSinceStartup + 2f;
            while (wanderer.Carry.IsTransported && Time.realtimeSinceStartup < dropDeadline) yield return null;
            Assert.That(wanderer.Carry.IsTransported, Is.False, "The dropped duck should return to the ground.");
            PlaceNearPlayer(wanderer, position);
            yield return Press(player, gamepad, "Player/Interact");
            Assert.That(carry.Items, Is.EqualTo(new[] { wanderer.Carry }));

            Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Mailbox.prefab"),
                position + Vector2.down * .75f, Quaternion.identity);
            Physics2D.SyncTransforms();
            yield return Press(player, gamepad, "Player/Interact");
            Assert.That(carry.Count, Is.Zero);
            Assert.That(duck.Discovered, Is.False);
            yield return new WaitForSecondsRealtime(1.2f);

            Assert.That(PlayerPrefs.GetString(duckKey), Does.Contain("\"discovered\":true"));
            Assert.That(Object.FindObjectsByType<Duck>(FindObjectsSortMode.None), Is.Empty);
            var labels = Object.FindObjectsByType<NewToadPopup>(FindObjectsSortMode.None)
                .Select(popup => popup.GetComponentInChildren<TMP_Text>().text);
            Assert.That(labels.Any(label => label.Contains("New Duck!")), Is.True);
            var run = GameSession.instance?.CurrentRun;
            if (sceneName == "LevelLoader")
            {
                Assert.That(run, Is.Not.Null);
                Assert.That(run.frogsCaught, Is.Zero);
                Assert.That(run.depositedFrogs, Is.Empty);
                Assert.That(run.MoneyEarned, Is.Zero);
                Assert.That(run.DepositTimeEarned, Is.Zero);
            }
        }
        finally
        {
            if (hadDucks) PlayerPrefs.SetString(duckKey, previousDucks);
            else PlayerPrefs.DeleteKey(duckKey);
            if (hadCheckpoint) PlayerPrefs.SetInt(checkpointKey, previousCheckpoint);
            else PlayerPrefs.DeleteKey(checkpointKey);
            PlayerPrefs.Save();
            if (gamepad.added) InputSystem.RemoveDevice(gamepad);
            Application.runInBackground = background;
            InputSystem.settings.editorInputBehaviorInPlayMode = previousRouting;
            InputSystem.settings.backgroundBehavior = previousBehavior;
        }
    }

    private static void PlaceNearPlayer(FrogWander wanderer, Vector2 playerPosition)
    {
        var point = playerPosition + Vector2.right * .4f;
        wanderer.transform.position = point;
        wanderer.GetComponent<Rigidbody2D>().position = point;
        Physics2D.SyncTransforms();
    }

    private static IEnumerator Press(PlayerInput player, Gamepad gamepad, string action)
    {
        var button = player.actions.FindAction(action, true).controls.OfType<ButtonControl>()
            .First(control => control.device == gamepad);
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
