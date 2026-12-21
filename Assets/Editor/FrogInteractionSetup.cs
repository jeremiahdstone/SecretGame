using System;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

public static class FrogInteractionSetup
{
    [MenuItem("Tools/Frogs/Configure Frog Interactions")]
    public static void Configure()
    {
        if (EditorApplication.isPlaying)
            throw new InvalidOperationException("Exit Play Mode before configuring frog interactions.");
        var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>("Assets/Player/TopDownPlayer.controller");
        if (controller == null)
            throw new InvalidOperationException("Create the top-down player animator first.");
        UpgradeAnimator(controller);
        const string playerPath = "Assets/Player/TopDownPlayer.prefab";
        var player = PrefabUtility.LoadPrefabContents(playerPath);
        try
        {
            if (player.GetComponent<PlayerFrogCarry>() == null)
                player.AddComponent<PlayerFrogCarry>();
            PrefabUtility.SaveAsPrefabAsset(player, playerPath);
        }
        finally { PrefabUtility.UnloadPrefabContents(player); }
        AssetDatabase.SaveAssets();
        Debug.Log("Frog interactions configured. Pickup and drop use each player's existing Interact and Drop actions.");
    }

    public static void UpgradeAnimator(AnimatorController controller)
    {
        if (!controller.parameters.Any(parameter => parameter.name == "IsHoldingFrog"))
            controller.AddParameter("IsHoldingFrog", AnimatorControllerParameterType.Bool);
        if (!controller.parameters.Any(parameter => parameter.name == "IsAttacking"))
            controller.AddParameter("IsAttacking", AnimatorControllerParameterType.Bool);
        var machine = controller.layers[0].stateMachine;
        var idle = machine.states.Single(state => state.state.name == "Idle").state;
        var walk = machine.states.Single(state => state.state.name == "Walk").state;
        var holdingIdle = EnsureHoldingState(controller, machine, "IdleHoldingFrogs", false);
        var holdingWalk = EnsureHoldingState(controller, machine, "WalkHoldingFrogs", true);
        var states = new[] { idle, walk, holdingIdle, holdingWalk };
        foreach (var from in states)
            foreach (var to in states)
            {
                if (from == to)
                    continue;
                bool moving = to == walk || to == holdingWalk;
                bool holding = to == holdingIdle || to == holdingWalk;
                var transition = from.transitions.FirstOrDefault(item => item.destinationState == to);
                if (transition == null)
                    transition = from.AddTransition(to);
                transition.hasExitTime = false;
                transition.duration = 0f;
                transition.canTransitionToSelf = false;
                transition.conditions = new[]
                {
                    new AnimatorCondition { mode = AnimatorConditionMode.IfNot, parameter = "IsAttacking" },
                    new AnimatorCondition { mode = moving ? AnimatorConditionMode.If : AnimatorConditionMode.IfNot, parameter = "IsMoving" },
                    new AnimatorCondition { mode = holding ? AnimatorConditionMode.If : AnimatorConditionMode.IfNot, parameter = "IsHoldingFrog" }
                };
            }
        EnsureAttackState(controller, machine, states);
        var passedOut = machine.states.FirstOrDefault(child => child.state.name == "EnemyPassedOut").state;
        if (passedOut == null)
            passedOut = machine.AddState("EnemyPassedOut", new Vector3(750f, 220f));
        passedOut.motion = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/Player/EnemyPassedOut.anim");
        passedOut.speedParameterActive = false;
        // Incapacitation/recovery explicitly enter and leave this state; no timed exit.
        EditorUtility.SetDirty(controller);
    }

    private static void EnsureAttackState(AnimatorController controller, AnimatorStateMachine machine, AnimatorState[] locomotion)
    {
        var attack = machine.states.FirstOrDefault(child => child.state.name == "Attack").state;
        if (attack == null)
        {
            attack = machine.AddState("Attack", new Vector3(750f, 50f));
            var tree = new BlendTree
            {
                name = "Attack Directions", blendType = BlendTreeType.SimpleDirectional2D,
                blendParameter = "FacingX", blendParameterY = "FacingY", useAutomaticThresholds = false
            };
            AssetDatabase.AddObjectToAsset(tree, controller);
            string[] names = { "Front", "Right", "Back", "Left" };
            Vector2[] directions = { Vector2.down, Vector2.right, Vector2.up, Vector2.left };
            for (int i = 0; i < names.Length; i++)
                tree.AddChild(AssetDatabase.LoadAssetAtPath<AnimationClip>($"Assets/Player/Animations/Attack{names[i]}.anim"), directions[i]);
            attack.motion = tree;
        }
        var enter = machine.anyStateTransitions.FirstOrDefault(transition => transition.destinationState == attack);
        if (enter == null)
            enter = machine.AddAnyStateTransition(attack);
        enter.hasExitTime = false;
        enter.duration = 0f;
        enter.canTransitionToSelf = false;
        enter.conditions = new[] { new AnimatorCondition { mode = AnimatorConditionMode.If, parameter = "IsAttacking" } };
        foreach (var destination in locomotion)
        {
            var exit = attack.transitions.FirstOrDefault(transition => transition.destinationState == destination);
            if (exit == null)
                exit = attack.AddTransition(destination);
            exit.hasExitTime = false;
            exit.duration = 0f;
            exit.conditions = new[]
            {
                new AnimatorCondition { mode = AnimatorConditionMode.IfNot, parameter = "IsAttacking" },
                new AnimatorCondition { mode = destination.name.StartsWith("Walk") ? AnimatorConditionMode.If : AnimatorConditionMode.IfNot, parameter = "IsMoving" },
                new AnimatorCondition { mode = destination.name.EndsWith("HoldingFrogs") ? AnimatorConditionMode.If : AnimatorConditionMode.IfNot, parameter = "IsHoldingFrog" }
            };
        }
    }

    private static AnimatorState EnsureHoldingState(AnimatorController controller, AnimatorStateMachine machine,
        string name, bool moving)
    {
        var state = machine.states.FirstOrDefault(child => child.state.name == name).state;
        if (state == null)
            state = machine.AddState(name, new Vector3(moving ? 500f : 250f, 220f));
        var tree = state.motion as BlendTree;
        if (tree == null)
        {
            tree = new BlendTree();
            AssetDatabase.AddObjectToAsset(tree, controller);
            state.motion = tree;
        }
        tree.name = moving ? "Walk Holding Frogs Directions" : "Idle Holding Frogs Directions";
        tree.blendType = BlendTreeType.SimpleDirectional2D;
        tree.blendParameter = "FacingX";
        tree.blendParameterY = "FacingY";
        tree.useAutomaticThresholds = false;
        string[] directions = { "Forward", "Right", "Back", "Left" };
        Vector2[] positions = { Vector2.down, Vector2.right, Vector2.up, Vector2.left };
        var children = new ChildMotion[directions.Length];
        for (int i = 0; i < directions.Length; i++)
        {
            string path = $"Assets/Player/Carry{(moving ? "Walk" : "Idle")}{directions[i]}.anim";
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            if (clip == null)
                throw new InvalidOperationException($"Missing carry animation: {path}");
            children[i] = new ChildMotion { motion = clip, position = positions[i], timeScale = 1f };
        }
        tree.children = children;
        EditorUtility.SetDirty(tree);
        state.speedParameter = "AnimationSpeed";
        state.speedParameterActive = moving;
        return state;
    }
}
