# Steam Controller setup

The game supports Steam Controllers through Steam Input's gamepad emulation.
Unity reads the emulated controller using the existing `Gamepad` control scheme.
Movement, sprint animation speed, and per-player device pairing use the same path
as other gamepads. Steamworks API integration is not required for this mode.

## Quick setup on Windows

1. Make a Windows build of the game from Unity.
2. Add the built game executable to your Steam Library as a non-Steam game.
3. In that game's Steam controller settings, enable Steam Input and apply a
   **Gamepad** layout.
4. Launch the game from that Steam Library entry so its controller layout is active.
5. Press **Start / Menu** on each controller to join.

## Recommended controller layout

| Physical control | Steam Input output | Game action |
| --- | --- | --- |
| Left stick | Left Joystick | Move |
| Left trackpad, optional | Joystick Move / Left Joystick | Move with analog speed |
| Left trackpad, alternative | Directional Pad / gamepad D-pad | Move in digital directions |
| Right shoulder / bumper | Right Bumper (RB) | Hold to sprint |
| Left stick click | Left Stick Click | Hold to sprint |
| Rear grip, optional | Right Bumper (RB) | Hold to sprint comfortably |
| Start / Menu | Start / Menu | Join as a separate player |

For trackpad movement, set its output to **Left Joystick** or **gamepad D-pad**.
The movement action does not read mouse motion or the right joystick.

For a grip sprint binding, use a normal held button output, with Toggle and Turbo
disabled. Sprint stops when the button is released.

## Several players

Keep movement, sprint, and joining mapped to gamepad outputs on every controller.
Keyboard emulation merges controller input into the shared keyboard and cannot
give each Steam Controller a separate player. Each emulated gamepad joins with
Start / Menu and is paired by `PlayerInputManager` to its own `PlayerInput`.

Steam Input's XInput emulation on Windows is subject to the platform's controller
limits; this setup does not promise unlimited simultaneous Steam Controllers.

## Testing and troubleshooting

- Use the built executable launched from Steam for the hardware check. The Unity
  Editor launched through Unity Hub may receive Steam's desktop bindings instead
  of the game's layout.
- If the controller moves the cursor or types keys, check that the active layout
  uses gamepad outputs.
- In the Unity Editor, focus the Game view for keyboard input. Use
  **Window > Analysis > Input Debugger** to inspect detected gamepads.
- **Tools > Top Down Player > Run Movement Integration Test** checks movement,
  sprinting, animation directions, stopping, and separate gamepad pairing using
  simulated devices. It does not test physical Steam hardware or a Steam layout.

## References

- [Valve: Legacy Mode Bindings](https://partner.steamgames.com/doc/features/steam_controller/legacy_mode)
- [Valve: Getting Started for Developers](https://partner.steamgames.com/doc/features/steam_controller/getting_started_for_devs)
- [Valve: Input Source Modes](https://partner.steamgames.com/doc/features/steam_controller/input_source_modes)
