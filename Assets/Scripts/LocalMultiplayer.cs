using UnityEngine;
using UnityEngine.InputSystem;

[DisallowMultipleComponent]
[RequireComponent(typeof(PlayerInputManager))]
public class LocalMultiplayer : MonoBehaviour
{
    [SerializeField] private Transform[] spawnPoints = new Transform[0];
    [SerializeField, Min(0.5f)] private float spawnSpacing = 1.5f;
    private PlayerInputManager manager;

    private void Awake()
    {
        manager = GetComponent<PlayerInputManager>();
        manager.notificationBehavior = PlayerNotifications.InvokeCSharpEvents;
    }

    private void OnEnable()
    {
        manager.onPlayerJoined += OnPlayerJoined;
    }

    private void OnDisable()
    {
        manager.onPlayerJoined -= OnPlayerJoined;
    }

    private void OnPlayerJoined(PlayerInput player)
    {
        int index = player.playerIndex;
        Vector3 position = index < spawnPoints.Length && spawnPoints[index] != null
            ? spawnPoints[index].position
            : transform.position + new Vector3(index % 4, -(index / 4), 0f) * spawnSpacing;
        player.transform.position = position;
        if (player.TryGetComponent<Rigidbody2D>(out var body))
            body.position = position;
        player.gameObject.name = $"Player {index + 1}";
    }
}
