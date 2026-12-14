# Direction

The goal of this repo and the ideas behind it, carried over from the Satisfactory project
next door (`../satisfactory`). Only the ideas carry over. Every choice that project made is
open again here, in [decisions.md](decisions.md).

## The goal

Claude understands your Dyson Sphere Program game and helps you play a smooth,
blueprint-driven run to the end of the game. Later you describe something, talk it over,
and Claude builds it, the way an AI writes code once the change is agreed.

What counts as "the end of the game" here is itself an open question.

## The ideas

### Claude plays through tools

- Claude works through an MCP server it calls from the conversation. "The user asks" means
  the user asks Claude, and Claude uses the tools to answer.
- There is one user today.

### Grow in stages, each usable on its own

- First understand the game, then see the running game, then build in it. Each stage
  works without the next one, and each later stage builds on the earlier ones. Which
  stages there are, and in what order, is open.
- Within a stage, abilities come in the order a run meets them: what the early game needs
  comes first, late-game and modded content last.
- A part an earlier stage left unbuilt is built when a later stage needs it.

### Know the whole game

- Claude knows every item, recipe, building and research, whether it is unlocked or not,
  with its costs and what it needs first. Nothing is hidden because the player hasn't
  reached it yet.
- It knows the whole world, not only the places the player has touched: every resource
  spot, marked as taken or free in a given save.
- Content it doesn't recognise (for example, from a mod that isn't installed) is reported
  by its internal name. It is never dropped silently, and it never stops a read.

### Read the save as the player's state

- What is built, what each machine makes and how fast, where production falls short or
  piles up, what the player holds, where the run stands, and what comes next.
- Each answer names the save it came from. Comparing two saves shows what changed between
  them.
- Health checks: whether power will hold, and whether belts can carry what is meant to
  flow through them.

### Plan from exact numbers

- Production plans come from the game's own recipes: the recipes to use, how many of each
  machine, raw inputs per minute, and power. When there are several targets, they are
  planned together so they share intermediate products.
- The run is treated as weighted pieces that change with what the player has, not as a
  fixed strategy. It is built in the order of the run, starter pieces first.
- A past run's save history serves as a model build order, improved with exact numbers.
- Power is planned ahead of demand.

### Blueprints are the building blocks

- The run is built from the user's blueprints. They are version-controlled here (library,
  work in progress, and other people's blueprints with credit) and kept in step with the
  game's blueprint folder.
- Claude can search, inspect and compare blueprints: what is inside each one, its rates,
  its build cost, simple scores, and where each copy lives.

### See it before it's built

- Claude can draw what exists and what it proposes: from above and from the side, filtered
  and highlighted. It can also get the same information as data, to reason about directly.
- Building goes: describe it, discuss it, see a preview, build, check the result. The user
  checks in the game only what only the game can show.
- Built things look like a careful player made them.

### Live control

Jeff's direction for this repo (2026-12-13, relayed by the Satisfactory session; his row "The
shape of the AI's play" in `../satisfactory/decisions.md`). How it is built is open in
[decisions.md](decisions.md).

- A mod in the running game serves MCP tools that reach the whole game: an agent can see and do
  anything a player can, and set every variable the game has. Whatever the game's code makes
  public works through a tool, called directly and reliably.
- Tools have no opinions and refuse nothing. How Jeff uses them decides what stays.
- It covers the same bases as the Satisfactory live mod: seeing the game, building and removing,
  controlling machines and logistics, progression, the player, the session, and the mod's own
  generic access and event feed. The items are in
  [mods/live-control-checklist.md](mods/live-control-checklist.md).
- Three layers sit on it. (1) The live control reaches the whole game. (2) Clean standard builds
  are made from those tools. (3) An opening book: each build records the situation, what was
  built and how it turned out, and the best-known sequence runs first next time.
- The goal: Jeff's part shrinks to a few hand tasks and checking in on builds.

### Safe with the user's game

- Game data may be changed, but only without destroying anything: write beside the original
  or back it up first, write atomically, never delete what the user made unless asked, and
  report what changed.
- Everything written is read back and checked before it is offered.
- Locations come from configuration and fail loudly when missing. Nothing is guessed.
- Tests use real game data: small real saves and blueprints kept as fixtures, plus a suite
  that runs against this machine's actual saves.

### How the work runs

- Features are specified with Spec Kit and the speckit engine. One check gate stays green
  on every commit. The user reviews each feature before it merges.
- Standing choices are recorded with what was passed over ([decisions.md](decisions.md)).
- While a feature is being built, anything only the user can do or decide goes into that
  feature's open-items file, so the work doesn't stop for each question.
- Each factory plan is one markdown file in `plans/`.

## Where Dyson Sphere Program differs

These facts shape the open questions. They are not answers to them.

- The universe is generated from a seed: many star systems, each with several planets, and
  resources spread across them.
- Planets are spheres, so a flat top-down map is only an approximation.
- The player is a mecha that flies and builds with construction drones, using what it
  carries.
- Combat with the Dark Fog is optional and is set when a game is created.
- The late game builds Dyson swarms and spheres around stars.
- It is a Unity game. Mods are C# plugins loaded by BepInEx and built against the game's
  own code, so a mod needs no engine project.
- Blueprints are text files holding a compressed blueprint string followed by a checksum.
