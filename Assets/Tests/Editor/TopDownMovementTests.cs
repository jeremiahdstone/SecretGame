using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using UnityEngine.SceneManagement;

public class TopDownMovementTests
{
    private InputSettings.EditorInputBehaviorInPlayMode previousInputBehavior;
    private InputSettings.BackgroundBehavior previousBackgroundBehavior;
    private bool previousRunInBackground;

    private static IEnumerator WaitForPhysics()
    {
        // Edit Mode tests keep their editor coroutine after EnterPlayMode;
        // wait for an actual physics tick rather than yielding a player coroutine instruction.
        float fixedTime = Time.fixedTime;
        float deadline = Time.realtimeSinceStartup + 2f;
        while (Time.fixedTime <= fixedTime && Time.realtimeSinceStartup < deadline)
            yield return null;
        Assert.That(Time.fixedTime, Is.GreaterThan(fixedTime), "Physics did not advance.");
    }

    [UnitySetUp]
    public IEnumerator RouteSyntheticInputToGame()
    {
        yield return new EnterPlayMode();
        previousInputBehavior = InputSystem.settings.editorInputBehaviorInPlayMode;
        previousBackgroundBehavior = InputSystem.settings.backgroundBehavior;
        previousRunInBackground = Application.runInBackground;
        Application.runInBackground = true;
        InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
        InputSystem.settings.editorInputBehaviorInPlayMode =
            InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
    }

    [UnityTearDown]
    public IEnumerator LeavePlayMode()
    {
        InputSystem.settings.editorInputBehaviorInPlayMode = previousInputBehavior;
        InputSystem.settings.backgroundBehavior = previousBackgroundBehavior;
        Application.runInBackground = previousRunInBackground;
        if (Application.isPlaying)
            yield return new ExitPlayMode();
    }

    [UnityTest]
    public IEnumerator KeyboardMovesAndSprints()
    {
        var keyboard = InputSystem.AddDevice<Keyboard>();
        var mouse = InputSystem.AddDevice<Mouse>();
        PlayerInput player = null;
        try
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Player/TopDownPlayer.prefab");
            player = PlayerInput.Instantiate(prefab, controlScheme: "Keyboard&Mouse",
                pairWithDevices: new InputDevice[] { keyboard, mouse });
            player.transform.position = new Vector3(20f, 20f, 0f);
            yield return null;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W));
            yield return null;
            yield return null;
            yield return WaitForPhysics();
            var movement = player.GetComponent<Movement>();
            var body = player.GetComponent<Rigidbody2D>();
            Assert.That(movement.MoveInput, Is.EqualTo(Vector2.up));
            Assert.That(body.linearVelocity.y, Is.EqualTo(3f).Within(0.02f));

            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W, Key.LeftShift));
            yield return null;
            yield return null;
            yield return WaitForPhysics();
            Assert.That(movement.IsSprinting, Is.True);
            Assert.That(body.linearVelocity.y, Is.EqualTo(5.25f).Within(0.02f));

            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return null;
            yield return null;
            yield return WaitForPhysics();
            Assert.That(body.linearVelocity, Is.EqualTo(Vector2.zero));
        }
        finally
        {
            if (player != null) Object.Destroy(player.gameObject);
            InputSystem.RemoveDevice(keyboard);
            InputSystem.RemoveDevice(mouse);
        }
    }

    [UnityTest]
    public IEnumerator WalkingPlaysFootstepsAndSprintingAlertsOnlyNearbyEnemies()
    {
        var gamepad = InputSystem.AddDevice<Gamepad>();
        PlayerInput player = null;
        StealthEnemyAI nearby = null;
        StealthEnemyAI distant = null;
        try
        {
            Vector3 origin = new Vector3(1000f, 1000f);
            var playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Player/TopDownPlayer.prefab");
            var enemyPrefab = AssetDatabase.LoadAssetAtPath<StealthEnemyAI>("Assets/Enemies/StealthEnemy.prefab");
            player = PlayerInput.Instantiate(playerPrefab, controlScheme: "Gamepad", pairWithDevice: gamepad);
            player.transform.position = origin;
            nearby = Object.Instantiate(enemyPrefab, origin + new Vector3(2f, -1.5f), Quaternion.identity);
            distant = Object.Instantiate(enemyPrefab, origin + new Vector3(2f, -5f), Quaternion.identity);
            yield return null;

            var move = player.actions.FindAction("Player/Move", true).controls.OfType<Vector2Control>()
                .First(control => control.device == gamepad);
            var sprint = player.actions.FindAction("Player/Sprint", true).controls.OfType<ButtonControl>()
                .First(control => control.device == gamepad);
            InputSystem.QueueDeltaStateEvent(move, Vector2.right);
            float walkDeadline = Time.realtimeSinceStartup + 2f;
            while (player.GetComponent<AudioSource>() == null && Time.realtimeSinceStartup < walkDeadline)
                yield return null;
            Assert.That(player.GetComponent<AudioSource>(), Is.Not.Null, "The walk animation should play a footstep.");
            Assert.That(nearby.CurrentState, Is.EqualTo(StealthEnemyAI.State.Guarding));
            Assert.That(distant.CurrentState, Is.EqualTo(StealthEnemyAI.State.Guarding));

            using (StateEvent.From(gamepad, out var state))
            {
                move.WriteValueIntoEvent(Vector2.right, state);
                sprint.WriteValueIntoEvent(1f, state);
                InputSystem.QueueEvent(state);
            }
            float sprintDeadline = Time.realtimeSinceStartup + 2f;
            while (nearby.CurrentState != StealthEnemyAI.State.InvestigatingSound && Time.realtimeSinceStartup < sprintDeadline)
                yield return null;
            Assert.That(player.GetComponent<Movement>().IsSprinting, Is.True);
            Assert.That(nearby.CurrentState, Is.EqualTo(StealthEnemyAI.State.InvestigatingSound));
            Assert.That(distant.CurrentState, Is.EqualTo(StealthEnemyAI.State.Guarding));
        }
        finally
        {
            if (player != null) Object.Destroy(player.gameObject);
            if (nearby != null) Object.Destroy(nearby.gameObject);
            if (distant != null) Object.Destroy(distant.gameObject);
            InputSystem.RemoveDevice(gamepad);
        }
    }

    [UnityTest]
    public IEnumerator ControllersMoveSprintAndAnimateIndependently()
    {
        yield return SceneManager.LoadSceneAsync("SampleScene", LoadSceneMode.Single);
        Gamepad first = null;
        Gamepad second = null;
        PlayerInput playerOne = null;
        PlayerInput playerTwo = null;
        try
        {
            var manager = Object.FindFirstObjectByType<PlayerInputManager>();
            Assert.That(manager, Is.Not.Null, "Run in SampleScene with its multiplayer manager.");
            first = InputSystem.AddDevice<Gamepad>();
            second = InputSystem.AddDevice<Gamepad>();
            InputSystem.QueueStateEvent(first, new GamepadState().WithButton(GamepadButton.Start));
            yield return null;
            yield return null;
            InputSystem.QueueStateEvent(first, new GamepadState());
            yield return null;
            InputSystem.QueueStateEvent(second, new GamepadState().WithButton(GamepadButton.Start));
            yield return null;
            yield return null;
            foreach (var player in PlayerInput.all)
            {
                if (player.devices.Contains(first)) playerOne = player;
                if (player.devices.Contains(second)) playerTwo = player;
            }
            Assert.That(playerOne, Is.Not.Null, "First controller should join with Start.");
            Assert.That(playerTwo, Is.Not.Null, "Second controller should join with Start.");
            Assert.That(playerOne.actions, Is.Not.SameAs(playerTwo.actions));
            Assert.That(Vector2.Distance(playerOne.transform.position, playerTwo.transform.position),
                Is.GreaterThan(1f), "Players need distinct spawn positions.");

            var movement = playerOne.GetComponent<Movement>();
            var otherMovement = playerTwo.GetComponent<Movement>();
            var animator = playerOne.GetComponent<Animator>();
            var body = playerOne.GetComponent<Rigidbody2D>();
            Vector2[] directions = { Vector2.down, Vector2.right, Vector2.up, Vector2.left };
            string[] names = { "Down", "Right", "Up", "Left" };
            for (int i = 0; i < directions.Length; i++)
            {
                InputSystem.QueueStateEvent(first, new GamepadState { leftStick = directions[i] });
                InputSystem.QueueStateEvent(second, new GamepadState());
                yield return null;
                yield return null;
                yield return WaitForPhysics();
                Assert.That(movement.FacingDirection, Is.EqualTo(directions[i]));
                Assert.That(body.linearVelocity.magnitude, Is.EqualTo(3f).Within(0.02f));
                Assert.That(otherMovement.MoveInput, Is.EqualTo(Vector2.zero));
                Assert.That(animator.GetCurrentAnimatorClipInfo(0)[0].clip.name,
                    Is.EqualTo("Walk" + names[i]));

                InputSystem.QueueStateEvent(first, new GamepadState());
                yield return null;
                yield return null;
                yield return WaitForPhysics();
                Assert.That(body.linearVelocity, Is.EqualTo(Vector2.zero));
                Assert.That(movement.FacingDirection, Is.EqualTo(directions[i]));
                Assert.That(animator.GetCurrentAnimatorClipInfo(0)[0].clip.name,
                    Is.EqualTo("Idle" + names[i]));
            }

            InputSystem.QueueStateEvent(first,
                new GamepadState { leftStick = Vector2.one }.WithButton(GamepadButton.RightShoulder));
            InputSystem.QueueStateEvent(second, new GamepadState { leftStick = Vector2.up });
            yield return null;
            yield return null;
            yield return WaitForPhysics();
            Assert.That(movement.IsSprinting, Is.True);
            Assert.That(otherMovement.IsSprinting, Is.False);
            Assert.That(body.linearVelocity.magnitude, Is.EqualTo(5.25f).Within(0.02f),
                "Sprinting diagonally must not exceed sprint speed.");
            Assert.That(animator.GetFloat("AnimationSpeed"), Is.EqualTo(1.75f));
            Assert.That(animator.GetCurrentAnimatorStateInfo(0).speedMultiplier,
                Is.EqualTo(1.75f));
            Assert.That(otherMovement.MoveInput.y, Is.GreaterThan(0.9f));

            InputSystem.QueueStateEvent(first, new GamepadState().WithButton(GamepadButton.RightShoulder));
            yield return null;
            yield return null;
            Assert.That(movement.IsSprinting, Is.False);
            Assert.That(animator.GetFloat("AnimationSpeed"), Is.EqualTo(1f));

            InputSystem.QueueStateEvent(first, new GamepadState { leftStick = Vector2.right });
            yield return null;
            yield return null;
            playerOne.DeactivateInput();
            yield return null;
            yield return WaitForPhysics();
            Assert.That(body.linearVelocity, Is.EqualTo(Vector2.zero));
            playerOne.ActivateInput();
            InputSystem.QueueStateEvent(first, new GamepadState { leftStick = Vector2.right });
            yield return null;
            yield return null;
            InputSystem.RemoveDevice(first);
            first = null;
            yield return null;
            yield return WaitForPhysics();
            Assert.That(body.linearVelocity, Is.EqualTo(Vector2.zero),
                "Disconnecting a controller must stop its player.");
        }
        finally
        {
            if (playerOne != null) Object.Destroy(playerOne.gameObject);
            if (playerTwo != null) Object.Destroy(playerTwo.gameObject);
            if (first != null && first.added) InputSystem.RemoveDevice(first);
            if (second != null && second.added) InputSystem.RemoveDevice(second);
        }
    }
}

