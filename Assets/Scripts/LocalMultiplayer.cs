using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

[DisallowMultipleComponent]
[RequireComponent(typeof(PlayerInputManager))]
public class LocalMultiplayer : MonoBehaviour
{
    [SerializeField] private Transform[] spawnPoints = new Transform[0];
    [SerializeField, Min(0.5f)] private float spawnSpacing = 1.5f;
    [SerializeField] private LevelLayout levelLayout;
    [SerializeField] private CharacterPicker characterPicker;
    private PlayerInputManager manager;
    private bool joiningAllowed;
    private bool levelReady;
    private bool started;
    private CharacterData joiningCharacter;

    internal static bool IsChoosingCharacter => PlayerInputManager.instance != null &&
        PlayerInputManager.instance.TryGetComponent<LocalMultiplayer>(out var local) &&
        local.characterPicker != null && local.characterPicker.IsChoosing;

    internal static float NearestPlayerDistance(Scene scene, Vector2 position, float maxDistance)
    {
        float distance = maxDistance;
        foreach (var player in PlayerInput.all)
            if (player.gameObject.scene == scene)
                distance = Mathf.Min(distance, Vector2.Distance(player.transform.position, position));
        return distance;
    }

    internal static void RequestCharacterSelection(Scene scene, InputDevice device)
    {
        if (device == null || !device.added) return;
        var destination = PlayerInputManager.instance;
        if (destination != null && destination.gameObject.scene == scene &&
            destination.TryGetComponent<LocalMultiplayer>(out var multiplayer) && multiplayer.PrepareLevel())
            multiplayer.characterPicker?.RequestJoin(device);
    }

    internal static bool TryLoadWithPlayers(string scenePath, Scene source, Action onLoaded = null)
    {
        var players = new List<(int Index, string Scheme, InputDevice[] Devices, CharacterData Character)>();
        foreach (var player in PlayerInput.all)
        {
            if (player.gameObject.scene != source || player.devices.Count == 0)
                continue;

            var devices = new InputDevice[player.devices.Count];
            for (int i = 0; i < devices.Length; i++)
                devices[i] = player.devices[i];
            var character = player.GetComponent<PlayerCharacter>();
            players.Add((player.playerIndex, player.currentControlScheme, devices, character?.Data));
        }

        return FadeHandler.Instance.TryLoadScene(scenePath, scene =>
        {
            onLoaded?.Invoke();
            var destination = PlayerInputManager.instance;
            if (destination == null || destination.gameObject.scene != scene) return;
            if (destination.TryGetComponent<LocalMultiplayer>(out var multiplayer) && !multiplayer.PrepareLevel())
                return;

            foreach (var player in players)
            {
                if (multiplayer != null && player.Character != null)
                    multiplayer.JoinProfile(player.Character, player.Scheme, player.Devices, player.Index);
                else
                    destination.JoinPlayer(player.Index, controlScheme: player.Scheme, pairWithDevices: player.Devices);
            }
        });
    }

    private void Awake()
    {
        manager = GetComponent<PlayerInputManager>();
        manager.notificationBehavior = PlayerNotifications.InvokeCSharpEvents;
        joiningAllowed = manager.joiningEnabled;
    }

    private void OnEnable()
    {
        manager.onPlayerJoined += OnPlayerJoined;
        if (characterPicker != null || (levelLayout != null && !levelReady))
            manager.DisableJoining();
        if (started) PrepareLevel();
    }

    private void Start()
    {
        started = true;
        PrepareLevel();
    }

    private bool PrepareLevel()
    {
        if (levelReady) return true;
        if (levelLayout != null && !levelLayout.Prepare(manager.playerPrefab, manager.maxPlayerCount, spawnPoints)) return false;
        levelReady = true;
        if (joiningAllowed)
        {
            if (characterPicker != null) characterPicker.Listen(this, manager);
            else if (levelLayout != null) manager.EnableJoining();
        }
        return true;
    }

    private void OnDisable()
    {
        manager.onPlayerJoined -= OnPlayerJoined;
        if (characterPicker != null) characterPicker.StopListening();
        levelReady = false;
    }

    internal bool IsTaken(CharacterId id, int profileNumber = 0)
    {
        foreach (var player in PlayerInput.all)
            if (player.gameObject.scene == gameObject.scene && player.GetComponent<PlayerCharacter>()?.Data is CharacterData data &&
                data.characterId == id && data.profileNumber == profileNumber)
                return true;
        return false;
    }

    internal PlayerInput JoinAs(CharacterId id, string scheme, InputDevice[] devices, int index = -1) =>
        JoinProfile(CharacterData.Load(id), scheme, devices, index);

    internal PlayerInput JoinProfile(CharacterData data, string scheme, InputDevice[] devices, int index = -1)
    {
        if (IsTaken(data.characterId, data.profileNumber)) return null;
        joiningCharacter = data;
        try
        {
            return manager.JoinPlayer(index, controlScheme: scheme, pairWithDevices: devices);
        }
        finally
        {
            joiningCharacter = null;
        }
    }

    private void OnPlayerJoined(PlayerInput player)
    {
        // With manual joining, Unity otherwise treats a lone player as single-player
        // and may move them onto the next controller before the picker sees its Join.
        player.neverAutoSwitchControlSchemes = true;
        int index = player.playerIndex;
        Vector3 position;
        // Explicit scene spawn points override the layout's default positions.
        if (index < spawnPoints.Length && spawnPoints[index] != null)
            position = spawnPoints[index].position;
        else if (levelLayout != null)
            position = levelLayout.PlayerSpawns[index];
        else
            position = transform.position + new Vector3(index % 4, -(index / 4), 0f) * spawnSpacing;
        player.transform.position = position;
        if (player.TryGetComponent<Rigidbody2D>(out var body))
            body.position = position;
        if (player.TryGetComponent<PlayerCharacter>(out var character))
        {
            character.Assign(joiningCharacter ?? CharacterData.Load(IsTaken(CharacterId.Nina) ? CharacterId.Jeremiah : CharacterId.Nina));
        }
        else
            player.gameObject.name = $"Player {index + 1}";
        GameSession.instance?.CurrentRun?.RegisterPlayer(player);
    }
}
