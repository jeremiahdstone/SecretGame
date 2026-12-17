using System.Collections;
using NUnit.Framework;
using Pathfinding;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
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
        Transform[] points = null, StealthEnemyAI.Direction direction = StealthEnemyAI.Direction.Up)
    {
        var instance = MakeObject("Test Enemy", position);
        instance.SetActive(false);
        instance.AddComponent<Rigidbody2D>();
        instance.AddComponent<CircleCollider2D>().radius = 0.25f;
        instance.AddComponent<SpriteRenderer>();
        instance.AddComponent<Animator>().runtimeAnimatorController =
            AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>("Assets/Player/TopDownPlayer.controller");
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

    private FrogWanderArea MakeHabitat(Vector2 position)
    {
        var area = MakeObject("Assigned Frog Habitat", position).AddComponent<FrogWanderArea>();
        var settings = new SerializedObject(area);
        settings.FindProperty("size").vector2Value = new Vector2(6f, 4f);
        settings.ApplyModifiedPropertiesWithoutUndo();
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
        var second = MakeFrog(origin + new Vector2(-1f, 2.5f), area);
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
        while (first.IsCarried && Time.time < deadline)
            yield return null;
        Assert.That(area.Contains(first.GetComponent<Rigidbody2D>().position), Is.True);
        Assert.That(enemy.FrogPhase, Is.EqualTo(StealthEnemyAI.FrogRetrievalPhase.ReturningToPickup));
        deadline = Time.time + 4f;
        while (enemy.FrogPhase == StealthEnemyAI.FrogRetrievalPhase.ReturningToPickup && Time.time < deadline)
            yield return null;
        Assert.That(enemy.FrogPhase, Is.EqualTo(StealthEnemyAI.FrogRetrievalPhase.CheckingPickup));
        Assert.That(Vector2.Distance(enemy.GetComponent<Rigidbody2D>().position, firstPickup), Is.LessThan(0.12f));
        deadline = Time.time + 4f;
        while (!second.IsCarried && Time.time < deadline)
            yield return null;
        Assert.That(second.IsCarried, Is.True, "The guard failed to notice a second escaped frog during its recheck.");
        deadline = Time.time + 7f;
        while (second.IsCarried && Time.time < deadline)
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
            var sprite = frog.GetComponentInChildren<SpriteRenderer>();
            int originalOrder = sprite.sortingOrder;
            var enemy = MakeEnemy(origin);
            ConfigureQuickFrogTask(enemy);
            yield return Ticks(3);
            Assert.That(enemy.CurrentState, Is.EqualTo(StealthEnemyAI.State.RetrievingFrog));
            Assert.That(enemy.FrogPhase, Is.EqualTo(StealthEnemyAI.FrogRetrievalPhase.Shocked));
            Assert.That(enemy.GetComponent<Rigidbody2D>().linearVelocity, Is.EqualTo(Vector2.zero));
            Assert.That(enemy.transform.Find("Frog Carry Point/Frog Surprise").gameObject.activeSelf, Is.True);
            yield return WaitForCarry(enemy);
            yield return Ticks(20);
            Assert.That(frog.IsCarried, Is.True);
            Assert.That(frog.GetComponent<Rigidbody2D>().simulated, Is.False);
            Assert.That(frog.IsHopping, Is.False);
            Assert.That(sprite.bounds.min.y, Is.EqualTo(enemy.transform.Find("Frog Carry Point").position.y).Within(0.003f));
            float deadline = Time.time + 7f;
            while (frog.IsCarried && Time.time < deadline)
                yield return null;
            Assert.That(frog.IsCarried, Is.False, $"{sizes[i]} was never put down.");
            Assert.That(area.Contains(frog.GetComponent<Rigidbody2D>().position), Is.True);
            Assert.That(frog.WanderArea, Is.SameAs(area));
            Assert.That(frog.GetComponent<Rigidbody2D>().simulated, Is.True);
            Assert.That(frog.ReservationOwner, Is.Null);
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
        Assert.That(frog.ReservationOwner, Is.SameAs(owner));
        owner.enabled = false;
        Assert.That(frog.ReservationOwner, Is.Null);
        yield return Ticks(2);
        Assert.That(frog.ReservationOwner, Is.SameAs(other));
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
        Assert.That(inside.ReservationOwner, Is.Null);
        Assert.That(unassigned.ReservationOwner, Is.Null);
        Assert.That(escaped.ReservationOwner, Is.Null);
        Object.Destroy(wall.gameObject);
        yield return Ticks(2);
        Assert.That(enemy.FrogTarget, Is.SameAs(escaped));
        escaped.GetComponent<Rigidbody2D>().position = area.transform.position;
        yield return Ticks(2);
        Assert.That(enemy.CurrentState, Is.EqualTo(StealthEnemyAI.State.Guarding));
        Assert.That(escaped.ReservationOwner, Is.Null, "A frog that returns on its own should release the task.");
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
        Assert.That(animator.enabled, Is.False);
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
        Assert.That(frog.IsCarried, Is.False);
        Assert.That(frog.IsCarryAnimating, Is.False);
        Assert.That(frog.ReservationOwner, Is.Null);
        Assert.That(frog.GetComponent<Rigidbody2D>().simulated, Is.True);
        Assert.That(frog.GetComponent<Collider2D>().Distance(enemy.GetComponent<Collider2D>()).isOverlapped, Is.False);
        Assert.That(enemy.FrogTarget, Is.Null);
        yield return Ticks(15);
        Assert.That(enemy.CurrentState, Is.EqualTo(StealthEnemyAI.State.Searching));
        Assert.That(frog.IsCarried, Is.False);
    }

    [UnityTest]
    public IEnumerator DetectingPlayerInterruptsFrogRetrievalAndPutsItDown()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        var frog = MakeFrog(origin + Vector2.up * 2.5f, MakeHabitat(origin + Vector2.up * 6f));
        var enemy = MakeEnemy(origin);
        ConfigureQuickFrogTask(enemy);
        yield return WaitForCarry(enemy);
        enemy.PlayerTarget = MakeObject("Player", enemy.GetComponent<Rigidbody2D>().position + Vector2.up * 2f).transform;
        yield return Ticks(30);
        Assert.That(enemy.CurrentState, Is.EqualTo(StealthEnemyAI.State.Chasing));
        Assert.That(frog.IsCarried, Is.False);
        Assert.That(frog.ReservationOwner, Is.Null);
        Assert.That(frog.GetComponent<Rigidbody2D>().simulated, Is.True);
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
        Assert.That(frog.IsCarried, Is.False);
        Assert.That(frog.GetComponent<Rigidbody2D>().simulated, Is.True);
        Assert.That(frog.ReservationOwner, Is.Null);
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
        while (frog.IsCarried && Time.time < deadline)
            yield return null;
        enemy.enabled = false;
        Assert.That(frog.IsCarried, Is.False);
        Assert.That(frog.ReservationOwner, Is.Null);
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
    public IEnumerator ClosePlayersRaiseSuspicionFasterAndDetectionStartsChase()
    {
        Vector2 origin = new Vector2(1000f, 1000f);
        var near = MakeEnemy(origin);
        var far = MakeEnemy(origin + Vector2.right * 20f);
        near.PlayerTarget = MakeObject("Near Player", origin + Vector2.up * 2f).transform;
        far.PlayerTarget = MakeObject("Far Player", origin + new Vector2(20f, 8f)).transform;
        yield return Ticks(3);
        Assert.That(near.CurrentState, Is.EqualTo(StealthEnemyAI.State.Guarding));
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
        yield return Ticks(4);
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
        yield return Ticks(30);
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
}
