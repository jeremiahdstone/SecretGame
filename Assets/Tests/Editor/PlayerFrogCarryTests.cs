using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.DualShock;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using UnityEngine.Tilemaps;

public class PlayerFrogCarryTests
{
    [UnityTest]
    public IEnumerator FrogShadowHidesDuringPickupCarryAndDropThenReturnsOnLanding()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        var player = MakePlayer(origin);
        var carry = player.GetComponent<PlayerCarry>();
        foreach (string size in new[] { "SmallFrog", "LargeFrog" })
        {
            var frog = MakeFrog(origin + Vector2.right * 0.6f, size);
            var shadow = frog.GetComponentInChildren<ShadowMaker>();
            Assert.That(shadow, Is.Not.Null);
            yield return null;
            float groundedStrength = ShadowStrength(shadow);
            Assert.That(groundedStrength, Is.GreaterThan(0f));
            Assert.That(carry.TryPickUpNearest(), Is.True);
            Assert.That(ShadowStrength(shadow), Is.Zero);
            yield return Ticks(20);
            Assert.That(ShadowStrength(shadow), Is.Zero);
            Assert.That(carry.TryDropBottom(), Is.True);
            Assert.That(frog.Carry.ReservesLanding, Is.True);
            Assert.That(ShadowStrength(shadow), Is.Zero);
            yield return Ticks(20);
            Assert.That(frog.Carry.IsTransported, Is.False);
            Assert.That(ShadowStrength(shadow), Is.EqualTo(groundedStrength));
            // Remove this size before testing the next nearest pickup.
            frog.gameObject.SetActive(false);
        }
    }

    private static float ShadowStrength(ShadowMaker shadow)
    {
        const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
        object stamp = typeof(ShadowMaker).GetProperty("Stamp", fields).GetValue(shadow);
        return (float)stamp.GetType().GetField("Strength", fields).GetValue(stamp);
    }

    [UnityTest]
    public IEnumerator TilemapFadeOnlyAffectsCoveredTilesAndRestoresColorLocks()
    {
        // This fixture's setup enters Play Mode and pairs this player's existing actions.
        Vector2 origin = new Vector2(1000f, 1000f);
        var player = MakePlayer(origin + Vector2.up * 0.3f);
        var gridObject = new GameObject("Fade Test Grid", typeof(Grid));
        gridObject.transform.SetParent(root.transform);
        gridObject.transform.position = origin;
        gridObject.GetComponent<Grid>().cellSize = Vector3.one * 3f;
        var instance = new GameObject("Fade Test Map", typeof(Tilemap), typeof(TilemapRenderer));
        instance.transform.SetParent(gridObject.transform, false);
        var map = instance.GetComponent<Tilemap>();
        map.tileAnchor = Vector3.zero;
        var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        texture.SetPixels(Enumerable.Repeat(Color.white, 4).ToArray());
        texture.Apply();
        var sprite = Sprite.Create(texture, new Rect(0, 0, 2, 2), Vector2.one * 0.5f, 1f);
        var tile = ScriptableObject.CreateInstance<Tile>();
        tile.sprite = sprite;
        var original = new Color(0.8f, 0.9f, 1f, 0.8f);
        TileFlags flags = TileFlags.LockColor | TileFlags.LockTransform;
        try
        {
            foreach (var cell in new[] { Vector3Int.zero, Vector3Int.right })
            {
                map.SetTile(cell, tile);
                map.SetTileFlags(cell, TileFlags.None);
                map.SetColor(cell, original);
                map.SetTileFlags(cell, flags);
            }
            var fade = instance.AddComponent<TilemapFoliageFade>();
            var settings = new SerializedObject(fade);
            settings.FindProperty("fadeDuration").floatValue = 0f;
            settings.FindProperty("fadedOpacity").floatValue = 0.7f;
            settings.ApplyModifiedPropertiesWithoutUndo();
            yield return Ticks(3);
            Assert.That(map.GetColor(Vector3Int.zero).a, Is.EqualTo(original.a * 0.7f).Within(0.001f));
            Assert.That(map.GetColor(Vector3Int.right), Is.EqualTo(original));
            Assert.That(map.GetTileFlags(Vector3Int.zero), Is.EqualTo(flags));
            var away = origin + Vector2.down * 3f;
            player.transform.position = away;
            player.GetComponent<Rigidbody2D>().position = away;
            yield return Ticks(3);
            Assert.That(map.GetColor(Vector3Int.zero), Is.EqualTo(original));
            var behind = origin + Vector2.up * 0.3f;
            player.transform.position = behind;
            player.GetComponent<Rigidbody2D>().position = behind;
            yield return Ticks(3);
            Assert.That(map.GetColor(Vector3Int.zero).a, Is.LessThan(original.a));
            fade.enabled = false;
            Assert.That(map.GetColor(Vector3Int.zero), Is.EqualTo(original));
            Assert.That(map.GetTileFlags(Vector3Int.zero), Is.EqualTo(flags));
        }
        finally
        {
            Object.Destroy(instance);
            Object.Destroy(tile);
            Object.Destroy(sprite);
            Object.Destroy(texture);
        }
    }

    private GameObject root;
    private Keyboard keyboard;
    private Mouse mouse;
    private Gamepad firstPad;
    private Gamepad secondPad;
    private bool previousRunInBackground;
    private int previousCaptureFramerate;
    private InputSettings.BackgroundBehavior previousBackground;
    private InputSettings.EditorInputBehaviorInPlayMode previousInputBehavior;

    [UnitySetUp]
    public IEnumerator EnterGame()
    {
        yield return new EnterPlayMode();
        previousRunInBackground = Application.runInBackground;
        previousCaptureFramerate = Time.captureFramerate;
        previousBackground = InputSystem.settings.backgroundBehavior;
        previousInputBehavior = InputSystem.settings.editorInputBehaviorInPlayMode;
        Application.runInBackground = true;
        Time.captureFramerate = 60;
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
        Time.captureFramerate = previousCaptureFramerate;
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
        Assert.That(player.GetComponent<PlayerCarry>(), Is.Not.Null);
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
    public IEnumerator PickupPromptTracksRangeWallsCarryAndPlayerInput()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        var player = MakePlayer(origin);
        var prompts = player.GetComponent<PlayerInteractionPrompts>();
        Assert.That(prompts, Is.Not.Null);
        var frog = MakeFrog(origin + Vector2.right * 2f);
        yield return null;
        yield return null;
        Assert.That(prompts.PickupTarget, Is.Null);

        frog.GetComponent<Rigidbody2D>().position = origin + Vector2.right * 0.8f;
        frog.transform.position = origin + Vector2.right * 0.8f;
        Physics2D.SyncTransforms();
        yield return null;
        yield return null;
        Assert.That(prompts.PickupTarget, Is.SameAs(frog.Carry));
        var prompt = player.transform.Find("Pickup Prompt");
        var label = prompt.GetComponentInChildren<TextMeshPro>();
        var icon = prompt.GetComponent<SpriteRenderer>();
        Assert.That(icon.enabled, Is.True);
        Assert.That(icon.sprite.name, Is.EqualTo("kb_dark_all_64"));
        Assert.That(label == null || !label.gameObject.activeSelf, Is.True);
        Assert.That(prompt.gameObject.activeSelf, Is.True);

        var wall = new GameObject("Prompt Wall");
        wall.transform.SetParent(root.transform);
        wall.transform.position = origin + Vector2.right * 0.4f;
        wall.AddComponent<BoxCollider2D>().size = new Vector2(0.1f, 1f);
        Physics2D.SyncTransforms();
        yield return null;
        yield return null;
        Assert.That(prompts.PickupTarget, Is.Null);
        Assert.That(prompt.gameObject.activeSelf, Is.False);
        wall.SetActive(false);
        Physics2D.SyncTransforms();

        player.DeactivateInput();
        yield return null;
        yield return null;
        Assert.That(prompts.PickupTarget, Is.Null);
        player.ActivateInput();
        yield return null;
        yield return null;
        Assert.That(prompts.PickupTarget, Is.SameAs(frog.Carry));
        Assert.That(player.GetComponent<PlayerCarry>().TryPickUpNearest(), Is.True);
        yield return null;
        yield return null;
        Assert.That(prompts.PickupTarget, Is.Null);
        Assert.That(prompt.gameObject.activeSelf, Is.False);
    }

    [UnityTest]
    public IEnumerator TakedownPromptRequiresRearPositionAndHidesAfterIncapacitation()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        firstPad = InputSystem.AddDevice<DualShockGamepad>();
        var player = MakePlayer(origin, firstPad);
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Enemies/StealthEnemy.prefab");
        var enemy = Object.Instantiate(prefab, origin + Vector2.down * 0.7f,
            Quaternion.identity, root.transform).GetComponent<StealthEnemyAI>();
        // Isolate takedown eligibility from detection turning the guard toward the player.
        var settings = new SerializedObject(enemy);
        settings.FindProperty("visionRange").floatValue = 0.1f;
        settings.FindProperty("closeVisionRange").floatValue = 0f;
        settings.FindProperty("enableTeamwork").boolValue = false;
        settings.ApplyModifiedPropertiesWithoutUndo();
        var prompts = player.GetComponent<PlayerInteractionPrompts>();
        yield return null;
        yield return null;
        Assert.That(prompts.TakedownTarget, Is.SameAs(enemy));
        var icon = player.transform.Find("Takedown Prompt").GetComponent<SpriteRenderer>();
        Assert.That(icon.sprite.texture.name, Is.EqualTo("controller_ps"));
        Assert.That(icon.gameObject.activeSelf, Is.True);

        // Put the player in front of the guard: rear position is still required.
        enemy.GetComponent<Rigidbody2D>().position = origin + Vector2.up * 0.7f;
        enemy.transform.position = origin + Vector2.up * 0.7f;
        Physics2D.SyncTransforms();
        yield return null;
        yield return null;
        Assert.That(prompts.TakedownTarget, Is.Null);
        Assert.That(icon.gameObject.activeSelf, Is.False);

        enemy.GetComponent<Rigidbody2D>().position = origin + Vector2.down * 0.7f;
        enemy.transform.position = origin + Vector2.down * 0.7f;
        Physics2D.SyncTransforms();
        yield return null;
        yield return null;
        Assert.That(prompts.TakedownTarget, Is.SameAs(enemy));
        enemy.Incapacitate();
        yield return null;
        yield return null;
        Assert.That(prompts.TakedownTarget, Is.Null);
        Assert.That(icon.gameObject.activeSelf, Is.False);
    }

    [UnityTest]
    public IEnumerator TakedownGraceExpiresAndStillRequiresRearPositionAndClearPath()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        var player = MakePlayer(origin);
        var movement = player.GetComponent<Movement>();
        var enemy = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Enemies/StealthEnemy.prefab"),
            origin + Vector2.down * 0.9f, Quaternion.identity, root.transform).GetComponent<StealthEnemyAI>();
        var settings = new SerializedObject(enemy);
        settings.FindProperty("visionRange").floatValue = 0.1f;
        settings.FindProperty("closeVisionRange").floatValue = 0f;
        settings.FindProperty("patrolSpeed").floatValue = 0f;
        settings.FindProperty("enableTeamwork").boolValue = false;
        settings.ApplyModifiedPropertiesWithoutUndo();
        yield return null;
        // Facing away does not prevent a valid rear approach.
        Assert.That(enemy.CanBeTakenDown(origin, Vector2.up, 1f, 180f), Is.True);
        Assert.That(enemy.CanBeTakenDown((Vector2)enemy.transform.position + new Vector2(0.8f, 0.1f),
            Vector2.right, 1f, 180f), Is.True, "A shallow rear approach need not line up directly with the guard's back.");
        Assert.That(movement.FindTakedownTarget(), Is.SameAs(enemy));
        enemy.transform.position = origin + Vector2.down * 1.2f;
        enemy.GetComponent<Rigidbody2D>().position = enemy.transform.position;
        Physics2D.SyncTransforms();
        Assert.That(movement.FindTakedownTarget(), Is.SameAs(enemy));
        yield return Ticks(20);
        Assert.That(movement.FindTakedownTarget(), Is.Null, "Grace must expire outside normal range.");

        enemy.transform.position = origin + Vector2.down * 0.9f;
        enemy.GetComponent<Rigidbody2D>().position = enemy.transform.position;
        Physics2D.SyncTransforms();
        Assert.That(movement.FindTakedownTarget(), Is.SameAs(enemy));
        var wall = new GameObject("Takedown Wall");
        wall.transform.SetParent(root.transform);
        wall.transform.position = origin + Vector2.down * 0.45f;
        wall.AddComponent<BoxCollider2D>().size = new Vector2(2f, 0.1f);
        Physics2D.SyncTransforms();
        Assert.That(movement.FindTakedownTarget(), Is.Null, "Grace cannot permit a hit through a wall.");
    }

    [UnityTest]
    public IEnumerator BoundAttackHitsEnemyThatStepsJustOutsideRangeDuringWindup()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        firstPad = InputSystem.AddDevice<Gamepad>();
        var player = MakePlayer(origin, firstPad);
        var enemy = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Enemies/StealthEnemy.prefab"),
            origin + Vector2.down * 0.95f, Quaternion.identity, root.transform).GetComponent<StealthEnemyAI>();
        var settings = new SerializedObject(enemy);
        settings.FindProperty("patrolSpeed").floatValue = 0f;
        settings.FindProperty("enableTeamwork").boolValue = false;
        settings.ApplyModifiedPropertiesWithoutUndo();
        yield return null;
        yield return null;
        var attack = player.actions.FindAction("Player/Attack").controls
            .OfType<ButtonControl>().First(control => control.device == firstPad);
        Assert.That(player.GetComponent<Movement>().FindTakedownTarget(), Is.SameAs(enemy));
        Write(attack, 1f);
        yield return null;
        enemy.transform.position = origin + Vector2.down * 1.15f;
        enemy.GetComponent<Rigidbody2D>().position = enemy.transform.position;
        Physics2D.SyncTransforms();
        Write(attack, 0f);
        yield return Ticks(12);
        Assert.That(enemy.CurrentState, Is.EqualTo(StealthEnemyAI.State.Incapacitated));
    }

    [Test]
    public void TacklePenaltyCountsEmptyStackHitsCanBeDisabledAndClampsTimerAtZero()
    {
        var run = new RunData(12f, null, null);
        run.RecordTackle(5);
        Assert.That(run.remainingTime, Is.EqualTo(7f));
        Assert.That(run.TackleTimeLost, Is.EqualTo(5));
        Assert.That(run.timesCaught, Is.EqualTo(1));
        run.RecordTackle(0);
        Assert.That(run.remainingTime, Is.EqualTo(7f));
        Assert.That(run.timesCaught, Is.EqualTo(2));
        run.RecordTackle(10);
        Assert.That(run.remainingTime, Is.Zero);
        Assert.That(run.DepositTimeEarned, Is.Zero);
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
        var carry = player.GetComponent<PlayerCarry>();
        var animator = player.GetComponent<Animator>();
        InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.E));
        yield return Ticks(10);
        Assert.That(carry.Count, Is.EqualTo(1), "Holding Interact must pick up only one frog.");
        Assert.That(carry.Items[0], Is.SameAs(first.Carry));
        InputSystem.QueueStateEvent(keyboard, new KeyboardState());
        yield return null;
        yield return null;
        yield return KeyPress(Key.E);
        yield return KeyPress(Key.E);
        Assert.That(carry.Count, Is.EqualTo(3));
        Assert.That(carry.Items[1], Is.SameAs(second.Carry));
        Assert.That(carry.Items[2], Is.SameAs(third.Carry));
        yield return Ticks(20);
        Assert.That(first.transform.position.y, Is.LessThan(second.transform.position.y));
        Assert.That(second.transform.position.y, Is.LessThan(third.transform.position.y));
        Assert.That(animator.GetCurrentAnimatorStateInfo(0).IsName("IdleHoldingFrogs"), Is.True);
        InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W, Key.LeftShift));
        yield return Ticks(5);
        Assert.That(animator.GetCurrentAnimatorStateInfo(0).IsName("WalkHoldingFrogs"), Is.True);
        var movementSettings = new SerializedObject(player.GetComponent<Movement>());
        float sprintScale = movementSettings.FindProperty("sprintAnimationMultiplier").floatValue;
        float slowdown = movementSettings.FindProperty("slowdownPerFrog").floatValue;
        Assert.That(animator.GetFloat("AnimationSpeed"), Is.EqualTo(sprintScale * Mathf.Pow(1f - slowdown, 3f)).Within(0.001f));
        InputSystem.QueueStateEvent(keyboard, new KeyboardState());
        yield return Ticks(2);
        float secondHeight = second.transform.position.y;
        InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Q));
        yield return Ticks(20);
        Assert.That(carry.Count, Is.EqualTo(2), "Holding Drop must release only the bottom frog.");
        Assert.That(carry.Items[0], Is.SameAs(second.Carry));
        Assert.That(first.Carry.IsTransported, Is.False);
        Assert.That(first.GetComponent<Rigidbody2D>().simulated, Is.True);
        Assert.That(second.transform.position.y, Is.LessThan(secondHeight));
        Assert.That(second.GetComponentInChildren<Animator>().GetComponent<SpriteRenderer>().bounds.min.y,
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
    public IEnumerator HitDropsTopHalfRoundedUpAndRestoresGroundFrogs()
    {
        for (int count = 0; count <= 5; count++)
        {
            Vector2 origin = new Vector2(1000f + count * 10f, 1000f);
            var carry = MakePlayer(origin).GetComponent<PlayerCarry>();
            var frogs = new FrogWander[count];
            for (int i = 0; i < count; i++)
            {
                frogs[i] = MakeFrog(origin + Vector2.down * 0.7f);
                Assert.That(carry.TryPickUpNearest(), Is.True);
            }
            yield return Ticks(20);
            Assert.That(carry.DropHalfFromHit(Vector2.right), Is.EqualTo((count + 1) / 2));
            Assert.That(carry.Count, Is.EqualTo(count / 2));
            yield return Ticks(25);
            for (int i = 0; i < count; i++)
            {
                Assert.That(frogs[i].Carry.IsTransported, Is.EqualTo(i < count / 2));
                Assert.That(frogs[i].GetComponent<Rigidbody2D>().simulated, Is.EqualTo(i >= count / 2));
            }
            Assert.That(carry.GetComponent<Animator>().GetBool("IsHoldingFrog"), Is.EqualTo(count / 2 > 0));
        }
    }

    [UnityTest]
    public IEnumerator HitJoltOverridesHeldMovementThenReturnsControlAndClearsOnDisable()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        firstPad = InputSystem.AddDevice<Gamepad>();
        var player = MakePlayer(origin, firstPad);
        yield return null;
        var moveControl = player.actions.FindAction("Player/Move").controls
            .OfType<StickControl>().First(control => control.device == firstPad);
        InputSystem.QueueDeltaStateEvent(moveControl, Vector2.left);
        yield return Ticks(3);
        var movement = player.GetComponent<Movement>();
        var body = player.GetComponent<Rigidbody2D>();
        Assert.That(movement.MoveInput.x, Is.LessThan(-0.9f));
        Vector2 impactPosition = body.position;

        // An empty-handed player must still recoil, even while holding movement into the hit.
        Assert.That(player.GetComponent<PlayerCarry>().Count, Is.Zero);
        movement.ApplyHitJolt(Vector2.right);
        yield return Ticks(3);
        Assert.That(movement.IsHitReacting, Is.True);
        Assert.That(movement.MoveInput, Is.EqualTo(Vector2.zero));
        Assert.That(body.linearVelocity.x, Is.GreaterThan(0f));
        Assert.That(body.position.x, Is.GreaterThan(impactPosition.x + 0.1f));
        yield return Ticks(12);
        Assert.That(movement.IsStunned, Is.True, "Stun must outlast the initial knockback.");
        Assert.That(movement.MoveInput, Is.EqualTo(Vector2.zero));
        Assert.That(body.linearVelocity, Is.EqualTo(Vector2.zero));
        var attack = player.actions.FindAction("Player/Attack").controls
            .OfType<ButtonControl>().First(control => control.device == firstPad);
        WriteMovementAndButtons(moveControl, Vector2.left, attack, 1f);
        yield return Ticks(3);
        Assert.That(player.GetComponent<Animator>().GetBool("IsAttacking"), Is.False);
        WriteMovementAndButtons(moveControl, Vector2.left, attack, 0f);
        yield return Ticks(37);
        Assert.That(movement.IsHitReacting, Is.False);
        Assert.That(movement.MoveInput.x, Is.LessThan(-0.9f));
        Assert.That(body.linearVelocity.x, Is.LessThan(0f));

        movement.ApplyHitJolt(Vector2.up);
        movement.enabled = false;
        Assert.That(movement.IsHitReacting, Is.False);
        Assert.That(body.linearVelocity, Is.EqualTo(Vector2.zero));
        InputSystem.QueueDeltaStateEvent(moveControl, Vector2.zero);
        movement.enabled = true;
        yield return Ticks(3);
        Assert.That(body.linearVelocity, Is.EqualTo(Vector2.zero));
    }

    [UnityTest]
    public IEnumerator HitJoltStopsAtSolidWalls()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        var player = MakePlayer(origin);
        var wall = new GameObject("Knockback Wall");
        wall.transform.SetParent(root.transform);
        wall.transform.position = origin + Vector2.right * 0.5f;
        var wallCollider = wall.AddComponent<BoxCollider2D>();
        wallCollider.size = new Vector2(0.1f, 3f);
        Physics2D.SyncTransforms();
        yield return null;

        player.GetComponent<Movement>().ApplyHitJolt(Vector2.right);
        yield return Ticks(15);
        var body = player.GetComponent<Rigidbody2D>();
        Assert.That(body.position.x, Is.GreaterThan(origin.x));
        Assert.That(body.position.x, Is.LessThan(origin.x + 0.23f));
        Assert.That(player.GetComponent<Collider2D>().Distance(wallCollider).distance,
            Is.GreaterThanOrEqualTo(-Physics2D.defaultContactOffset));
        Assert.That(player.GetComponent<Movement>().IsStunned, Is.True);
        yield return Ticks(45);
        Assert.That(player.GetComponent<Movement>().IsHitReacting, Is.False);
    }

    [UnityTest]
    public IEnumerator HitWobbleTiltsPlayerAndSurvivingStackThenRestoresRenderingAndRotations()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        var player = MakePlayer(origin);
        var movement = player.GetComponent<Movement>();
        var settings = new SerializedObject(movement);
        settings.FindProperty("hitJoltSpeed").floatValue = 0f;
        settings.ApplyModifiedPropertiesWithoutUndo();
        var carry = player.GetComponent<PlayerCarry>();
        var frogs = new FrogWander[4];
        for (int i = 0; i < frogs.Length; i++)
        {
            frogs[i] = MakeFrog(origin + Vector2.down * 0.7f);
            Assert.That(carry.TryPickUpNearest(), Is.True);
        }
        yield return Ticks(20);
        Quaternion playerRotation = player.transform.rotation;
        movement.ApplyHitJolt(Vector2.right);
        Assert.That(carry.DropHalfFromHit(Vector2.right), Is.EqualTo(2));
        Assert.That(carry.TryDropBottom(), Is.False);
        Assert.That(carry.TryPickUpNearest(), Is.False);
        var visual = player.transform.Find("Hit Wobble Visual");
        Assert.That(visual, Is.Not.Null);
        float largestAngle = 0f;
        float smallestAngle = 0f;
        float wobbleDeadline = Time.time + 0.7f;
        float realtimeDeadline = Time.realtimeSinceStartup + 3f;
        // Observe the rendered effect while the real DOTween and carry LateUpdates run.
        while (Time.time < wobbleDeadline && Time.realtimeSinceStartup < realtimeDeadline)
        {
            yield return null;
            if (!visual.GetComponent<SpriteRenderer>().enabled)
                break;
            float angle = movement.HitWobbleAngle;
            largestAngle = Mathf.Max(largestAngle, angle);
            smallestAngle = Mathf.Min(smallestAngle, angle);
            Assert.That(visual.GetComponent<SpriteRenderer>().enabled, Is.True);
            Assert.That(player.GetComponent<SpriteRenderer>().forceRenderingOff, Is.True);
            Assert.That(player.transform.rotation, Is.EqualTo(playerRotation));
            Assert.That(Vector2.Distance(player.GetComponent<Rigidbody2D>().position, origin), Is.LessThan(0.01f));
            foreach (var frog in carry.Items)
                Assert.That(Mathf.DeltaAngle(0f, frog.transform.eulerAngles.z), Is.EqualTo(angle).Within(0.01f));
        }
        Assert.That(largestAngle, Is.GreaterThan(1f), "The player and stack must visibly lean.");
        Assert.That(smallestAngle, Is.LessThan(-0.2f), "The wobble must swing back in the opposite direction.");
        yield return Ticks(8);
        Assert.That(movement.HitWobbleAngle, Is.Zero);
        Assert.That(player.GetComponent<SpriteRenderer>().forceRenderingOff, Is.False);
        Assert.That(visual.GetComponent<SpriteRenderer>().enabled, Is.False);
        foreach (var frog in frogs)
            Assert.That(Quaternion.Angle(frog.transform.rotation, Quaternion.identity), Is.LessThan(0.01f));

        movement.ApplyHitJolt(Vector2.right);
        yield return Ticks(3);
        movement.enabled = false;
        yield return null;
        Assert.That(movement.IsStunned, Is.False);
        Assert.That(movement.HitWobbleAngle, Is.Zero);
        Assert.That(player.GetComponent<SpriteRenderer>().forceRenderingOff, Is.False);
        foreach (var frog in carry.Items)
            Assert.That(Quaternion.Angle(frog.transform.rotation, Quaternion.identity), Is.LessThan(0.01f));
    }

    [UnityTest]
    public IEnumerator AttacksAllowMovementAndNewPressRestartsAnimationDuringCooldown()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        firstPad = InputSystem.AddDevice<Gamepad>();
        var player = MakePlayer(origin, firstPad);
        var settings = new SerializedObject(player.GetComponent<Movement>());
        settings.FindProperty("attackDuration").floatValue = 1f;
        settings.FindProperty("attackCooldown").floatValue = 10f;
        settings.ApplyModifiedPropertiesWithoutUndo();
        yield return null;
        var move = player.actions.FindAction("Player/Move").controls
            .OfType<StickControl>().First(control => control.device == firstPad);
        var sprint = player.actions.FindAction("Player/Sprint").controls
            .OfType<ButtonControl>().First(control => control.device == firstPad);
        var attack = player.actions.FindAction("Player/Attack").controls
            .OfType<ButtonControl>().First(control => control.device == firstPad);
        WriteMovementAndButtons(move, Vector2.right, sprint, 1f, attack, 1f);
        yield return Ticks(3);
        var movement = player.GetComponent<Movement>();
        var body = player.GetComponent<Rigidbody2D>();
        var animator = player.GetComponent<Animator>();
        Assert.That(animator.GetCurrentAnimatorStateInfo(0).IsName("Attack"), Is.True);
        Assert.That(movement.MoveInput.x, Is.GreaterThan(0.9f));
        Assert.That(movement.IsSprinting, Is.True);
        Assert.That(body.linearVelocity.x, Is.EqualTo(movement.CurrentSpeed).Within(0.02f));
        WriteMovementAndButtons(move, Vector2.right, sprint, 1f, attack, 0f);
        yield return Ticks(7);
        float beforeRestart = animator.GetCurrentAnimatorStateInfo(0).normalizedTime;
        Vector2 beforePosition = body.position;
        WriteMovementAndButtons(move, Vector2.right, sprint, 1f, attack, 1f);
        yield return null;
        yield return null;
        float afterRestart = animator.GetCurrentAnimatorStateInfo(0).normalizedTime;
        Assert.That(afterRestart, Is.LessThan(beforeRestart), "A new press must restart the active attack despite its cooldown.");
        yield return Ticks(4);
        Assert.That(animator.GetCurrentAnimatorStateInfo(0).normalizedTime, Is.GreaterThan(afterRestart + 0.05f),
            "Holding Attack must let the restarted animation advance.");
        Assert.That(body.position.x, Is.GreaterThan(beforePosition.x + 0.1f));
        WriteMovementAndButtons(move, Vector2.zero, sprint, 0f, attack, 0f);
        yield return Ticks(60);
        Assert.That(animator.GetBool("IsAttacking"), Is.False);
        Assert.That(animator.GetCurrentAnimatorStateInfo(0).IsName("Idle"), Is.True);
    }

    [UnityTest]
    public IEnumerator RestartingAttackCancelsTheInterruptedSwingsPendingHit()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        firstPad = InputSystem.AddDevice<Gamepad>();
        var player = MakePlayer(origin, firstPad);
        var settings = new SerializedObject(player.GetComponent<Movement>());
        settings.FindProperty("attackDuration").floatValue = 1f;
        settings.FindProperty("attackHitDelay").floatValue = 0.5f;
        settings.FindProperty("attackCooldown").floatValue = 10f;
        settings.ApplyModifiedPropertiesWithoutUndo();
        var enemyPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Enemies/StealthEnemy.prefab");
        var enemy = Object.Instantiate(enemyPrefab, origin + Vector2.down * 0.8f, Quaternion.identity, root.transform)
            .GetComponent<StealthEnemyAI>();
        yield return null;
        var attack = player.actions.FindAction("Player/Attack").controls
            .OfType<ButtonControl>().First(control => control.device == firstPad);
        Write(attack, 1f);
        yield return Ticks(8);
        Write(attack, 0f);
        yield return Ticks(2);
        Write(attack, 1f);
        yield return Ticks(18);
        Assert.That(enemy.CurrentState, Is.Not.EqualTo(StealthEnemyAI.State.Incapacitated),
            "The cancelled swing must not hit at its original deadline.");
        Write(attack, 0f);
        yield return Ticks(12);
        Assert.That(enemy.CurrentState, Is.EqualTo(StealthEnemyAI.State.Incapacitated),
            "The restarted swing must still apply its own hit after its new delay.");
    }

    [UnityTest]
    public IEnumerator GamepadPickupAndDropRemainSpecificToEachPlayer()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        firstPad = InputSystem.AddDevice<Gamepad>();
        secondPad = InputSystem.AddDevice<Gamepad>();
        var first = MakePlayer(origin, firstPad).GetComponent<PlayerCarry>();
        var second = MakePlayer(origin + Vector2.right * 20f, secondPad).GetComponent<PlayerCarry>();
        MakeFrog(origin + Vector2.down * 0.7f);
        MakeFrog(origin + new Vector2(20f, -0.7f));
        yield return null;
        var firstInteract = first.GetComponent<PlayerInput>().actions.FindAction("Player/Interact").controls.OfType<ButtonControl>().First(control => control.device == firstPad);
        var secondInteract = second.GetComponent<PlayerInput>().actions.FindAction("Player/Interact").controls.OfType<ButtonControl>().First(control => control.device == secondPad);
        var firstDrop = first.GetComponent<PlayerInput>().actions.FindAction("Player/Drop").controls.OfType<ButtonControl>().First(control => control.device == firstPad);
        Write(firstInteract, 1f);
        yield return Ticks(3);
        Assert.That(first.Count, Is.EqualTo(1));
        Assert.That(second.Count, Is.Zero);
        Write(firstInteract, 0f);
        Write(secondInteract, 1f);
        yield return Ticks(3);
        Assert.That(first.Count, Is.EqualTo(1));
        Assert.That(second.Count, Is.EqualTo(1));
        Write(secondInteract, 0f);
        Write(firstDrop, 1f);
        yield return Ticks(3);
        Assert.That(first.Count, Is.Zero);
        Assert.That(second.Count, Is.EqualTo(1));
    }

    [UnityTest]
    public IEnumerator InteractPressPicksUpNearestFrogOrPlayerWhoCanStruggleFree()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        firstPad = InputSystem.AddDevice<Gamepad>();
        secondPad = InputSystem.AddDevice<DualShockGamepad>();
        var first = MakePlayer(origin, firstPad);
        var second = MakePlayer(origin + Vector2.right, secondPad);
        var firstCarry = first.GetComponent<PlayerCarry>();
        var secondCarry = second.GetComponent<PlayerCarry>();
        var passenger = second.GetComponent<Carryable>();
        var frog = MakeFrog(origin + Vector2.left * 0.7f);
        var nestedFrog = MakeFrog(origin + Vector2.right * 1.75f);
        yield return null;
        Assert.That(secondCarry.TryPickUpNearest(), Is.True);

        var interact = BoundButton(first, "Interact", firstPad);
        yield return Tap(interact);
        Assert.That(firstCarry.Items, Is.EqualTo(new[] { frog.Carry }));
        Write(interact, 1f);
        yield return Ticks(2);
        Assert.That(firstCarry.Items, Is.EqualTo(new[] { frog.Carry, passenger }));
        Write(interact, 0f);
        Assert.That(secondCarry.Items, Is.EqualTo(new[] { nestedFrog.Carry }));
        Assert.That(firstCarry.TotalWeight, Is.EqualTo(3f));
        Assert.That(first.GetComponent<Carryable>().TryCarry(second.transform, secondCarry), Is.False);
        Assert.That(first.GetComponent<Carryable>().TryCarry(first.transform, firstCarry), Is.False);
        Assert.That(second.GetComponent<Rigidbody2D>().simulated, Is.False);
        Assert.That(second.inputIsActive, Is.True);
        Assert.That(second.transform.Find("Struggle Prompt")?.GetComponent<SpriteRenderer>().sprite, Is.Not.Null);

        // Removing something from a carried stack immediately changes its carrier's weight.
        Object.Destroy(nestedFrog.gameObject);
        yield return null;
        Assert.That(firstCarry.TotalWeight, Is.EqualTo(2f));
        var struggle = BoundButton(second, "Drop", secondPad);
        for (int i = 0; i < 4; i++)
            yield return Tap(struggle);
        Assert.That(passenger.IsHeld, Is.True);
        yield return Tap(struggle);
        Assert.That(passenger.State, Is.EqualTo(CarryState.Dropping));
        Assert.That(firstCarry.Items, Is.EqualTo(new[] { frog.Carry }));
        yield return Ticks(20);
        Assert.That(passenger.IsGrounded, Is.True);
        Assert.That(second.GetComponent<Rigidbody2D>().simulated, Is.True);
        Assert.That(firstCarry.FindPickupTarget(), Is.Null);
        yield return Ticks(24);
        Assert.That(firstCarry.FindPickupTarget(), Is.SameAs(passenger));
    }

    [UnityTest]
    public IEnumerator PickupCatchesThrownFrogAndCancelsItsLanding()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        firstPad = InputSystem.AddDevice<Gamepad>();
        secondPad = InputSystem.AddDevice<Gamepad>();
        var thrower = MakePlayer(origin, firstPad);
        var catcher = MakePlayer(origin + new Vector2(0.8f, -1f), secondPad);
        var frog = MakeFrog(origin + Vector2.left * 0.65f).Carry;
        int landings = 0;
        frog.Landed += _ => landings++;
        yield return null;
        Assert.That(thrower.GetComponent<PlayerCarry>().TryPickUpNearest(), Is.True);
        yield return Ticks(18);
        yield return Tap(BoundButton(thrower, "Throw", firstPad));
        Assert.That(frog.State, Is.EqualTo(CarryState.Thrown));
        yield return Tap(BoundButton(catcher, "Interact", secondPad));
        Assert.That(catcher.GetComponent<PlayerCarry>().Items, Is.EqualTo(new[] { frog }));
        Assert.That(thrower.GetComponent<PlayerCarry>().TryPickUpNearest(), Is.False);
        yield return Ticks(30);
        Assert.That(frog.IsHeld, Is.True);
        Assert.That(landings, Is.Zero);
    }

    [UnityTest]
    public IEnumerator PassengerCanStruggleOutOfBushWhileCarrierRemainsHidden()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        firstPad = InputSystem.AddDevice<Gamepad>();
        secondPad = InputSystem.AddDevice<Gamepad>();
        var carrier = MakePlayer(origin, firstPad);
        var passenger = MakePlayer(origin + Vector2.right, secondPad);
        var item = passenger.GetComponent<Carryable>();
        yield return null;
        var interact = BoundButton(carrier, "Interact", firstPad);
        yield return Tap(interact);
        Assert.That(item.IsHeld, Is.True);

        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Bush.prefab");
        var bush = Object.Instantiate(prefab, origin + Vector2.up, Quaternion.identity, root.transform);
        yield return Tap(interact);
        yield return Ticks(22);
        Assert.That(BushHideout.IsHidden(carrier.transform), Is.True);
        var glyph = passenger.transform.Find("Struggle Prompt");
        var bushVisual = bush.transform.Find("Visual");
        Assert.That(glyph.gameObject.activeSelf, Is.True);
        Assert.That(glyph.position.x, Is.EqualTo(bushVisual.position.x).Within(0.01f));
        var struggle = BoundButton(passenger, "Drop", secondPad);
        Write(struggle, 1f);
        yield return Ticks(2);
        Assert.That(Quaternion.Angle(bushVisual.localRotation, Quaternion.identity), Is.GreaterThan(0.1f));
        Assert.That(passenger.GetComponent<SpriteRenderer>().enabled, Is.False);
        Assert.That(passenger.transform.Find("Carry Motion Visual"), Is.Null);
        Write(struggle, 0f);
        yield return Ticks(2);
        for (int i = 1; i < 5; i++)
            yield return Tap(struggle);
        Assert.That(item.State, Is.EqualTo(CarryState.Dropping));
        yield return Ticks(22);
        Assert.That(item.IsGrounded, Is.True);
        Assert.That(passenger.GetComponent<SpriteRenderer>().enabled, Is.True);
        Assert.That(passenger.GetComponent<Rigidbody2D>().simulated, Is.True);
        Assert.That(passenger.inputIsActive, Is.True);
        Assert.That(BushHideout.IsHidden(carrier.transform), Is.True);
        Assert.That(bush.GetComponent<BushHideout>().OccupantCount, Is.EqualTo(1));
    }

    [UnityTest]
    public IEnumerator ThrowPressShortensForLandingFootprintAndClearsLowObstacle()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        firstPad = InputSystem.AddDevice<Gamepad>();
        var player = MakePlayer(origin, firstPad);
        var carry = player.GetComponent<PlayerCarry>();
        var frog = MakeFrog(origin + Vector2.right * 0.7f).Carry;
        var wall = MakeThrowObstacle(origin + Vector2.down * 1.5f, new Vector2(1f, 0.2f), "LowObstacle");
        Vector2 maxLanding = origin + Vector2.down * 3f;
        yield return null;
        Assert.That(carry.TryPickUpNearest(), Is.True);
        var top = MakeFrog(origin + Vector2.left * 0.7f).Carry;
        Assert.That(carry.TryPickUpNearest(), Is.True);
        yield return Ticks(18);
        var throwing = BoundButton(player, "Throw", firstPad);
        // The endpoint itself is clear, but the frog's footprint overlaps the edge.
        MakeThrowObstacle(maxLanding + Vector2.right * frog.GroundExtents.x,
            new Vector2(0.1f, 0.25f), "Obstacle");
        Write(throwing, 1f);
        yield return Ticks(2);
        Assert.That(frog.State, Is.EqualTo(CarryState.Thrown));
        Assert.That(carry.Items, Is.EqualTo(new[] { top }));
        Vector2 landing = frog.LandingPosition;
        Assert.That(landing.x, Is.EqualTo(origin.x));
        Assert.That(origin.y - landing.y, Is.InRange(2.5f, 2.95f));
        Assert.That(player.GetComponents<AudioSource>().Any(source => Mathf.Approximately(source.pitch, 0.8f)), Is.True);
        var animator = player.GetComponent<Animator>();
        var throwPose = animator.GetCurrentAnimatorStateInfo(0);
        Assert.That(throwPose.IsName("Attack"), Is.True);
        var attackClip = animator.GetCurrentAnimatorClipInfo(0)[0].clip;
        Assert.That(throwPose.normalizedTime, Is.EqualTo(1f / (attackClip.length * attackClip.frameRate)).Within(0.002f));
        yield return Ticks(9);
        var shadow = frog.GetComponentInChildren<ShadowMaker>();
        var airborne = frog.transform.Find("Carry Motion Visual");
        Assert.That(ShadowStrength(shadow), Is.GreaterThan(0f));
        Assert.That(shadow.transform.rotation, Is.EqualTo(Quaternion.identity));
        Assert.That(airborne.position.y, Is.GreaterThan(frog.transform.position.y));
        Assert.That(Quaternion.Angle(airborne.rotation, shadow.transform.rotation), Is.GreaterThan(1f));
        Assert.That(wall.activeSelf, Is.True);
        yield return Ticks(12);
        Assert.That(frog.State, Is.EqualTo(CarryState.Thrown));
        yield return Ticks(10);
        Assert.That(frog.IsGrounded, Is.True);
        Assert.That(Vector2.Distance(frog.GroundPosition, landing), Is.LessThan(0.01f));
        yield return Ticks(12);
        Assert.That(airborne.GetComponent<SpriteRenderer>().enabled, Is.False);
        Assert.That(carry.Items, Is.EqualTo(new[] { top }), "Holding Throw must not launch a second item.");
        Write(throwing, 0f);
        yield return Ticks(2);
        Assert.That(carry.Items, Is.EqualTo(new[] { top }), "Releasing Throw must not launch another item.");
    }

    [UnityTest]
    public IEnumerator ThrowCarriesPassengersStackAndMovementResumesOnLanding()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        firstPad = InputSystem.AddDevice<Gamepad>();
        secondPad = InputSystem.AddDevice<Gamepad>();
        var first = MakePlayer(origin, firstPad);
        var second = MakePlayer(origin + Vector2.right, secondPad);
        var passenger = second.GetComponent<Carryable>();
        var passengerCarry = second.GetComponent<PlayerCarry>();
        var frog = MakeFrog(origin + Vector2.right * 1.75f).Carry;
        yield return null;
        Assert.That(passengerCarry.TryPickUpNearest(), Is.True);
        var interact = BoundButton(first, "Interact", firstPad);
        Write(interact, 1f);
        yield return Ticks(2);
        Write(interact, 0f);
        Assert.That(passenger.IsHeld, Is.True);

        var move = second.actions.FindAction("Player/Move").controls.OfType<StickControl>()
            .First(control => control.device == secondPad);
        InputSystem.QueueDeltaStateEvent(move, Vector2.right);
        yield return Tap(BoundButton(first, "Throw", firstPad));
        Assert.That(passenger.State, Is.EqualTo(CarryState.Thrown));
        Assert.That(Vector2.Distance(passenger.LandingPosition, origin + Vector2.down * 3f), Is.LessThan(0.01f));
        yield return Ticks(9);
        Assert.That(second.GetComponent<Movement>().MoveInput, Is.EqualTo(Vector2.zero));
        Assert.That(second.GetComponent<Rigidbody2D>().simulated, Is.False);
        Assert.That(passengerCarry.Items, Is.EqualTo(new[] { frog }));
        var flyingVisual = passenger.transform.Find("Carry Motion Visual");
        Assert.That(Quaternion.Angle(flyingVisual.rotation, Quaternion.identity), Is.LessThan(0.01f));
        Assert.That(Vector2.Distance(passenger.transform.position, frog.transform.position), Is.LessThan(3f));
        yield return Ticks(25);
        Assert.That(passenger.IsGrounded, Is.True);
        Assert.That(second.GetComponent<Rigidbody2D>().simulated, Is.True);
        Assert.That(second.inputIsActive, Is.True);
        Assert.That(passenger.GroundPosition.x, Is.GreaterThan(origin.x));
        Assert.That(passengerCarry.Items, Is.EqualTo(new[] { frog }));
    }

    [UnityTest]
    public IEnumerator ThrowShortensBeforeAnInaccessibleEnclosure()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        Vector2 landing = origin + Vector2.down * 3f;
        var player = MakePlayer(origin);
        var carry = player.GetComponent<PlayerCarry>();
        var frog = MakeFrog(origin + Vector2.right * 0.7f).Carry;
        MakeThrowObstacle(landing + Vector2.up * 0.65f, new Vector2(1.5f, 0.15f), "LowObstacle");
        MakeThrowObstacle(landing + Vector2.down * 0.65f, new Vector2(1.5f, 0.15f), "LowObstacle");
        MakeThrowObstacle(landing + Vector2.left * 0.65f, new Vector2(0.15f, 1.5f), "Obstacle");
        MakeThrowObstacle(landing + Vector2.right * 0.65f, new Vector2(0.15f, 1.5f), "Obstacle");
        yield return null;
        Assert.That(carry.TryPickUpNearest(), Is.True);
        yield return Tap(BoundButton(player, "Throw", mouse));
        Assert.That(carry.Count, Is.Zero);
        Assert.That(frog.State, Is.EqualTo(CarryState.Thrown));
        Assert.That(frog.LandingPosition.x, Is.EqualTo(origin.x));
        Assert.That(frog.LandingPosition.y, Is.GreaterThan(landing.y + 0.725f));
    }

    [UnityTest]
    public IEnumerator ThrowKeepsItemWhenEveryForwardLandingIsBlocked()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        var player = MakePlayer(origin);
        var carry = player.GetComponent<PlayerCarry>();
        var frog = MakeFrog(origin + Vector2.right * 0.7f).Carry;
        var obstacle = MakeThrowObstacle(origin + Vector2.down * 1.75f, new Vector2(1f, 3.1f), "Obstacle");
        Physics2D.IgnoreCollision(player.GetComponent<Collider2D>(), obstacle.GetComponent<Collider2D>());
        yield return null;
        Assert.That(carry.TryPickUpNearest(), Is.True);
        yield return Tap(BoundButton(player, "Throw", mouse));
        Assert.That(carry.Items, Is.EqualTo(new[] { frog }));
        Assert.That(frog.IsHeld, Is.True);
    }

    private static ButtonControl BoundButton(PlayerInput player, string action, InputDevice device) =>
        player.actions.FindAction("Player/" + action).controls.OfType<ButtonControl>().First(control => control.device == device);

    private static void Write(ButtonControl button, float value)
    {
        using (StateEvent.From(button.device, out var inputEvent))
        {
            button.WriteValueIntoEvent(value, inputEvent);
            InputSystem.QueueEvent(inputEvent);
        }
    }

    private static void WriteMovementAndButtons(StickControl move, Vector2 direction,
        ButtonControl first, float firstValue, ButtonControl second = null, float secondValue = 0f)
    {
        using (StateEvent.From(move.device, out var inputEvent))
        {
            move.WriteValueIntoEvent(direction, inputEvent);
            first.WriteValueIntoEvent(firstValue, inputEvent);
            second?.WriteValueIntoEvent(secondValue, inputEvent);
            InputSystem.QueueEvent(inputEvent);
        }
    }

    private static IEnumerator Tap(ButtonControl button)
    {
        Write(button, 1f);
        yield return Ticks(2);
        Write(button, 0f);
        yield return Ticks(2);
    }

    private GameObject MakeThrowObstacle(Vector2 center, Vector2 size, string layer)
    {
        var obstacle = new GameObject("Throw obstacle");
        obstacle.transform.SetParent(root.transform);
        obstacle.transform.position = center;
        obstacle.layer = LayerMask.NameToLayer(layer);
        obstacle.AddComponent<BoxCollider2D>().size = size;
        Physics2D.SyncTransforms();
        return obstacle;
    }

    [UnityTest]
    public IEnumerator MailboxInteractionDepositsTheStackAndBouncesWhenEmpty()
    {
        var session = GameSession.instance;
        GameObject testSession = null;
        if (session == null)
        {
            testSession = new GameObject("Test Game Session");
            session = testSession.AddComponent<GameSession>();
            session.BeginRun(300f);
        }

        try
        {
            var run = session.CurrentRun;
            int depositedBefore = run.depositedFrogs.Count;
            int caughtBefore = run.frogsCaught;
            Vector2 origin = new Vector2(1000f, 1000f);
            firstPad = InputSystem.AddDevice<Gamepad>();
            var player = MakePlayer(origin, firstPad);
            var carry = player.GetComponent<PlayerCarry>();
            var small = MakeFrog(origin + Vector2.right * 0.55f);
            var large = MakeFrog(origin + Vector2.left * 0.9f, "LargeFrog");
            yield return null;
            Assert.That(carry.TryPickUpNearest(), Is.True);
            Assert.That(carry.TryPickUpNearest(), Is.True);
            yield return Ticks(20);

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Mailbox.prefab");
            var mailbox = Object.Instantiate(prefab, origin + Vector2.down * 0.9f, Quaternion.identity, root.transform);
            var visual = mailbox.transform.Find("Visual");
            Vector3 restScale = visual.localScale;
            Vector3 restPosition = visual.localPosition;
            var nearby = MakeFrog(origin + Vector2.right * 0.5f);
            Assert.That(carry.FindPickupTarget(), Is.SameAs(nearby.Carry));
            var interact = player.actions.FindAction("Player/Interact").controls.OfType<ButtonControl>()
                .First(control => control.device == firstPad);

            Write(interact, 1f);
            yield return Ticks(3);
            Assert.That(carry.Count, Is.Zero);
            Assert.That(run.frogsCaught, Is.EqualTo(caughtBefore));
            Assert.That(small.Carry.IsTransported && large.Carry.IsTransported, Is.True);
            Assert.That(nearby.Carry.IsTransported, Is.False);
            Write(interact, 0f);

            bool bounced = false;
            float deadline = Time.realtimeSinceStartup + 3f;
            while (run.depositedFrogs.Count < depositedBefore + 2 && Time.realtimeSinceStartup < deadline)
            {
                bounced |= visual.localScale != restScale;
                yield return null;
            }
            yield return null;
            Assert.That(bounced || visual.localScale != restScale, Is.True);
            Assert.That(run.frogsCaught, Is.EqualTo(caughtBefore + 2));
            Assert.That(run.depositedFrogs.Skip(depositedBefore).Select(frog => frog.size),
                Is.EqualTo(new[] { FrogSize.Large, FrogSize.Small }));
            Assert.That(run.depositedFrogs.Skip(depositedBefore).Select(frog => frog.varietyId),
                Is.All.EqualTo("green-frog"));
            Assert.That(small == null && large == null, Is.True);
            yield return Ticks(20);
            Assert.That(visual.localScale, Is.EqualTo(restScale));
            Assert.That(visual.localPosition, Is.EqualTo(restPosition));

            Write(interact, 1f);
            yield return Ticks(4);
            Assert.That(visual.localScale, Is.Not.EqualTo(restScale));
            Assert.That(carry.Count, Is.Zero);
            Assert.That(nearby.Carry.IsTransported, Is.False);
            Assert.That(run.frogsCaught, Is.EqualTo(caughtBefore + 2));
        }
        finally
        {
            if (testSession != null) Object.Destroy(testSession);
        }
    }

    [UnityTest]
    public IEnumerator DropHopsOverNearbyFrogsAndFindsAnUnoccupiedLanding()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        var player = MakePlayer(origin);
        var carry = player.GetComponent<PlayerCarry>();
        var carried = MakeFrog(origin + Vector2.right * 0.7f);
        yield return null;
        Assert.That(carry.TryPickUpNearest(), Is.True);

        Vector2 facing = player.GetComponent<Movement>().FacingDirection;
        var nearby = MakeFrog(origin + facing * 0.1f);
        var preferredLanding = MakeFrog(origin + facing * 0.9f);
        Assert.That(carry.FindPickupTarget(), Is.SameAs(nearby.Carry));

        var dropKey = player.actions.FindAction("Player/Drop").controls.OfType<KeyControl>()
            .First(control => control.device == keyboard);
        yield return KeyPress(dropKey.keyCode);

        Assert.That(carry.Count, Is.Zero);
        Assert.That(nearby.Carry.IsTransported, Is.False);
        Assert.That(preferredLanding.Carry.IsTransported, Is.False);
        yield return Ticks(20);
        Assert.That(carried.Carry.IsTransported, Is.False);
        Assert.That(carried.GetComponent<Rigidbody2D>().simulated, Is.True);
        foreach (var other in new[] { nearby, preferredLanding })
        {
            Vector2 separation = carried.GetComponent<Rigidbody2D>().position - other.GetComponent<Rigidbody2D>().position;
            Assert.That(separation.magnitude, Is.GreaterThan(0.34f));
        }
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
        var carry = player.GetComponent<PlayerCarry>();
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
        var carry = player.GetComponent<PlayerCarry>();
        var frog = MakeFrog(origin + Vector2.down * 0.7f);
        yield return null;
        Vector3 start = frog.transform.position;
        Assert.That(carry.TryPickUpNearest(), Is.True);
        var animator = frog.GetComponentInChildren<Animator>();
        Assert.That(frog.Carry.IsCarryAnimating, Is.True);
        Assert.That(animator.enabled, Is.False);
        Assert.That(animator.GetCurrentAnimatorClipInfo(0)[0].clip.name.EndsWith("Jump"), Is.True);
        Assert.That(frog.GetComponent<Rigidbody2D>().simulated, Is.False);
        yield return Ticks(5);
        Assert.That(frog.Carry.IsCarryAnimating, Is.True);
        Assert.That(Vector3.Distance(frog.transform.position, start), Is.GreaterThan(0.05f));
        yield return Ticks(20);
        Assert.That(frog.Carry.IsCarryAnimating, Is.False);
        Assert.That(animator.enabled, Is.True);
        Assert.That(frog.GetComponentInChildren<Animator>().GetComponent<SpriteRenderer>().bounds.min.y,
            Is.EqualTo(carry.HeadSupportPosition.y).Within(0.003f));
        Assert.That(carry.TryDropBottom(), Is.True);
        Vector2 landing = frog.Carry.LandingPosition;
        Assert.That(frog.Carry.ReservesLanding, Is.True);
        Assert.That(frog.GetComponent<Rigidbody2D>().simulated, Is.False);
        Assert.That(animator.GetCurrentAnimatorClipInfo(0)[0].clip.name.EndsWith("Jump"), Is.True);
        yield return Ticks(5);
        Assert.That(frog.Carry.ReservesLanding, Is.True);
        Assert.That(frog.GetComponent<Rigidbody2D>().simulated, Is.False);
        yield return Ticks(20);
        Assert.That(frog.Carry.IsTransported, Is.False);
        Assert.That(frog.Carry.IsCarryAnimating, Is.False);
        Assert.That(frog.GetComponent<Rigidbody2D>().simulated, Is.True);
        Assert.That(animator.enabled, Is.True);
        Assert.That(Vector2.Distance(frog.GetComponent<Rigidbody2D>().position, landing), Is.LessThan(0.003f));
        Assert.That(frog.Carry.IsCarryAnimating, Is.False);
    }

    [UnityTest]
    public IEnumerator DropButtonAndFrogTouchdownPlaySeparateSounds()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        var player = MakePlayer(origin);
        var carry = player.GetComponent<PlayerCarry>();
        var frog = MakeFrog(origin + Vector2.down * 0.7f);
        var settings = new SerializedObject(frog);
        settings.FindProperty("ribbitPitch").vector2Value = Vector2.one * 1.4f;
        settings.ApplyModifiedPropertiesWithoutUndo();
        var timer = typeof(FrogWander).GetField("ribbitRemaining", BindingFlags.Instance | BindingFlags.NonPublic);
        timer.SetValue(frog, 100f);
        yield return null;
        var dropKey = player.actions.FindAction("Player/Drop", true).controls.OfType<KeyControl>()
            .First(control => control.device == keyboard);

        var press = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Art/SFX/UI/Press.wav");
        Assert.That(press, Is.Not.Null);
        System.Collections.Generic.IEnumerable<AudioSource> PressSources() =>
            GameObject.Find("UI Audio")?.GetComponents<AudioSource>().Where(source => source.clip == press)
            ?? Enumerable.Empty<AudioSource>();

        foreach (bool tackled in new[] { false, true })
        {
            // Place the second pickup back in reach after the normal drop.
            frog.transform.position = origin + Vector2.down * 0.7f;
            frog.GetComponent<Rigidbody2D>().position = frog.transform.position;
            Physics2D.SyncTransforms();
            foreach (var source in PressSources())
                source.pitch = 1.2f;
            Assert.That(carry.TryPickUpNearest(), Is.True);
            Assert.That(PressSources().Any(source => source.pitch >= 0.8f && source.pitch <= 1f), Is.True);
            Assert.That(frog.GetComponents<AudioSource>().Any(source => Mathf.Approximately(source.pitch, 1.5f)), Is.True);
            yield return Ticks(20);

            timer.SetValue(frog, 0f);
            yield return null;
            Assert.That(frog.Carry.IsTransported, Is.True);
            var reaction = frog.transform.Find("Ribbit Reaction");
            Assert.That(reaction, Is.Not.Null);
            Assert.That(reaction.gameObject.activeSelf, Is.True);
            Assert.That(frog.GetComponents<AudioSource>().Any(source => Mathf.Approximately(source.pitch, 1.4f)), Is.True);
            timer.SetValue(frog, 100f);

            foreach (var source in frog.GetComponents<AudioSource>().Where(source => Mathf.Approximately(source.pitch, 1f)))
                source.pitch = 1.2f;
            if (tackled)
                Assert.That(carry.DropHalfFromHit(Vector2.right), Is.EqualTo(1));
            else
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(dropKey.keyCode));
            yield return Ticks(5);
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            Assert.That(frog.Carry.ReservesLanding, Is.True);
            Assert.That(PressSources().Any(source => source.pitch >= 0.5f && source.pitch <= 0.7f), Is.EqualTo(!tackled));
            Assert.That(frog.GetComponents<AudioSource>().Any(source => Mathf.Approximately(source.pitch, 1f)), Is.False,
                "The landing sound should wait for ground contact.");
            yield return Ticks(20);
            Assert.That(frog.Carry.IsTransported, Is.False);
            Assert.That(frog.GetComponents<AudioSource>().Any(source => Mathf.Approximately(source.pitch, 1f)), Is.True,
                "The landing sound should play after either kind of drop.");
        }

        Assert.That(carry.Count, Is.Zero);
        InputSystem.QueueStateEvent(keyboard, new KeyboardState(dropKey.keyCode));
        yield return Ticks(5);
        InputSystem.QueueStateEvent(keyboard, new KeyboardState());
        Assert.That(PressSources().Any(source => source.pitch >= 0.5f && source.pitch <= 0.7f), Is.False,
            "An empty stack should not play the drop cue.");
    }

    [UnityTest]
    public IEnumerator MixedSizeStackFollowsAuthoredAnchorPointsAndSettlesAfterBottomDrop()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        var player = MakePlayer(origin);
        var carry = player.GetComponent<PlayerCarry>();
        var bottom = MakeFrog(origin + Vector2.down * 0.55f);
        var top = MakeFrog(origin + Vector2.right * 0.9f, "LargeFrog");
        top.transform.localScale *= 1.3f;
        yield return null;
        Assert.That(carry.TryPickUpNearest(), Is.True);
        yield return Ticks(20);
        Assert.That(carry.TryPickUpNearest(), Is.True);
        yield return Ticks(20);
        Assert.That(bottom.Carry.AnchorPoint, Is.SameAs(bottom.transform.Find("anchorPoint")));
        Assert.That(top.Carry.AnchorPoint, Is.SameAs(top.transform.Find("anchorPoint")));
        var topSprite = top.GetComponentInChildren<Animator>().GetComponent<SpriteRenderer>();
        Assert.That(topSprite.bounds.min.y, Is.EqualTo(bottom.Carry.AnchorPoint.position.y).Within(0.003f));
        Assert.That(topSprite.bounds.center.x, Is.EqualTo(bottom.Carry.AnchorPoint.position.x).Within(0.003f));
        bottom.Carry.AnchorPoint.localPosition += new Vector3(0.12f, 0.08f, 0f);
        InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W));
        for (int i = 0; i < 10; i++)
        {
            yield return Ticks(1);
            Assert.That(topSprite.bounds.min.y, Is.EqualTo(bottom.Carry.AnchorPoint.position.y).Within(0.003f));
            Assert.That(topSprite.bounds.center.x, Is.EqualTo(bottom.Carry.AnchorPoint.position.x).Within(0.003f));
        }
        InputSystem.QueueStateEvent(keyboard, new KeyboardState());
        yield return Ticks(2);
        Vector3 topBefore = top.transform.position;
        Assert.That(carry.TryDropBottom(), Is.True);
        Assert.That(top.Carry.IsCarryAnimating, Is.True);
        Assert.That(Vector3.Distance(top.transform.position, topBefore), Is.LessThan(0.003f), "The upper frog must tween instead of snapping.");
        yield return Ticks(20);
        Assert.That(carry.Count, Is.EqualTo(1));
        Assert.That(top.Carry.IsCarryAnimating, Is.False);
        Assert.That(top.transform.position.y, Is.LessThan(topBefore.y));
        Assert.That(topSprite.bounds.min.y, Is.EqualTo(carry.HeadSupportPosition.y).Within(0.003f));
    }

    [UnityTest]
    public IEnumerator InterruptedCarryMotionsKillTweensAndKeepRemainingFrogsSupported()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        var player = MakePlayer(origin);
        var carry = player.GetComponent<PlayerCarry>();
        var bottom = MakeFrog(origin + Vector2.down * 0.55f);
        var top = MakeFrog(origin + Vector2.right * 0.9f);
        yield return null;
        Assert.That(carry.TryPickUpNearest(), Is.True);
        Assert.That(carry.TryPickUpNearest(), Is.True);
        Assert.That(bottom.Carry.IsCarryAnimating && top.Carry.IsCarryAnimating, Is.True);
        Object.Destroy(bottom.gameObject);
        yield return Ticks(25);
        Assert.That(carry.Count, Is.EqualTo(1));
        Assert.That(top.GetComponentInChildren<Animator>().GetComponent<SpriteRenderer>().bounds.min.y,
            Is.EqualTo(carry.HeadSupportPosition.y).Within(0.003f));
        carry.enabled = false;
        Assert.That(top.Carry.IsTransported, Is.False);
        Assert.That(top.GetComponent<Rigidbody2D>().simulated, Is.True);
        Assert.That(top.GetComponentInChildren<Animator>().enabled, Is.True);
        Assert.That(top.Carry.IsCarryAnimating, Is.False);
        yield return Ticks(20);
        Assert.That(top.Carry.IsTransported, Is.False);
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
        Assert.That(player.GetComponent<PlayerCarry>().TryPickUpNearest(), Is.True);
        Object.Destroy(player.gameObject);
        yield return null;
        Assert.That(frog != null, Is.True);
        Assert.That(frog.Carry.IsTransported, Is.False);
        Assert.That(frog.GetComponent<Rigidbody2D>().simulated, Is.True);
        Assert.That(frog.Carry.ReservationOwner, Is.Null);
    }
}
