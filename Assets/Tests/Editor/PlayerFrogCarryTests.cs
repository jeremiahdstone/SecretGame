using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;

public class PlayerFrogCarryTests
{
    private GameObject root;
    private Keyboard keyboard;
    private Mouse mouse;
    private Gamepad firstPad;
    private Gamepad secondPad;
    private bool previousRunInBackground;
    private InputSettings.BackgroundBehavior previousBackground;
    private InputSettings.EditorInputBehaviorInPlayMode previousInputBehavior;

    [UnitySetUp]
    public IEnumerator EnterGame()
    {
        yield return new EnterPlayMode();
        previousRunInBackground = Application.runInBackground;
        previousBackground = InputSystem.settings.backgroundBehavior;
        previousInputBehavior = InputSystem.settings.editorInputBehaviorInPlayMode;
        Application.runInBackground = true;
        InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
        InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
        root = new GameObject("Frog Carry Test Objects");
        keyboard = InputSystem.AddDevice<Keyboard>();
        mouse = InputSystem.AddDevice<Mouse>();
    }

    [UnityTearDown]
    public IEnumerator LeaveGame()
    {
        Object.Destroy(root);
        InputSystem.RemoveDevice(keyboard);
        InputSystem.RemoveDevice(mouse);
        if (firstPad != null) InputSystem.RemoveDevice(firstPad);
        if (secondPad != null) InputSystem.RemoveDevice(secondPad);
        Application.runInBackground = previousRunInBackground;
        InputSystem.settings.backgroundBehavior = previousBackground;
        InputSystem.settings.editorInputBehaviorInPlayMode = previousInputBehavior;
        if (Application.isPlaying) yield return new ExitPlayMode();
    }

    private PlayerInput MakePlayer(Vector2 position, Gamepad pad = null)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Player/TopDownPlayer.prefab");
        var player = pad != null
            ? PlayerInput.Instantiate(prefab, controlScheme: "Gamepad", pairWithDevice: pad)
            : PlayerInput.Instantiate(prefab, controlScheme: "Keyboard&Mouse", pairWithDevices: new InputDevice[] { keyboard, mouse });
        player.transform.SetParent(root.transform);
        player.transform.position = position;
        player.GetComponent<Rigidbody2D>().position = position;
        Assert.That(player.GetComponent<PlayerFrogCarry>(), Is.Not.Null);
        return player;
    }

    private FrogWander MakeFrog(Vector2 position, string name = "SmallFrog")
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Frogs/{name}.prefab");
        var instance = Object.Instantiate(prefab, position, Quaternion.identity, root.transform);
        instance.SetActive(false);
        var frog = instance.GetComponent<FrogWander>();
        var settings = new SerializedObject(frog);
        settings.FindProperty("idleDuration").vector2Value = Vector2.one * 100f;
        settings.ApplyModifiedPropertiesWithoutUndo();
        instance.SetActive(true);
        Physics2D.SyncTransforms();
        return frog;
    }

    private static IEnumerator Ticks(int count)
    {
        float end = Time.fixedTime + count * Time.fixedDeltaTime;
        float deadline = Time.realtimeSinceStartup + 3f;
        while (Time.fixedTime < end && Time.realtimeSinceStartup < deadline)
            yield return null;
        Assert.That(Time.fixedTime, Is.GreaterThanOrEqualTo(end));
    }

    private IEnumerator KeyPress(Key key)
    {
        InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));
        yield return null;
        yield return null;
        InputSystem.QueueStateEvent(keyboard, new KeyboardState());
        yield return null;
        yield return null;
    }

    [UnityTest]
    public IEnumerator InteractStacksFrogsAndDropRemovesBottomWithoutRepeatingWhileHeld()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        var player = MakePlayer(origin);
        var first = MakeFrog(origin + Vector2.down * 0.55f);
        var second = MakeFrog(origin + Vector2.right * 0.9f, "LargeFrog");
        var third = MakeFrog(origin + Vector2.left * 1.05f);
        yield return null;
        var carry = player.GetComponent<PlayerFrogCarry>();
        var animator = player.GetComponent<Animator>();
        InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.E));
        yield return Ticks(10);
        Assert.That(carry.Count, Is.EqualTo(1), "Holding Interact must pick up only one frog.");
        Assert.That(carry.Frogs[0], Is.SameAs(first));
        InputSystem.QueueStateEvent(keyboard, new KeyboardState());
        yield return null;
        yield return null;
        yield return KeyPress(Key.E);
        yield return KeyPress(Key.E);
        Assert.That(carry.Count, Is.EqualTo(3));
        Assert.That(carry.Frogs[1], Is.SameAs(second));
        Assert.That(carry.Frogs[2], Is.SameAs(third));
        yield return Ticks(20);
        Assert.That(first.transform.position.y, Is.LessThan(second.transform.position.y));
        Assert.That(second.transform.position.y, Is.LessThan(third.transform.position.y));
        Assert.That(animator.GetCurrentAnimatorStateInfo(0).IsName("IdleHoldingFrogs"), Is.True);
        InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W, Key.LeftShift));
        yield return Ticks(5);
        Assert.That(animator.GetCurrentAnimatorStateInfo(0).IsName("WalkHoldingFrogs"), Is.True);
        Assert.That(animator.GetFloat("AnimationSpeed"), Is.EqualTo(1.75f));
        InputSystem.QueueStateEvent(keyboard, new KeyboardState());
        yield return Ticks(2);
        float secondHeight = second.transform.position.y;
        InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Q));
        yield return Ticks(20);
        Assert.That(carry.Count, Is.EqualTo(2), "Holding Drop must release only the bottom frog.");
        Assert.That(carry.Frogs[0], Is.SameAs(second));
        Assert.That(first.IsCarried, Is.False);
        Assert.That(first.GetComponent<Rigidbody2D>().simulated, Is.True);
        Assert.That(second.transform.position.y, Is.LessThan(secondHeight));
        Assert.That(second.GetComponentInChildren<SpriteRenderer>().bounds.min.y,
            Is.EqualTo(carry.HeadSupportPosition.y).Within(0.02f));
        InputSystem.QueueStateEvent(keyboard, new KeyboardState());
        yield return null;
        yield return null;
        yield return KeyPress(Key.Q);
        yield return KeyPress(Key.Q);
        Assert.That(carry.Count, Is.Zero);
        Assert.That(animator.GetBool("IsHoldingFrog"), Is.False);
        Assert.That(animator.GetCurrentAnimatorStateInfo(0).IsName("Idle"), Is.True);
    }

    [UnityTest]
    public IEnumerator GamepadPickupAndDropRemainSpecificToEachPlayer()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        firstPad = InputSystem.AddDevice<Gamepad>();
        secondPad = InputSystem.AddDevice<Gamepad>();
        var first = MakePlayer(origin, firstPad).GetComponent<PlayerFrogCarry>();
        var second = MakePlayer(origin + Vector2.right * 20f, secondPad).GetComponent<PlayerFrogCarry>();
        MakeFrog(origin + Vector2.down * 0.7f);
        MakeFrog(origin + new Vector2(20f, -0.7f));
        yield return null;
        var firstInteract = first.GetComponent<PlayerInput>().actions.FindAction("Player/Interact").controls.OfType<ButtonControl>().First(control => control.device == firstPad);
        var secondInteract = second.GetComponent<PlayerInput>().actions.FindAction("Player/Interact").controls.OfType<ButtonControl>().First(control => control.device == secondPad);
        var firstDrop = first.GetComponent<PlayerInput>().actions.FindAction("Player/Drop").controls.OfType<ButtonControl>().First(control => control.device == firstPad);
        InputSystem.QueueDeltaStateEvent(firstInteract, 1f);
        yield return Ticks(3);
        Assert.That(first.Count, Is.EqualTo(1));
        Assert.That(second.Count, Is.Zero);
        InputSystem.QueueDeltaStateEvent(firstInteract, 0f);
        InputSystem.QueueDeltaStateEvent(secondInteract, 1f);
        yield return Ticks(3);
        Assert.That(first.Count, Is.EqualTo(1));
        Assert.That(second.Count, Is.EqualTo(1));
        InputSystem.QueueDeltaStateEvent(secondInteract, 0f);
        InputSystem.QueueDeltaStateEvent(firstDrop, 1f);
        yield return Ticks(3);
        Assert.That(first.Count, Is.Zero);
        Assert.That(second.Count, Is.EqualTo(1));
    }

    [UnityTest]
    public IEnumerator PickupAndDropRespectWallsAndPreserveNonTriggerColliders()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        var player = MakePlayer(origin);
        var frog = MakeFrog(origin + Vector2.down * 0.8f);
        var wall = new GameObject("Pickup Wall");
        wall.transform.SetParent(root.transform);
        wall.transform.position = origin + Vector2.down * 0.4f;
        wall.AddComponent<BoxCollider2D>().size = new Vector2(3f, 0.1f);
        Physics2D.SyncTransforms();
        yield return null;
        var carry = player.GetComponent<PlayerFrogCarry>();
        Assert.That(carry.TryPickUpNearest(), Is.False);
        Object.Destroy(wall);
        yield return Ticks(1);
        Assert.That(carry.TryPickUpNearest(), Is.True);
        Vector2[] directions = { Vector2.down, Vector2.right, Vector2.up, Vector2.left };
        foreach (var direction in directions)
        {
            var side = new GameObject("Drop Wall");
            side.transform.SetParent(root.transform);
            side.transform.position = origin + direction * 0.5f;
            side.AddComponent<BoxCollider2D>().size = direction.x == 0f ? new Vector2(1.1f, 0.1f) : new Vector2(0.1f, 1.1f);
        }
        Physics2D.SyncTransforms();
        Assert.That(carry.TryDropBottom(), Is.True);
        yield return Ticks(20);
        Vector2 dropped = frog.GetComponent<Rigidbody2D>().position - origin;
        Assert.That(Mathf.Abs(dropped.x), Is.LessThan(0.3f));
        Assert.That(Mathf.Abs(dropped.y), Is.LessThan(0.3f));
        Assert.That(frog.GetComponent<Collider2D>().isTrigger, Is.False);
        Assert.That(frog.GetComponent<Rigidbody2D>().simulated, Is.True);
        Assert.That(Physics2D.GetIgnoreCollision(frog.GetComponent<Collider2D>(), player.GetComponent<Collider2D>()), Is.True);
    }

    [UnityTest]
    public IEnumerator CarryHopsHoldJumpFrameAndRestorePhysicsOnlyAfterLanding()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        var player = MakePlayer(origin);
        var carry = player.GetComponent<PlayerFrogCarry>();
        var frog = MakeFrog(origin + Vector2.down * 0.7f);
        yield return null;
        Vector3 start = frog.transform.position;
        Assert.That(carry.TryPickUpNearest(), Is.True);
        var animator = frog.GetComponentInChildren<Animator>();
        Assert.That(frog.IsCarryAnimating, Is.True);
        Assert.That(animator.enabled, Is.False);
        Assert.That(animator.GetCurrentAnimatorClipInfo(0)[0].clip.name.EndsWith("Jump"), Is.True);
        Assert.That(frog.GetComponent<Rigidbody2D>().simulated, Is.False);
        yield return Ticks(5);
        Assert.That(frog.IsCarryAnimating, Is.True);
        Assert.That(Vector3.Distance(frog.transform.position, start), Is.GreaterThan(0.05f));
        yield return Ticks(20);
        Assert.That(frog.IsCarryAnimating, Is.False);
        Assert.That(animator.enabled, Is.True);
        Assert.That(frog.GetComponentInChildren<SpriteRenderer>().bounds.min.y,
            Is.EqualTo(carry.HeadSupportPosition.y).Within(0.003f));
        Assert.That(carry.TryDropBottom(), Is.True);
        Vector2 landing = frog.DropPosition;
        Assert.That(frog.IsDropping, Is.True);
        Assert.That(frog.GetComponent<Rigidbody2D>().simulated, Is.False);
        Assert.That(animator.GetCurrentAnimatorClipInfo(0)[0].clip.name.EndsWith("Jump"), Is.True);
        yield return Ticks(5);
        Assert.That(frog.IsDropping, Is.True);
        Assert.That(frog.GetComponent<Rigidbody2D>().simulated, Is.False);
        yield return Ticks(20);
        Assert.That(frog.IsCarried, Is.False);
        Assert.That(frog.IsCarryAnimating, Is.False);
        Assert.That(frog.GetComponent<Rigidbody2D>().simulated, Is.True);
        Assert.That(animator.enabled, Is.True);
        Assert.That(Vector2.Distance(frog.GetComponent<Rigidbody2D>().position, landing), Is.LessThan(0.003f));
        Assert.That(frog.IsCarryAnimating, Is.False);
    }

    [UnityTest]
    public IEnumerator MixedSizeStackFollowsAuthoredAnchorPointsAndSettlesAfterBottomDrop()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        var player = MakePlayer(origin);
        var carry = player.GetComponent<PlayerFrogCarry>();
        var bottom = MakeFrog(origin + Vector2.down * 0.55f);
        var top = MakeFrog(origin + Vector2.right * 0.9f, "LargeFrog");
        top.transform.localScale *= 1.3f;
        yield return null;
        Assert.That(carry.TryPickUpNearest(), Is.True);
        yield return Ticks(20);
        Assert.That(carry.TryPickUpNearest(), Is.True);
        yield return Ticks(20);
        Assert.That(bottom.AnchorPoint, Is.SameAs(bottom.transform.GetChild(0)));
        Assert.That(top.AnchorPoint, Is.SameAs(top.transform.GetChild(0)));
        var topSprite = top.GetComponentInChildren<SpriteRenderer>();
        Assert.That(topSprite.bounds.min.y, Is.EqualTo(bottom.AnchorPoint.position.y).Within(0.003f));
        Assert.That(topSprite.bounds.center.x, Is.EqualTo(bottom.AnchorPoint.position.x).Within(0.003f));
        bottom.AnchorPoint.localPosition += new Vector3(0.12f, 0.08f, 0f);
        InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W));
        for (int i = 0; i < 10; i++)
        {
            yield return Ticks(1);
            Assert.That(topSprite.bounds.min.y, Is.EqualTo(bottom.AnchorPoint.position.y).Within(0.003f));
            Assert.That(topSprite.bounds.center.x, Is.EqualTo(bottom.AnchorPoint.position.x).Within(0.003f));
        }
        InputSystem.QueueStateEvent(keyboard, new KeyboardState());
        yield return Ticks(2);
        Vector3 topBefore = top.transform.position;
        Assert.That(carry.TryDropBottom(), Is.True);
        Assert.That(top.IsCarryAnimating, Is.True);
        Assert.That(Vector3.Distance(top.transform.position, topBefore), Is.LessThan(0.003f), "The upper frog must tween instead of snapping.");
        yield return Ticks(20);
        Assert.That(carry.Count, Is.EqualTo(1));
        Assert.That(top.IsCarryAnimating, Is.False);
        Assert.That(top.transform.position.y, Is.LessThan(topBefore.y));
        Assert.That(topSprite.bounds.min.y, Is.EqualTo(carry.HeadSupportPosition.y).Within(0.003f));
    }

    [UnityTest]
    public IEnumerator InterruptedCarryMotionsKillTweensAndKeepRemainingFrogsSupported()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        var player = MakePlayer(origin);
        var carry = player.GetComponent<PlayerFrogCarry>();
        var bottom = MakeFrog(origin + Vector2.down * 0.55f);
        var top = MakeFrog(origin + Vector2.right * 0.9f);
        yield return null;
        Assert.That(carry.TryPickUpNearest(), Is.True);
        Assert.That(carry.TryPickUpNearest(), Is.True);
        Assert.That(bottom.IsCarryAnimating && top.IsCarryAnimating, Is.True);
        Object.Destroy(bottom.gameObject);
        yield return Ticks(25);
        Assert.That(carry.Count, Is.EqualTo(1));
        Assert.That(top.GetComponentInChildren<SpriteRenderer>().bounds.min.y,
            Is.EqualTo(carry.HeadSupportPosition.y).Within(0.003f));
        carry.enabled = false;
        Assert.That(top.IsCarried, Is.False);
        Assert.That(top.GetComponent<Rigidbody2D>().simulated, Is.True);
        Assert.That(top.GetComponentInChildren<Animator>().enabled, Is.True);
        Assert.That(top.IsCarryAnimating, Is.False);
        yield return Ticks(20);
        Assert.That(top.IsCarried, Is.False);
    }

    [UnityTest]
    public IEnumerator PlayerWalksThroughGroundFrogAndDestroyingStackReleasesIt()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        var player = MakePlayer(origin);
        var frog = MakeFrog(origin + Vector2.down * 0.8f);
        yield return null;
        Assert.That(Physics2D.GetIgnoreCollision(player.GetComponent<Collider2D>(), frog.GetComponent<Collider2D>()), Is.True);
        Vector2 frogPosition = frog.GetComponent<Rigidbody2D>().position;
        InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.S));
        yield return Ticks(30);
        InputSystem.QueueStateEvent(keyboard, new KeyboardState());
        yield return Ticks(2);
        Assert.That(player.GetComponent<Rigidbody2D>().position.y, Is.LessThan(frogPosition.y - 0.5f));
        Assert.That(Vector2.Distance(frog.GetComponent<Rigidbody2D>().position, frogPosition), Is.LessThan(0.01f));
        Assert.That(player.GetComponent<PlayerFrogCarry>().TryPickUpNearest(), Is.True);
        Object.Destroy(player.gameObject);
        yield return null;
        Assert.That(frog != null, Is.True);
        Assert.That(frog.IsCarried, Is.False);
        Assert.That(frog.GetComponent<Rigidbody2D>().simulated, Is.True);
        Assert.That(frog.ReservationOwner, Is.Null);
    }
}
