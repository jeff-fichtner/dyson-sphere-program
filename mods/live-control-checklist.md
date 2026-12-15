# Live control: everything it should do

The live control is a mod inside the running game that serves MCP tools. It should let an agent
see and do anything a player can, and set every variable the game has. Whatever the game's code
makes public works through a tool, called directly and reliably. Tools have no opinions and
refuse nothing: what Claude may do in a given run is decided by how it is used, never by what
the mod refuses ([direction.md](../direction.md), "Live control").

The sections follow the Satisfactory live mod's checklist (`../satisfactory/mods/live-mod-checklist.md`),
so the two games cover the same bases. The items are this game's own. How the mod is
built is in [decisions.md](../decisions.md).

Status: **works** (tested live), **exists** (in the mod, not yet tested live), **partly** (what is
missing is named), **missing**. Nothing has been tried in the game yet. Where the offline tools already read
the same thing from a save, the item says so: a save shows the game as it was when saved, the
live control shows it as it is.

## 1. Seeing the game
- [ ] The mecha: position (planet, or space between stars), heading, flying or walking, energy
      and its fuel chamber, warpers, health and shield. Partly, untested (`game_state`): no fuel chamber detail, warpers, health or shield.
- [ ] The mecha's inventory, logistics package (delivery slots), hand item, construction drones
      and the build queue. Partly, untested (`inventory`, `construction`): no drones (offline: inventory and logistics package from a save,
      `stock`).
- [ ] The galaxy: stars and planets with type, size, orbit, rotation, wind, light, temperature;
      which are explored and scanned. Exists (`stars`, `planet`) (offline: the galaxy from its seed, by the game's own
      generator, outside the repo so far).
- [ ] Buildings by type and area, on any planet, with position, facing and the recipe. Exists (`buildings`)
      (offline: `whats_built`).
- [ ] Machine state: working, short of input, output full, no power; progress, buffers,
      proliferator level, extra products or speed. Exists (`building`).
- [ ] Belts, sorters, splitters and pilers: items on each belt and their stack, speed, stalls,
      sorter filters and stack size, splitter priorities and filters, pilers' stack setting.
      Partly, untested (`building`): not the items on a belt.
- [ ] Tanks: fill and what they hold. The game has no pipes: fluids travel on belts like items.
      Exists (`building`) (offline: what tanks hold, `stock`).
- [ ] Power: each network's generation, use, accumulators' charge, every generator's output and
      fuel (wind, solar, thermal, mini fusion, artificial star, ray receivers, energy exchangers),
      wireless towers and satellite substations, how far a network reaches. Partly, untested (`power`, `building`): not how far a network reaches (offline:
      power generated and used from a save's statistics, `production_rates`).
- [ ] Production statistics as the game shows them: per item, made and used per minute, per planet
      and in all, over each window. Exists (`production`) (offline: `production_rates`, per planet in
      `whats_built`).
- [ ] Research: current research and queue, progress, what is done, what each research unlocks,
      metadata held. Partly, untested (`research`): no metadata (offline: `save_progress`, `research_path`).
- [ ] Storage boxes, tanks, logistics distributors, planetary and interstellar logistics
      stations: contents, supply and demand settings, drones and vessels, warpers, charge.
      Exists (`building`) (offline: contents, `stock`).
- [ ] Resources: every vein group on every planet with amount left; oil seeps and their rate; gas
      giants' gases; ocean type. Exists (`planet`, `ore_patches`) (offline: scanned planets, `resources`).
- [ ] Logistics carriers in flight: drones, vessels, bots, and what each carries and where to.
      Missing.
- [ ] The Dyson spheres and swarms: per star, layers, nodes, frames, shells, sails in orbit and
      their life, power generated, what is still to build; EM rail ejectors and vertical launching
      silos with their targets. Missing.
- [ ] The Dark Fog: hives per star, bases on planets with level and threat, relays inbound, fleets
      and units, the planet shields and defenses on our side (turrets, signal towers, planetary
      shield generators, battlefield analysis bases) with ammunition and state. Missing.
- [ ] Space and ground units the player commands (mecha fleets and their state). Missing.
- [ ] Time: game time and day length per planet, where the sun is, light and night. Missing.
- [ ] Game settings in force: seed, star count, resource multiplier, Dark Fog settings, sandbox.
      Partly, untested (`game_state`): not the Dark Fog settings (offline: `list_saves`).
- [ ] Blueprints: list, read, and what one would cost and need unlocked. Missing (offline:
      `list_blueprints`, `inspect_blueprint`, `stock` with a blueprint).
- [ ] Markers and their text and icons. Missing.
- [ ] Pictures: the player's screen, and a picture from any camera position on any planet or in
      space, the star map, the planet view, the Dyson sphere editor. Partly, untested (`screenshot`): only from the player's camera.

## 2. Building and removing
- [ ] Place any building a player can, at any position and facing, on any planet, the way the
      player does (drones fly the parts from the mecha). Partly, untested (`build`): only on the planet the player is on.
- [ ] Lines: belts with their path (including up and down), sorters between two buildings,
      power lines between poles. Partly, untested (`paste_blueprint`): only as a blueprint.
- [ ] Every placement mode the build tool offers: single, belt drawing, grid snapping, stacking
      on top (labs, storage), repeat placement in a row with spacing. Missing.
- [ ] Paste a blueprint at a position and facing on any planet. Partly, untested (`paste_blueprint`): only on the planet the player is on (offline: blueprints are
      written for Jeff to paste, `write_blueprint`).
- [ ] Upgrade in place (belts, sorters, smelters, assemblers, the next tier of anything that has
      one), as the upgrade tool does, single or over an area. Partly, untested (`upgrade`): a list, not an area.
- [ ] Foundations and terrain: lay foundations, raise and lower ground, flatten a planet, bury and
      unbury veins, paint foundations with colours. Missing.
- [ ] Dismantle a list or an area, with the refund to the mecha as the game gives it. Partly, untested (`dismantle`): a list, not an area.
- [ ] Belt labels and icon tags on buildings and belts. Missing.
- [ ] Dyson sphere building: add layers, nodes, frames and shells; swarm orbits; colours and paint.
      Missing.

## 3. Controlling machines and logistics
- [ ] Recipe of any machine, and proliferator use (extra products or speed). Partly, untested (`set_recipe`): no proliferator use.
- [ ] On and off for any machine; generators' on and off and fuel. Missing.
- [ ] Sorter filters and stack size; splitter priority and filters; piler stacking. Missing.
- [ ] Logistics stations: each slot's item, supply or demand (local and remote), limits, drone
      and vessel ranges, minimum loads, warper use, how many drones and vessels; distributors'
      settings. Partly, untested (`set_station_item`): a slot's item, limit and supply or demand.
- [ ] Storage boxes: limit bars and filters; tank settings. Missing.
- [ ] Move items between the mecha and any box, machine or station, either way, any amount.
      Partly, untested (`take_from_building`, `put_in_building`): on the planet the player is on.
- [ ] Power: accumulator and energy exchanger modes, ray receivers' photon mode, artificial star
      fuel. Missing.
- [ ] EM rail ejectors' and silos' orbit targets. Missing.
- [ ] Defense: turret targets and modes, signal tower and shield settings, battlefield analysis
      base settings (what it picks up and builds). Missing.
- [ ] Copy one building's settings onto others, as the game's copy and paste of settings does.
      Missing.
- [ ] Traffic monitors and speakers: their settings and alarms. Missing.

## 4. Progression
- [ ] Research: start, queue, reorder, cancel; upgrades (the mecha's and logistics'). Partly, untested (`queue_research`, `unlock_research`): no reorder or cancel.
- [ ] Labs: research or production mode, the matrix they make. Exists (`set_recipe`).
- [ ] Metadata: what is held, and paying research with it. Missing.
- [ ] The mission: universe matrix points uploaded, the end of the game. Missing.

## 5. The player
- [ ] Move the mecha to any point on any planet, or to a star, and set where it faces. Partly, untested (`walk_to`, `teleport`): to planets, not to a star or a heading.
- [ ] Give and take items; drop items. Partly, untested (`give_items`, `remove_items`): no dropping.
- [ ] The mecha's equipment and appearance: fuel chamber, warpers, ammunition, fleets; its
      paint and parts. Missing.
- [ ] Craft in the mecha (the replicator), with the queue. Exists (`craft`).
- [ ] Mine by hand (a vein, a tree, a rock). Exists (`mine_by_hand`).
- [ ] Health, shield, energy; respawn. Missing.

## 6. The session
- [ ] Save as a new save; load a save. Exists (`save_game`, `load_game`, `new_game`).
- [ ] Pause and unpause; game speed where the game allows it. Partly, untested (`pause_game`): no game speed.
- [ ] Sandbox tools where the game has them (instant build, unlock all, item spawn), only in a
      sandbox game. Missing.
- [ ] On-screen messages and sounds in the game, for when Claude needs Jeff. Partly, untested (`notify`): messages only.
- [ ] Markers: add, change, remove. Missing.
- [ ] The camera and the open view: planet, star map, Dyson sphere editor. Missing.

## 7. The mod itself
- [ ] One generic way to read and set any field or property of any game object by name, and call
      any method, for whatever the dedicated tools don't cover yet. Exists (`get_value`, `set_value`, `call_function`, `find_members`).
- [ ] A live feed of game events (built, removed, research done, Dark Fog attack, power short)
      instead of polling. Missing.
- [ ] Results that say exactly what happened, read after the game has applied it. Missing.
