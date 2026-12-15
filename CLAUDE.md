# Dyson Sphere Program

Factory plans, a blueprint library, and later an MCP server that lets Claude read the game
and build in it. The goal is the same as the Satisfactory project's (`../satisfactory`).
The ideas carried over are in [direction.md](direction.md). Every choice is open in
[decisions.md](decisions.md) until the user answers it: don't treat Satisfactory's answers as
defaults here. The folder layout is in [README.md](README.md).

## Where the game lives on this machine
- Install: `C:\Program Files (x86)\Steam\steamapps\common\Dyson Sphere Program` (Steam). It is
  a Unity game: `DSPGAME.exe`, with its data in `DSPGAME_Data\`.
- Saves: `%USERPROFILE%\Documents\Dyson Sphere Program\Save\`, as `.dsv` files. Autosaves are
  `_autosave_0` to `_autosave_3`, and `_lastexit_` is written on quit.
- Blueprints: `%USERPROFILE%\Documents\Dyson Sphere Program\Blueprint\`, one `.txt` per
  blueprint, in subfolders. The sibling `Blueprints\` folder holds only a Steam Cloud file.
- Mods: BepInEx 5.4.17 (the mod loader) is in the install folder: `BepInEx\`, `winhttp.dll`,
  `doorstop_config.ini`. The mod manager (r2modman, `%APPDATA%\r2modmanPlus-local\`) isn't used.

These paths differ per machine. Code takes them from configuration and fails loudly when
one is missing or wrong; it never guesses a default.

## Blueprints the builder makes
They follow [blueprint-rules.md](blueprint-rules.md): complete by default (paths, labels, power),
and nothing that moves items is ever the bottleneck.

## Working rules
- Saves, blueprints, game files and the mod manager's config may be changed, but only
  non-destructively: write beside the original or back it up first, write atomically,
  never delete what the user made without being asked, and report what changed.
- Saves are binary. A blueprint file is one line: a header, a compressed payload and a
  checksum, so a change made by hand breaks it. How either is read and written is open
  (decisions.md).
- Published Artifacts live in `artifacts/`.

## Code
- One C# solution on .NET 10 (`Dsp.slnx`): `src/` and `tests/`, described in [README.md](README.md).
- `pwsh ./check.ps1` is the gate (format, build with warnings as errors, unit tests) and stays
  green at every commit. `pwsh ./check.ps1 -Real` adds the suite against this machine's game,
  reading the locations from `.env`.
- Claude Code runs the server from `server/` (`pwsh ./publish-server.ps1`), never from a build
  folder.
- The work queue and the items waiting on the user are in `specs/work-queue.md` and
  `specs/open-items.md`.

## Spec Kit
Features are specified with Spec Kit and the speckit engine (local plug, no tracker):
`.specify/`, `specs/`, and the `speckit-*` skills in `.claude/skills/`. The constitution is a
draft until the stack questions in decisions.md are answered; ratify it with
`/speckit-constitution`.

The engine's extensions are installed with `specify extension add --dev`, which writes
their skill files as symlinks into `.specify/extensions/*/.specify-dev/` (gitignored).
After any re-install, replace them with real files:

```
find .claude/skills -type l -exec sh -c 'cp "$1" "$1.tmp" && mv "$1.tmp" "$1"' sh '{}' ';'
```

A re-install is also the only way a `--dev` extension updates; `specify extension update`
skips them.
