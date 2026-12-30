# What a player can do, and which live tool does it

The live tools were gone through against the game's own code (0.10.35, decompiled): every window, build tool,
key and panel that lets a player change something. This is each thing that no tool did, with what
became of it. What the tools already did is in [live-control-checklist.md](live-control-checklist.md).

Each tool calls the function that the game calls for the player, or writes the field that the game's window
writes, and makes the window's checks where the function doesn't, except those that are only about the mouse or an item
in the hand. Costs are the game's own, unless an
argument says otherwise (`instant`).

How each was tried:

- **game**: used in a running test game by the steps of [`try-live-tools.ps1`](../try-live-tools.ps1), which starts one
  on a copy of a save. What it did was read back or seen in a picture; **called** says that only its answer was. A step also
  fails when the game itself reports an error meanwhile.
- **by hand**: used in a running test game, but by no step.
- **test**: an automated test runs the tool in the game's own code on a copy of a real save
  (`tests/Dsp.Real.Tests`).
- **save**: tried by hand the same way: what it changed was read back, and what it must refuse was asked for.
- **read**: written against the game's code and not run yet, because it needs time to pass, the game's
  graphics or the start of a game.

## The four named first

| What a player does | Tool | Tried |
|---|---|---|
| Hears of an attack from the ground or from space, relays and seeds on their way | `events` | game (a hive's attack, a relay and a seed; an attack from the ground, asked for by hand: no step waits for one) |
| Hears of a building off the grid, without power, fuel or ammunition, and of that being over | `events` | test, game (off the grid) |
| Hears of a station that has run dry, or has the item again | `events` | save, game (run dry) |
| Hears of a building built, removed or destroyed, research done, the mecha destroyed or whole again, a vein run out | `events` | game, but the mecha whole again read |
| Waits for the next one | `events` with `wait` and `kinds` | game |
| Lays a belt from place to place, up and down, tilted, from and into buildings | `belt` | test (level, and out of a station), game (the same, by drones and at once), the rest save |
| Puts a sorter between two buildings or belts | `sorter` | test, game |
| Places one building, or one onto another | `build`, `put_on` | test, game |
| Builds orbital collectors above a gas giant's equator | `build` | game |
| Levels ground, lays foundation in a style and colour, buries veins, keeps plants, gives the ground its shape back | `foundation` | test (laying, its cost, the own shape), game (style, colour, the own shape), veins save, plants read |
| Fills the pit of a destroyed Dark Fog base | `foundation` | read |
| Covers a whole planet, or uncovers it (a sandbox button) | `whole_planet_foundation` | test |
| Adds, tilts and removes layers of a Dyson sphere | `dyson_layer` | test, game (adding) |
| Plans nodes, frames and shells, and removes them | `dyson_structure`, `dyson_remove` | test, game (planning), removing save |
| Paints them and changes a shell's style | `dyson_look` | save, game |
| Copies and applies a Dyson blueprint | `dyson_blueprint` | save, game |
| Adds, changes, closes and removes sail orbits, removes their sails | `swarm_orbit` | test, game (adding, tilting, removing), removing sails save |

## Machines and logistics

| What a player does | Tool | Tried |
|---|---|---|
| A station's name, drones, vessels, warpers, refill, charging power, ranges, loads, warp distance, stack size, priority and groups of its routes, orbital collectors, an advanced miner's speed | `station` | test and game (name, drones, drone range), game (routes, taking from orbital collectors), test (loads), the rest save, but mining speed read |
| A station's slot: refuses an item another slot has, as the window does | `set_station_item` | test, game |
| Moves items into and out of a station's slot by hand | `station_stock` | save, game |
| Which item a belt out of a station carries | `station_output`, `belt` with `takes` | test, game (`belt` with `takes`) |
| Routes between two stations, planets or stars | `logistics_route` | game (between two stations: a vessel leaves only once there is one; between planets: added and taken away), between stars read |
| A distributor's item, delivery to the player and other boxes, bots, refill, charging power, held-up items; it guesses the item from the box | `distributor` | save |
| Carriers on their way, with their load | `carriers` | save, game (vessels) |
| Copies one building's settings onto others | `copy_settings` | test, game |
| Extra products or more speed; the alarm of one building | `machine` | save |
| Takes a recipe away; only recipes that the machine can make and that are researched | `set_recipe` | test |
| Takes some of one item out of a storage box | `take_from_building` | test, game |
| A sorter's filter | `sorter_filter` | save |
| A splitter's priorities and filter | `splitter` | save |
| A box's open slots, what slots are kept for, its order | `box` | test, game (open slots) |
| A tank's way in and out | `tank` | save |
| A belt's icon and number; turning a belt round | `belt_sign`, `reverse_belt` | game, `reverse_belt` also test |
| Traffic monitors and speakers | `traffic_monitor`, `speaker` | save |
| Fuel, graviton lenses and ammunition: put in, swapped, taken out | `load` | test |
| An energy exchanger's mode | `exchanger` | save |

## The mecha

| What a player does | Tool | Tried |
|---|---|---|
| Warps to another star | `fly_to` with `warp` | game |
| Comes back after the mecha is destroyed | `respawn` | game (at home, in a sandbox game, where it costs the account nothing) |
| Cancels hand crafting | `cancel_craft` | save |
| Its logistics slots, and items in and out of them | `logistics_slot` | save |
| Sorts the inventory, keeps slots for an item | `arrange_inventory` | save, sorting called in the game |
| Drops items, picks litter up, removes all litter | `litter` | test, game (dropping, removing all) |
| Which spoils are dropped and picked up | `loot` | save |
| Refill switches, shield, construction drones, matrices from the inventory, the burning fuel | `mecha` | test (shield speed, one refill switch), game (shield speed, drones), the rest save |
| Takes things out of the mecha's own slots | `take_from_mecha` | save |
| Builds by hand, without the drones | `build_by_hand` | save |

## Defence

| What a player does | Tool | Tried |
|---|---|---|
| A turret's group, targets and phase | `turret` | save |
| Overloads turrets | `supernova` | game (some turrets and a group, started and stopped), by hand (all of a planet's) |
| A Battlefield Analysis Base's power, drones, fighters and what it picks up | `battle_base` | save |
| Combat mode, and which weapons fire by themselves | `fight` | save, called in the game |
| Throws a bomb; sets off the shield burst | `throw_bomb`, `shield_burst` | game (explosive units at 10, 30 and 60 metres; how near they came down was measured by hand) |
| Fleets: their fighters and formation, launched, sent, called back | `fleet` | save, game (launched, sent to a place, called back) |
| Sees hives, bases, their level and threat, and the rules in force | `dark_fog` | save, game |
| A truce; more or less aggressive | `dark_fog_truce`, `dark_fog_aggressiveness` | game |
| The game's list of warnings, on every planet | `alarms` | save, called in the game |

## Research and metadata

| What a player does | Tool | Tried |
|---|---|---|
| Takes research out of the queue, changes the order, pauses | `research_queue` | test (taking out), the rest save |
| Sees metadata, pays research with it, turns it into items | `metadata`, `buy_research`, `metadata_to_items` | game, with metadata made up for the test game's own account; the refusal to spend unasked also test |

Metadata belongs to the player's account and not to a save, so every tool that can spend it does so
only with `spendMetadata: true`.

## Map, names and markers

| What a player does | Tool | Tried |
|---|---|---|
| Names planets, stars and buildings | `rename`, `name_building` | test, game (a planet), buildings save |
| Notes on planets and stars | `note` | test, game |
| Pins something on the screen, shows the way to it | `pin`, `point_to` | save, game (the way shown; pinning called), to the communicator read |
| Flies to the Dark Fog's communicator and stays beside it | `fly_to` with `communicator` | game |
| Flies to a gas giant and stays above it | `fly_to` | by hand; the steps get there by `fast_travel` |
| Shows where an ore lies | `highlight_ore` | save, called in the game |
| Sets a Holo Beacon | `marker` | test, game |

## Session, sandbox and blueprints

| What a player does | Tool | Tried |
|---|---|---|
| Starts a game with chosen Dark Fog settings and environment damage | `new_game` | game (as a sandbox game; environment damage read) |
| Goes back to the main menu | `main_menu` | game |
| Which goals are shown | `goals` | save |
| Endless energy and soil, spheres that build themselves, instant dismantling and building, an amount of soil | `sandbox` | called in the game (energy, soil, building at once), the rest read |
| Travels to another planet at once | `fast_travel` | game |
| Copies an area into a new blueprint, with its foundation | `save_blueprint` | test, game |
| Pastes a blueprint with its own foundation | `paste_blueprint` with `foundation` | test, game |

## Reachable without a tool of its own

`set_value` and `call_function` reach these as the game's window does. Each is one field or one call
and too rare for a tool:

- One slot of a station kept at its amount (sandbox): `storage[i].keepMode`.
- Boost of launchers, silos and artificial stars (sandbox): `boost` in their pools.
- Sails that never expire (sandbox): `swarm.SetAllSailsEternal`.
- The colour of a sail orbit: `swarm.SetOrbitColor`.
- When the game warns of veins running out: `GameMain.preferences.mineralExhaustionAlertMode`.
- Kills, and the statistics window's power, Dyson and research tabs: `GameMain.data.statistics`.
- Items on a belt: `CargoPath`.

## Not built, and why

- **Switching a machine off**: the game has no such switch.
- **Taking only the products out of a machine**: `take_from_building` takes everything a machine holds, like the game's
  quick take-out. Some of one item comes out of boxes (`take_from_building`) and stations (`station_stock`).
- **Game speed**: the player can't change it.
- **Shooting at one chosen enemy**: the game aims at what is under the mouse. Weapons on auto shoot at what is
  in reach (`fight`), and `fleet` attacks a place.
- **Planting collected plants**: decoration, placed under the mouse.
- **Placing, resizing and removing veins in the sandbox**: done under the mouse. Editing a save does it.
- **Dismantling or upgrading an area or a whole chain**: `buildings` finds the ids by place and kind, and `dismantle` and
  `upgrade` take a list.
- **Clearing the inventory, a set of useful items, everything researched (sandbox)**: `remove_items`, `give_items` and
  `unlock_research` do it by name.
- **Cutting, moving and deleting blueprint files**: that is work on files, for the offline tools. The mod only adds
  new ones.
- **Muting an alert, the item checklist, the chart dashboard, view filters, the mecha's light, the camera**: they change what the
  screen shows and nothing in the game.
- **Language, graphics, sound, keys, achievements, uploads, tutorials, the mecha's paint**: not play.
