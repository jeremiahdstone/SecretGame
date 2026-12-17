using System.IO;
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;

// Runs the integration check from the same menu as the prefab setup.
[InitializeOnLoad]
public static class TopDownPlayerTestRunner
{
    private static TestRunnerApi runner;

    static TopDownPlayerTestRunner()
    {
        runner = ScriptableObject.CreateInstance<TestRunnerApi>();
        runner.RegisterCallbacks(new Results());
    }

    [MenuItem("Tools/Top Down Player/Run Movement Integration Test")]
    public static void Run()
    {
        runner.Execute(new ExecutionSettings(new Filter
        {
            testMode = TestMode.EditMode,
            testNames = new[] { "TopDownMovementTests" }
        }));
    }

    [MenuItem("Tools/Frogs/Run Frog Integration Test")]
    public static void RunFrogTests()
    {
        runner.Execute(new ExecutionSettings(new Filter
        {
            testMode = TestMode.EditMode,
            testNames = new[] { "FrogWanderTests", "PlayerFrogCarryTests" }
        }));
    }

    [MenuItem("Tools/Stealth Enemies/Run AI Integration Tests")]
    public static void RunStealthEnemyTests()
    {
        runner.Execute(new ExecutionSettings(new Filter
        {
            testMode = TestMode.EditMode,
            testNames = new[] { "StealthEnemyTests" }
        }));
    }

    private class Results : ICallbacks
    {
        public void RunStarted(ITestAdaptor testsToRun) { }
        public void TestStarted(ITestAdaptor test) { }
        public void TestFinished(ITestResultAdaptor result)
        {
            if (result.Test.IsSuite) return;
            Directory.CreateDirectory("Logs");
            File.AppendAllText("Logs/TopDownMovementTestDetails.txt",
                $"{result.Test.FullName}: {result.ResultState}\n{result.Message}\n{result.StackTrace}\n");
        }
        public void RunFinished(ITestResultAdaptor result)
        {
            Directory.CreateDirectory("Logs");
            File.WriteAllText("Logs/TopDownMovementTests.txt",
                $"{result.ResultState}: Passed={result.PassCount}, Failed={result.FailCount}\n{result.Message}");
            TestRunnerApi.SaveResultToFile(result, "Logs/TopDownMovementTests.xml");
            Debug.Log($"Movement integration test: {result.ResultState} ({result.PassCount} passed, {result.FailCount} failed)");
        }
    }
}
