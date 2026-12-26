# Work queue (autonomous run)

Jeff asked on 2026-11-26, relayed by the Satisfactory session, for this work to run on its own
the same way: build as much as possible, make every decision that can be made, log the ones only
he can make in [open-items.md](open-items.md) and keep working around them, and restart after
each usage reset until nothing buildable is left.

Earlier the same evening he chose, for this repo: blueprints first (Claude builds by writing
blueprints you paste, reading saves comes later), C# throughout, and building directly without
Spec Kit for this first stretch ([decisions.md](../decisions.md)).

## How each run works

- Take the first item below that is not done and not blocked; mark it done here when it is.
- Tests first where they fit; `pwsh ./check.ps1` green at every commit (format, build with
  warnings as errors, unit tests). The real suite (`pwsh ./check.ps1 -Real`, against this machine's
  game and blueprints) passes before an item is marked done.
- Commit on branch `001-blueprint-tools`. The repo has no remote: nothing is pushed, and creating
  one is Jeff's call (decisions.md Q6). No merging to `main`: Jeff reviews first.
- Never write into the game's folders except the builder's `AI` subfolder of the blueprint folder,
  and only new files there. Saves are only read.
- A decision Jeff could want to revisit goes in open-items' "Decided without you" with what was
  chosen and what was passed over. A decision only he can make goes in "Decisions" and the work
  moves to the next item.
- Anything only the game can show (does a written blueprint paste and run) goes in open-items'
  "Waiting on you in the game", with the file to paste.
- Restarts: this session's cron job fires hourly while idle (job id below). When nothing
  buildable is left, delete it with CronDelete and stop.
- Shell scripts: text with apostrophes breaks single-quoted `node -e` and `perl -e` one-liners;
  edit files with the editor instead.

Cron jobs: `f587ef0d` and then `d4108a87` (started for item 7) were both deleted on 2026-11-27: everything left in the queue waits on the in-game checks in open items. Start a new run (and a new job) once they are done.

## Queue

4. Stretch more layouts: what still refuses most is a splitter (34), an interstellar station (23),
   spray coaters (16) and depots (13). Looked into on 2026-11-27: the splitters sit in belt
   manifolds that feed several rows (belts on sub-cell positions, turns), not at a simple inlet, so
   stretching them needs belt rerouting, the same ability item 6 needs; do it with item 6. Two-area
   blueprints (6) stay refused.
5. Building geometry from the game: port positions, footprints, sorter reach, from each prefab
   (needed only for generating from nothing). Blocked: waits on the in-game checks G1 to G4 (open
   items); generating layouts before written blueprints are known to paste and run would pile up
   unverified work. The prefabs hold mostly meshes; the slots are on SlotConfig transforms, in
   metres, and blueprint positions are in grid cells.
6. Builder v2 (`plan_line`): generate a line from nothing: a row of machines with input and output
   belts, sorters and power poles, written as a blueprint to paste. Blocked with item 5.
7. Live control: a mod in the running game serving MCP tools that cover the same bases as the
   Satisfactory live mod (Jeff's direction, 2026-12-13; [direction.md](../direction.md), "Live
   control"). The checklist of what it must do is
   [mods/live-control-checklist.md](../mods/live-control-checklist.md). Built so far, in `src/Dsp.Live.*`:
   the host, which can swap the tools while the game runs, and 114 tools; each thing a player can do and its tool are in
   [mods/live-control-gaps.md](../mods/live-control-gaps.md). The mod is in Jeff's game and
   played the save `ai-1` to Mission Completed on 2026-12-16 ([plans/ai-1-run.md](../plans/ai-1-run.md)).
   Left: register it in Claude Code, run `try-live-tools.ps1` in the game, then work down the checklist.

## Done

- Blueprint format: read and write every version, checksum ported from the game; all 175 library
  blueprints parse, round-trip, and the three in the current format export byte for byte.
- Library imported from the game's blueprint folder (180 files, unchanged).
- Game data extractor: items, recipes, research, buildings with stats, English names, in under
  3 seconds; cached per game build in `data/`, refreshed when the extractor's format changes.
- Game data real tests: names, ids, recipes against items, machine and belt speeds, unlocks, the
  cache.
- Blueprint analysis: outputs, inputs and internal flows per minute, power, cost, size, scores,
  notes.
- Blueprint locations: every copy in the game's folder and the repo, by path and by content.
- Production planner: targets together, shared intermediates, by-products credited, raw inputs,
  machines, power, research; options for raw items, recipes and machines.
- MCP server over stdio: `list_blueprints`, `inspect_blueprint`, `lookup`, `plan_goal`; published
  to `server/` by `publish-server.ps1`; README with settings and the registration command;
  end-to-end tests drive the built server over stdio.
- Builder v1: `retarget_blueprint` previews (recipe, tier, filters, icons, name, warnings, rates),
  `write_blueprint` writes into the game's `AI` folder, checked by our code and the game's own;
  every library blueprint as rewritten by our code is read by the game's code. Two samples wait
  in the game (open items G1, G2).
- Blueprint sync: `sync_blueprints` and `dsp-mcp sync [--apply]` report, then copy game-only
  blueprints into the repo (AI into wip/AI); never overwrite, delete, or write into the game.
  Not applied to the real repo yet: the only game-only files are the two AI test samples.
- Stretch: `stretch_blueprint` makes row blueprints longer or shorter (belts rebuilt, each machine's
  sorters copied on their slots, poles repeated); 10 library blueprints stretch, the rest are
  refused by reason. Builder tools start from a file or an earlier preview, so stretch and retarget
  compose. The game's code reads every stretch of every stretchable library blueprint. Sample G3
  waits in the game.
- Proliferator: the game's own tables (level 1/2/4 from each proliferator, sprays per item); plans
  spray every recipe's inputs for extra products where the recipe allows it (else speed) or for
  speed, count the proliferator used (its own making included, settled by repeating the plan), and
  plan making it unless it is raw. `plan_goal` takes `proliferator` and `spray`. Blueprint
  analysis notes spray coaters.
- Plans to blueprints: `build_plan` plans, then for each step stretches and retargets the best of
  your own row blueprints of the right kind (fewest warnings, already on the recipe, least
  stretching, same tier), as previews to write; steps without a template say why (no lab or
  fractionator templates yet). The AI folder is never a template.
- Saves, first look: `list_saves` reads each save's header and galaxy description as the game's
  load menu does (build, play time, Dark Fog or peaceful and its settings, sandbox, seed, stars,
  resources, complete or not); `save_screenshot` returns the save's picture. Account fields are
  read past and never kept. New required setting `DSP_SAVE_DIR`.
- Stretch grouped rows: machines in equal groups with gaps between (3, 3, 3 with a pole in each
  gap) stretch by group; 21 library blueprints stretch now (was 10). Sample G4 waits in the game.
- Save research: every save on this machine reads as far as its unlocked recipes (achievements and
  preferences read by the game's own code); `save_progress` shows unlocked and locked recipes with
  the research that unlocks them and the best machine of each kind; `plan_goal` and `build_plan`
  take `save` to plan with only what it has unlocked, naming the save in the answer.
- Research: the save's research states, current research and queue are read (the rest of the
  history ported, journal entries included); `research_path` lists the research still needed to
  make an item from raw materials or finish a research, prerequisites first, with matrices left by
  the game's own rule; `save_progress` shows research done, current and queued.
- Saves, part 3: the whole research history (upgrades: mining speed and cost, lab and research
  speed, logistics, station piler level, universe matrix points; old saves get the game's on-load
  recipe fix-ups), then each scanned planet's vein groups. All 23 saves read; those before save
  data version 13 keep no scanned planets. Tool `resources`. The vein table comes from the game
  (extractor format 5).
- Saves, part 4: production statistics, read for all 23 saves: per item, made and used in the
  game's windows (10 seconds to 100 hours, and in all), and power generated and used. Tool
  `production_rates` (rates per minute over a window, shortages, power). Per planet needs the
  factory blocks further on, which are not read yet.
- Compare saves: `compare_saves` shows play time, research finished, recipes unlocked, production
  and power changes per minute over a window, factories and scanned planets between two saves.
- What's built: the save reader goes on through the player, the interstellar logistics and every
  planet's factory with all its systems, checked by reaching the Dyson sphere block with one entry
  per star; all 22 complete saves read through (the one the game didn't finish writing is refused
  by name). Tool `whats_built`: each planet's buildings, planned buildings, machines by recipe
  with their full-speed output, and the planet's own production and power from the statistics the
  game keeps per factory.
- Stock: the factory reader keeps what storage boxes, tanks and logistics stations hold, and the
  player's inventory and logistics package. Tool `stock`: items carried, stored and in stations,
  per planet and in all; with a blueprint (a file or a preview), whether the player carries its
  buildings, what is short, and how many are stored on the planets.
- Whats built, more: `compare_saves` lists buildings added and removed on each planet; `whats_built`
  shows each machine group's share of its full speed where it is the planet's only maker.
- Power: generator kinds, fuel draw and item fuel types from the game (extractor format 7). Tool
  `plan_power`: each generator with the count for an amount of power, fuelled ones once per fuel
  with the fuel burned per minute; with a save, only what it can build, its power now, and how much
  of each fuel it makes.
- Save editing: every editable part of a save is read into its values and written back byte for byte (41
  of 41 readable saves). Tools `inspect_save` and `edit_save` write a changed copy into the new required
  setting `DSP_EDITED_SAVE_DIR`: items, research, the queue, veins, building settings
  (extractor format 9). Research done by an edit gives the numbers the game itself saved, in every
  save here. Moving the player and adding and removing buildings are made by the game's own code, which
  runs outside the game on a copy of the save (`src/Dsp.GameCode`, README, "Editing saves").
