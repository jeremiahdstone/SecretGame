using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

public class ScreenEdgeWaypointMathTests
{
    private const BindingFlags PrivateStatic = BindingFlags.NonPublic | BindingFlags.Static;

    [TestCase(0f, 0f, 960f, 1080f, 1f, 0f, 936f, 540f, 1)]
    [TestCase(960f, 0f, 960f, 1080f, -1f, 0f, 984f, 540f, 0)]
    [TestCase(0f, 540f, 1920f, 540f, 0f, 1f, 960f, 1056f, 3)]
    [TestCase(0f, 0f, 1920f, 540f, 0f, -1f, 960f, 24f, 2)]
    [TestCase(0f, 0f, 960f, 1080f, 0.5f, 0.5f, 936f, 1053f, 1)]
    public void ProjectionUsesThePlayersOwnViewportAndKeepsTheWholeIconInset(
        float x, float y, float width, float height, float dx, float dy, float px, float py, int edge)
    {
        var arguments = new object[] { new Vector2(dx, dy), new Rect(x, y, width, height), Vector2.one * 24f, 0 };
        var actual = (Vector2)typeof(ScreenEdgeWaypoints).GetMethod("EdgePosition", PrivateStatic).Invoke(null, arguments);
        Assert.That(actual.x, Is.EqualTo(px).Within(0.001f));
        Assert.That(actual.y, Is.EqualTo(py).Within(0.001f));
        Assert.That(arguments[3], Is.EqualTo(edge));
    }

    [TestCase(3)]
    [TestCase(40)]
    public void CrowdedIndicatorsStayOrderedInsideTheirOwnScreenEdge(int count)
    {
        var type = typeof(ScreenEdgeWaypoints).GetNestedType("Indicator", BindingFlags.NonPublic);
        var list = (IList)System.Activator.CreateInstance(typeof(System.Collections.Generic.List<>).MakeGenericType(type));
        const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
        for (int i = 0; i < count; i++)
        {
            object indicator = System.Activator.CreateInstance(type);
            type.GetField("Edge", fields).SetValue(indicator, 1);
            type.GetField("Position", fields).SetValue(indicator, new Vector2(1896f, 1000f));
            list.Add(indicator);
        }
        typeof(ScreenEdgeWaypoints).GetMethod("SpaceIndicators", PrivateStatic).Invoke(null,
            new object[] { list, new Rect(960f, 0f, 960f, 1080f), Vector2.one * 24f, Vector2.one * 40f });
        float previous = float.NegativeInfinity;
        foreach (var indicator in list)
        {
            var point = (Vector2)type.GetField("Position", fields).GetValue(indicator);
            Assert.That(point.x, Is.EqualTo(1896f));
            Assert.That(point.y, Is.InRange(23.99f, 1056.01f));
            Assert.That(point.y, Is.GreaterThan(previous));
            if (count == 3 && !float.IsNegativeInfinity(previous))
                Assert.That(point.y - previous, Is.GreaterThanOrEqualTo(39.99f));
            previous = point.y;
        }
    }
}

public class ScreenEdgeWaypointTargetTests
{
    private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;

    [UnityTearDown]
    public IEnumerator LeaveGame()
    {
        if (Application.isPlaying) yield return new ExitPlayMode();
    }

    [UnityTest]
    public IEnumerator FrogMarkersUseCurrentZoneContainmentAndExcludeCarriedFrogs()
    {
        yield return new EnterPlayMode();
        yield return SceneManager.LoadSceneAsync("SampleScene");
        var waypoints = Object.FindFirstObjectByType<ScreenEdgeWaypoints>();
        Assert.That(waypoints, Is.Not.Null);
        var root = new GameObject("Waypoint Classification Test");
        try
        {
            var assigned = MakeArea(root.transform, new Vector2(2000f, 2000f));
            var visited = MakeArea(root.transform, new Vector2(2020f, 2000f));
            var instance = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Frogs/SmallFrog.prefab"),
                visited.transform.position, Quaternion.identity, root.transform);
            var frog = instance.GetComponent<FrogWander>();
            frog.WanderArea = assigned;
            Physics2D.SyncTransforms();

            Refresh(waypoints);
            Assert.That(KindFor(waypoints, frog), Is.Null, "A frog inside another zone is still inside a zone.");
            Assert.That(KindFor(waypoints, assigned), Is.EqualTo(WaypointKind.EmptyFrogZone));
            Assert.That(KindFor(waypoints, visited), Is.EqualTo(WaypointKind.OccupiedFrogZone));

            Vector2 outside = new Vector2(2023f, 2000f);
            frog.GetComponent<Rigidbody2D>().position = outside;
            frog.transform.position = outside;
            Refresh(waypoints);
            Assert.That(KindFor(waypoints, frog), Is.EqualTo(WaypointKind.LooseFrog));
            Assert.That(KindFor(waypoints, visited), Is.EqualTo(WaypointKind.EmptyFrogZone));

            Assert.That(frog.Carry.TryCarry(root.transform, root.transform), Is.True);
            Refresh(waypoints);
            Assert.That(KindFor(waypoints, frog), Is.Null, "Any carrier, including an enemy, suppresses the frog marker.");

            Assert.That(frog.Carry.PutDown(visited.transform.position, root.transform, false), Is.True);
            Refresh(waypoints);
            Assert.That(KindFor(waypoints, frog), Is.Null);
            Assert.That(KindFor(waypoints, visited), Is.EqualTo(WaypointKind.OccupiedFrogZone));
            visited.enabled = false;
            Refresh(waypoints);
            Assert.That(KindFor(waypoints, visited), Is.Null);
            Assert.That(KindFor(waypoints, frog), Is.EqualTo(WaypointKind.LooseFrog));
        }
        finally { Object.Destroy(root); }
    }

    private static FrogWanderArea MakeArea(Transform root, Vector2 position)
    {
        var instance = new GameObject("Waypoint Test Zone");
        instance.transform.SetParent(root, false);
        instance.transform.position = position;
        var area = instance.AddComponent<FrogWanderArea>();
        var settings = new SerializedObject(area);
        settings.FindProperty("size").vector2Value = Vector2.one * 2f;
        settings.ApplyModifiedPropertiesWithoutUndo();
        return area;
    }

    private static void Refresh(ScreenEdgeWaypoints waypoints) =>
        typeof(ScreenEdgeWaypoints).GetMethod("CollectTargets", PrivateInstance).Invoke(waypoints, null);

    private static WaypointKind? KindFor(ScreenEdgeWaypoints waypoints, Component source)
    {
        var targets = (IList)typeof(ScreenEdgeWaypoints).GetField("targets", PrivateInstance).GetValue(waypoints);
        foreach (var target in targets)
            if ((Component)target.GetType().GetField("Source", PrivateInstance).GetValue(target) == source)
                return (WaypointKind)target.GetType().GetField("Kind", PrivateInstance).GetValue(target);
        return null;
    }
}
