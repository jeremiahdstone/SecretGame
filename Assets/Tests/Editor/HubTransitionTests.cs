using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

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
                if (SceneManager.GetActiveScene().name == "SampleScene")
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

            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo("SampleScene"));
            Assert.That(sawLevelUnderBlack, Is.True);
            Assert.That(fadeInSteps, Is.GreaterThanOrEqualTo(5));
            Assert.That(FadeHandler.IsTransitioning, Is.False);
            Assert.That(FadeHandler.Instance, Is.SameAs(handler));
            Assert.That(overlay.alpha, Is.Zero);
            Assert.That(GameSession.instance, Is.SameAs(hubSession));
            Assert.That(GameSession.instance.CurrentRun.remainingTime, Is.GreaterThan(295f));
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
        var firstPad = InputSystem.AddDevice<Gamepad>();
        var secondPad = InputSystem.AddDevice<Gamepad>();
        try
        {
            var load = SceneManager.LoadSceneAsync("SampleScene");
            while (!load.isDone) yield return null;
            var manager = PlayerInputManager.instance;
            var primary = Camera.main;
            var secondary = GameObject.Find("Second Player Camera").GetComponent<Camera>();
            var first = manager.JoinPlayer(pairWithDevice: firstPad);
            Assert.That(primary.rect, Is.EqualTo(new Rect(0f, 0f, 1f, 1f)));
            Assert.That(secondary.enabled, Is.False);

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

            Object.Destroy(first.gameObject);
            yield return null;
            Assert.That(primary.rect, Is.EqualTo(new Rect(0f, 0f, 1f, 1f)));
            Assert.That(secondary.enabled, Is.False);
        }
        finally
        {
            InputSystem.RemoveDevice(firstPad);
            InputSystem.RemoveDevice(secondPad);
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
            var frog = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Frogs/SmallFrog.prefab"));
            var wander = frog.GetComponent<FrogWander>();
            var data = frog.GetComponent<Frog>();
            int sale = data.SellValue;
            var run = session.CurrentRun;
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
            Assert.That(GameSession.BankedMoney, Is.EqualTo(20 + sale));
            Assert.That(run.MoneyEarned, Is.EqualTo(sale));
            Assert.That(run.frogsCaught, Is.EqualTo(1));
        }
        finally
        {
            if (hadBalance) PlayerPrefs.SetInt(key, balance);
            else PlayerPrefs.DeleteKey(key);
            PlayerPrefs.Save();
        }
    }
}
