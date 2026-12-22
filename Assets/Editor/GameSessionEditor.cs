using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(GameSession))]
public class GameSessionEditor : Editor
{
    private bool showDepositedFrogs;

    public override bool RequiresConstantRepaint() => Application.isPlaying;

    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Current Run", EditorStyles.boldLabel);

        var run = ((GameSession)target).CurrentRun;
        if (run == null)
        {
            EditorGUILayout.HelpBox("Enter Play Mode to see the current run.", MessageType.Info);
            return;
        }

        using (new EditorGUI.DisabledScope(true))
        {
            EditorGUILayout.FloatField("Remaining Time", run.remainingTime);
            EditorGUILayout.IntField("Money Earned", run.MoneyEarned);
            EditorGUILayout.IntField("Frogs Caught", run.frogsCaught);
            EditorGUILayout.IntField("Times Caught", run.timesCaught);
            EditorGUILayout.IntField("Time Pickups Collected", run.timePickupsCollected);
            EditorGUILayout.ObjectField("Forest Material", run.forestMaterial, typeof(Material), false);
            EditorGUILayout.ObjectField("Dark Forest Material", run.darkForestMaterial, typeof(Material), false);
        }

        showDepositedFrogs = EditorGUILayout.Foldout(
            showDepositedFrogs, $"Deposited Frogs ({run.depositedFrogs.Count})", true);
        if (!showDepositedFrogs)
            return;

        using (new EditorGUI.IndentLevelScope())
        {
            foreach (var frog in run.depositedFrogs)
                EditorGUILayout.LabelField(frog.varietyId, frog.size.ToString());
        }
    }
}
