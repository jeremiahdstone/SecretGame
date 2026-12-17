# Project instructions

- Preserve the user's Input System bindings. Do not reset, regenerate, or remap
  `Assets/InputSystem_Actions.inputactions` unless the user explicitly requests a
  binding change. The user's Unity Input Actions editor configuration is authoritative.
- Gameplay must read each player's existing named actions through `PlayerInput`.
  Do not hard-code physical buttons in runtime pickup/drop or movement code.
- Input tests should drive the bound control for the action under test rather
  than assume a particular controller button.
