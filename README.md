# Dyson Sphere Program

Factory plans, a version-controlled blueprint library, and an MCP server that lets Claude read
the game's data and your blueprints, plan production, and (next) build by writing blueprints you
paste in the game. The goal and the ideas behind it are in [direction.md](direction.md); the
choices still open are in [decisions.md](decisions.md).

## Layout
| Folder | What goes there |
|---|---|
| `plans/` | One markdown file per factory plan, named `YYYY-MM-short-name.md` (copy `plans/_template.md`). Screenshots in `plans/screenshots/`. |
| `blueprints/library/` | **Master copies** of your own blueprints, one `.txt` file each. Subfolders are fine; the game's blueprint folder uses them too. |
| `blueprints/wip/` | Blueprints still being iterated on. |
| `blueprints/imported/` | Other people's blueprints. Add a line to `imported/CREDITS.md` for each. |
| `src/Dsp.Core/` | The blueprint format, the game data model, blueprint analysis and the production planner. |
| `src/Dsp.Extract/` | Reads the game's own tables out of the installed game, and saves in full; `Editing/` writes changed copies of saves. |
| `src/Dsp.GameCode/` | Runs the installed game's own code outside the game, for the save edits only it can make; built against the game's files. |
| `src/Dsp.Mcp/` | The MCP server (`dsp-mcp`). |
| `src/Dsp.Live.*` | The live control mod: `Protocol` (MCP and reaching game objects by name, tested without the game), `Host` (the plugin that stays loaded) and `Tools` (the tools, swapped while the game runs). |
| `tests/` | Unit tests (`Dsp.Core.Tests`) and the suite against this machine's game (`Dsp.Real.Tests`). |
| `specs/` | The work queue and open items; Spec Kit features later. |
| `data/` | Game data extracted from the installed game, one file per game build (gitignored). |
| `saves/` | Optional manual save backups, and edited copies of saves in `saves/edited/` (gitignored). |
| `mods/` | What the live control must do, and credits for code it borrows. |
| `direction.md` | The goal, and the ideas carried over from the Satisfactory project. |
| `decisions.md` | Choices: the open ones, and the decided ones with what was passed over. |

## Where the game keeps things
- Saves: `%USERPROFILE%\Documents\Dyson Sphere Program\Save\` (`.dsv`)
- Blueprints: `%USERPROFILE%\Documents\Dyson Sphere Program\Blueprint\` (`.txt`, in folders)

## Blueprint files
A blueprint file is a single line: a header, a compressed payload, and a checksum. A change
made by hand breaks the checksum, so edit blueprints in the game or with a tool that
re-signs them. Git treats them as binary so line endings are never touched.

## The MCP server

### Settings

Every location comes from an environment variable; a missing or wrong one stops the server at
start with the setting's name. Nothing falls back to a default. `.env.example` lists them; copy
it to `.env` (gitignored) with this machine's values for the check script.

| Setting | What it is |
|---|---|
| `DSP_INSTALL` | The game install folder (holds `DSPGAME.exe`) |
| `DSP_BLUEPRINT_DIR` | The game's blueprint folder |
| `DSP_REPO_BLUEPRINTS` | This repo's `blueprints` folder |
| `DSP_GAME_DATA` | Where extracted game data is written and read (`data/`) |
| `DSP_SAVE_DIR` | The game's save folder (`.dsv` files); only read |
| `DSP_EDITED_SAVE_DIR` | Where edited copies of saves are written (`saves/edited`); outside the game's save folder |
| `DSP_LIVE_PORT` | The port the live control mod listens on, on this machine only |
| `DSP_LIVE_TOKEN` | The secret Claude Code sends to the mod; any long random text |

### Running it

Claude Code runs the published copy in `server/`, so building never fights a running session
over its files. The script builds against the installed game, found through `.env`. Publish after a
change, then start a new Claude Code session:

```
pwsh ./publish-server.ps1
```

Register it once (user scope), with this machine's locations:

```
claude mcp add dsp --scope user -e "DSP_INSTALL=C:/Program Files (x86)/Steam/steamapps/common/Dyson Sphere Program" -e "DSP_BLUEPRINT_DIR=C:/Users/jefff/Documents/Dyson Sphere Program/Blueprint" -e "DSP_REPO_BLUEPRINTS=C:/dev/games/dyson-sphere-program/blueprints" -e "DSP_GAME_DATA=C:/dev/games/dyson-sphere-program/data" -e "DSP_SAVE_DIR=C:/Users/jefff/Documents/Dyson Sphere Program/Save" -e "DSP_EDITED_SAVE_DIR=C:/dev/games/dyson-sphere-program/saves/edited" -- C:/dev/games/dyson-sphere-program/server/dsp-mcp.exe
```

### Tools

| Tool | What it does |
|---|---|
| `list_blueprints` | Every blueprint in the game's folder and the repo: where each copy is, whether they match, what it mainly makes per minute |
| `sync_blueprints` | Reports, then (with `apply`) copies blueprints only in the game into the repo; never overwrites, deletes, or writes into the game's folder |
| `inspect_blueprint` | One blueprint: buildings, recipes, outputs, inputs and internal flows per minute, power, cost, size, scores, notes |
| `lookup` | The game's items, recipes, buildings and research by name or id, unlocked or not |
| `plan_goal` | Production for one or more items per minute: recipes, machines, raw inputs, by-products, power, research; with `save`, only what that save has unlocked and its best machines |
| `retarget_blueprint` | Previews a new blueprint from one of yours (or from a preview) with its machines on another recipe (and optionally another tier): what changed, warnings, what it makes |
| `stretch_blueprint` | Previews a row blueprint with more or fewer machines per row: belts rebuilt, each machine's sorters on the same slots, poles repeated; refuses what it can't stretch |
| `build_plan` | Plans like `plan_goal`, then makes a blueprint preview for each step from your own row blueprints, stretched and set to the step's recipe and machine |
| `list_saves` | Your saves, newest first: game build, play time, Dark Fog or peaceful, seed, stars, resources; reads no world data |
| `save_screenshot` | The picture a save carries, as the load menu shows it |
| `save_progress` | What a save has researched: research done, current research and queue, unlocked recipes, the best machine of each kind it can build, and what is still locked with the research that unlocks it |
| `production_rates` | What a save's factories made and used per minute over a recent window (the game's own statistics), items used faster than made, and power generated against used |
| `compare_saves` | What changed between two saves: research finished, recipes unlocked, production and power per minute, factories, scanned planets, buildings added and removed on each planet |
| `resources` | What each scanned planet in a save holds: vein groups by kind, veins and ore left (oil as oil a second), with totals |
| `whats_built` | What stands on each planet in a save: buildings by kind, those planned, machines by recipe with their full-speed output, and the planet's own production and power per minute |
| `stock` | What a save holds by item: carried (inventory and logistics package), in storage boxes and tanks, in logistics stations, per planet and in all; with a blueprint, whether you carry its buildings and what is short |
| `plan_opening` | A new game's opening, step by step, to a finish line (blue and red science automated by default): research in order, what to mine and craft for each, when to build each line and what to place, with times |
| `plan_power` | The ways to make an amount of power: each generator with the count for it, fuelled ones once per fuel with the fuel burned per minute; with a save, only what it can build, its power now and the fuel it makes |
| `research_path` | The research still needed to make an item from raw materials or to finish a research, in order, with matrices left (from a save, or from a new game) |
| `inspect_save` | What `edit_save` can change in a save, with the ids its edits take: the player, inventory, research begun and queued; a planet's vein groups; its buildings with their settings and contents |
| `edit_save` | Writes a changed copy of a save as a new file, and says each value it changed, old and new ([Editing saves](#editing-saves)) |
| `write_blueprint` | Writes a preview as a new file in the `AI` folder of the game's blueprint folder, checked by the game's own blueprint code first |

Every answer names the game build its data came from. The game data is read from the installed
game's own files the first time it is needed for a build, in a few seconds, and kept in
`data/`.

The same program has commands for trying things from a terminal, with the settings set:
`dsp-mcp extract`, `dsp-mcp inspect <file>...`, `dsp-mcp plan <item> <per minute>...`,
`dsp-mcp sync [--apply]`.

## Editing saves

`edit_save` takes a save and a list of changes, and writes a new file in `DSP_EDITED_SAVE_DIR`. The
save is only read, and no file is ever written over. To play the copy, put it in the game's save
folder yourself.

| Edit | What it sets |
|---|---|
| `Items` | How many of an item the inventory, a logistics slot, a storage box, a tank or a station holds; soil |
| `Research` | Research done, up to a level, with its recipes, the items it gives and every number it raises |
| `Queue` | The research queue, in the order the game would accept |
| `Veins` | What a vein group holds in all, shared over its veins as they are now |
| `Building` | A machine's or lab's recipe (a lab's whole stack), research in a lab, what sprayed inputs do, a sorter's or splitter's filter, a box's blocked slots, a station slot's item, limit and supply or demand |
| `Move` | Where the player stands: a planet of any star, at a place or where the game's fast travel arrives |
| `Add` | A building, or a whole blueprint, put up standing or left planned; on any planet, also one nobody has built on, and orbital collectors over gas giants |
| `Remove` | Buildings taken down, with the sorters and belt ends attached to them; what they give back goes to the inventory, or away with `Discard` |

The last three are made by the game's own code, which runs here without the game: the program loads
the installed game's code into memory, answers what it asks of the Unity engine (shapes in the way,
the height of the ground, worked out from the galaxy's seed), and lets it load the save, build or
dismantle, and save again. So the game's rules decide: `Add` is refused with the game's reason, the
place and the building in the way, and with `Within` it takes the nearest spot the game allows. What
stands at once costs nothing and may be a building not researched yet; what is planned takes its items
from the inventory, as in the game. `Remove` refuses a building that another one stands on, and one
whose contents don't fit the inventory. The first such edit in a session takes about 10 seconds and
0.7 GB of memory, later ones one to three.

How a copy is known to be right:

- Each part of a save that can be edited is read into its values and written back; a part that
  doesn't give its own bytes again is refused. Everything else is copied as it is.
- The new file is read back in full, and compared with the save byte for byte outside the parts
  that changed.
- What the game holds twice is checked in the save and in its copy: file size and play time, the
  player's planet, slots and counts, the research queue against research done, research against
  recipes, ids and free ids, buildings against their machines, connections from both ends, the lookup
  of places, veins, recipes against contents and signs, stacked labs, sorter signs. A disagreement
  the save doesn't have itself stops the copy.
- For the edits the game's code makes, the save is also written by that code with nothing changed.
  What the save holds has to be the same in it, and everything an edit has no part in has to be the
  same, byte for byte, with and without the edits. An error the game's code logs stops the copy.

What it doesn't do, and why:

- **What the game wouldn't build.** A single sorter has no ends, so sorters go up in a blueprint with
  their machines; no blueprint goes over a gas giant, and none over a tropic line it can't cross.
- **Dyson spheres, terrain and foundations** as edits of their own. `Add` levels the ground under what
  it builds, as the game does.
- **Undoing research, or unlocking a recipe alone.** What a research raised can't be told apart from
  what others raised, and a recipe without its research would disagree with it.
- **What a machine is working on**, and what boxes that take only set items hold.

The game watches for numbers it finds abnormal (matrices made against research done, for one) and stops
counting achievements for such a save. An edited copy can be marked that way; nothing here hides an edit.

## The live control mod

A BepInEx plugin that serves MCP from inside the running game at
`http://127.0.0.1:<DSP_LIVE_PORT>/mcp`, with `DSP_LIVE_TOKEN` as the bearer token; `/health` needs
none. Its tools act at once and as asked. What it covers and what is missing is in
[mods/live-control-checklist.md](mods/live-control-checklist.md), and which tool does what a player can do in
[mods/live-control-gaps.md](mods/live-control-gaps.md).

```
pwsh ./publish-mod.ps1
```

builds it and puts it into the game's BepInEx folder. New tools go into a running game with the
`reload_tools` tool; a change to the host or the protocol needs the game closed. The mod's settings
are in `live.json` beside it, which the script writes from `.env`.

### A test game

A second copy of the game with a mod folder, saves and settings of its own, so that nothing is tried on the
player's:

```
pwsh ./publish-mod.ps1 -BepInEx <folder>/BepInEx -Port <port> -DocumentsFolder <folder>/documents
pwsh ./start-test-game.ps1 -Folder <folder> -Save <save>
```

`<folder>` holds a BepInEx of its own; saves go to `documents/Dyson Sphere Program/Save` in it. The game runs
in a window behind the others, without sound. Achievements, leaderboards and the Milky Way get nothing from
it. Steam has to be running, and shows the game as being played.

```
pwsh ./try-live-tools.ps1 -Save <save file>
```

does all of that with a copy of a save, tries the live tools one after another, and stops the game. It starts
nothing while any program runs from a Steam library folder. What each step did is in
`live-test/try-tools/results`. Without the game, `./check.ps1 -Real` runs many of the tools on a copy of a save.

## Checks

`pwsh ./check.ps1` runs formatting, a build with warnings as errors, and the unit tests.
`pwsh ./check.ps1 -Real` also runs the suite against this machine's game and blueprints (with
the locations in `.env`), including the server driven over stdio, and checks and builds the live
control mod, which needs the game's own files.
