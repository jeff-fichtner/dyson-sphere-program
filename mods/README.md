# Mod work

Dyson Sphere Program mods are C# plugins loaded by BepInEx, built against the game's own
code; a mod needs no engine project. Mod repository:
https://thunderstore.io/c/dyson-sphere-program/

- The live control: a mod serving MCP tools from inside the running game. What it must do, and how
  far it is, is in [live-control-checklist.md](live-control-checklist.md); its code is in
  `src/Dsp.Live.*`, described in the [README](../README.md).
- Code borrowed from other mods: [CREDITS.md](CREDITS.md).
