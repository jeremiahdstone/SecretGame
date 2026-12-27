using System.Collections.Generic;
using UnityEngine;

/// <summary>Players pass through enemies; enemies collide with one another. All characters pass through frogs.</summary>
public static class FrogCollisionRules
{
    private static readonly HashSet<Collider2D> characters = new HashSet<Collider2D>();
    private static readonly HashSet<Collider2D> frogs = new HashSet<Collider2D>();
    private static readonly HashSet<Collider2D> enemies = new HashSet<Collider2D>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset()
    {
        characters.Clear();
        frogs.Clear();
        enemies.Clear();
    }

    public static void RegisterCharacter(Component character)
    {
        characters.RemoveWhere(collider => collider == null);
        enemies.RemoveWhere(collider => collider == null);
        bool isEnemy = character is StealthEnemyAI;
        foreach (var collider in character.GetComponentsInChildren<Collider2D>(true))
        {
            characters.Add(collider);
            if (isEnemy)
            {
                enemies.Add(collider);
                foreach (var other in characters)
                    if (other != collider)
                        SetIgnored(collider, other, !enemies.Contains(other));
            }
            else
                foreach (var enemy in enemies)
                    Ignore(collider, enemy);
            foreach (var frog in frogs)
                Ignore(collider, frog);
        }
    }

    public static void RegisterFrog(FrogWander frog)
    {
        frogs.RemoveWhere(collider => collider == null);
        foreach (var collider in frog.GetComponentsInChildren<Collider2D>(true))
        {
            frogs.Add(collider);
            foreach (var character in characters)
                Ignore(character, collider);
        }
    }

    public static void UnregisterCharacter(Component character)
    {
        foreach (var collider in character.GetComponentsInChildren<Collider2D>(true))
        {
            characters.Remove(collider);
            enemies.Remove(collider);
        }
    }

    public static void UnregisterFrog(FrogWander frog)
    {
        foreach (var collider in frog.GetComponentsInChildren<Collider2D>(true))
            frogs.Remove(collider);
    }

    public static bool IsCharacter(Collider2D collider) => collider != null &&
        (characters.Contains(collider) || collider.GetComponentInParent<Movement>() != null ||
            collider.GetComponentInParent<StealthEnemyAI>() != null);

    public static bool IsFrog(Collider2D collider) => collider != null &&
        (frogs.Contains(collider) || collider.GetComponentInParent<FrogWander>() != null);

    private static void Ignore(Collider2D character, Collider2D frog)
        => SetIgnored(character, frog, true);

    private static void SetIgnored(Collider2D character, Collider2D frog, bool ignored)
    {
        if (character != null && frog != null && character.enabled && frog.enabled &&
            character.gameObject.activeInHierarchy && frog.gameObject.activeInHierarchy)
            Physics2D.IgnoreCollision(character, frog, ignored);
    }
}
