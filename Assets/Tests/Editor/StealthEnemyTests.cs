using System.Collections;
using System.Linq;
using NUnit.Framework;
using Pathfinding;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.TestTools;

public class StealthEnemyTests
{
    private GameObject root;
    private bool previousRunInBackground;
    private AstarPath astar;
    private GridGraph testGraph;

    [UnitySetUp]
    public IEnumerator EnterGame()
    {
        yield return new EnterPlayMode();
        previousRunInBackground = Application.runInBackground;
        Application.runInBackground = true;
        root = new GameObject("Stealth AI Test Objects");
        astar = AstarPath.active;
        if (astar == null)
            astar = MakeObject("Test Navigation", Vector2.zero).AddComponent<AstarPath>();
        testGraph = (GridGraph)astar.data.AddGraph(typeof(GridGraph));
        testGraph.center = new Vector3(1030f, 1000f, 0f);
        testGraph.rotation = new Vector3(-90f, 0f, 0f);
        testGraph.SetDimensions(320, 96, 0.25f);
        testGraph.cutCorners = false;
        testGraph.erodeIterations = 0;
        testGraph.collision.use2D = true;
        testGraph.collision.heightCheck = false;
        testGraph.collision.type = Pathfinding.ColliderType.Sphere;
        testGraph.collision.mask = LayerMask.GetMask("Obstacle");
        testGraph.collision.diameter = 4f;
        astar.Scan(testGraph);
    }

    [UnityTearDown]
    public IEnumerator LeaveGame()
    {
        // Remove the test graph without changing graphs provided by the current scene.
        foreach (var enemy in root.GetComponentsInChildren<StealthEnemyAI>())
            enemy.enabled = false;
        if (astar != null && testGraph != null)
            astar.data.RemoveGraph(testGraph);
        Object.Destroy(root);
        Application.runInBackground = previousRunInBackground;
        if (Application.isPlaying)
            yield return new ExitPlayMode();
    }

    private GameObject MakeObject(string name, Vector2 position)
    {
        var instance = new GameObject(name);
        instance.transform.SetParent(root.transform);
        instance.transform.position = position;
        return instance;
    }

    private StealthEnemyAI MakeEnemy(Vector2 position, StealthEnemyAI.Routine routine = StealthEnemyAI.Routine.Guarding,
        Transform[] points = null, StealthEnemyAI.Direction direction = StealthEnemyAI.Direction.Up, bool capsuleCollider = false)
    {
        var instance = MakeObject("Test Enemy", position);
        instance.SetActive(false);
        instance.AddComponent<Rigidbody2D>();
        if (capsuleCollider)
        {
            var collider = instance.AddComponent<CapsuleCollider2D>();
            collider.size = new Vector2(0.6f, 0.7f);
            collider.offset = new Vector2(0f, -0.1f);
        }
        else
            instance.AddComponent<CircleCollider2D>().radius = 0.25f;
        instance.AddComponent<SpriteRenderer>();
        instance.AddComponent<Animator>().runtimeAnimatorController =
            AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>("Assets/Enemies/StealthEnemy.controller");
        var enemy = instance.AddComponent<StealthEnemyAI>();
        var settings = new SerializedObject(enemy);
        settings.FindProperty("guardDirection").enumValueIndex = (int)direction;
        settings.FindProperty("routine").enumValueIndex = (int)routine;
        settings.FindProperty("eyeOffset").vector2Value = Vector2.zero;
        settings.FindProperty("visionRange").floatValue = 10f;
        settings.FindProperty("nearDetectionTime").floatValue = 0.2f;
        settings.FindProperty("farDetectionTime").floatValue = 0.8f;
        settings.FindProperty("suspicionDecay").floatValue = 2f;
        settings.FindProperty("lostSightGracePeriod").floatValue = 0.2f;
        settings.FindProperty("searchPointCount").intValue = 0;
        settings.FindProperty("searchDuration").floatValue = 0.4f;
        settings.FindProperty("alertCooldown").floatValue = 0.3f;
        settings.FindProperty("waypointPause").floatValue = 0.06f;
        // Existing perception/navigation tests isolate chasing from the attack lifecycle.
        settings.FindProperty("diveRange").floatValue = 0f;
        // Individual AI tests isolate perception from local team communication.
        settings.FindProperty("enableTeamwork").boolValue = false;
        if (points != null)
        {
            var property = settings.FindProperty("patrolPoints");
            property.arraySize = points.Length;
            for (int i = 0; i < points.Length; i++)
                property.GetArrayElementAtIndex(i).objectReferenceValue = points[i];
        }
        settings.ApplyModifiedPropertiesWithoutUndo();
        instance.SetActive(true);
        instance.GetComponent<Seeker>().graphMask = GraphMask.FromGraph(testGraph);
        return enemy;
    }

    private static IEnumerator Ticks(int count)
    {
        float deadline = Time.realtimeSinceStartup + 3f;
        float end = Time.fixedTime + count * Time.fixedDeltaTime;
        while (Time.fixedTime < end && Time.realtimeSinceStartup < deadline)
            yield return null;
        Assert.That(Time.fixedTime, Is.GreaterThanOrEqualTo(end), "Physics did not advance.");
    }

    private static IEnumerator WaitForSearchArrival(StealthEnemyAI enemy)
    {
        float deadline = Time.time + 6f;
        while (!enemy.SearchTimerStarted && Time.time < deadline)
            yield return null;
        Assert.That(enemy.CurrentState, Is.EqualTo(StealthEnemyAI.State.Searching));
        Assert.That(enemy.SearchTimerStarted, Is.True, "The enemy never reached the last known position.");
    }

    private FrogWanderArea MakeHabitat(Vector2 position, bool registerArea = false)
    {
        var area = MakeObject("Assigned Frog Habitat", position).AddComponent<FrogWanderArea>();
        var settings = new SerializedObject(area);
        settings.FindProperty("size").vector2Value = new Vector2(6f, 4f);
        settings.ApplyModifiedPropertiesWithoutUndo();
        // Keep hand-placed test frogs at their authored positions when the habitat starts.
        area.enabled = registerArea;
        return area;
    }

    private FrogWander MakeFrog(Vector2 position, FrogWanderArea area, string prefabName = "SmallFrog")
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Frogs/{prefabName}.prefab");
        Assert.That(prefab, Is.Not.Null);
        var instance = Object.Instantiate(prefab, position, Quaternion.identity, root.transform);
        instance.SetActive(false);
        var frog = instance.GetComponent<FrogWander>();
        frog.WanderArea = area;
        var settings = new SerializedObject(frog);
        // Keep the frog stationary so these tests measure the guard's task, not random hop timing.
        settings.FindProperty("idleDuration").vector2Value = Vector2.one * 100f;
        settings.ApplyModifiedPropertiesWithoutUndo();
        instance.SetActive(true);
        Physics2D.SyncTransforms();
        return frog;
    }

    private static void ConfigureQuickFrogTask(StealthEnemyAI enemy)
    {
        var settings = new SerializedObject(enemy);
        settings.FindProperty("frogShockDuration").floatValue = 0.2f;
        settings.ApplyModifiedPropertiesWithoutUndo();
    }

    private static IEnumerator WaitForCarry(StealthEnemyAI enemy)
    {
        float deadline = Time.time + 5f;
        while (enemy.FrogPhase != StealthEnemyAI.FrogRetrievalPhase.Carrying && Time.time < deadline)
            yield return null;
        Assert.That(enemy.FrogPhase, Is.EqualTo(StealthEnemyAI.FrogRetrievalPhase.Carrying), "The guard never picked up the frog.");
    }

    [UnityTest]
    public IEnumerator PatrolCanWalkThroughAFrogWithoutPushingIt()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        var frog = MakeFrog(origin + Vector2.up * 2f, null);
        var waypoint = MakeObject("Waypoint Past Frog", origin + Vector2.up * 4f).transform;
        var enemy = MakeEnemy(origin, StealthEnemyAI.Routine.Patrolling, new[] { waypoint });
        yield return Ticks(125);
        Assert.That(enemy.GetComponent<Rigidbody2D>().position.y, Is.GreaterThan(origin.y + 3.5f));
        Assert.That(Vector2.Distance(frog.GetComponent<Rigidbody2D>().position, origin + Vector2.up * 2f), Is.LessThan(0.01f));
        Assert.That(Physics2D.GetIgnoreCollision(enemy.GetComponent<Collider2D>(), frog.GetComponent<Collider2D>()), Is.True);
        Assert.That(frog.GetComponent<Collider2D>().isTrigger, Is.False);
    }

    [UnityTest]
    public IEnumerator GuardReturnsToPickupSpotChecksForMoreFrogsThenResumesWork()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        var area = MakeHabitat(origin + Vector2.up * 6f);
        Vector2 firstPickup = origin + Vector2.up * 2.5f;
        var first = MakeFrog(firstPickup, area);
        var enemy = MakeEnemy(origin);
        ConfigureQuickFrogTask(enemy);
        var settings = new SerializedObject(enemy);
        settings.FindProperty("frogRecheckDuration").floatValue = 0.4f;
        settings.FindProperty("scanTurnInterval").floatValue = 0.05f;
        settings.ApplyModifiedPropertiesWithoutUndo();
        yield return WaitForCarry(enemy);
        Assert.That(enemy.FrogTarget, Is.SameAs(first));
        Assert.That(enemy.GetComponent<Animator>().GetBool("IsHoldingFrog"), Is.True);
        float deadline = Time.time + 7f;
        while (first.Carry.IsTransported && Time.time < deadline)
            yield return null;
        Assert.That(area.Contains(first.GetComponent<Rigidbody2D>().position), Is.True);
        Assert.That(enemy.FrogPhase, Is.EqualTo(StealthEnemyAI.FrogRetrievalPhase.ReturningToPickup));
        deadline = Time.time + 4f;
        while (enemy.FrogPhase == StealthEnemyAI.FrogRetrievalPhase.ReturningToPickup && Time.time < deadline)
            yield return null;
        Assert.That(enemy.FrogPhase, Is.EqualTo(StealthEnemyAI.FrogRetrievalPhase.CheckingPickup));
        Assert.That(Vector2.Distance(enemy.GetComponent<Rigidbody2D>().position, firstPickup), Is.LessThan(0.12f));
        var second = MakeFrog(origin + new Vector2(-1f, 2.5f), area);
        deadline = Time.time + 4f;
        while (!second.Carry.IsTransported && Time.time < deadline)
            yield return null;
        Assert.That(second.Carry.IsTransported, Is.True, "The guard failed to notice a second escaped frog during its recheck.");
        deadline = Time.time + 7f;
        while (second.Carry.IsTransported && Time.time < deadline)
            yield return null;
        Assert.That(area.Contains(second.GetComponent<Rigidbody2D>().position), Is.True);
        deadline = Time.time + 6f;
        while (enemy.CurrentState == StealthEnemyAI.State.RetrievingFrog && Time.time < deadline)
            yield return null;
        Assert.That(enemy.CurrentState, Is.EqualTo(StealthEnemyAI.State.Guarding));
        Assert.That(enemy.GetComponent<Animator>().GetBool("IsHoldingFrog"), Is.False);
    }

    [UnityTest]
    public IEnumerator SoundHookInvestigatesLooksAroundAndResumesWork()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        var enemy = MakeEnemy(origin);
        var settings = new SerializedObject(enemy);
        settings.FindProperty("soundLookDuration").floatValue = 0.2f;
        settings.ApplyModifiedPropertiesWithoutUndo();
        Vector2 sound = origin + Vector2.up * 2f;
        Assert.That(enemy.HearSound(sound), Is.True, "The hook should work even before Start runs.");
        Assert.That(enemy.CurrentState, Is.EqualTo(StealthEnemyAI.State.InvestigatingSound));
        float deadline = Time.time + 4f;
        while (!enemy.ReachedSound && Time.time < deadline)
            yield return null;
        Assert.That(enemy.ReachedSound, Is.True);
        Assert.That(Vector2.Distance(enemy.GetComponent<Rigidbody2D>().position, sound), Is.LessThan(0.12f));
        Assert.That(enemy.LastSeenTime, Is.EqualTo(-1f), "Hearing a sound must not invent a player sighting.");
        yield return Ticks(15);
        Assert.That(enemy.CurrentState, Is.EqualTo(StealthEnemyAI.State.Guarding));
    }

    [UnityTest]
    public IEnumerator RibbitsAlertNearbyGuardsOnlyOutsideAllHabitats()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        var assigned = MakeHabitat(origin + Vector2.up * 10f);
        var covering = MakeHabitat(origin, registerArea: true);
        yield return null;
        var frog = MakeFrog(origin, assigned);
        var nearby = MakeEnemy(origin + Vector2.right * 3f);
        var distant = MakeEnemy(origin + Vector2.left * 3.25f);
        foreach (var guard in new[] { nearby, distant })
        {
            var guardSettings = new SerializedObject(guard);
            guardSettings.FindProperty("retrieveEscapedFrogs").boolValue = false;
            guardSettings.ApplyModifiedPropertiesWithoutUndo();
        }

        frog.gameObject.SetActive(false);
        var frogSettings = new SerializedObject(frog);
        frogSettings.FindProperty("ribbitInterval").vector2Value = Vector2.one;
        frogSettings.ApplyModifiedPropertiesWithoutUndo();
        frog.gameObject.SetActive(true);

        yield return Ticks(70);
        Assert.That(frog.IsOutsideAssignedHabitat, Is.True);
        Assert.That(nearby.CurrentState, Is.EqualTo(StealthEnemyAI.State.Guarding),
            "A frog in another habitat should not alert a guard.");
        Assert.That(distant.CurrentState, Is.EqualTo(StealthEnemyAI.State.Guarding));

        covering.enabled = false;
        float deadline = Time.time + 3f;
        while (nearby.CurrentState != StealthEnemyAI.State.InvestigatingSound && Time.time < deadline)
            yield return null;
        Assert.That(nearby.CurrentState, Is.EqualTo(StealthEnemyAI.State.InvestigatingSound));
        Assert.That(nearby.SoundInvestigationPosition, Is.EqualTo(origin));
        Assert.That(distant.CurrentState, Is.EqualTo(StealthEnemyAI.State.Guarding));
    }

    [UnityTest]
    public IEnumerator BothFrogSizesAreNoticedCarriedOnHeadAndReturnedToTheirOwnArea()
    {
        string[] sizes = { "SmallFrog", "LargeFrog" };
        for (int i = 0; i < sizes.Length; i++)
        {
            Vector2 origin = new Vector2(1000f + i * 20f, 1000f);
            var area = MakeHabitat(origin + Vector2.up * 6f);
            MakeHabitat(origin + new Vector2(6f, 1f)); // A nearby unrelated habitat must never be used.
            var frog = MakeFrog(origin + Vector2.up * 2.5f, area, sizes[i]);
            var parent = frog.transform.parent;
            var sprite = frog.GetComponentInChildren<Animator>().GetComponent<SpriteRenderer>();
            int originalOrder = sprite.sortingOrder;
            var enemy = MakeEnemy(origin);
            ConfigureQuickFrogTask(enemy);
            var settings = new SerializedObject(enemy);
            settings.FindProperty("questionReaction").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/Art/QuestionReaction.anim");
            settings.ApplyModifiedPropertiesWithoutUndo();
            yield return Ticks(3);
            Assert.That(enemy.CurrentState, Is.EqualTo(StealthEnemyAI.State.RetrievingFrog));
            Assert.That(enemy.FrogPhase, Is.EqualTo(StealthEnemyAI.FrogRetrievalPhase.Shocked));
            Assert.That(enemy.GetComponent<Rigidbody2D>().linearVelocity, Is.EqualTo(Vector2.zero));
            var reaction = enemy.transform.Find("Frog Carry Point/Reaction");
            Assert.That(reaction, Is.Not.Null);
            Assert.That(reaction.gameObject.activeSelf, Is.True);
            yield return WaitForCarry(enemy);
            yield return Ticks(20);
            Assert.That(frog.Carry.IsTransported, Is.True);
            Assert.That(frog.GetComponent<Rigidbody2D>().simulated, Is.False);
            Assert.That(frog.IsHopping, Is.False);
            Assert.That(sprite.bounds.min.y, Is.EqualTo(enemy.transform.Find("Frog Carry Point").position.y).Within(0.003f));
            float deadline = Time.time + 7f;
            while (frog.Carry.IsTransported && Time.time < deadline)
                yield return null;
            Assert.That(frog.Carry.IsTransported, Is.False, $"{sizes[i]} was never put down.");
            Assert.That(area.Contains(frog.GetComponent<Rigidbody2D>().position), Is.True);
            Assert.That(frog.WanderArea, Is.SameAs(area));
            Assert.That(frog.GetComponent<Rigidbody2D>().simulated, Is.True);
            Assert.That(frog.Carry.ReservationOwner, Is.Null);
            Assert.That(frog.enabled, Is.True);
            Assert.That(frog.transform.parent, Is.SameAs(parent));
            Assert.That(sprite.sortingOrder, Is.EqualTo(originalOrder));
            var frogBounds = frog.GetComponent<Collider2D>().bounds;
            Assert.That(area.Contains(frogBounds.min) && area.Contains(frogBounds.max), Is.True,
                "The frog's full collider must fit inside its own habitat.");
            enemy.enabled = false;
        }
    }

    [UnityTest]
    public IEnumerator TwoGuardsCannotReserveTheSameFrog()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        var frog = MakeFrog(origin + new Vector2(0.4f, 2.5f), MakeHabitat(origin + Vector2.up * 6f));
        var first = MakeEnemy(origin);
        var second = MakeEnemy(origin + Vector2.right * 0.8f);
        yield return Ticks(2);
        bool firstClaimed = first.FrogTarget == frog;
        bool secondClaimed = second.FrogTarget == frog;
        Assert.That(firstClaimed ^ secondClaimed, Is.True);
        var owner = firstClaimed ? first : second;
        var other = firstClaimed ? second : first;
        Assert.That(frog.Carry.ReservationOwner, Is.SameAs(owner));
        owner.enabled = false;
        Assert.That(frog.Carry.ReservationOwner, Is.Null);
        yield return Ticks(2);
        Assert.That(frog.Carry.ReservationOwner, Is.SameAs(other));
    }

    [UnityTest]
    public IEnumerator FrogsInsideTheirAreaUnassignedOrHiddenAreNotRetrieved()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        var area = MakeHabitat(origin + Vector2.up * 6f);
        var inside = MakeFrog(origin + Vector2.up * 6f, area);
        var unassigned = MakeFrog(origin + new Vector2(1f, 2f), null);
        var escaped = MakeFrog(origin + Vector2.up * 3f, area);
        var wall = MakeObject("Vision Blocker", origin + Vector2.up * 1f).AddComponent<BoxCollider2D>();
        wall.size = new Vector2(5f, 0.2f);
        var enemy = MakeEnemy(origin);
        Physics2D.SyncTransforms();
        yield return Ticks(4);
        Assert.That(enemy.CurrentState, Is.EqualTo(StealthEnemyAI.State.Guarding));
        Assert.That(inside.Carry.ReservationOwner, Is.Null);
        Assert.That(unassigned.Carry.ReservationOwner, Is.Null);
        Assert.That(escaped.Carry.ReservationOwner, Is.Null);
        Object.Destroy(wall.gameObject);
        yield return Ticks(2);
        Assert.That(enemy.FrogTarget, Is.SameAs(escaped));
        escaped.GetComponent<Rigidbody2D>().position = area.transform.position;
        yield return Ticks(2);
        Assert.That(enemy.CurrentState, Is.EqualTo(StealthEnemyAI.State.Guarding));
        Assert.That(escaped.Carry.ReservationOwner, Is.Null, "A frog that returns on its own should release the task.");
    }

    [UnityTest]
    public IEnumerator IncapacitationFreezesEverythingThenSearchesLocallyAndRecovers()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        var enemy = MakeEnemy(origin);
        var body = enemy.GetComponent<Rigidbody2D>();
        var animator = enemy.GetComponent<Animator>();
        var renderer = enemy.GetComponent<SpriteRenderer>();
        var originalConstraints = body.constraints;
        var originalColor = renderer.color;
        var settings = new SerializedObject(enemy);
        settings.FindProperty("recoverySearchDuration").floatValue = 0.3f;
        settings.ApplyModifiedPropertiesWithoutUndo();
        var player = MakeObject("Visible Player", origin + Vector2.up * 2f);
        enemy.PlayerTarget = player.transform;
        enemy.Incapacitate(0.2f);
        Assert.That(enemy.HearSound(origin + Vector2.right), Is.False);
        Assert.That(animator.enabled, Is.True, "The passed-out animation must keep playing while incapacitated.");
        Assert.That(animator.GetCurrentAnimatorStateInfo(0).IsName("EnemyPassedOut"), Is.True);
        Assert.That(body.constraints, Is.EqualTo(RigidbodyConstraints2D.FreezeAll));
        body.AddForce(Vector2.right * 1000f);
        yield return Ticks(5);
        Assert.That(enemy.CurrentState, Is.EqualTo(StealthEnemyAI.State.Incapacitated));
        Assert.That(enemy.Suspicion, Is.Zero);
        Assert.That(body.position, Is.EqualTo(origin));
        enemy.Incapacitate(0.35f);
        Assert.That(enemy.IncapacitationTimeRemaining, Is.GreaterThanOrEqualTo(0.35f));
        player.SetActive(false);
        yield return Ticks(20);
        Assert.That(enemy.CurrentState, Is.EqualTo(StealthEnemyAI.State.Searching));
        Assert.That(enemy.SearchOrigin, Is.EqualTo(origin));
        Assert.That(enemy.LastSeenTime, Is.EqualTo(-1f));
        Assert.That(body.constraints, Is.EqualTo(originalConstraints));
        Assert.That(animator.enabled, Is.True);
        Assert.That(renderer.color, Is.EqualTo(originalColor));
        yield return Ticks(20);
        Assert.That(enemy.CurrentState, Is.EqualTo(StealthEnemyAI.State.Guarding));
    }

    [UnityTest]
    public IEnumerator ChasingEnemiesRejectRearTakedownsUntilTheyStartSearching()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        var enemy = MakeEnemy(origin);
        var settings = new SerializedObject(enemy);
        settings.FindProperty("lostSightGracePeriod").floatValue = 0.5f;
        settings.ApplyModifiedPropertiesWithoutUndo();
        yield return Ticks(1);
        Assert.That(CanTakeDownFromRear(enemy), Is.True);
        var target = MakeObject("Player", origin + Vector2.up * 3f).transform;
        enemy.PlayerTarget = target;
        yield return WaitForDiveState(enemy, StealthEnemyAI.State.Chasing);
        Assert.That(CanTakeDownFromRear(enemy), Is.False,
            "Getting behind a chasing enemy must not allow incapacitation.");

        target.position = origin + Vector2.right * 30f;
        yield return Ticks(2);
        Assert.That(enemy.CurrentState, Is.EqualTo(StealthEnemyAI.State.Chasing));
        Assert.That(CanTakeDownFromRear(enemy), Is.False,
            "Briefly breaking sight must not bypass chase immunity.");
        yield return WaitForDiveState(enemy, StealthEnemyAI.State.Searching);
        Assert.That(CanTakeDownFromRear(enemy), Is.True,
            "A valid rear approach should work again after pursuit ends.");
    }

    private static bool CanTakeDownFromRear(StealthEnemyAI enemy)
    {
        Vector2 position = enemy.GetComponent<Rigidbody2D>().position;
        return enemy.CanBeTakenDown(position - enemy.FacingDirection * 0.5f,
            enemy.FacingDirection, 1f, 120f);
    }

    [UnityTest]
    public IEnumerator PursuedPlayerCannotTakeDownGuardButAnotherPlayerCanSneakUp()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Player/TopDownPlayer.prefab");
        var pursued = Object.Instantiate(prefab, origin + Vector2.up * 3f, Quaternion.identity, root.transform);
        var helper = Object.Instantiate(prefab, origin + Vector2.left * 4f, Quaternion.identity, root.transform);
        pursued.GetComponent<PlayerInput>().DeactivateInput();
        helper.GetComponent<PlayerInput>().DeactivateInput();
        var enemy = MakeEnemy(origin);
        enemy.PlayerTarget = pursued.transform;
        yield return WaitForDiveState(enemy, StealthEnemyAI.State.Chasing);
        Assert.That(enemy.TrackedPlayer, Is.SameAs(pursued.transform));

        Vector2 rear = enemy.GetComponent<Rigidbody2D>().position - enemy.FacingDirection * 0.7f;
        helper.transform.position = rear;
        helper.GetComponent<Rigidbody2D>().position = rear;
        Physics2D.SyncTransforms();
        var target = helper.GetComponent<Movement>().FindTakedownTarget();
        Assert.That(target, Is.SameAs(enemy), "Another player's valid rear approach must allow a rescue takedown.");

        pursued.transform.position = rear;
        pursued.GetComponent<Rigidbody2D>().position = rear;
        Physics2D.SyncTransforms();
        Assert.That(pursued.GetComponent<Movement>().FindTakedownTarget(), Is.Null,
            "Being behind the guard must not let its own pursuit target incapacitate it.");
        Assert.That(helper.GetComponent<Movement>().FindTakedownTarget(), Is.SameAs(enemy));
        target.Incapacitate();
        Assert.That(enemy.CurrentState, Is.EqualTo(StealthEnemyAI.State.Incapacitated));
    }

    [UnityTest]
    public IEnumerator IncapacitationInterruptsChaseAndSoundsCannotInterruptIt()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        var enemy = MakeEnemy(origin);
        var player = MakeObject("Player", origin + Vector2.up * 4f);
        enemy.PlayerTarget = player.transform;
        yield return Ticks(30);
        Assert.That(enemy.CurrentState, Is.EqualTo(StealthEnemyAI.State.Chasing));
        Assert.That(enemy.HearSound(origin + Vector2.right * 2f), Is.False);
        Vector2 evidence = enemy.LastKnownPlayerPosition;
        enemy.Incapacitate(0.3f);
        player.transform.position = origin + Vector2.right * 2f;
        yield return Ticks(5);
        Assert.That(enemy.CurrentState, Is.EqualTo(StealthEnemyAI.State.Incapacitated));
        Assert.That(enemy.LastKnownPlayerPosition, Is.EqualTo(evidence));
        Assert.That(enemy.GetComponent<Rigidbody2D>().linearVelocity, Is.EqualTo(Vector2.zero));
    }

    [UnityTest]
    public IEnumerator IncapacitationPutsDownCarriedFrogAndRecoveryDoesNotKeepIt()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        var frog = MakeFrog(origin + Vector2.up * 2.5f, MakeHabitat(origin + Vector2.up * 6f));
        var enemy = MakeEnemy(origin);
        ConfigureQuickFrogTask(enemy);
        yield return WaitForCarry(enemy);
        enemy.Incapacitate(0.2f);
        Assert.That(frog.Carry.IsTransported, Is.False);
        Assert.That(frog.Carry.IsCarryAnimating, Is.False);
        Assert.That(frog.Carry.ReservationOwner, Is.Null);
        Assert.That(frog.GetComponent<Rigidbody2D>().simulated, Is.True);
        Assert.That(frog.GetComponent<Collider2D>().Distance(enemy.GetComponent<Collider2D>()).isOverlapped, Is.False);
        Assert.That(enemy.FrogTarget, Is.Null);
        yield return Ticks(15);
        Assert.That(enemy.CurrentState, Is.EqualTo(StealthEnemyAI.State.Searching));
        Assert.That(frog.Carry.IsTransported, Is.False);
    }

    [UnityTest]
    public IEnumerator VisiblePlayerDoesNotInterruptCarriedFrogRetrieval()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        var frog = MakeFrog(origin + Vector2.up * 2.5f, MakeHabitat(origin + Vector2.up * 6f));
        var enemy = MakeEnemy(origin);
        ConfigureQuickFrogTask(enemy);
        yield return WaitForCarry(enemy);
        enemy.PlayerTarget = MakeObject("Player", enemy.GetComponent<Rigidbody2D>().position + Vector2.up * 2f).transform;
        yield return Ticks(30);
        Assert.That(enemy.CurrentState, Is.EqualTo(StealthEnemyAI.State.RetrievingFrog));
        Assert.That(frog.Carry.IsTransported, Is.True);
        Assert.That(frog.Carry.ReservationOwner, Is.SameAs(enemy));
        Assert.That(frog.GetComponent<Rigidbody2D>().simulated, Is.False);
    }

    [UnityTest]
    public IEnumerator DestroyedCarrierLeavesFrogAliveAndDisabledGuardRestoresPhysics()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        var frog = MakeFrog(origin + Vector2.up * 2.5f, MakeHabitat(origin + Vector2.up * 6f));
        var enemy = MakeEnemy(origin);
        ConfigureQuickFrogTask(enemy);
        yield return WaitForCarry(enemy);
        Object.Destroy(enemy.gameObject);
        yield return null;
        Assert.That(frog != null, Is.True);
        Assert.That(frog.Carry.IsTransported, Is.False);
        Assert.That(frog.GetComponent<Rigidbody2D>().simulated, Is.True);
        Assert.That(frog.Carry.ReservationOwner, Is.Null);
        var replacement = MakeEnemy(origin + Vector2.right * 10f);
        var originalConstraints = replacement.GetComponent<Rigidbody2D>().constraints;
        replacement.Incapacitate(60f);
        replacement.enabled = false;
        Assert.That(replacement.GetComponent<Rigidbody2D>().constraints, Is.EqualTo(originalConstraints));
        Assert.That(replacement.GetComponent<Animator>().enabled, Is.True);
    }

    [UnityTest]
    public IEnumerator UnreachableHabitatDoesNotTeleportTheFrogThroughAWall()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        var area = MakeHabitat(origin + Vector2.up * 6f);
        var frog = MakeFrog(origin + Vector2.up * 2.5f, area);
        var wall = MakeObject("Habitat Barrier", origin + Vector2.up * 4f).AddComponent<BoxCollider2D>();
        wall.gameObject.layer = LayerMask.NameToLayer("Obstacle");
        wall.size = new Vector2(200f, 0.3f);
        Physics2D.SyncTransforms();
        astar.Scan(testGraph);
        var enemy = MakeEnemy(origin);
        ConfigureQuickFrogTask(enemy);
        var settings = new SerializedObject(enemy);
        settings.FindProperty("frogTaskTimeout").floatValue = 1.5f;
        settings.ApplyModifiedPropertiesWithoutUndo();
        yield return WaitForCarry(enemy);
        float deadline = Time.time + 3f;
        while (frog.Carry.IsTransported && Time.time < deadline)
            yield return null;
        enemy.enabled = false;
        Assert.That(frog.Carry.IsTransported, Is.False);
        Assert.That(frog.Carry.ReservationOwner, Is.Null);
        Assert.That(area.Contains(frog.GetComponent<Rigidbody2D>().position), Is.False);
        Assert.That(frog.GetComponent<Rigidbody2D>().position.y, Is.LessThan(wall.transform.position.y));
    }

    [UnityTest]
    public IEnumerator MovingPlayerRepathsWithoutRestartingWalkAnimation()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        var enemy = MakeEnemy(origin);
        var target = MakeObject("Moving Player", origin + Vector2.up * 4f).transform;
        enemy.PlayerTarget = target;
        yield return Ticks(32);
        var body = enemy.GetComponent<Rigidbody2D>();
        var animator = enemy.GetComponent<Animator>();
        var seeker = enemy.GetComponent<Seeker>();
        int completedPaths = 0;
        seeker.pathCallback += path => completedPaths++;
        var previous = animator.GetCurrentAnimatorStateInfo(0);
        Assert.That(previous.IsName("Walk"), Is.True);
        for (int i = 0; i < 100; i++)
        {
            // Keep the moving player ahead so a genuine arrival cannot interrupt this chase.
            target.position = body.position + Vector2.up * 4f;
            yield return Ticks(1);
            Assert.That(enemy.CurrentState, Is.EqualTo(StealthEnemyAI.State.Chasing));
            Assert.That(animator.GetBool("IsMoving"), Is.True,
                "Replanning a moving target must not briefly send the animator back to Idle.");
            var current = animator.GetCurrentAnimatorStateInfo(0);
            Assert.That(current.IsName("Walk"), Is.True);
            Assert.That(current.normalizedTime, Is.GreaterThanOrEqualTo(previous.normalizedTime - 0.001f),
                "The walk cycle restarted during an uninterrupted chase.");
            previous = current;
        }
        Assert.That(completedPaths, Is.GreaterThanOrEqualTo(5), "The chase must exercise repeated path recalculation.");
        Assert.That(body.position.y, Is.GreaterThan(origin.y + 4f));
    }

    [UnityTest]
    public IEnumerator ReachingPlayerStillStopsTheWalkAnimation()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        var enemy = MakeEnemy(origin);
        enemy.PlayerTarget = MakeObject("Stationary Player", origin + Vector2.up * 4f).transform;
        yield return Ticks(100);
        Assert.That(enemy.CurrentState, Is.EqualTo(StealthEnemyAI.State.Chasing));
        Assert.That(enemy.GetComponent<Rigidbody2D>().linearVelocity, Is.EqualTo(Vector2.zero));
        Assert.That(enemy.GetComponent<Animator>().GetBool("IsMoving"), Is.False);
        Assert.That(enemy.GetComponent<Animator>().GetCurrentAnimatorStateInfo(0).IsName("Idle"), Is.True);
    }

    [UnityTest]
    public IEnumerator DetectionBarsShowIndependentProgressAndFadeAfterLeavingSight()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        var first = MakeEnemy(origin);
        var second = MakeEnemy(origin + Vector2.right * 20f);
        var firstTarget = MakeObject("First Player", origin + Vector2.up * 3f);
        var secondTarget = MakeObject("Second Player", origin + new Vector2(20f, 3f));
        first.PlayerTarget = firstTarget.transform;
        second.PlayerTarget = secondTarget.transform;
        secondTarget.SetActive(false);
        foreach (var enemy in new[] { first, second })
        {
            var settings = new SerializedObject(enemy);
            settings.FindProperty("nearDetectionTime").floatValue = 1f;
            settings.FindProperty("farDetectionTime").floatValue = 1f;
            settings.FindProperty("suspicionDecay").floatValue = 0.5f;
            settings.ApplyModifiedPropertiesWithoutUndo();
        }
        yield return Ticks(15);
        var firstBar = first.transform.Find("Detection Bar");
        Assert.That(firstBar, Is.Not.Null);
        Assert.That(firstBar.gameObject.activeInHierarchy, Is.True);
        float pixel = 1f / first.GetComponent<SpriteRenderer>().sprite.pixelsPerUnit;
        float border = (firstBar.Find("Background").localScale.y - firstBar.Find("Fill").localScale.y) * 0.5f;
        Assert.That(border, Is.EqualTo(pixel).Within(0.0001f), "The outline must be one full sprite pixel.");
        Assert.That(firstBar.position.y, Is.GreaterThan(first.GetComponent<SpriteRenderer>().bounds.max.y));
        Assert.That(second.Suspicion, Is.Zero);
        float before = first.Suspicion;
        float widthBefore = firstBar.Find("Fill").localScale.x;

        firstTarget.SetActive(false);
        secondTarget.SetActive(true);
        yield return Ticks(5);
        Assert.That(first.Suspicion, Is.GreaterThan(0f).And.LessThan(before));
        Assert.That(firstBar.gameObject.activeInHierarchy, Is.True, "Keep the bar visible during decay.");
        Assert.That(firstBar.Find("Fill").localScale.x, Is.GreaterThan(0f).And.LessThan(widthBefore));
        var secondBar = second.transform.Find("Detection Bar");
        Assert.That(secondBar, Is.Not.Null);
        Assert.That(secondBar, Is.Not.SameAs(firstBar));
        Assert.That(second.Suspicion, Is.GreaterThan(0f).And.LessThan(first.Suspicion));

        float remaining = first.Suspicion;
        firstTarget.SetActive(true);
        yield return Ticks(3);
        Assert.That(first.Suspicion, Is.GreaterThan(remaining), "Re-entering sight must build on retained awareness.");
        firstTarget.SetActive(false);
        secondTarget.SetActive(false);
        yield return Ticks(45);
        Assert.That(first.Suspicion, Is.Zero);
        Assert.That(firstBar.gameObject.activeInHierarchy, Is.False);
        Assert.That(secondBar.gameObject.activeInHierarchy, Is.False);

        firstTarget.SetActive(true);
        yield return Ticks(3);
        Assert.That(firstBar.gameObject.activeInHierarchy, Is.True);
        first.Incapacitate(0.2f);
        yield return null;
        Assert.That(firstBar.gameObject.activeInHierarchy, Is.False);
    }

    [UnityTest]
    public IEnumerator ReactionsFollowDetectionBarVisibilityDuringPlayback()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        var enemy = MakeEnemy(origin);
        var settings = new SerializedObject(enemy);
        settings.FindProperty("nearDetectionTime").floatValue = 0.8f;
        settings.FindProperty("farDetectionTime").floatValue = 0.8f;
        settings.FindProperty("questionReaction").objectReferenceValue =
            AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/Art/QuestionReaction.anim");
        settings.FindProperty("shockedReaction").objectReferenceValue =
            AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/Art/ShockedReaction.anim");
        settings.ApplyModifiedPropertiesWithoutUndo();
        enemy.PlayerTarget = MakeObject("Player", origin + Vector2.up * 3f).transform;

        foreach (var state in new[] { StealthEnemyAI.State.Suspicious, StealthEnemyAI.State.Chasing })
        {
            yield return WaitForDiveState(enemy, state);
            yield return null; // Let the meter and reaction finish layout in LateUpdate.
            var reaction = enemy.transform.Find("Frog Carry Point/Reaction").GetComponent<SpriteRenderer>();
            var bar = enemy.transform.Find("Detection Bar");
            Assert.That(reaction.gameObject.activeSelf, Is.True);
            Assert.That(bar.gameObject.activeSelf, Is.True);
            float meterTop = bar.position.y + bar.Find("Background").localScale.y * 0.5f;
            Assert.That(reaction.transform.position.y - reaction.sprite.pivot.y / reaction.sprite.pixelsPerUnit,
                Is.EqualTo(meterTop).Within(0.001f));

            settings.FindProperty("showDetectionBar").boolValue = false;
            settings.ApplyModifiedPropertiesWithoutUndo();
            yield return null;
            Assert.That(enemy.Suspicion, Is.GreaterThan(0f));
            Assert.That(bar.gameObject.activeSelf, Is.False);
            Assert.That(reaction.gameObject.activeSelf, Is.True);
            var body = enemy.GetComponent<SpriteRenderer>().sprite;
            float head = enemy.transform.position.y + (body.rect.height - body.pivot.y) / body.pixelsPerUnit;
            Assert.That(reaction.transform.position.y - reaction.sprite.pivot.y / reaction.sprite.pixelsPerUnit,
                Is.EqualTo(head).Within(0.001f));
            settings.FindProperty("showDetectionBar").boolValue = true;
            settings.ApplyModifiedPropertiesWithoutUndo();
        }
    }

    [UnityTest]
    public IEnumerator DetectionBarPopsInAndSettlesAtItsAuthoredScale()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        var enemy = MakeEnemy(origin);
        enemy.PlayerTarget = MakeObject("Player", origin + Vector2.up * 3f).transform;

        yield return null;

        var bar = enemy.transform.Find("Detection Bar");
        Assert.That(bar, Is.Not.Null);
        Assert.That(bar.localScale.x, Is.GreaterThanOrEqualTo(0f).And.LessThan(1.15f));

        yield return Ticks(10);
        Assert.That(bar.localScale, Is.EqualTo(Vector3.one));
    }

    [UnityTest]
    public IEnumerator FullDetectionDecaysThroughSearchAndReturnInsteadOfResetting()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        var enemy = MakeEnemy(origin);
        var target = MakeObject("Player", origin + Vector2.up * 3f);
        enemy.PlayerTarget = target.transform;
        var settings = new SerializedObject(enemy);
        settings.FindProperty("suspicionDecay").floatValue = 0.5f;
        settings.FindProperty("chaseSpeed").floatValue = 0f;
        settings.FindProperty("searchSpeed").floatValue = 0f;
        settings.FindProperty("investigationTimeout").floatValue = 0.2f;
        settings.ApplyModifiedPropertiesWithoutUndo();
        yield return Ticks(30);
        Assert.That(enemy.CurrentState, Is.EqualTo(StealthEnemyAI.State.Chasing));
        Assert.That(enemy.Suspicion, Is.EqualTo(1f));
        target.SetActive(false);
        yield return Ticks(13);
        Assert.That(enemy.CurrentState, Is.EqualTo(StealthEnemyAI.State.Searching));
        Assert.That(enemy.Suspicion, Is.GreaterThan(0.8f).And.LessThan(1f));
        var bar = enemy.transform.Find("Detection Bar");
        Assert.That(bar.gameObject.activeInHierarchy, Is.True);
        float duringSearch = enemy.Suspicion;
        yield return Ticks(15);
        Assert.That(enemy.CurrentState, Is.EqualTo(StealthEnemyAI.State.Guarding));
        Assert.That(enemy.Suspicion, Is.GreaterThan(0f).And.LessThan(duringSearch),
            "Finishing a search and returning home must not clear remaining detection.");
        Assert.That(enemy.TrackedPlayer, Is.SameAs(target.transform));
        yield return Ticks(80);
        Assert.That(enemy.Suspicion, Is.Zero);
        Assert.That(bar.gameObject.activeInHierarchy, Is.False);
    }

    [UnityTest]
    public IEnumerator SuspiciousEnemyPausesInvestigatesObservedPositionAndCanFullyDetect()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        var enemy = MakeEnemy(origin);
        var target = MakeObject("Partially Seen Player", origin + Vector2.up * 2f);
        enemy.PlayerTarget = target.transform;
        var settings = new SerializedObject(enemy);
        settings.FindProperty("nearDetectionTime").floatValue = 2f;
        settings.FindProperty("farDetectionTime").floatValue = 2f;
        settings.FindProperty("suspicionDecay").floatValue = 0.5f;
        settings.FindProperty("suspiciousThreshold").floatValue = 0.2f;
        settings.FindProperty("suspiciousPauseDuration").floatValue = 0.3f;
        settings.FindProperty("suspiciousLookDuration").floatValue = 0.25f;
        settings.ApplyModifiedPropertiesWithoutUndo();
        yield return WaitForDiveState(enemy, StealthEnemyAI.State.Suspicious);
        Assert.That(enemy.Suspicion, Is.GreaterThanOrEqualTo(0.2f).And.LessThan(1f));
        Assert.That(enemy.GetComponent<Rigidbody2D>().linearVelocity, Is.EqualTo(Vector2.zero));
        Assert.That(enemy.FacingDirection, Is.EqualTo(Vector2.up));
        Assert.That(enemy.IsAlerted, Is.False, "Partial detection must not immediately use full-alert recognition speed.");
        Assert.That(enemy.HearSound(origin), Is.False);
        yield return Ticks(5);
        Assert.That(Vector2.Distance(enemy.GetComponent<Rigidbody2D>().position, origin), Is.LessThan(0.01f));
        Vector2 observedPosition = enemy.LastKnownPlayerPosition;
        target.SetActive(false);
        target.transform.position = origin + Vector2.right * 20f;
        yield return Ticks(20);
        Assert.That(enemy.CurrentState, Is.EqualTo(StealthEnemyAI.State.Suspicious));
        Assert.That(enemy.LastKnownPlayerPosition, Is.EqualTo(observedPosition));
        Assert.That(enemy.GetComponent<Rigidbody2D>().position.y, Is.GreaterThan(origin.y + 0.1f));
        Assert.That(enemy.IsDiving, Is.False);
        yield return WaitForDiveState(enemy, StealthEnemyAI.State.Guarding);
        float returnDeadline = Time.time + 3f;
        while (Vector2.Distance(enemy.GetComponent<Rigidbody2D>().position, origin) > 0.11f && Time.time < returnDeadline)
            yield return null;
        yield return Ticks(2);
        target.transform.position = origin + Vector2.up * 2f;
        target.SetActive(true);
        yield return WaitForDiveState(enemy, StealthEnemyAI.State.Chasing);
        Assert.That(enemy.Suspicion, Is.EqualTo(1f));
    }

    [UnityTest]
    public IEnumerator SuspiciousGuardRecognizesReportedPlayerQuicklyBeforeJoiningPursuit()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        var source = MakeEnemy(origin);
        var ally = MakeEnemy(origin + Vector2.right);
        var target = MakeObject("Pursued Player", origin + Vector2.up * 3f).transform;
        source.PlayerTarget = ally.PlayerTarget = target;
        ConfigureTeamGuard(source, 10f);
        ConfigureTeamGuard(ally, 1f);
        yield return Ticks(25);
        Assert.That(ally.CurrentState, Is.EqualTo(StealthEnemyAI.State.Suspicious));
        Assert.That(ally.Suspicion, Is.GreaterThan(0.4f).And.LessThan(0.8f));
        ConfigureTeamGuard(ally, 10f);
        var settings = new SerializedObject(ally);
        settings.FindProperty("diveRange").floatValue = 3.5f;
        settings.FindProperty("divePursuitDelay").floatValue = 0.6f;
        settings.ApplyModifiedPropertiesWithoutUndo();
        ConfigureTeamGuard(source, 0.05f);
        float deadline = Time.time + 1f;
        while (!ally.HasTeamAlert && Time.time < deadline)
            yield return null;
        Assert.That(ally.HasTeamAlert, Is.True);
        Assert.That(ally.TeamReportedPlayer, Is.SameAs(target));
        Assert.That(ally.CurrentState, Is.Not.EqualTo(StealthEnemyAI.State.Chasing), "A report must still require the ally's own recognition.");
        yield return Ticks(12);
        Assert.That(ally.CurrentState, Is.EqualTo(StealthEnemyAI.State.Chasing));
        Assert.That(ally.TrackedPlayer, Is.SameAs(target));
        Assert.That(ally.IsDiving, Is.False, "Joining a chase must still respect the pursuit delay.");
    }

    [UnityTest]
    public IEnumerator HiddenPlayerReportStartsInvestigationWithoutInventingSightings()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        var source = MakeEnemy(origin);
        var ally = MakeEnemy(origin + Vector2.right, direction: StealthEnemyAI.Direction.Right);
        var target = MakeObject("Pursued Player", origin + Vector2.up * 3f);
        source.PlayerTarget = ally.PlayerTarget = target.transform;
        ConfigureTeamGuard(source, 0.05f);
        ConfigureTeamGuard(ally, 10f);
        var settings = new SerializedObject(ally);
        settings.FindProperty("visionRange").floatValue = 0.1f;
        settings.FindProperty("closeVisionRange").floatValue = 0f;
        settings.ApplyModifiedPropertiesWithoutUndo();
        yield return Ticks(6);
        Assert.That(ally.HasTeamAlert, Is.True);
        Assert.That(ally.CurrentState, Is.EqualTo(StealthEnemyAI.State.Searching));
        Assert.That(ally.LastSeenTime, Is.EqualTo(-1f));
        Assert.That(ally.Suspicion, Is.Zero);
        Vector2 reported = ally.TeamReportedPosition;
        Assert.That(ally.SearchOrigin, Is.EqualTo(reported));
        target.SetActive(false);
        target.transform.position = origin + Vector2.right * 20f;
        yield return Ticks(15);
        Assert.That(ally.TeamReportedPosition, Is.EqualTo(reported));
        Assert.That(ally.SearchOrigin, Is.EqualTo(reported));
        Assert.That(ally.LastSeenTime, Is.EqualTo(-1f));
        Assert.That(ally.LastKnownPlayerPosition, Is.EqualTo(Vector2.zero));
        Assert.That(ally.CurrentState, Is.EqualTo(StealthEnemyAI.State.Searching));
        Assert.That(ally.GetComponent<Rigidbody2D>().position.y, Is.GreaterThan(origin.y + 0.1f));
    }

    [UnityTest]
    public IEnumerator TeamAlertsRespectWallsRangeAndIncapacitation()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        var source = MakeEnemy(origin);
        var blocked = MakeEnemy(origin + Vector2.right * 2f, direction: StealthEnemyAI.Direction.Left);
        var distant = MakeEnemy(origin + Vector2.right * 10f);
        var downed = MakeEnemy(origin + Vector2.right * 0.5f);
        var target = MakeObject("Pursued Player", origin + Vector2.up * 3f).transform;
        foreach (var enemy in new[] { source, blocked, distant, downed })
        {
            ConfigureTeamGuard(enemy, enemy == source ? 0.05f : 10f);
            enemy.PlayerTarget = target;
        }
        var wall = MakeObject("Communication Blocker", origin + Vector2.right).AddComponent<BoxCollider2D>();
        wall.size = new Vector2(0.1f, 10f);
        Physics2D.SyncTransforms();
        downed.Incapacitate(2f);
        yield return Ticks(8);
        Assert.That(source.CurrentState, Is.EqualTo(StealthEnemyAI.State.Chasing));
        Assert.That(blocked.HasTeamAlert, Is.False);
        Assert.That(distant.HasTeamAlert, Is.False);
        Assert.That(downed.HasTeamAlert, Is.False);
    }

    [UnityTest]
    public IEnumerator TeamReportDoesNotCombineSuspicionFromDifferentPlayers()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        var source = MakeEnemy(origin);
        var ally = MakeEnemy(origin + Vector2.right);
        var firstPlayer = MakeObject("Own Suspected Player", origin + new Vector2(1f, 3f)).transform;
        var otherPlayer = MakeObject("Ally's Pursued Player", origin + Vector2.up * 3f).transform;
        source.PlayerTarget = otherPlayer;
        ally.PlayerTarget = firstPlayer;
        ConfigureTeamGuard(source, 10f);
        ConfigureTeamGuard(ally, 1f);
        yield return Ticks(25);
        Assert.That(ally.TrackedPlayer, Is.SameAs(firstPlayer));
        ConfigureTeamGuard(ally, 10f);
        ally.PlayerTarget = null;
        ConfigureTeamGuard(source, 0.05f);
        yield return Ticks(8);
        Assert.That(source.CurrentState, Is.EqualTo(StealthEnemyAI.State.Chasing));
        Assert.That(ally.TrackedPlayer, Is.SameAs(firstPlayer));
        Assert.That(ally.HasTeamAlert, Is.False);
        Assert.That(ally.Suspicion, Is.LessThan(0.8f));
        Assert.That(ally.CurrentState, Is.EqualTo(StealthEnemyAI.State.Suspicious));
    }

    [UnityTest]
    public IEnumerator RepeatedTeamCallsDoNotRestartAnUnchangedInvestigation()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        var source = MakeEnemy(origin);
        var ally = MakeEnemy(origin + Vector2.right * 0.5f);
        var target = MakeObject("Pursued Player", origin + Vector2.up * 0.5f).transform;
        source.PlayerTarget = ally.PlayerTarget = target;
        ConfigureTeamGuard(source, 0.05f);
        ConfigureTeamGuard(ally, 10f);
        var settings = new SerializedObject(ally);
        settings.FindProperty("visionRange").floatValue = 0.1f;
        settings.FindProperty("closeVisionRange").floatValue = 0f;
        settings.FindProperty("teamInvestigationDuration").floatValue = 0.4f;
        // Stop outside the tiny sight radius so this remains a report-only investigation.
        settings.FindProperty("arrivalDistance").floatValue = 0.3f;
        settings.ApplyModifiedPropertiesWithoutUndo();
        var sourceSettings = new SerializedObject(source);
        // Keep the approaching ally from obscuring the sender's sight in this countdown test.
        sourceSettings.FindProperty("visionBlockingLayers").intValue = 0;
        sourceSettings.ApplyModifiedPropertiesWithoutUndo();
        yield return Ticks(6);
        Assert.That(ally.HasTeamAlert, Is.True);
        yield return Ticks(70);
        Assert.That(source.CurrentState, Is.EqualTo(StealthEnemyAI.State.Chasing));
        Assert.That(ally.CurrentState, Is.Not.EqualTo(StealthEnemyAI.State.Searching));
        Assert.That(ally.HasTeamAlert, Is.True);
        Assert.That(ally.LastSeenTime, Is.EqualTo(-1f));
    }

    private static void ConfigureTeamGuard(StealthEnemyAI enemy, float detectionTime)
    {
        var settings = new SerializedObject(enemy);
        settings.FindProperty("enableTeamwork").boolValue = true;
        settings.FindProperty("nearDetectionTime").floatValue = detectionTime;
        settings.FindProperty("farDetectionTime").floatValue = detectionTime;
        settings.FindProperty("chaseSpeed").floatValue = 0f;
        settings.FindProperty("suspiciousMoveSpeed").floatValue = 0f;
        settings.FindProperty("teamAlertRepeatInterval").floatValue = 0.1f;
        settings.ApplyModifiedPropertiesWithoutUndo();
    }

    [UnityTest]
    public IEnumerator ClosePlayersRaiseSuspicionFasterAndDetectionStartsChase()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        var near = MakeEnemy(origin);
        var far = MakeEnemy(origin + Vector2.right * 20f);
        near.PlayerTarget = MakeObject("Near Player", origin + Vector2.up * 2f).transform;
        far.PlayerTarget = MakeObject("Far Player", origin + new Vector2(20f, 8f)).transform;
        yield return Ticks(3);
        Assert.That(near.CurrentState, Is.EqualTo(StealthEnemyAI.State.Guarding)
            .Or.EqualTo(StealthEnemyAI.State.Suspicious), "Partial awareness must not start a chase.");
        Assert.That(near.Suspicion, Is.GreaterThan(0f).And.LessThan(1f));
        Assert.That(near.Suspicion, Is.GreaterThan(far.Suspicion));
        Assert.That(near.DetectionTimeAtDistance(0f), Is.LessThan(near.DetectionTimeAtDistance(10f)));
        yield return Ticks(40);
        Assert.That(near.CurrentState, Is.EqualTo(StealthEnemyAI.State.Chasing));
        Assert.That(far.CurrentState, Is.EqualTo(StealthEnemyAI.State.Chasing));
        Assert.That(near.GetComponent<Rigidbody2D>().position.y, Is.GreaterThan(origin.y));
        Assert.That(near.GetComponent<Animator>().GetFloat("AnimationSpeed"), Is.GreaterThan(1f));
    }

    [UnityTest]
    public IEnumerator PrefabDetectionStartsPursuitWithinHalfASecondAtMidRange()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        var enemy = MakeEnemy(origin);
        var prefab = new SerializedObject(AssetDatabase.LoadAssetAtPath<StealthEnemyAI>(
            "Assets/Enemies/StealthEnemy.prefab"));
        var settings = new SerializedObject(enemy);
        foreach (string property in new[] { "nearDetectionTime", "farDetectionTime", "visionRange" })
            settings.FindProperty(property).floatValue = prefab.FindProperty(property).floatValue;
        settings.ApplyModifiedPropertiesWithoutUndo();
        // At 2.5 units the authored 0.15-to-1 second curve takes about 0.454 seconds.
        // Three units takes 0.514 seconds and cannot meet a half-second assertion.
        enemy.PlayerTarget = MakeObject("Visible Player", origin + Vector2.up * 2.5f).transform;

        yield return Ticks(25);

        Assert.That(enemy.CurrentState, Is.EqualTo(StealthEnemyAI.State.Chasing));
        Assert.That(enemy.DetectionTimeAtDistance(0f), Is.LessThanOrEqualTo(0.2f));
    }

    [UnityTest]
    public IEnumerator PursuitKeepsKnownPlayerInSightBehindEnemyButWallsStillBlock()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        var enemy = MakeEnemy(origin);
        var target = MakeObject("Player", origin + Vector2.up * 3f).transform;
        enemy.PlayerTarget = target;
        yield return Ticks(30);
        Assert.That(enemy.CurrentState, Is.EqualTo(StealthEnemyAI.State.Chasing));
        Vector2 position = enemy.GetComponent<Rigidbody2D>().position;
        Vector2 behind = -enemy.FacingDirection;
        target.position = position + behind * 2f;
        Assert.That(enemy.CanSee(target), Is.True);
        var unknownPlayer = MakeObject("Unknown Player", target.position).transform;
        Assert.That(enemy.CanSee(unknownPlayer), Is.False);
        var wall = MakeObject("Rear Wall", position + behind).AddComponent<BoxCollider2D>();
        wall.size = Vector2.one * 0.4f;
        Physics2D.SyncTransforms();
        Assert.That(enemy.CanSee(target), Is.False);
    }

    [UnityTest]
    public IEnumerator UnseenPursuitContinuesAlongObservedMovementWithoutUpdatingEvidence()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        var enemy = MakeEnemy(origin);
        var settings = new SerializedObject(enemy);
        settings.FindProperty("lostSightGracePeriod").floatValue = 2f;
        settings.ApplyModifiedPropertiesWithoutUndo();
        var target = MakeObject("Player", origin + Vector2.up * 3f).transform;
        enemy.PlayerTarget = target;
        yield return Ticks(30);
        target.position += Vector3.right * 0.5f;
        yield return Ticks(2);
        Vector2 lastSeen = enemy.LastKnownPlayerPosition;
        float lastSeenAt = enemy.LastSeenTime;
        target.position = origin + Vector2.right * 30f;
        yield return Ticks(45);

        Assert.That(enemy.CurrentState, Is.EqualTo(StealthEnemyAI.State.Chasing));
        Assert.That(enemy.GetComponent<Rigidbody2D>().position.x, Is.GreaterThan(lastSeen.x + 0.3f),
            "Pursuit should continue past the sighting in the witnessed direction.");
        Assert.That(enemy.LastKnownPlayerPosition, Is.EqualTo(lastSeen));
        Assert.That(enemy.LastSeenTime, Is.EqualTo(lastSeenAt));
    }

    [UnityTest]
    public IEnumerator SightRejectsBehindPeripheryRangeAndWallsButIgnoresTriggers()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        var enemy = MakeEnemy(origin);
        var target = MakeObject("Player", origin + Vector2.up * 4f).transform;
        enemy.PlayerTarget = target;
        yield return Ticks(1);
        Assert.That(enemy.CanSee(target), Is.True);
        target.position = origin + Vector2.down;
        Assert.That(enemy.CanSee(target), Is.False);
        target.position = origin + new Vector2(4f, 1f);
        Assert.That(enemy.CanSee(target), Is.False);
        target.position = origin + Vector2.up * 11f;
        Assert.That(enemy.CanSee(target), Is.False);
        target.position = origin + Vector2.up * 4f;
        var wall = MakeObject("Sight Blocker", origin + Vector2.up * 2f).AddComponent<BoxCollider2D>();
        wall.size = new Vector2(3f, 0.2f);
        Physics2D.SyncTransforms();
        Assert.That(enemy.CanSee(target), Is.False);
        float suspicionBeforeOcclusion = enemy.Suspicion;
        yield return Ticks(4);
        Assert.That(enemy.Suspicion, Is.LessThan(suspicionBeforeOcclusion));
        // Ticks waits across rendered frames, which can advance several physics steps.
        // Drain the awareness actually accumulated instead of assuming one initial step.
        int decayTicks = Mathf.CeilToInt(enemy.Suspicion / (2f * Time.fixedDeltaTime)) + 1;
        yield return Ticks(decayTicks);
        Assert.That(enemy.Suspicion, Is.Zero);
        wall.isTrigger = true;
        Physics2D.SyncTransforms();
        Assert.That(enemy.CanSee(target), Is.True);
    }

    [UnityTest]
    public IEnumerator EvidenceFreezesWhenHiddenAndSearchTimerWaitsForArrival()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        var enemy = MakeEnemy(origin);
        var target = MakeObject("Player", origin + Vector2.up * 4f).transform;
        enemy.PlayerTarget = target;
        yield return Ticks(3);
        float suspicion = enemy.Suspicion;
        target.position = origin + Vector2.down * 4f;
        yield return Ticks(2);
        Assert.That(enemy.Suspicion, Is.LessThan(suspicion));
        target.position = origin + Vector2.up * 4f;
        yield return Ticks(30);
        Assert.That(enemy.CurrentState, Is.EqualTo(StealthEnemyAI.State.Chasing));
        Vector2 lastSeen = enemy.LastKnownPlayerPosition;
        float lastSeenTime = enemy.LastSeenTime;
        target.position = origin + Vector2.right * 20f;
        Assert.That(enemy.CanSee(target), Is.False);
        yield return Ticks(5);
        Assert.That(enemy.CurrentState, Is.EqualTo(StealthEnemyAI.State.Chasing));
        Assert.That(enemy.LastKnownPlayerPosition, Is.EqualTo(lastSeen));
        Assert.That(enemy.LastSeenTime, Is.EqualTo(lastSeenTime));
        Assert.That(enemy.GetComponent<Rigidbody2D>().linearVelocity.y, Is.GreaterThan(0f));
        Assert.That(enemy.LostSightGraceRemaining, Is.GreaterThan(0f).And.LessThan(0.2f));
        yield return Ticks(15);
        Assert.That(enemy.CurrentState, Is.EqualTo(StealthEnemyAI.State.Searching));
        Assert.That(enemy.SearchTimerStarted, Is.False);
        yield return Ticks(25);
        Assert.That(enemy.SearchTimeRemaining, Is.EqualTo(0.4f).Within(0.001f),
            "Travel took longer than the search duration, but must not consume the search timer.");
        Assert.That(enemy.LastKnownPlayerPosition, Is.EqualTo(lastSeen));
        Assert.That(enemy.LastSeenTime, Is.EqualTo(lastSeenTime));
        yield return WaitForSearchArrival(enemy);
        yield return Ticks(25);
        Assert.That(enemy.CurrentState, Is.EqualTo(StealthEnemyAI.State.Returning));
        Assert.That(enemy.Suspicion, Is.Zero);
        yield return Ticks(125);
        Assert.That(enemy.CurrentState, Is.EqualTo(StealthEnemyAI.State.Guarding));
        Assert.That(Vector2.Distance(enemy.GetComponent<Rigidbody2D>().position, origin), Is.LessThan(0.12f));
        Assert.That(enemy.FacingDirection, Is.EqualTo(Vector2.up));
    }

    [UnityTest]
    public IEnumerator SeeingPlayerAgainRestartsLostSightGrace()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        var enemy = MakeEnemy(origin);
        var settings = new SerializedObject(enemy);
        settings.FindProperty("lostSightGracePeriod").floatValue = 0.5f;
        settings.ApplyModifiedPropertiesWithoutUndo();
        var target = MakeObject("Player", origin + Vector2.up * 4f).transform;
        enemy.PlayerTarget = target;
        yield return Ticks(30);
        Assert.That(enemy.CurrentState, Is.EqualTo(StealthEnemyAI.State.Chasing));

        target.position = origin + Vector2.right * 20f;
        yield return Ticks(10);
        Assert.That(enemy.LostSightGraceRemaining, Is.LessThan(0.4f));
        target.position = enemy.GetComponent<Rigidbody2D>().position + enemy.FacingDirection * 2f;
        Assert.That(enemy.CanSee(target), Is.True);
        yield return Ticks(2);
        Assert.That(enemy.LostSightGraceRemaining, Is.EqualTo(0.5f).Within(0.001f));

        target.position = origin + Vector2.right * 20f;
        yield return Ticks(17);
        Assert.That(enemy.CurrentState, Is.EqualTo(StealthEnemyAI.State.Chasing),
            "Seeing the player again should restart the full grace period.");
        yield return Ticks(10);
        Assert.That(enemy.CurrentState, Is.EqualTo(StealthEnemyAI.State.Searching));
        Assert.That(enemy.LostSightGraceRemaining, Is.Zero);
    }

    [UnityTest]
    public IEnumerator SearchReturnsToPatrolAndAlertnessEventuallyExpires()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        var point = MakeObject("Waypoint", origin + Vector2.up * 6f).transform;
        var enemy = MakeEnemy(origin, StealthEnemyAI.Routine.Patrolling, new[] { point });
        var settings = new SerializedObject(enemy);
        settings.FindProperty("lostSightGracePeriod").floatValue = 0.06f;
        settings.ApplyModifiedPropertiesWithoutUndo();
        var target = MakeObject("Player", origin + Vector2.up * 4f).transform;
        enemy.PlayerTarget = target;
        // Detection is setup here; this test measures the subsequent search/return lifecycle.
        yield return WaitForDiveState(enemy, StealthEnemyAI.State.Chasing);
        Assert.That(enemy.CurrentState, Is.EqualTo(StealthEnemyAI.State.Chasing));

        target.position = origin + Vector2.right * 20f;
        yield return Ticks(6);
        Assert.That(enemy.CanSee(target), Is.False);
        Assert.That(enemy.CurrentState, Is.EqualTo(StealthEnemyAI.State.Searching));
        yield return WaitForSearchArrival(enemy);
        yield return Ticks(25);
        Assert.That(enemy.CurrentState, Is.EqualTo(StealthEnemyAI.State.Returning));
        Assert.That(enemy.IsAlerted, Is.True);
        float deadline = Time.time + 5f;
        while (enemy.CurrentState == StealthEnemyAI.State.Returning && Time.time < deadline)
            yield return null;
        Assert.That(enemy.CurrentState, Is.EqualTo(StealthEnemyAI.State.Patrolling));
        Assert.That(enemy.TrackedPlayer, Is.Null);
        Assert.That(enemy.IsAlerted, Is.True);
        yield return Ticks(20);
        Assert.That(enemy.IsAlerted, Is.False);
        Assert.That(enemy.EffectiveVisionAngle, Is.EqualTo(90f));
    }

    [UnityTest]
    public IEnumerator AlertedVisionWidensAndRecognizesFasterButWallsStillBlockSight()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        var enemy = MakeEnemy(origin);
        var target = MakeObject("Player", origin + new Vector2(3.46f, 2f)).transform;
        enemy.PlayerTarget = target;
        yield return Ticks(1);
        Assert.That(enemy.CanSee(target), Is.False, "The calm 90-degree cone should exclude this peripheral target.");
        float calmDetectionTime = enemy.DetectionTimeAtDistance(7f);
        target.position = origin + Vector2.up * 4f;
        yield return Ticks(30);
        Assert.That(enemy.CurrentState, Is.EqualTo(StealthEnemyAI.State.Chasing));
        Assert.That(enemy.EffectiveVisionAngle, Is.EqualTo(150f));
        Assert.That(enemy.EffectiveVisionRange, Is.EqualTo(12f).Within(0.001f));
        Assert.That(enemy.DetectionTimeAtDistance(7f), Is.LessThan(calmDetectionTime));
        Vector2 position = enemy.GetComponent<Rigidbody2D>().position;
        target.position = position + new Vector2(3.46f, 2f);
        Assert.That(enemy.CanSee(target), Is.True);
        target.position = position + Vector2.up * 11f;
        Assert.That(enemy.CanSee(target), Is.True);
        var wall = MakeObject("Occluding Wall", position + Vector2.up * 2f).AddComponent<BoxCollider2D>();
        wall.size = new Vector2(3f, 0.2f);
        Physics2D.SyncTransforms();
        Assert.That(enemy.CanSee(target), Is.False, "Alertness must not see through walls.");
    }

    [UnityTest]
    public IEnumerator SearchingRequiresVisibleRecognitionBeforeChasingAgain()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        var enemy = MakeEnemy(origin);
        var target = MakeObject("Player", origin + Vector2.up * 4f).transform;
        enemy.PlayerTarget = target;
        yield return Ticks(30);
        target.position = origin + Vector2.right * 20f;
        yield return Ticks(12);
        Assert.That(enemy.CurrentState, Is.EqualTo(StealthEnemyAI.State.Searching));
        target.position = enemy.GetComponent<Rigidbody2D>().position + Vector2.up * 2f;
        Assert.That(enemy.CanSee(target), Is.True);
        yield return Ticks(5);
        Assert.That(enemy.CurrentState, Is.EqualTo(StealthEnemyAI.State.Searching));
        Assert.That(enemy.Suspicion, Is.GreaterThan(0f).And.LessThan(1f));
        yield return Ticks(12);
        Assert.That(enemy.CurrentState, Is.EqualTo(StealthEnemyAI.State.Chasing));
        Assert.That(Vector2.Distance(enemy.LastKnownPlayerPosition, target.position), Is.LessThan(0.01f));
    }

    [UnityTest]
    public IEnumerator SearchChoosesReachableDistinctPointsAndScansCardinalDirections()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        var enemy = MakeEnemy(origin);
        var settings = new SerializedObject(enemy);
        settings.FindProperty("searchPointCount").intValue = 4;
        settings.FindProperty("searchRadius").floatValue = 2f;
        settings.FindProperty("searchDuration").floatValue = 4f;
        settings.FindProperty("searchPointPause").floatValue = 0.3f;
        settings.FindProperty("scanTurnInterval").floatValue = 0.08f;
        settings.ApplyModifiedPropertiesWithoutUndo();
        var target = MakeObject("Player", origin + Vector2.up * 4f).transform;
        enemy.PlayerTarget = target;
        yield return Ticks(30);
        target.position += Vector3.right * 0.3f;
        yield return Ticks(2);
        Assert.That(enemy.LastKnownMovementDirection.x, Is.GreaterThan(0.9f));
        Vector2 anchor = enemy.LastKnownPlayerPosition;
        target.position = origin + new Vector2(20f, -20f);
        yield return Ticks(12);
        yield return WaitForSearchArrival(enemy);
        Assert.That(enemy.SearchDestinations.Count, Is.EqualTo(4));
        var originNode = astar.GetNearest(anchor).node;
        for (int i = 0; i < enemy.SearchDestinations.Count; i++)
        {
            Vector2 point = enemy.SearchDestinations[i];
            Assert.That(Vector2.Distance(point, anchor), Is.LessThanOrEqualTo(2f));
            var node = astar.GetNearest(point).node;
            Assert.That(node.Walkable, Is.True);
            Assert.That(PathUtilities.IsPathPossible(originNode, node), Is.True);
            for (int j = 0; j < i; j++)
                Assert.That(Vector2.Distance(point, enemy.SearchDestinations[j]), Is.GreaterThanOrEqualTo(0.75f));
        }
        Assert.That(enemy.SearchDestinations[0].x, Is.GreaterThan(anchor.x),
            "The first search point should favour the last observed movement direction.");
        Assert.That(enemy.HasRecentlySearched(anchor), Is.True);
        Vector2 firstDestination = enemy.SearchDestinations[0];
        Vector2 firstFacing = enemy.FacingDirection;
        bool turnedWhileStopped = false;
        bool moved = false;
        for (int i = 0; i < 50; i++)
        {
            yield return Ticks(1);
            Vector2 facing = enemy.FacingDirection;
            var body = enemy.GetComponent<Rigidbody2D>();
            Assert.That(facing == Vector2.left || facing == Vector2.right || facing == Vector2.up || facing == Vector2.down, Is.True);
            turnedWhileStopped |= body.linearVelocity == Vector2.zero && facing != firstFacing;
            moved |= Vector2.Distance(body.position, anchor) > 0.2f;
        }
        Assert.That(turnedWhileStopped, Is.True);
        Assert.That(moved, Is.True);
        Assert.That(enemy.LastKnownPlayerPosition, Is.EqualTo(anchor));
        yield return Ticks(30);
        Assert.That(enemy.HasRecentlySearched(firstDestination), Is.True, "Arriving at a search point should remember the inspection.");
        enemy.Incapacitate(0.1f);
        yield return WaitForSearchArrival(enemy);
        foreach (var point in enemy.SearchDestinations)
            Assert.That(enemy.HasRecentlySearched(point), Is.False, "A new search should avoid recently checked open locations.");
    }

    [UnityTest]
    public IEnumerator SearchFavorsReachablePositionsBehindNearbyCover()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        var wall = MakeObject("Nearby Hiding Cover", origin + new Vector2(1.5f, 4f)).AddComponent<BoxCollider2D>();
        wall.gameObject.layer = LayerMask.NameToLayer("Obstacle");
        wall.size = new Vector2(0.3f, 2f);
        Physics2D.SyncTransforms();
        astar.Scan(testGraph);
        var enemy = MakeEnemy(origin);
        var settings = new SerializedObject(enemy);
        settings.FindProperty("searchPointCount").intValue = 4;
        settings.FindProperty("searchRadius").floatValue = 3f;
        settings.FindProperty("searchDuration").floatValue = 4f;
        settings.ApplyModifiedPropertiesWithoutUndo();
        var target = MakeObject("Player", origin + Vector2.up * 4f);
        enemy.PlayerTarget = target.transform;
        yield return Ticks(30);
        target.transform.position += Vector3.right * 0.3f;
        yield return Ticks(2);
        Vector2 lastSeen = enemy.LastKnownPlayerPosition;
        target.SetActive(false);
        yield return WaitForSearchArrival(enemy);
        Assert.That(enemy.SearchDestinations.Count, Is.GreaterThan(0));
        Vector2 first = enemy.SearchDestinations[0];
        Assert.That(first.x, Is.GreaterThan(lastSeen.x));
        Assert.That(Physics2D.Linecast(lastSeen, first, LayerMask.GetMask("Obstacle")).collider, Is.SameAs(wall),
            "The observed escape direction should lead the search around nearby cover.");
        var constraint = NNConstraint.Default;
        constraint.graphMask = GraphMask.FromGraph(testGraph);
        Assert.That(PathUtilities.IsPathPossible(astar.GetNearest(lastSeen, constraint).node,
            astar.GetNearest(first, constraint).node), Is.True);
    }

    [UnityTest]
    public IEnumerator UnreachableLastKnownPositionUsesSeparateInvestigationTimeout()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        var enemy = MakeEnemy(origin);
        var settings = new SerializedObject(enemy);
        settings.FindProperty("investigationTimeout").floatValue = 0.3f;
        settings.ApplyModifiedPropertiesWithoutUndo();
        var target = MakeObject("Player", origin + Vector2.up * 4f).transform;
        enemy.PlayerTarget = target;
        yield return Ticks(30);
        target.position = origin + Vector2.right * 20f;
        var wall = MakeObject("New Blocking Wall", origin + Vector2.up * 2f).AddComponent<BoxCollider2D>();
        wall.gameObject.layer = LayerMask.NameToLayer("Obstacle");
        wall.size = new Vector2(200f, 0.3f);
        Physics2D.SyncTransforms();
        astar.Scan(testGraph);
        yield return Ticks(30);
        Assert.That(enemy.SearchTimerStarted, Is.False);
        Assert.That(enemy.CurrentState == StealthEnemyAI.State.Returning || enemy.CurrentState == StealthEnemyAI.State.Guarding, Is.True);
    }

    [UnityTest]
    public IEnumerator PatrolLoopsPausesAndKeepsVisionAndAnimatorCardinal()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        var first = MakeObject("Waypoint 1", origin + new Vector2(0.6f, 0.3f)).transform;
        var second = MakeObject("Waypoint 2", origin + new Vector2(-0.6f, 0.3f)).transform;
        var enemy = MakeEnemy(origin, StealthEnemyAI.Routine.Patrolling, new[] { first, second });
        bool reachedFirst = false;
        bool reachedSecond = false;
        bool paused = false;
        for (int i = 0; i < 100; i++)
        {
            yield return Ticks(1);
            var body = enemy.GetComponent<Rigidbody2D>();
            reachedFirst |= Vector2.Distance(body.position, first.position) <= 0.12f;
            reachedSecond |= Vector2.Distance(body.position, second.position) <= 0.12f;
            paused |= reachedFirst && body.linearVelocity == Vector2.zero;
            Vector2 facing = enemy.FacingDirection;
            Assert.That(facing == Vector2.left || facing == Vector2.right || facing == Vector2.up || facing == Vector2.down,
                Is.True, "The vision cone must never face diagonally.");
            var animator = enemy.GetComponent<Animator>();
            Assert.That(animator.GetFloat("FacingX"), Is.EqualTo(facing.x));
            Assert.That(animator.GetFloat("FacingY"), Is.EqualTo(facing.y));
            Assert.That(enemy.CurrentState, Is.EqualTo(StealthEnemyAI.State.Patrolling));
            if (reachedFirst && reachedSecond && paused)
                break;
        }
        Assert.That(reachedFirst && reachedSecond && paused, Is.True,
            $"First={reachedFirst}, second={reachedSecond}, paused={paused}, position={enemy.GetComponent<Rigidbody2D>().position}");
        enemy.enabled = false;
        Assert.That(enemy.GetComponent<Rigidbody2D>().linearVelocity, Is.EqualTo(Vector2.zero));
        Assert.That(enemy.GetComponent<Animator>().GetBool("IsMoving"), Is.False);
    }

    [UnityTest]
    public IEnumerator MissingTargetLeavesEvidenceAndSolidObstaclesStopMovement()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        var point = MakeObject("Waypoint", origin + Vector2.up * 6f).transform;
        var enemy = MakeEnemy(origin, StealthEnemyAI.Routine.Patrolling, new[] { point });
        var target = MakeObject("Player", origin + Vector2.up * 4f);
        enemy.PlayerTarget = target.transform;
        yield return Ticks(30);
        Assert.That(enemy.CurrentState, Is.EqualTo(StealthEnemyAI.State.Chasing));
        target.SetActive(false);
        yield return Ticks(15);
        Assert.That(enemy.CurrentState, Is.EqualTo(StealthEnemyAI.State.Searching));
        float wallY = enemy.GetComponent<Rigidbody2D>().position.y + 0.6f;
        var wall = MakeObject("Wall", new Vector2(origin.x, wallY)).AddComponent<BoxCollider2D>();
        wall.size = new Vector2(3f, 0.2f);
        Physics2D.SyncTransforms();
        yield return Ticks(40);
        Assert.That(enemy.GetComponent<Rigidbody2D>().position.y, Is.LessThan(wallY - 0.3f));
    }

    [UnityTest]
    public IEnumerator AllGuardDirectionsUseTheMatchingCone()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        Vector2[] directions = { Vector2.down, Vector2.right, Vector2.up, Vector2.left };
        for (int i = 0; i < directions.Length; i++)
        {
            Vector2 position = origin + Vector2.right * (i * 20f);
            var enemy = MakeEnemy(position, direction: (StealthEnemyAI.Direction)i);
            var target = MakeObject("Player", position + directions[i] * 3f).transform;
            enemy.PlayerTarget = target;
            yield return Ticks(1);
            Assert.That(enemy.FacingDirection, Is.EqualTo(directions[i]));
            Assert.That(enemy.CanSee(target), Is.True);
            target.position = position - directions[i] * 3f;
            Assert.That(enemy.CanSee(target), Is.False);
        }
    }

    [UnityTest]
    public IEnumerator PatrolFindsARouteAroundObstacleLayerWall()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        var wall = MakeObject("Obstacle Wall", origin + Vector2.up * 3f).AddComponent<BoxCollider2D>();
        wall.gameObject.layer = LayerMask.NameToLayer("Obstacle");
        wall.size = new Vector2(3f, 0.5f);
        Physics2D.SyncTransforms();
        astar.Scan(testGraph);
        Assert.That(astar.GetNearest(wall.transform.position).node.Walkable, Is.False);
        var point = MakeObject("Waypoint Beyond Wall", origin + Vector2.up * 6f).transform;
        var enemy = MakeEnemy(origin, StealthEnemyAI.Routine.Patrolling, new[] { point });
        var collider = enemy.GetComponent<Collider2D>();
        bool wentAround = false;
        bool arrived = false;
        float deadline = Time.time + 10f;
        while (Time.time < deadline)
        {
            yield return Ticks(1);
            Vector2 position = enemy.GetComponent<Rigidbody2D>().position;
            wentAround |= Mathf.Abs(position.x - origin.x) > 1.8f;
            Assert.That(collider.Distance(wall).isOverlapped, Is.False);
            if (Vector2.Distance(position, point.position) < 0.12f)
            {
                arrived = true;
                break;
            }
        }
        Assert.That(wentAround, Is.True, "The enemy never steered around the wall.");
        Assert.That(arrived, Is.True, "The enemy failed to reach its patrol point beyond the wall.");
    }

    [UnityTest]
    public IEnumerator DenseFootprintNavigationPassesNarrowCorridorWithoutTouchingWalls()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        var left = MakeObject("Left Corridor Wall", origin + Vector2.left * 1.4f).AddComponent<BoxCollider2D>();
        var right = MakeObject("Right Corridor Wall", origin + Vector2.right * 1.4f).AddComponent<BoxCollider2D>();
        foreach (var wall in new[] { left, right })
        {
            wall.size = new Vector2(2f, 20f);
            wall.gameObject.layer = LayerMask.NameToLayer("Obstacle");
        }
        testGraph.center = origin + Vector2.right * (StealthNavigationClearance.NodeSize * 0.5f);
        int cells = Mathf.RoundToInt(12f / StealthNavigationClearance.NodeSize);
        testGraph.SetDimensions(cells, cells, StealthNavigationClearance.NodeSize);
        testGraph.collision.collisionCheck = false;
        astar.Scan(testGraph);
        var clearance = new StealthNavigationClearance();
        clearance.Configure(new Vector2(0.6f, 0.7f), new Vector2(0f, -0.1f), 0.03f, LayerMask.GetMask("Obstacle"));
        astar.AddWorkItem(() => clearance.RebuildGrid(testGraph));
        astar.FlushWorkItems();
        var destination = MakeObject("Far End Of Corridor", origin + Vector2.up * 4f).transform;
        var enemy = MakeEnemy(origin + Vector2.down * 4f, StealthEnemyAI.Routine.Patrolling, new[] { destination }, capsuleCollider: true);
        float deadline = Time.time + 7f;
        while (Time.time < deadline)
        {
            yield return null;
            Assert.That(enemy.GetComponent<Collider2D>().Distance(left).isOverlapped, Is.False);
            Assert.That(enemy.GetComponent<Collider2D>().Distance(right).isOverlapped, Is.False);
            if (Vector2.Distance(enemy.GetComponent<Rigidbody2D>().position, destination.position) < 0.15f)
                break;
        }
        Assert.That(Vector2.Distance(enemy.GetComponent<Rigidbody2D>().position, destination.position), Is.LessThan(0.15f),
            "A 0.6-unit-wide enemy must be able to traverse this 0.8-unit corridor.");
    }

    [UnityTest]
    public IEnumerator FootprintNavigationClosesCorridorTooNarrowForTheCollider()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        foreach (float side in new[] { -1f, 1f })
        {
            var wall = MakeObject("Too Narrow Corridor Wall", origin + Vector2.right * (side * 1.275f)).AddComponent<BoxCollider2D>();
            wall.size = new Vector2(2f, 20f);
            wall.gameObject.layer = LayerMask.NameToLayer("Obstacle");
        }
        testGraph.center = origin + Vector2.right * (StealthNavigationClearance.NodeSize * 0.5f);
        int cells = Mathf.RoundToInt(12f / StealthNavigationClearance.NodeSize);
        testGraph.SetDimensions(cells, cells, StealthNavigationClearance.NodeSize);
        testGraph.collision.collisionCheck = false;
        astar.Scan(testGraph);
        var clearance = new StealthNavigationClearance();
        clearance.Configure(new Vector2(0.6f, 0.7f), new Vector2(0f, -0.1f), 0.03f, LayerMask.GetMask("Obstacle"));
        astar.AddWorkItem(() => clearance.RebuildGrid(testGraph));
        astar.FlushWorkItems();
        Assert.That(testGraph.nodes[(testGraph.depth / 2) * testGraph.width + testGraph.width / 2].Walkable, Is.False,
            "A 0.55-unit gap must remain closed to the 0.6-unit-wide enemy.");
        yield return null;
    }

    [UnityTest]
    public IEnumerator PatrolUsesNearbyWalkableEndpointThenContinuesToNextWaypoint()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        var wall = MakeObject("Wall Beside Waypoint", origin + Vector2.up * 3f).AddComponent<BoxCollider2D>();
        wall.gameObject.layer = LayerMask.NameToLayer("Obstacle");
        wall.size = new Vector2(3f, 0.1f);
        Physics2D.SyncTransforms();
        astar.Scan(testGraph);
        var projectedPoint = MakeObject("Waypoint In Navigation Clearance", origin + Vector2.up * 2.75f).transform;
        var nextPoint = MakeObject("Next Waypoint", origin + Vector2.right * 4f).transform;
        var constraint = NNConstraint.Default;
        constraint.graphMask = GraphMask.FromGraph(testGraph);
        Vector2 endpoint = astar.GetNearest(projectedPoint.position, constraint).position;
        Assert.That(Vector2.Distance(endpoint, projectedPoint.position), Is.GreaterThan(0.11f).And.LessThan(0.75f));
        var enemy = MakeEnemy(origin, StealthEnemyAI.Routine.Patrolling, new[] { projectedPoint, nextPoint });
        bool approachedProjectedPoint = false;
        float deadline = Time.time + 7f;
        while (Time.time < deadline)
        {
            yield return null;
            Vector2 position = enemy.GetComponent<Rigidbody2D>().position;
            approachedProjectedPoint |= position.y > origin.y + 2f;
            Assert.That(enemy.GetComponent<Collider2D>().Distance(wall).isOverlapped, Is.False);
            if (approachedProjectedPoint && Vector2.Distance(position, nextPoint.position) < 0.15f)
                break;
        }
        Assert.That(approachedProjectedPoint, Is.True);
        Assert.That(Vector2.Distance(enemy.GetComponent<Rigidbody2D>().position, nextPoint.position), Is.LessThan(0.15f),
            "Reaching the projected endpoint must complete the waypoint instead of waiting for the original off-grid point.");
    }

    [UnityTest]
    public IEnumerator SearchCanFinishAtProjectedLastKnownPositionAndReturnHome()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        var wall = MakeObject("Wall Near Last Sighting", origin + Vector2.up * 3f).AddComponent<BoxCollider2D>();
        wall.gameObject.layer = LayerMask.NameToLayer("Obstacle");
        wall.size = new Vector2(3f, 0.1f);
        Physics2D.SyncTransforms();
        astar.Scan(testGraph);
        var target = MakeObject("Player Beside Wall", origin + Vector2.up * 2.75f);
        var enemy = MakeEnemy(origin);
        enemy.PlayerTarget = target.transform;
        var settings = new SerializedObject(enemy);
        settings.FindProperty("chaseSpeed").floatValue = 0f;
        settings.ApplyModifiedPropertiesWithoutUndo();
        yield return Ticks(30);
        Assert.That(enemy.CurrentState, Is.EqualTo(StealthEnemyAI.State.Chasing));
        Vector2 rememberedPosition = target.transform.position;
        target.SetActive(false);
        yield return WaitForSearchArrival(enemy);
        Assert.That(enemy.LastKnownPlayerPosition, Is.EqualTo(rememberedPosition));
        Assert.That(Vector2.Distance(enemy.GetComponent<Rigidbody2D>().position, rememberedPosition), Is.GreaterThan(0.11f));
        Assert.That(enemy.GetComponent<Collider2D>().Distance(wall).isOverlapped, Is.False);
        float deadline = Time.time + 5f;
        while (enemy.CurrentState != StealthEnemyAI.State.Guarding && Time.time < deadline)
            yield return null;
        Assert.That(enemy.CurrentState, Is.EqualTo(StealthEnemyAI.State.Guarding));
        Assert.That(Vector2.Distance(enemy.GetComponent<Rigidbody2D>().position, origin), Is.LessThan(0.12f));
    }

    [UnityTest]
    public IEnumerator PatrolSkipsPhysicallyBlockedWaypointWhenGraphHasNotBeenUpdated()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        var first = MakeObject("Initially Reachable Waypoint", origin + Vector2.up * 3f).transform;
        var second = MakeObject("Alternative Waypoint", origin + Vector2.right * 4f).transform;
        var enemy = MakeEnemy(origin, StealthEnemyAI.Routine.Patrolling, new[] { first, second });
        var settings = new SerializedObject(enemy);
        settings.FindProperty("navigationStallTimeout").floatValue = 0.3f;
        settings.ApplyModifiedPropertiesWithoutUndo();
        float deadline = Time.time + 3f;
        while (enemy.GetComponent<Rigidbody2D>().position.y < origin.y + 0.3f && Time.time < deadline)
            yield return null;
        Assert.That(enemy.GetComponent<Rigidbody2D>().position.y, Is.GreaterThanOrEqualTo(origin.y + 0.3f));
        var wall = MakeObject("New Wall Missing From Graph", origin + Vector2.up * 1.5f).AddComponent<BoxCollider2D>();
        wall.gameObject.layer = LayerMask.NameToLayer("Obstacle");
        wall.size = new Vector2(6f, 0.1f);
        Physics2D.SyncTransforms();
        deadline = Time.time + 7f;
        while (Time.time < deadline)
        {
            yield return null;
            Assert.That(enemy.GetComponent<Collider2D>().Distance(wall).isOverlapped, Is.False);
            if (Vector2.Distance(enemy.GetComponent<Rigidbody2D>().position, second.position) < 0.15f)
                break;
        }
        Assert.That(Vector2.Distance(enemy.GetComponent<Rigidbody2D>().position, second.position), Is.LessThan(0.15f),
            "A stalled patrol must skip its blocked waypoint and continue to another one.");
        Assert.That(enemy.IsWaypointBlacklisted(first), Is.True);
    }

    [UnityTest]
    public IEnumerator BlockedWaypointCooldownExpiresAndMovingWaypointClearsIt()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        var wall = MakeObject("Disconnected Patrol Area", origin + Vector2.up * 3f).AddComponent<BoxCollider2D>();
        wall.gameObject.layer = LayerMask.NameToLayer("Obstacle");
        wall.size = new Vector2(200f, 1f);
        Physics2D.SyncTransforms();
        astar.Scan(testGraph);
        var first = MakeObject("Unreachable Waypoint A", origin + Vector2.up * 6f).transform;
        var second = MakeObject("Unreachable Waypoint B", origin + Vector2.up * 7f).transform;
        var reachable = MakeObject("Reachable Waypoint", origin + Vector2.right * 2f).transform;
        var enemy = MakeEnemy(origin, StealthEnemyAI.Routine.Patrolling, new[] { first, second, reachable });
        var settings = new SerializedObject(enemy);
        settings.FindProperty("blockedWaypointRetryDelay").floatValue = 0.8f;
        settings.ApplyModifiedPropertiesWithoutUndo();
        float deadline = Time.time + 0.6f;
        while ((!enemy.IsWaypointBlacklisted(first) || !enemy.IsWaypointBlacklisted(second)) && Time.time < deadline)
            yield return null;
        Assert.That(enemy.IsWaypointBlacklisted(first), Is.True);
        Assert.That(enemy.IsWaypointBlacklisted(second), Is.True);
        Assert.That(enemy.IsWaypointBlacklisted(reachable), Is.False);
        first.position = origin + Vector2.left * 2f;
        Assert.That(enemy.IsWaypointBlacklisted(first), Is.False, "A moved waypoint should be eligible immediately.");
        enemy.enabled = false;
        yield return Ticks(45);
        Assert.That(enemy.IsWaypointBlacklisted(second), Is.False, "The cooldown must expire without permanently banning the waypoint.");
    }

    [UnityTest]
    public IEnumerator UnreachableDestinationDoesNotFallBackToStraightLineMovement()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        var wall = MakeObject("Wall Across Entire Graph", origin + Vector2.up * 3f).AddComponent<BoxCollider2D>();
        wall.gameObject.layer = LayerMask.NameToLayer("Obstacle");
        wall.size = new Vector2(200f, 1f);
        Physics2D.SyncTransforms();
        astar.Scan(testGraph);
        var point = MakeObject("Unreachable Point", origin + Vector2.up * 6f).transform;
        var enemy = MakeEnemy(origin, StealthEnemyAI.Routine.Patrolling, new[] { point });
        yield return Ticks(30);
        Assert.That(Vector2.Distance(enemy.GetComponent<Rigidbody2D>().position, origin), Is.LessThan(0.01f));
        Assert.That(enemy.GetComponent<Animator>().GetBool("IsMoving"), Is.False);
    }

    private void EnableDive(StealthEnemyAI enemy)
    {
        var settings = new SerializedObject(enemy);
        settings.FindProperty("diveRange").floatValue = 3f;
        settings.FindProperty("diveRecoveryDuration").floatValue = 0.4f;
        settings.FindProperty("diveCooldown").floatValue = 2f;
        settings.ApplyModifiedPropertiesWithoutUndo();
    }

    private static IEnumerator WaitForDiveState(StealthEnemyAI enemy, StealthEnemyAI.State state)
    {
        float deadline = Time.time + 3f;
        while (enemy.CurrentState != state && Time.time < deadline)
            yield return null;
        Assert.That(enemy.CurrentState, Is.EqualTo(state));
    }

    [UnityTest]
    public IEnumerator DiveRequiresEstablishedPursuitAndResetsAfterLosingThePlayer()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        var enemy = MakeEnemy(origin);
        var target = MakeObject("Nearby Player", origin + Vector2.up * 2f);
        enemy.PlayerTarget = target.transform;
        EnableDive(enemy);
        var settings = new SerializedObject(enemy);
        settings.FindProperty("divePursuitDelay").floatValue = 0.6f;
        settings.FindProperty("chaseSpeed").floatValue = 0.5f;
        settings.ApplyModifiedPropertiesWithoutUndo();

        yield return Ticks(5);
        Assert.That(enemy.CurrentState, Is.EqualTo(StealthEnemyAI.State.Suspicious));
        Assert.That(enemy.Suspicion, Is.GreaterThan(0f));
        Assert.That(enemy.IsDiving, Is.False, "Proximity and partial suspicion must not trigger a dive.");
        yield return WaitForDiveState(enemy, StealthEnemyAI.State.Chasing);
        yield return Ticks(5);
        Assert.That(enemy.CurrentState, Is.EqualTo(StealthEnemyAI.State.Chasing),
            "Detection must lead to pursuit before a dive is allowed.");

        target.SetActive(false);
        yield return WaitForDiveState(enemy, StealthEnemyAI.State.Searching);
        target.SetActive(true);
        yield return WaitForDiveState(enemy, StealthEnemyAI.State.Chasing);
        yield return Ticks(20);
        Assert.That(enemy.CurrentState, Is.EqualTo(StealthEnemyAI.State.Chasing),
            "A new pursuit must not inherit time accumulated before losing the player.");
        yield return WaitForDiveState(enemy, StealthEnemyAI.State.Diving);
    }

    [UnityTest]
    public IEnumerator DiveUsesFourClipsSlidesHoldsFinalFrameAndResumesWithCooldown()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        Vector2[] directions = { Vector2.down, Vector2.right, Vector2.up, Vector2.left };
        string[] names = { "EnemyDiveForward", "EnemyDiveRight", "EnemyDiveBack", "EnemyDiveLeft" };
        for (int i = 0; i < directions.Length; i++)
        {
            Vector2 start = origin + Vector2.right * (i * 12f);
            var enemy = MakeEnemy(start, direction: (StealthEnemyAI.Direction)i);
            var target = MakeObject("Dive Target", start + directions[i] * 2f).transform;
            enemy.PlayerTarget = target;
            EnableDive(enemy);
            yield return WaitForDiveState(enemy, StealthEnemyAI.State.Diving);
            Assert.That(enemy.GetComponent<Animator>().GetCurrentAnimatorStateInfo(0).IsName(names[i]), Is.True);
            Assert.That(CanTakeDownFromRear(enemy), Is.False);
            Assert.That(enemy.HearSound(start), Is.False);
            yield return WaitForDiveState(enemy, StealthEnemyAI.State.Sliding);
            Assert.That(CanTakeDownFromRear(enemy), Is.False);
            Vector2 landing = enemy.GetComponent<Rigidbody2D>().position;
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>($"Assets/Player/{names[i]}.anim");
            var keys = AnimationUtility.GetObjectReferenceCurve(clip, EditorCurveBinding.PPtrCurve("", typeof(SpriteRenderer), "m_Sprite"));
            var lastSprite = keys[keys.Length - 1].value;
            Assert.That(enemy.GetComponent<SpriteRenderer>().sprite, Is.SameAs(lastSprite));
            yield return WaitForDiveState(enemy, StealthEnemyAI.State.RecoveringFromDive);
            Assert.That(CanTakeDownFromRear(enemy), Is.False);
            Assert.That(Vector2.Dot(enemy.GetComponent<Rigidbody2D>().position - landing, directions[i]), Is.GreaterThan(0.1f));
            yield return Ticks(2);
            Vector2 resting = enemy.GetComponent<Rigidbody2D>().position;
            yield return Ticks(5);
            Assert.That(enemy.GetComponent<Rigidbody2D>().position, Is.EqualTo(resting));
            Assert.That(enemy.GetComponent<SpriteRenderer>().sprite, Is.SameAs(lastSprite));
            // Put the target back in front before getting up, so recovery resumes chasing.
            target.position = resting + directions[i];
            yield return WaitForDiveState(enemy, StealthEnemyAI.State.Chasing);
            Assert.That(enemy.GetComponent<Animator>().GetCurrentAnimatorStateInfo(0).IsName(names[i]), Is.False);
            yield return Ticks(10);
            Assert.That(enemy.CurrentState, Is.EqualTo(StealthEnemyAI.State.Chasing));
            enemy.enabled = false;
        }
    }

    [UnityTest]
    public IEnumerator MissedDiveReacquiresPlayerBehindAndResumesPursuit()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        var enemy = MakeEnemy(origin);
        var target = MakeObject("Dodging Player", origin + Vector2.up * 2f).transform;
        enemy.PlayerTarget = target;
        EnableDive(enemy);
        yield return WaitForDiveState(enemy, StealthEnemyAI.State.Diving);
        yield return WaitForDiveState(enemy, StealthEnemyAI.State.RecoveringFromDive);
        target.position = enemy.GetComponent<Rigidbody2D>().position - enemy.FacingDirection * 2f;
        yield return Ticks(2);
        Assert.That(enemy.CanSee(target), Is.True);
        Assert.That(enemy.LastKnownPlayerPosition, Is.EqualTo((Vector2)target.position));
        yield return WaitForDiveState(enemy, StealthEnemyAI.State.Chasing);
        yield return Ticks(10);
        Assert.That(enemy.CurrentState, Is.EqualTo(StealthEnemyAI.State.Chasing));
        Assert.That(enemy.GetComponent<Rigidbody2D>().linearVelocity.sqrMagnitude, Is.GreaterThan(0f));
    }

    [UnityTest]
    public IEnumerator DiveHitDropsHalfOnceAndLeavesOtherPlayersStackAlone()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Player/TopDownPlayer.prefab");
        var player = Object.Instantiate(prefab, origin + Vector2.up * 2f, Quaternion.identity, root.transform);
        player.GetComponent<PlayerInput>().DeactivateInput();
        var carry = player.GetComponent<PlayerCarry>();
        for (int i = 0; i < 5; i++)
        {
            MakeFrog((Vector2)player.transform.position + Vector2.right * 0.7f, null);
            Assert.That(carry.TryPickUpNearest(), Is.True);
        }
        // A second player behind the victim must not be hit by the same tackle.
        var other = Object.Instantiate(prefab, origin + Vector2.up * 3.5f, Quaternion.identity, root.transform);
        other.GetComponent<PlayerInput>().DeactivateInput();
        MakeFrog((Vector2)other.transform.position + Vector2.right * 0.7f, null);
        var otherCarry = other.GetComponent<PlayerCarry>();
        Assert.That(otherCarry.TryPickUpNearest(), Is.True);
        yield return Ticks(20);
        var enemy = MakeEnemy(origin);
        enemy.PlayerTarget = player.transform;
        EnableDive(enemy);
        var settings = new SerializedObject(enemy);
        settings.FindProperty("diveSpeed").floatValue = 100f;
        settings.ApplyModifiedPropertiesWithoutUndo();
        float playerNearEdge = player.GetComponent<Collider2D>().bounds.min.y;
        float hitDeadline = Time.time + 3f;
        while (carry.Count == 5 && Time.time < hitDeadline)
            yield return null;
        Assert.That(carry.Count, Is.EqualTo(2));
        Assert.That(player.GetComponent<Movement>().IsHitReacting, Is.True);
        Assert.That(player.GetComponent<Rigidbody2D>().linearVelocity.y, Is.GreaterThan(0f));
        Assert.That(other.GetComponent<Movement>().IsHitReacting, Is.False);
        yield return Ticks(2);
        Vector2 stoppedAtContact = enemy.GetComponent<Rigidbody2D>().position;
        Assert.That(enemy.GetComponent<Collider2D>().bounds.max.y, Is.LessThanOrEqualTo(playerNearEdge + 0.01f),
            "Even a fast dive must stop before entering the player's collider.");
        Assert.That(enemy.GetComponent<Rigidbody2D>().linearVelocity, Is.EqualTo(Vector2.zero));
        yield return WaitForDiveState(enemy, StealthEnemyAI.State.RecoveringFromDive);
        Assert.That(enemy.GetComponent<Rigidbody2D>().position, Is.EqualTo(stoppedAtContact));
        Assert.That(carry.Count, Is.EqualTo(2));
        Assert.That(otherCarry.Count, Is.EqualTo(1));
        yield return Ticks(8);
        Assert.That(carry.Count, Is.EqualTo(2), "Contact must only remove frogs once per dive.");
    }

    [UnityTest]
    public IEnumerator DiveCanBeDodgedStopsAtWallsAndCanBeInterrupted()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        var enemy = MakeEnemy(origin);
        var target = MakeObject("Dodge Target", origin + Vector2.up * 2f).transform;
        enemy.PlayerTarget = target;
        EnableDive(enemy);
        yield return WaitForDiveState(enemy, StealthEnemyAI.State.Diving);
        Vector2 launchPosition = enemy.GetComponent<Rigidbody2D>().position;
        target.position += Vector3.right * 3f;
        var wall = MakeObject("Dive Wall", launchPosition + Vector2.up).AddComponent<BoxCollider2D>();
        wall.size = new Vector2(4f, 0.1f);
        Physics2D.SyncTransforms();
        yield return WaitForDiveState(enemy, StealthEnemyAI.State.RecoveringFromDive);
        var body = enemy.GetComponent<Rigidbody2D>();
        Assert.That(body.position.x, Is.EqualTo(origin.x).Within(0.01f), "A dive must keep its launch direction.");
        Assert.That(body.position.y, Is.LessThan(launchPosition.y + 0.72f));
        Assert.That(enemy.GetComponent<Collider2D>().Distance(wall).isOverlapped, Is.False);
        enemy.Incapacitate(0.2f);
        Assert.That(enemy.CurrentState, Is.EqualTo(StealthEnemyAI.State.Incapacitated));
        yield return Ticks(15);
        Assert.That(enemy.IsDiving, Is.False);
        Assert.That(body.constraints, Is.EqualTo(RigidbodyConstraints2D.FreezeRotation));
        enemy.enabled = false;
        Assert.That(body.linearVelocity, Is.EqualTo(Vector2.zero));
    }

    [Test]
    public void EnemyPrefabSharesPlayerAnimatorWithoutPlayerInput()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Enemies/StealthEnemy.prefab");
        var player = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Player/TopDownPlayer.prefab");
        Assert.That(prefab, Is.Not.Null, "Create an enemy using Tools > Stealth Enemies first.");
        Assert.That(prefab.GetComponent<StealthEnemyAI>(), Is.Not.Null);
        Assert.That(prefab.GetComponent<Seeker>(), Is.Not.Null);
        Assert.That(prefab.GetComponent<PlayerInput>(), Is.Null);
        Assert.That(prefab.GetComponent<Movement>(), Is.Null);
        Assert.That(prefab.GetComponent<Animator>().runtimeAnimatorController,
            Is.SameAs(player.GetComponent<Animator>().runtimeAnimatorController));
    }

    [UnityTest]
    public IEnumerator ApproachingGuardsCollideAndSteerPastEachOther()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        var first = MakeEnemy(origin + Vector2.left * 1.5f, direction: StealthEnemyAI.Direction.Right);
        var second = MakeEnemy(origin + Vector2.right * 1.5f, direction: StealthEnemyAI.Direction.Left);
        var firstCollider = first.GetComponent<Collider2D>();
        var secondCollider = second.GetComponent<Collider2D>();
        Assert.That(Physics2D.GetIgnoreCollision(firstCollider, secondCollider), Is.False);
        first.HearSound(origin + Vector2.right * 2f);
        second.HearSound(origin + Vector2.left * 2f);
        for (int i = 0; i < 150; i++)
        {
            yield return Ticks(1);
            Assert.That(firstCollider.Distance(secondCollider).isOverlapped, Is.False,
                "Guards must not enter one another while sharing a route.");
        }
        Assert.That(first.transform.position.x, Is.GreaterThan(second.transform.position.x),
            "Guards should pass around one another instead of remaining stuck face to face.");
    }

    [UnityTest]
    public IEnumerator EscapedFrogInterruptsChaseAndRemainsPriorityOverVisiblePlayerAndSound()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        var area = MakeHabitat(origin + Vector2.up * 6f);
        var frog = MakeFrog(area.transform.position, area);
        var enemy = MakeEnemy(origin);
        enemy.PlayerTarget = MakeObject("Visible Player", origin + Vector2.up * 3f).transform;
        yield return WaitForDiveState(enemy, StealthEnemyAI.State.Chasing);
        Vector2 escapedPosition = enemy.GetComponent<Rigidbody2D>().position + enemy.FacingDirection * 0.7f;
        frog.GetComponent<Rigidbody2D>().position = escapedPosition;
        frog.transform.position = escapedPosition;
        Physics2D.SyncTransforms();
        yield return Ticks(2);
        Assert.That(enemy.CurrentState, Is.EqualTo(StealthEnemyAI.State.RetrievingFrog));
        Assert.That(enemy.FrogTarget, Is.SameAs(frog));
        Assert.That(enemy.HasInterruptedPursuit, Is.True);
        Assert.That(enemy.TrackedPlayer, Is.SameAs(enemy.PlayerTarget));
        Assert.That(enemy.HearSound(origin), Is.False);
        yield return Ticks(20);
        Assert.That(frog.Carry.IsTransported, Is.True);
        Assert.That(frog.Carry.ReservationOwner, Is.SameAs(enemy));
        Assert.That(enemy.CurrentState, Is.EqualTo(StealthEnemyAI.State.RetrievingFrog));
    }

    [UnityTest]
    public IEnumerator PursuedPlayersDroppedFrogIsRushedHomeThenGuardSearchesRememberedSighting()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        var area = MakeHabitat(origin + Vector2.up * 6f);
        var player = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Player/TopDownPlayer.prefab"),
            origin + Vector2.up * 3f, Quaternion.identity, root.transform);
        player.GetComponent<PlayerInput>().DeactivateInput();
        var carry = player.GetComponent<PlayerCarry>();
        var frog = MakeFrog((Vector2)player.transform.position + Vector2.right * 0.6f, area);
        Assert.That(frog.Carry.TryCarry(player.transform, carry, true), Is.True);
        var enemy = MakeEnemy(origin);
        enemy.PlayerTarget = player.transform;
        yield return WaitForDiveState(enemy, StealthEnemyAI.State.Chasing);
        Vector2 drop = enemy.GetComponent<Rigidbody2D>().position + enemy.FacingDirection * 1.5f;
        Assert.That(frog.Carry.PutDown(drop, carry, false), Is.True);
        Assert.That(frog.Carry.LastPlayerDropper, Is.SameAs(player.transform));
        Physics2D.SyncTransforms();
        yield return Ticks(1);
        Assert.That(enemy.CurrentState, Is.EqualTo(StealthEnemyAI.State.AggroRetrievingFrog));
        Assert.That(enemy.FrogPhase, Is.EqualTo(StealthEnemyAI.FrogRetrievalPhase.Pursuing),
            "Urgent retrieval must skip the casual notice pause.");
        Assert.That(enemy.TrackedPlayer, Is.SameAs(player.transform));
        Assert.That(enemy.IsPursuing, Is.True);
        Assert.That(enemy.HearSound(origin), Is.False);
        Vector2 rear = enemy.GetComponent<Rigidbody2D>().position - enemy.FacingDirection * 0.7f;
        Assert.That(enemy.CanBeTakenDown(rear, Vector2.up, 1f, 180f, player.transform), Is.False);
        var teammate = MakeObject("Sneaking Teammate", rear).transform;
        Assert.That(enemy.CanBeTakenDown(rear, Vector2.up, 1f, 180f, teammate), Is.True);
        yield return WaitForCarry(enemy);
        Vector2 remembered = enemy.LastKnownPlayerPosition;
        player.SetActive(false);
        player.transform.position = origin + Vector2.right * 15f;
        bool hurriedHome = false;
        float deadline = Time.time + 7f;
        while (enemy.IsRetrievingFrog && Time.time < deadline)
        {
            hurriedHome |= enemy.GetComponent<Rigidbody2D>().linearVelocity.magnitude > 1.6f;
            yield return null;
        }
        Assert.That(hurriedHome, Is.True, "Returning a chase drop should be faster than casual frog carrying.");
        Assert.That(enemy.CurrentState, Is.EqualTo(StealthEnemyAI.State.Searching));
        Assert.That(enemy.SearchOrigin, Is.EqualTo(remembered));
        Assert.That(enemy.LastKnownPlayerPosition, Is.EqualTo(remembered), "An unseen player must not be tracked remotely.");
        Assert.That(enemy.HasInterruptedPursuit, Is.False);
        Assert.That(enemy.FrogPhase, Is.EqualTo(StealthEnemyAI.FrogRetrievalPhase.None));
        Assert.That(area.Contains(frog.Carry.ReservesLanding ? frog.Carry.LandingPosition : (Vector2)frog.transform.position), Is.True);
    }

    [UnityTest]
    public IEnumerator WitnessedBushEntryKeepsGuardAlertAndBoundMoveChoosesExitDirection() =>
        BushEntryScenario(forceExit: false);

    [UnityTest]
    public IEnumerator WitnessedBushEntryForcesPlayerOutWithoutAnotherInteraction() =>
        BushEntryScenario(forceExit: true);

    [UnityTest]
    public IEnumerator SeeingBushEntryWithoutAnExistingPursuitLeavesPlayerHidden() =>
        BushEntryScenario(forceExit: false, pursueBeforeEntry: false);

    [UnityTest]
    public IEnumerator PursuingGuardWitnessesBushEntryBeyondTheOldFourUnitLimit() =>
        BushEntryScenario(forceExit: true, enemyOffset: Vector2.down * 3f);

    [UnityTest]
    public IEnumerator PursuingGuardWitnessesBushInsideItsAlertedForwardCone() =>
        BushEntryScenario(forceExit: true, enemyOffset: Vector2.left * 3f,
            enemyDirection: StealthEnemyAI.Direction.Right);

    [UnityTest]
    public IEnumerator GuardCanStartWitnessingAfterABlockedFirstEntryFrame() =>
        BushEntryScenario(forceExit: true, occlusion: BushEntryOcclusion.BriefAtStart);

    [UnityTest]
    public IEnumerator ConfirmedBushEntryIsRememberedWhenSightBreaksBeforeLanding() =>
        BushEntryScenario(forceExit: true, occlusion: BushEntryOcclusion.AfterConfirmation);

    [UnityTest]
    public IEnumerator BushEntryBlockedForTheWholeHopDoesNotRevealTheHidingPlace() =>
        BushEntryScenario(forceExit: false, occlusion: BushEntryOcclusion.ThroughoutEntry);

    private enum BushEntryOcclusion { None, BriefAtStart, AfterConfirmation, ThroughoutEntry }

    private IEnumerator BushEntryScenario(bool forceExit, bool pursueBeforeEntry = true,
        Vector2 enemyOffset = default, StealthEnemyAI.Direction enemyDirection = StealthEnemyAI.Direction.Up,
        BushEntryOcclusion occlusion = BushEntryOcclusion.None)
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        var pad = InputSystem.AddDevice<Gamepad>();
        PlayerInput player = null;
        try
        {
            player = PlayerInput.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Player/TopDownPlayer.prefab"),
                controlScheme: "Gamepad", pairWithDevice: pad);
            player.transform.SetParent(root.transform);
            player.transform.position = origin + Vector2.up * 1.9f;
            player.GetComponent<Rigidbody2D>().position = player.transform.position;
            var bush = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Bush.prefab"),
                origin + Vector2.up * 3f, Quaternion.identity, root.transform).GetComponent<BushHideout>();
            var enemy = MakeEnemy(origin + enemyOffset, direction: enemyDirection);
            enemy.PlayerTarget = player.transform;
            var settings = new SerializedObject(enemy);
            settings.FindProperty("lostSightGracePeriod").floatValue = 2f;
            settings.FindProperty("bushForceOutDelay").floatValue = forceExit ? 0.15f : 10f;
            if (occlusion != BushEntryOcclusion.None)
                settings.FindProperty("chaseSpeed").floatValue = 0f;
            if (!pursueBeforeEntry)
            {
                settings.FindProperty("nearDetectionTime").floatValue = 10f;
                settings.FindProperty("farDetectionTime").floatValue = 10f;
                settings.FindProperty("bushForceOutDelay").floatValue = 0.15f;
            }
            settings.ApplyModifiedPropertiesWithoutUndo();
            var unaware = MakeEnemy(origin + Vector2.right * 6f, direction: StealthEnemyAI.Direction.Right);
            unaware.PlayerTarget = player.transform;
            Physics2D.SyncTransforms();
            yield return null;
            yield return null;
            if (pursueBeforeEntry)
                yield return WaitForDiveState(enemy, StealthEnemyAI.State.Chasing);
            var interact = player.actions.FindAction("Player/Interact").controls.OfType<ButtonControl>()
                .First(control => control.device == pad);
            var move = player.actions.FindAction("Player/Move").controls.OfType<InputControl<Vector2>>()
                .First(control => control.device == pad);
            Assert.That(enemy.CanSee(player.transform), Is.True);
            Assert.That(unaware.CanSee(player.transform), Is.False);
            GameObject entryOccluder = null;
            if (occlusion == BushEntryOcclusion.BriefAtStart || occlusion == BushEntryOcclusion.ThroughoutEntry)
                entryOccluder = MakeBushEntryOccluder(origin);
            float entryStartedAt = Time.time;
            InputSystem.QueueDeltaStateEvent(interact, 1f);
            yield return Ticks(1);
            InputSystem.QueueDeltaStateEvent(interact, 0f);
            float deadline = Time.time + 3f;
            while (!BushHideout.IsHidden(player.transform) && Time.time < deadline)
            {
                float entryElapsed = Time.time - entryStartedAt;
                if (occlusion == BushEntryOcclusion.BriefAtStart && entryOccluder != null && entryElapsed >= 0.06f)
                {
                    Object.Destroy(entryOccluder);
                    entryOccluder = null;
                }
                if (occlusion == BushEntryOcclusion.AfterConfirmation && entryOccluder == null && entryElapsed >= 0.22f)
                    entryOccluder = MakeBushEntryOccluder(origin);
                yield return null;
            }
            Assert.That(BushHideout.IsHidden(player.transform), Is.True);
            if (entryOccluder != null) Object.Destroy(entryOccluder);
            if (!pursueBeforeEntry || occlusion == BushEntryOcclusion.ThroughoutEntry)
            {
                yield return Ticks(75);
                Assert.That(BushHideout.IsHidden(player.transform), Is.True,
                    "An entry without a confirmed clear sighting during pursuit must not reveal the hiding place.");
                Assert.That(enemy.CurrentState, Is.Not.EqualTo(StealthEnemyAI.State.InvestigatingBush));
                yield break;
            }
            Assert.That(enemy.CurrentState, Is.EqualTo(StealthEnemyAI.State.InvestigatingBush));
            Assert.That(enemy.InvestigatedBush, Is.SameAs(bush));
            Assert.That(enemy.TrackedPlayer, Is.SameAs(player.transform));
            float distanceBefore = Vector2.Distance(enemy.transform.position, bush.InvestigationPosition);
            if (!forceExit)
            {
                yield return Ticks(50);
                Assert.That(enemy.CurrentState, Is.EqualTo(StealthEnemyAI.State.InvestigatingBush));
                Assert.That(enemy.Suspicion, Is.EqualTo(1f));
                Assert.That(Vector2.Distance(enemy.transform.position, bush.InvestigationPosition), Is.LessThan(distanceBefore));
                Assert.That(player.GetComponent<Movement>().enabled, Is.False);
                InputSystem.QueueDeltaStateEvent(move, Vector2.right);
                InputSystem.QueueDeltaStateEvent(interact, 1f);
                yield return Ticks(1);
                InputSystem.QueueDeltaStateEvent(interact, 0f);
            }
            Assert.That(unaware.CurrentState, Is.Not.EqualTo(StealthEnemyAI.State.InvestigatingBush));
            deadline = Time.time + 5f;
            while (BushHideout.IsHidden(player.transform) && Time.time < deadline)
                yield return null;
            Assert.That(BushHideout.IsHidden(player.transform), Is.False,
                "The guard must force the witnessed player out without another Interact press.");
            Assert.That(enemy.CurrentState, Is.EqualTo(StealthEnemyAI.State.Chasing));
            Assert.That(enemy.Suspicion, Is.EqualTo(1f), "Recognition must be immediate while the player hops out.");
            while (bush.OccupantCount > 0 && Time.time < deadline)
                yield return null;
            InputSystem.QueueDeltaStateEvent(move, Vector2.zero);
            Assert.That(bush.OccupantCount, Is.Zero);
            Assert.That(player.GetComponent<Movement>().enabled, Is.True);
            Assert.That(Vector2.Distance(player.transform.position, bush.InvestigationPosition), Is.GreaterThan(0.8f));
            if (!forceExit)
            {
                Assert.That(player.transform.position.x, Is.GreaterThan(bush.InvestigationPosition.x + 0.8f));
                Assert.That(player.transform.position.y, Is.EqualTo(bush.InvestigationPosition.y).Within(0.05f));
            }
            Assert.That(unaware.TrackedPlayer, Is.Not.SameAs(player.transform));
        }
        finally
        {
            if (player != null) player.DeactivateInput();
            InputSystem.RemoveDevice(pad);
        }
    }

    private GameObject MakeBushEntryOccluder(Vector2 origin)
    {
        var wall = MakeObject("Temporary Bush Entry Occluder", origin + Vector2.up);
        wall.AddComponent<BoxCollider2D>().size = new Vector2(2f, 0.15f);
        Physics2D.SyncTransforms();
        return wall;
    }
}
