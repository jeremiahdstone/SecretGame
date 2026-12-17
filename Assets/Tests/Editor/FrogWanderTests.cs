using System.Collections;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

public class FrogWanderTests
{
    private bool previousRunInBackground;

    [UnitySetUp]
    public IEnumerator EnterGame()
    {
        yield return new EnterPlayMode();
        previousRunInBackground = Application.runInBackground;
        Application.runInBackground = true;
    }

    [UnityTearDown]
    public IEnumerator LeaveGame()
    {
        Application.runInBackground = previousRunInBackground;
        if (Application.isPlaying) yield return new ExitPlayMode();
    }

    [UnityTest]
    public IEnumerator ObstaclesKeepAFrogInsideACage()
    {
        var cage = new GameObject("Test Cage");
        cage.transform.position = new Vector3(40f, 40f, 0f);
        try
        {
            Vector2[] offsets = { Vector2.left, Vector2.right, Vector2.up, Vector2.down };
            for (int i = 0; i < offsets.Length; i++)
            {
                var wall = new GameObject("Wall");
                wall.transform.SetParent(cage.transform, false);
                wall.transform.localPosition = offsets[i] * 0.5f;
                wall.AddComponent<BoxCollider2D>().size = i < 2
                    ? new Vector2(0.1f, 1.1f) : new Vector2(1.1f, 0.1f);
            }
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Frogs/SmallFrog.prefab");
            Assert.That(prefab, Is.Not.Null);
            var frog = Object.Instantiate(prefab, cage.transform.position, Quaternion.identity, cage.transform);
            var body = frog.GetComponent<Rigidbody2D>();
            Physics2D.SyncTransforms();
            float deadline = Time.realtimeSinceStartup + 2f;
            while (Time.realtimeSinceStartup < deadline)
            {
                Assert.That(Vector2.Distance(body.position, cage.transform.position), Is.LessThan(0.01f),
                    "A frog should wait when every hop is blocked.");
                yield return null;
            }
        }
        finally { Object.Destroy(cage); }
    }

    [UnityTest]
    public IEnumerator BothFrogsHopPauseAnimateAndStayInTheirArea()
    {
        var habitat = new GameObject("Test Habitat");
        habitat.transform.position = new Vector3(30f, 30f, 0f);
        var area = habitat.AddComponent<FrogWanderArea>();
        var frogs = new FrogWander[2];
        var startingPositions = new Vector2[2];
        bool[] moved = new bool[2];
        bool[] raised = new bool[2];
        bool[] landed = new bool[2];
        bool[] jumpPose = new bool[2];
        try
        {
            string[] names = { "SmallFrog", "LargeFrog" };
            for (int i = 0; i < 2; i++)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Frogs/{names[i]}.prefab");
                Assert.That(prefab, Is.Not.Null, "Create the frog prefabs before running this test.");
                Vector3 position = habitat.transform.position + new Vector3(i * 3f - 1.5f, 0f, 0f);
                var frog = Object.Instantiate(prefab, position, Quaternion.identity, habitat.transform);
                frogs[i] = frog.GetComponent<FrogWander>();
                frogs[i].WanderArea = area;
                startingPositions[i] = position;
            }

            float deadline = Time.realtimeSinceStartup + 9f;
            while (Time.realtimeSinceStartup < deadline)
            {
                for (int i = 0; i < frogs.Length; i++)
                {
                    var frog = frogs[i];
                    var visual = frog.transform.Find("Visual");
                    var body = frog.GetComponent<Rigidbody2D>();
                    var animator = visual.GetComponent<Animator>();
                    moved[i] |= Vector2.Distance(body.position, startingPositions[i]) > 0.1f;
                    raised[i] |= visual.localPosition.y > 0.05f;
                    landed[i] |= raised[i] && !frog.IsHopping && visual.localPosition.y == 0f;
                    var clips = animator.GetCurrentAnimatorClipInfo(0);
                    if (clips.Length > 0)
                        jumpPose[i] |= frog.IsHopping && clips[0].clip.name.EndsWith("Jump");
                    Assert.That(area.Bounds.Contains(new Vector3(body.position.x, body.position.y, 0f)), Is.True);
                    if (!frog.IsHopping)
                        Assert.That(visual.localPosition.y, Is.EqualTo(0f));
                    Assert.That(body.gravityScale, Is.EqualTo(0f));
                }
                if (moved[0] && moved[1] && landed[0] && landed[1] && jumpPose[0] && jumpPose[1])
                    break;
                yield return null;
            }

            for (int i = 0; i < frogs.Length; i++)
            {
                Assert.That(moved[i], Is.True, $"{frogs[i].name} never moved.");
                Assert.That(raised[i], Is.True, $"{frogs[i].name} never rose during a hop.");
                Assert.That(landed[i], Is.True, $"{frogs[i].name} did not land and rest.");
                Assert.That(jumpPose[i], Is.True, $"{frogs[i].name} did not use its jump clip.");
                frogs[i].enabled = false;
                Assert.That(frogs[i].transform.Find("Visual").localPosition.y, Is.EqualTo(0f));
                Assert.That(frogs[i].GetComponent<Rigidbody2D>().linearVelocity, Is.EqualTo(Vector2.zero));
            }
        }
        finally { Object.Destroy(habitat); }
    }
}
