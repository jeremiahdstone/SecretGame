using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

public class GameMenuTests
{
    private Gamepad pad, otherPad;
    private PlayerInput player, otherPlayer;
    private GameMenu menu;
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
        pad = InputSystem.AddDevice<Gamepad>();
        otherPad = InputSystem.AddDevice<Gamepad>();
        var load = SceneManager.LoadSceneAsync("Hub");
        while (!load.isDone) yield return null;
        yield return null;
        menu = Object.FindFirstObjectByType<GameMenu>();
        Assert.That(menu, Is.Not.Null);
        Assert.That(GameMenu.IsOpen, Is.False);
        player = PlayerInputManager.instance.JoinPlayer(pairWithDevice: pad);
        otherPlayer = PlayerInputManager.instance.JoinPlayer(pairWithDevice: otherPad);
        yield return null;
    }

    [UnityTearDown]
    public IEnumerator TearDown()
    {
        if (menu != null) menu.Close();
        if (pad != null && pad.added) InputSystem.RemoveDevice(pad);
        if (otherPad != null && otherPad.added) InputSystem.RemoveDevice(otherPad);
        InputSystem.settings.backgroundBehavior = previousBackground;
        InputSystem.settings.editorInputBehaviorInPlayMode = previousRouting;
        Application.runInBackground = previousRunInBackground;
        yield return new ExitPlayMode();
    }

    private IEnumerator OpenFromSign()
    {
        var sign = Object.FindFirstObjectByType<HubPlaySign>();
        var bounds = sign.GetComponent<Collider2D>().bounds;
        Vector2 position = new Vector2(bounds.center.x, bounds.min.y - 0.5f);
        player.transform.position = position;
        player.GetComponent<Rigidbody2D>().position = position;
        Physics2D.SyncTransforms();
        yield return null;
        var interact = BoundButton(player, "Player/Interact", pad);
        Write(interact, 1f);
        yield return null;
        yield return null;
        Write(interact, 0f);
        float deadline = Time.realtimeSinceStartup + 3f;
        while (EventSystem.current.currentSelectedGameObject == null && Time.realtimeSinceStartup < deadline)
            yield return null;
        Assert.That(GameMenu.IsOpen, Is.True);
        Assert.That(GameSession.instance.CurrentRun, Is.Null);
        Assert.That(FadeHandler.IsTransitioning, Is.False);
        Assert.That(EventSystem.current.currentSelectedGameObject.name, Is.EqualTo("Start Game"));
    }

    [UnityTest]
    public IEnumerator BoundDpadAndStickAdjustAllSettingsResetAndCancelWithoutGameplayInput()
    {
        var ui = Object.FindFirstObjectByType<InputSystemUIInputModule>();
        var originalUIActions = ui.actionsAsset;
        var originalUIMove = ui.move;
        bool originalNavigationEvents = EventSystem.current.sendNavigationEvents;
        var enabledBefore = player.actions.Where(action => action.enabled).ToArray();
        yield return OpenFromSign();
        Assert.That(ui.actionsAsset, Is.SameAs(player.actions));
        Assert.That(player.currentActionMap.name, Is.EqualTo("UI"));

        yield return Navigate(Vector2.down);
        AssertSelected(GameMenuOption.Time);
        yield return Navigate(Vector2.right);
        Assert.That(menu.Settings.durationSeconds, Is.EqualTo(330));
        yield return Navigate(Vector2.left);
        Assert.That(menu.Settings.durationSeconds, Is.EqualTo(300));
        var otherMove = otherPlayer.actions.FindAction("Player/Move").controls.OfType<Vector2Control>()
            .First(control => control.device == otherPad);
        var otherBody = otherPlayer.GetComponent<Rigidbody2D>();
        var otherPosition = otherBody.position;
        Write(otherMove, Vector2.right);
        // Unowned UI actions use the same bindings, but must not operate this player's menu.
        var foreignSubmit = BoundButton(otherPlayer, "UI/Submit", otherPad);
        var foreignCancel = BoundButton(otherPlayer, "UI/Cancel", otherPad);
        Write(foreignSubmit, 1f);
        Write(foreignCancel, 1f);
        float deadline = Time.realtimeSinceStartup + 0.25f;
        while (Time.realtimeSinceStartup < deadline) yield return null;
        Assert.That(GameMenu.IsOpen, Is.True);
        Assert.That(otherBody.position, Is.EqualTo(otherPosition));
        Assert.That(menu.Settings.durationSeconds, Is.EqualTo(300));
        AssertSelected(GameMenuOption.Time);
        Write(foreignSubmit, 0f);
        Write(foreignCancel, 0f);

        yield return Navigate(Vector2.down);
        AssertSelected(GameMenuOption.MapSize);
        yield return Navigate(Vector2.left, useStick: true);
        Assert.That(menu.Settings.mapSize, Is.EqualTo(LevelSize.Small));
        yield return Navigate(Vector2.down, useStick: true);
        AssertSelected(GameMenuOption.Preset);
        yield return Navigate(Vector2.right, useStick: true);
        Assert.That(menu.Settings.preset, Is.EqualTo(LevelPreset.DenseForest));
        yield return Navigate(Vector2.down);
        AssertSelected(GameMenuOption.FrogBonus);
        yield return Navigate(Vector2.right);
        Assert.That(menu.Settings.secondsPerFrog, Is.EqualTo(6));
        yield return Navigate(Vector2.down);
        AssertSelected(GameMenuOption.TacklePenalty);
        yield return Navigate(Vector2.right);
        Assert.That(menu.Settings.tackleTimePenalty, Is.EqualTo(11));
        yield return Navigate(Vector2.down);
        AssertSelected(GameMenuOption.Quota);
        yield return Navigate(Vector2.right);
        Assert.That(menu.Settings.quotaPercent, Is.EqualTo(80));

        menu.Settings.durationSeconds = GameSettings.TimerStep;
        menu.Adjust(GameMenuOption.Time, -1);
        Assert.That(menu.Settings.durationSeconds, Is.EqualTo(GameSettings.TimerStep));
        menu.Settings.durationSeconds = GameSettings.MaximumDuration;
        menu.Adjust(GameMenuOption.Time, 1);
        Assert.That(menu.Settings.durationSeconds, Is.EqualTo(GameSettings.MaximumDuration));

        yield return Navigate(Vector2.down);
        AssertSelected(GameMenuOption.Music);
        var musicLabel = EventSystem.current.currentSelectedGameObject.GetComponent<TMPro.TMP_Text>();
        Assert.That(musicLabel.text, Is.EqualTo("Music: < Random >"));
        yield return Navigate(Vector2.left);
        Assert.That(musicLabel.text, Is.EqualTo("Music: < Track 5 >"));
        yield return Navigate(Vector2.right, useStick: true);
        Assert.That(musicLabel.text, Is.EqualTo("Music: < Random >"));
        yield return Navigate(Vector2.right);
        Assert.That(musicLabel.text, Is.EqualTo("Music: < Track 1 >"));

        yield return Navigate(Vector2.down);
        Assert.That(EventSystem.current.currentSelectedGameObject.name, Is.EqualTo("Reset to Default"));
        yield return Press("UI/Submit");
        Assert.That(menu.Settings.durationSeconds, Is.EqualTo(300));
        Assert.That(menu.Settings.mapSize, Is.EqualTo(LevelSize.Medium));
        Assert.That(menu.Settings.preset, Is.EqualTo(LevelPreset.Riverbend));
        Assert.That(menu.Settings.secondsPerFrog, Is.EqualTo(5));
        Assert.That(menu.Settings.tackleTimePenalty, Is.EqualTo(10));
        Assert.That(menu.Settings.quotaPercent, Is.EqualTo(75));
        Assert.That(menu.Settings.musicTrack, Is.Zero);

        yield return Navigate(Vector2.up);
        AssertSelected(GameMenuOption.Music);
        yield return Navigate(Vector2.left);
        Assert.That(menu.Settings.musicTrack, Is.EqualTo(5));
        yield return Navigate(Vector2.up);
        AssertSelected(GameMenuOption.Quota);
        yield return Navigate(Vector2.right);
        Assert.That(menu.Settings.quotaPercent, Is.EqualTo(80));
        yield return Navigate(Vector2.up);
        yield return Navigate(Vector2.right);
        yield return Press("UI/Cancel");
        Assert.That(GameMenu.IsOpen, Is.False);
        Assert.That(player.currentActionMap.name, Is.EqualTo("Player"));
        Assert.That(ui.actionsAsset, Is.SameAs(originalUIActions));
        Assert.That(ui.move, Is.SameAs(originalUIMove));
        Assert.That(EventSystem.current.sendNavigationEvents, Is.EqualTo(originalNavigationEvents));
        CollectionAssert.AreEquivalent(enabledBefore, player.actions.Where(action => action.enabled).ToArray());
        deadline = Time.realtimeSinceStartup + 0.15f;
        while (Time.realtimeSinceStartup < deadline) yield return null;
        Assert.That(otherBody.position.x, Is.GreaterThan(otherPosition.x), "Gameplay resumes after Cancel.");
        Write(otherMove, Vector2.zero);

        yield return OpenFromSign();
        Assert.That(menu.Settings.tackleTimePenalty, Is.EqualTo(11), "Reopening keeps the latest options.");
        Assert.That(menu.Settings.quotaPercent, Is.EqualTo(80), "Reopening keeps the latest quota.");
        Assert.That(menu.Settings.musicTrack, Is.EqualTo(5), "Reopening keeps the selected track.");
        // Back is reachable by wrapping upward from Start.
        yield return Navigate(Vector2.up);
        Assert.That(EventSystem.current.currentSelectedGameObject.name, Is.EqualTo("Back"));
        yield return Press("UI/Submit");
        deadline = Time.realtimeSinceStartup + 2f;
        while (GameMenu.IsOpen && Time.realtimeSinceStartup < deadline) yield return null;
        Assert.That(GameMenu.IsOpen, Is.False);
        Assert.That(GameSession.instance.CurrentRun, Is.Null);
    }

    [UnityTest]
    public IEnumerator HeldBoundDpadKeepsRepeatingAfterOtherNavigationSourcesReturnToNeutral()
    {
        yield return OpenFromSign();
        yield return Navigate(Vector2.down);
        var navigate = player.actions.FindAction("UI/Navigate");
        var dpad = navigate.controls.OfType<DpadControl>().First(control => control.device == pad);
        var stick = navigate.controls.Select(control => control.parent).OfType<StickControl>()
            .First(control => control.device == pad);
        Write(dpad, Vector2.right);
        yield return null;
        yield return null;
        Assert.That(menu.Settings.durationSeconds, Is.EqualTo(330));

        // Both events arrive after the D-pad event. A last-event-only navigation
        // cache would now be zero even though the D-pad remains held.
        Write(stick, Vector2.up);
        Write(stick, Vector2.zero);
        float deadline = Time.realtimeSinceStartup + 0.7f;
        while (Time.realtimeSinceStartup < deadline) yield return null;
        Assert.That(menu.Settings.durationSeconds, Is.GreaterThan(330));
        AssertSelected(GameMenuOption.Time);

        Write(dpad, Vector2.zero);
        yield return null;
        yield return null;
        int releasedValue = menu.Settings.durationSeconds;
        deadline = Time.realtimeSinceStartup + 0.65f;
        while (Time.realtimeSinceStartup < deadline) yield return null;
        Assert.That(menu.Settings.durationSeconds, Is.EqualTo(releasedValue), "Releasing the D-pad stops repeats.");
    }

    [UnityTest]
    public IEnumerator LosingMenuOwnerRestoresUIAndUnblocksOtherPlayer()
    {
        var ui = Object.FindFirstObjectByType<InputSystemUIInputModule>();
        var originalUIActions = ui.actionsAsset;
        yield return OpenFromSign();
        InputSystem.RemoveDevice(pad);
        float deadline = Time.realtimeSinceStartup + 2f;
        while (GameMenu.IsOpen && Time.realtimeSinceStartup < deadline) yield return null;
        Assert.That(GameMenu.IsOpen, Is.False);
        Assert.That(ui.actionsAsset, Is.SameAs(originalUIActions));
        Assert.That(otherPlayer.inputIsActive, Is.True);
        Assert.That(otherPlayer.actions.FindAction("Player/Move").enabled, Is.True);
    }

    private IEnumerator Navigate(Vector2 direction, bool useStick = false)
    {
        var action = player.actions.FindAction("UI/Navigate");
        // Select controls exposed by the action; no assumed physical button bindings.
        InputControl<Vector2> control = useStick
            ? action.controls.Select(bound => bound.parent).OfType<StickControl>().First(bound => bound.device == pad)
            : action.controls.OfType<DpadControl>().First(bound => bound.device == pad);
        Write(control, direction);
        yield return null;
        yield return null;
        Write(control, Vector2.zero);
        yield return null;
        yield return null;
    }

    private IEnumerator Press(string actionName)
    {
        var control = BoundButton(player, actionName, pad);
        Write(control, 1f);
        yield return null;
        yield return null;
        Write(control, 0f);
        yield return null;
        yield return null;
    }

    private static ButtonControl BoundButton(PlayerInput input, string action, InputDevice device) =>
        input.actions.FindAction(action).controls.OfType<ButtonControl>().First(control => control.device == device);

    private static void AssertSelected(GameMenuOption option)
    {
        Assert.That(EventSystem.current.currentSelectedGameObject, Is.Not.Null);
        var row = EventSystem.current.currentSelectedGameObject.GetComponent<GameMenuSetting>();
        Assert.That(row, Is.Not.Null);
        Assert.That(row.Option, Is.EqualTo(option));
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
