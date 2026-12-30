# Live control: everything it should do

The live control is a mod inside the running game that serves MCP tools. It should let an agent
see and do anything a player can, and set every variable the game has. Whatever the game's code
makes public works through a tool, called directly and reliably. Tools have no opinions and
refuse nothing: what Claude may do in a given run is decided by how it is used, never by what
the mod refuses ([direction.md](../direction.md), "Live control").

The sections follow the Satisfactory live mod's checklist (`../satisfactory/mods/live-mod-checklist.md`),
so the two games cover the same bases. The items are this game's own. How the mod is
built is in [decisions.md](../decisions.md).

Status: **works** (tested live), **tried** (run in the game's own code on a copy of a save), **exists** (in the mod, neither yet), **partly** (what is missing is named), **missing**.
[live-control-gaps.md](live-control-gaps.md) says tool by tool how far each was tried, and which of the tried ones have since
been seen in a running test game. The live tests ran first in a hidden test game (`publish-mod.ps1` with a
folder of its own), then through a whole playthrough on 2026-12-16
([plans/ai-1-run.md](../plans/ai-1-run.md)). Where the offline tools already read
the same thing from a save, the item says so: a save shows the game as it was when saved, the
live control shows it as it is.

## 1. Seeing the game
- [ ] The mecha: position (planet, or space between stars), heading, flying or walking, energy
      and its fuel chamber, warpers, health and shield.
      Works (`game_state`, `inventory`); warpers, health and shield tried (`mecha`).
- [ ] The mecha's inventory, logistics package (delivery slots), hand item, construction drones
      and the build queue.
      Works (`inventory`); drones, build queue and logistics slots tried (`mecha`, `construction`, `logistics_slot`) (offline: inventory and logistics package from a save, `stock`).
- [ ] The galaxy: stars and planets with type, size, orbit, rotation, wind, light, temperature;
      which are explored and scanned. Works (`stars`, `planet`) (offline: the galaxy from its seed, by the game's own
      generator, outside the repo so far).
- [ ] Buildings by type and area, on any planet, with position, facing and the recipe. Works (`buildings`, `overview`)
      (offline: `whats_built`).
- [ ] Machine state: working, short of input, output full, no power; progress, buffers,
      proliferator level, extra products or speed. Works (`building`, and `buildings` with the problem the game shows).
- [ ] Belts, sorters, splitters and pilers: items on each belt and their stack, speed, stalls,
      sorter filters and stack size, splitter priorities and filters, pilers' stack setting.
      Partly, tried (`building`, `sorter_filter`, `splitter`): not the items on a belt.
- [ ] Tanks: fill and what they hold. The game has no pipes: fluids travel on belts like items.
      Exists (`building`) (offline: what tanks hold, `stock`).
- [ ] Power: each network's generation, use, accumulators' charge, every generator's output and
      fuel (wind, solar, thermal, mini fusion, artificial star, ray receivers, energy exchangers),
      wireless towers and satellite substations, how far a network reaches. Partly (`power` works): not how far a network reaches (offline:
      power generated and used from a save's statistics, `production_rates`).
- [ ] Production statistics as the game shows them: per item, made and used per minute, per planet
      and in all, over each window. Works (`production`) (offline: `production_rates`, per planet in
      `whats_built`).
- [ ] Research: current research and queue, progress, what is done, what each research unlocks,
      metadata held.
      Works (`research`); metadata tried (`metadata`) (offline: `save_progress`, `research_path`).
- [ ] Storage boxes, tanks, logistics distributors, planetary and interstellar logistics
      stations: contents, supply and demand settings, drones and vessels, warpers, charge.
      Tried (`building`, `station`, `distributor`, `box`) (offline: contents, `stock`).
- [ ] Resources: every vein group on every planet with amount left; oil seeps and their rate; gas
      giants' gases; ocean type. Works (`planet`, `ore_patches`) (offline: scanned planets, `resources`).
- [ ] Logistics carriers in flight: drones, vessels, bots, and what each carries and where to.
      Tried (`carriers`).
- [ ] The Dyson spheres and swarms: per star, layers, nodes, frames, shells, sails in orbit and
      their life, power generated, what is still to build; EM rail ejectors and vertical launching
      silos with their targets.
      Works for sails, orbits and power (`dyson`); layers and nodes tried. Not each rocket on its way.
- [ ] The Dark Fog: hives per star, bases on planets with level and threat, relays inbound, fleets
      and units, the planet shields and defenses on our side (turrets, signal towers, planetary
      shield generators, battlefield analysis bases) with ammunition and state.
      Tried (`dark_fog`, `building`).
- [ ] Space and ground units the player commands (mecha fleets and their state).
      Tried (`fleet`).
- [ ] Time: game time and day length per planet, where the sun is, light and night. Missing.
- [ ] Game settings in force: seed, star count, resource multiplier, Dark Fog settings, sandbox.
      Works (`game_state`); the Dark Fog settings tried (`dark_fog`) (offline: `list_saves`).
- [ ] Blueprints: list, read, and what one would cost and need unlocked. Missing (offline:
      `list_blueprints`, `inspect_blueprint`, `stock` with a blueprint).
- [ ] Markers and their text and icons.
      Tried (`marker`).
- [ ] Pictures: the player's screen, and a picture from any camera position on any planet or in
      space, the star map, the planet view, the Dyson sphere editor. Partly (`screenshot` works: the player's screen, and any place on the planet the player is on, from the air): machines further than about 100 m from the mecha aren't drawn, only their icons.

## 2. Building and removing
- [ ] Place any building a player can, at any position and facing, on any planet, the way the
      player does (drones fly the parts from the mecha).
      Partly: `place` and `place_miners` work, finished at once and paid for; `build` tried, by drones or at once. Only on the planet the player is on.
- [ ] Lines: belts with their path (including up and down), sorters between two buildings,
      power lines between poles.
      Works for power (`connect_power`); belts and sorters tried (`belt`, `sorter`).
- [ ] Every placement mode the build tool offers: single, belt drawing, grid snapping, stacking
      on top (labs, storage), repeat placement in a row with spacing.
      Tried (`build`, `put_on`, `belt`); a row is one call for each building.
- [ ] Paste a blueprint at a position and facing on any planet.
      Partly, tried (`paste_blueprint`, with the blueprint's foundation when asked): only on the planet the player is on (offline: blueprints are written for Jeff to paste, `write_blueprint`).
- [ ] Upgrade in place (belts, sorters, smelters, assemblers, the next tier of anything that has
      one), as the upgrade tool does, single or over an area. Partly, untested (`upgrade`): a list, not an area.
- [ ] Foundations and terrain: lay foundations, raise and lower ground, flatten a planet, bury and
      unbury veins, paint foundations with colours.
      Tried (`foundation`, `whole_planet_foundation`).
- [ ] Dismantle a list or an area, with the refund to the mecha as the game gives it. Partly (`dismantle` works): a list, not an area.
- [ ] Belt labels and icon tags on buildings and belts.
      Tried for belts and beacons (`belt_sign`, `marker`); buildings show icons by themselves.
- [ ] Dyson sphere building: add layers, nodes, frames and shells; swarm orbits; colours and paint.
      `sail_orbit` works; the rest tried (`dyson_layer`, `dyson_structure`, `dyson_remove`, `dyson_look`, `dyson_blueprint`, `swarm_orbit`).

## 3. Controlling machines and logistics
- [ ] Recipe of any machine, and proliferator use (extra products or speed). Works (`set_recipe`, on any planet; the `foreman` sprays what it carries).
- [ ] On and off for any machine; generators' on and off and fuel.
      Tried for fuel (`load`). The game has no switch that turns a machine off.
- [ ] Sorter filters and stack size; splitter priority and filters; piler stacking.
      Tried (`sorter_filter`, `splitter`, `station` for the stack size out of a station).
- [ ] Logistics stations: each slot's item, supply or demand (local and remote), limits, drone
      and vessel ranges, minimum loads, warper use, how many drones and vessels; distributors'
      settings.
      Tried (`station`, `set_station_item`, `station_stock`, `station_output`, `distributor`); `logistics_route` exists.
- [ ] Storage boxes: limit bars and filters; tank settings.
      Tried (`box`, `tank`).
- [ ] Move items between the mecha and any box, machine or station, either way, any amount.
      Works on the planet the player is on (`take_from_building`, `put_in_building`); `station_stock` and `load` tried. The `foreman` carries between machines and boxes on every planet.
- [ ] Power: accumulator and energy exchanger modes, ray receivers' photon mode, artificial star
      fuel.
      Works for ray receivers and fuel (`receiver_mode`, the `foreman`); the rest tried (`exchanger`, `load`).
- [ ] EM rail ejectors' and silos' orbit targets. Partly (`sail_orbit` works, with the game's automatic choice of orbit): no silos.
- [ ] Defense: turret targets and modes, signal tower and shield settings, battlefield analysis
      base settings (what it picks up and builds).
      Tried (`turret`, `battle_base`); `supernova` exists.
- [ ] Copy one building's settings onto others, as the game's copy and paste of settings does.
      Tried (`copy_settings`).
- [ ] Traffic monitors and speakers: their settings and alarms.
      Tried (`traffic_monitor`, `speaker`).

## 4. Progression
- [ ] Research: start, queue, reorder, cancel; upgrades (the mecha's and logistics').
      Works for queueing (`queue_research`); taking out, order and pause tried (`research_queue`).
- [ ] Labs: research or production mode, the matrix they make. Works (`set_recipe`).
- [ ] Metadata: what is held, and paying research with it.
      Seeing it tried (`metadata`); spending it exists (`buy_research`, `metadata_to_items`), only when the call says so.
- [ ] The mission: universe matrix points uploaded, the end of the game. Missing.

## 5. The player
- [ ] Move the mecha to any point on any planet, or to a star, and set where it faces.
      Works (`walk_to`, `fly_to`); `teleport`, `fast_travel` and warping to another star exist.
- [ ] Give and take items; drop items.
      Tried (`give_items`, `remove_items`, `litter`).
- [ ] The mecha's equipment and appearance: fuel chamber, warpers, ammunition, fleets; its
      paint and parts.
      Works for fuel (the `foreman`); the rest tried (`put_in_mecha`, `take_from_mecha`, `mecha`, `fleet`). Not its paint or parts, which change only its look.
- [x] Craft in the mecha (the replicator), with the queue. Works (`craft`).
- [ ] Mine by hand (a vein, a tree, a rock). Partly (`mine_by_hand`): veins work; trees and rocks gave nothing in
      the live test, and the repair is untested.
- [ ] Health, shield, energy; respawn.
      Tried (`mecha`); `respawn` exists.

## 6. The session
- [x] Save as a new save; load a save; start a new game. Works (`save_game`, `load_game`, `new_game`).
- [ ] Pause and unpause; game speed where the game allows it. Partly, untested (`pause_game`): no game speed.
- [ ] Sandbox tools where the game has them (instant build, unlock all, item spawn), only in a
      sandbox game.
      Exists (`sandbox`, `fast_travel`, `whole_planet_foundation`, `give_items`, `unlock_research`).
- [ ] On-screen messages and sounds in the game, for when Claude needs Jeff. Partly, untested (`notify`): messages only.
- [ ] Markers: add, change, remove.
      Tried (`build`, `marker`, `dismantle`).
- [ ] The camera and the open view: planet, star map, Dyson sphere editor. Missing.

## 7. The mod itself
- [x] Start a test game with its own mods and saves, and load a save in it. Works (`start-test-game.ps1`: it
      refuses when the game would use the player's own saves or leave too little memory, and nothing
      done in it reaches the player's Steam account or the Milky Way).
- [ ] One generic way to read and set any field or property of any game object by name, and call
      any method, for whatever the dedicated tools don't cover yet. Works (`get_value`, `set_value`, `call_function`; `find_members`
      untested).
- [x] New tools go into the running game without a restart. Works (`reload_tools`).
- [x] A live feed of game events (built, removed, research done, Dark Fog attack, power short)
      instead of polling. Works (`events`: what came after the last number seen, waiting up to 5 minutes for something to happen).
- [ ] Results that say exactly what happened, read after the game has applied it. Missing.
