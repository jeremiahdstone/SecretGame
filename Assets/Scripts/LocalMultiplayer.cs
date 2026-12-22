using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

[DisallowMultipleComponent]
[RequireComponent(typeof(PlayerInputManager))]
public class LocalMultiplayer : MonoBehaviour
{
    [SerializeField] private Transform[] spawnPoints = new Transform[0];
    [SerializeField, Min(0.5f)] private float spawnSpacing = 1.5f;
    private PlayerInputManager manager;

    internal static bool TryLoadWithPlayers(string scenePath, Component source)
    {
        var players = new List<(int Index, string Scheme, InputDevice[] Devices)>();
        foreach (var player in PlayerInput.all)
        {
            if (player.gameObject.scene != source.gameObject.scene || player.devices.Count == 0)
                continue;

            var devices = new InputDevice[player.devices.Count];
            for (int i = 0; i < devices.Length; i++)
                devices[i] = player.devices[i];
            players.Add((player.playerIndex, player.currentControlScheme, devices));
        }

        return FadeHandler.Instance.TryLoadScene(scenePath, scene =>
        {
            var destination = PlayerInputManager.instance;
            if (destination == null || destination.gameObject.scene != scene) return;

            foreach (var player in players)
                destination.JoinPlayer(player.Index, controlScheme: player.Scheme, pairWithDevices: player.Devices);
        });
    }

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
