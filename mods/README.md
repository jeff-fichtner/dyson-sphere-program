# Mod work

Dyson Sphere Program mods are C# plugins loaded by BepInEx, built against the game's own
code; a mod needs no engine project. Mod repository:
https://thunderstore.io/c/dyson-sphere-program/

- The live control: a mod serving MCP tools from inside the running game. What it must do, and how
  far it is, is in [live-control-checklist.md](live-control-checklist.md), and which tool does what a player can do in
  [live-control-gaps.md](live-control-gaps.md); its code is in
  `src/Dsp.Live.*`, described in the [README](../README.md).
- The guide: a panel in the game with the three things to do now. What it does and how it chooses:
  [guide/README.md](guide/README.md); its code is in `src/Dsp.Guide*`.
- The chores: keys that place miners, turrets, sail launchers and ray receivers. What they do and how they choose:
  [chores/README.md](chores/README.md); their code is in `src/Dsp.Chores*`.
- Code borrowed from other mods: [CREDITS.md](CREDITS.md).
