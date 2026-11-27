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

Cron job: `f587ef0d` in this session (hourly at :43, session-only, expires after 30 days).

## Queue

1. Game data: real tests for the extractor and the store (items, recipes, buildings, names),
   recipe unlocks checked against the tech tree.
2. Blueprint analysis: what each blueprint holds (buildings, recipes), what it makes and uses per
   minute at full speed, power, build cost, size; simple scores. Unit tests on library fixtures.
3. Blueprint locations: the game's folder and the repo's library, wip and imported, matched by
   path and content; which copies are the same, differ, or exist on one side only.
4. Production planner (`plan_goal`): one or more targets per minute → recipes, machines (with a
   default machine per recipe type, overridable), raw inputs, power, by-products; shared
   intermediates planned together.
5. MCP server over stdio: `list_blueprints`, `inspect_blueprint`, `lookup` (items, recipes,
   buildings, research), `plan_goal`; README with settings and the `claude mcp add` command; an
   end-to-end test that drives the server over stdio.
6. Builder v1 (`retarget_blueprint`): take a library blueprint, set a new recipe on its machines
   (and sorter filters, icons, name), write it as a new file under the game's blueprint folder
   `AI/`, read it back and check it; check it with the game's own blueprint code too.
7. Blueprint sync script: report differences between the game's folder and the library, copy
   blueprints that exist only in the game into the library; never overwrite or delete.
8. Building geometry from the game: port positions, footprints, sorter reach, from each prefab.
9. Builder v2 (`plan_line`): generate a line from nothing: a row of machines with input and output
   belts, sorters and power poles, written as a blueprint to paste.
10. Proliferator in analysis and plans (extra products or speed per recipe).
11. Saves, first look: list saves with their header (name, game version, play time, the
    screenshot) without reading the world.

## Done

- Blueprint format: read and write every version, checksum ported from the game; all 175 library
  blueprints parse, round-trip, and the three in the current format export byte for byte.
- Library imported from the game's blueprint folder (180 files, unchanged).
- Game data extractor: items, recipes, research, buildings with stats, English names, in under
  3 seconds; cached per game build in `data/`.
