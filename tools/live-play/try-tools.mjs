// Tries the live tools in a running test game, one step after another, and writes what each one did:
//   node tools/live-play/try-tools.mjs <results folder> [step name …]
// try-live-tools.ps1 starts the game for it. It changes the open game freely, so it refuses every game but a test game
// that keeps to itself (test-game.mjs).
import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { proveTestGame } from "./test-game.mjs";

const DEPOT = "Depot Mk.I";
const BELT = "Conveyor Belt Mk.I";
const SORTER = "Sorter Mk.I";
const ASSEMBLER = "Assembling Machine Mk.I";

function must(condition, what) {
  if (!condition) {
    throw new Error(what);
  }
}

const text = (value) => JSON.stringify(value);

/** The steps. `time` marks those that need the game to run or its windows; the others also work on a save without the game. */
export function stepsWith({ call, sleep, picture, evidence }) {
  const places = freePlaces(call);
  const place = async () => {
    const next = await places.next();
    must(!next.done, "the planet has no free place left near the player");
    return next.value;
  };
  const build = async (item, latitude, longitude, more = {}) => {
    const answer = await call("build", { item, latitude, longitude, instant: true, ...more });
    must(answer.accepted, text(answer));
    return answer.built[0];
  };
  /** A tower with a turbine beside it. */
  const power = async (latitude, longitude) => {
    await build("Tesla Tower", latitude, longitude);
    await build("Wind Turbine", latitude, longitude + 1.4);
  };
  const refuses = async (tool, args) => {
    let answer;
    try {
      answer = await call(tool, args);
    } catch (error) {
      return error.message;
    }
    throw new Error(`${tool} ${text(args)} should have been refused and answered ${text(answer).slice(0, 200)}`);
  };
  const until = async (what, seconds, ready) => {
    const end = Date.now() + seconds * 1000;
    for (;;) {
      const answer = await ready();
      if (answer) {
        return answer;
      }
      must(Date.now() < end, `${what} didn't happen within ${seconds} seconds`);
      await sleep(1000);
    }
  };
  /** Where the record of events ends now. */
  const nextEvent = async () => {
    let after = 0;
    for (;;) {
      const { events, next } = await call("events", { after });
      if (events.length === 0) {
        return next;
      }
      after = next;
    }
  };
  /** The first event of a kind with these words in it, waited for by the tool itself. */
  const event = async (after, kind, words, seconds = 60) => {
    let from = after;
    return until(`a ${kind} event about "${words}"`, seconds, async () => {
      const page = await call("events", { after: from, kinds: [kind], wait: 10 });
      from = page.next;
      return page.events.find((e) => e.what.includes(words));
    });
  };
  const value = async (path, more = {}) => (await call("get_value", { path, ...more })).value;
  const set = (path, value) => call("set_value", { path, value });
  /** Metadata as another cluster would have earned it: the game doesn't let a save spend its own. The account is the test game's. */
  const giveMetadata = async () => {
    const otherCluster = 1;
    for (let matrix = 6001; matrix <= 6006; matrix++) {
      await call("call_function", { path: "DSPGame.propertySystem.AddItemProduction", arguments: [otherCluster, matrix, 5000] });
    }
  };
  /** The path of the hive at the star the player is at. */
  const hive = async () => {
    const { star } = (await call("game_state")).player;
    const path = `GameMain.data.spaceSector.dfHives[${star.id - 1}]`;
    must((await call("dark_fog", { star: star.id })).hives.length > 0, "the Dark Fog has no hive at this star");
    return path;
  };
  /** Puts one of a hive's ships in space this far from a body, on the side away from the star. */
  const putShip = async (enemy, body, metres) => {
    const at = await value(`${body}.uPos`);
    const { star } = (await call("game_state")).player;
    const sun = await value(`GameMain.galaxy.StarById(${star.id}).uPosition`);
    const away = Math.hypot(at.x - sun.x, at.y - sun.y, at.z - sun.z);
    const further = (from, to) => to + ((to - from) * metres) / away;
    await set(`GameMain.data.spaceSector.enemyPool[${enemy}].pos`, [further(sun.x, at.x), further(sun.y, at.y), further(sun.z, at.z)]);
  };
  /** The sandbox game's first planet, and the planets round its star. */
  const sandbox = async () => {
    must((await call("game_state")).galaxy.sandbox, "sandbox-game has to run first");
    const home = await value("GameMain.galaxy.birthPlanetId");
    const { planets } = (await call("stars", { limit: 100 })).find((s) => s.planets.some((p) => p.id === home));
    return { home, planets };
  };
  const travel = async (planet) => {
    if ((await call("game_state")).player.planet?.id !== planet) {
      const arrived = await call("fast_travel", { planet });
      must(arrived.arrived, text(arrived));
    }
  };
  /** An interstellar station with vessels and full of energy, with 1000 of what it supplies. */
  const chargedStation = async (item, betweenPlanets) => {
    const tower = "Interstellar Logistics Station";
    let id;
    // Stations keep a distance from each other.
    for await (const [latitude, longitude] of freePlaces(call)) {
      if ((await call("build", { item: tower, latitude, longitude, checkOnly: true })).accepted) {
        id = await build(tower, latitude, longitude);
        break;
      }
    }
    must(id, "the planet has no place for a station near the player");
    await call("give_items", { item: "Interstellar Logistics Vessel", count: 5 });
    await call("station", { id, vessels: 5 });
    await call("set_station_item", { id, slot: 0, item, max: 5000, onPlanet: "None", betweenPlanets });
    if (betweenPlanets === "Supply") {
      await call("give_items", { item, count: 1000 });
      await call("station_stock", { id, item, count: 1000 });
    }
    const factory = "GameMain.localPlanet.factory";
    const pool = `${factory}.transport.stationPool[${await value(`${factory}.entityPool[${id}].stationId`)}]`;
    // Charging it takes minutes, and a power plant.
    await set(`${pool}.energy`, await value(`${pool}.energyMax`));
    return id;
  };
  const built = async (seconds = 120) =>
    until("the drones' work", seconds, async () => Object.keys((await call("construction")).waiting).length === 0);

  return [
    {
      name: "belt-by-drones",
      time: true,
      async run() {
        const [latitude, longitude] = await place();
        await call("give_items", { item: BELT, count: 60 });
        const after = await nextEvent();
        const laid = await call("belt", { item: BELT, path: [{ latitude, longitude }, { latitude: latitude + 2, longitude: longitude + 3 }] });
        must(laid.accepted, text(laid));
        await built();
        evidence(await event(after, "built", BELT));
        await picture("belt", latitude, longitude);
      },
    },
    {
      name: "sorter-moves-items",
      time: true,
      async run() {
        const [latitude, longitude] = await place();
        const from = await build(DEPOT, latitude, longitude);
        const to = await build(DEPOT, latitude + 1.6, longitude);
        await power(latitude, longitude + 1.6);
        await call("give_items", { item: "Iron Ore", count: 50 });
        await call("put_in_building", { id: from, item: "Iron Ore", count: 50 });
        const put = await call("sorter", { item: SORTER, from, to, filter: "Iron Ore", instant: true });
        must(put.accepted, text(put));
        await until("ore in the second box", 60, async () => (await call("take_from_building", { id: to, item: "Iron Ore", count: 1 })).taken > 0);
        await picture("sorter", latitude, longitude, { distance: 20, heading: 60 });
      },
    },
    {
      name: "stack-and-copy-settings",
      async run() {
        const [latitude, longitude] = await place();
        const box = await build(DEPOT, latitude, longitude);
        const other = await build(DEPOT, latitude, longitude + 4);
        const stack = await call("put_on", { item: DEPOT, id: box, count: 2, instant: true });
        must(stack.accepted, text(stack));
        await call("box", { id: box, openSlots: 10 });
        await call("copy_settings", { from: box, to: [other] });
        must((await call("box", { id: other })).openSlots === 10, "the setting wasn't copied");
        await picture("stack", latitude, longitude, { distance: 30, tilt: 20 });
      },
    },
    {
      name: "ground",
      async run() {
        const [latitude, longitude] = await place();
        const covered = async () =>
          (await call("save_blueprint", { latitude: latitude - 1, longitude: longitude - 1, toLatitude: latitude + 1, toLongitude: longitude + 5, foundation: true })).foundation;
        // A blueprint needs a building to copy; it stands beside the foundation, which stays where a building is on it.
        await build(DEPOT, latitude, longitude + 4);
        // Foundation of the player's own could lie here.
        await call("foundation", { latitude, longitude: longitude + 2, size: 10, restore: true, instant: true });
        must(!(await covered()), "there is foundation here already, out of the brush's reach");
        const laid = await call("foundation", { latitude, longitude, size: 8, style: 2, colour: 3, instant: true });
        must(laid.done && (await covered()), text(laid));
        await picture("ground-foundation", latitude, longitude);
        const restored = await call("foundation", { latitude, longitude, size: 8, restore: true, instant: true });
        must(restored.done && !(await covered()), text(restored));
        evidence({ laid, restored });
        await picture("ground-own-shape", latitude, longitude);
      },
    },
    {
      name: "station-settings",
      async run() {
        const [latitude, longitude] = await place();
        const id = await build("Interstellar Logistics Station", latitude, longitude);
        await call("give_items", { item: "Logistics Drone", count: 5 });
        await call("set_station_item", { id, slot: 0, item: "Iron Ore", max: 1000, onPlanet: "Supply" });
        const now = await call("station", { id, name: "Try", drones: 5, droneRange: 90 });
        must(now.drones.idle === 5 && now.name === "Try" && now.drones.range === 90, text(now));
        evidence(await refuses("set_station_item", { id, slot: 1, item: "Iron Ore", max: 100, onPlanet: "Supply" }));
        const belt = await call("belt", { item: BELT, path: [{ id }, { latitude: latitude - 5, longitude }], takes: "Iron Ore", instant: true });
        must(belt.accepted, text(belt));
        await call("give_items", { item: "Iron Ore", count: 200 });
        await call("station_stock", { id, item: "Iron Ore", count: 200 });
        await picture("station", latitude, longitude);
      },
    },
    {
      name: "station-runs-dry",
      time: true,
      async run() {
        const stations = (await call("buildings", { item: "Interstellar Logistics Station", limit: 20 })).shown;
        const all = await Promise.all(stations.map((s) => call("station", { id: s.id })));
        const mine = all.find((s) => s.name === "Try");
        must(mine, "station-settings has to run first");
        await sleep(5000);
        const after = await nextEvent();
        const left = (await call("station", { id: mine.id })).items[0].count;
        await call("station_stock", { id: mine.id, item: "Iron Ore", count: -left });
        evidence(await event(after, "station", `${mine.id} on`));
      },
    },
    {
      name: "belt-turned-round",
      async run() {
        const [latitude, longitude] = await place();
        const laid = await call("belt", { item: BELT, path: [{ latitude, longitude }, { latitude: latitude + 2, longitude }], instant: true });
        const piece = laid.built[2];
        const before = (await call("building", { id: piece })).connections;
        await call("reverse_belt", { id: piece });
        const now = (await call("building", { id: piece })).connections;
        must(text(before) !== text(now), text(now));
        await call("belt_sign", { id: piece, icon: "Iron Ore", number: 12 });
        await picture("belt-sign", latitude, longitude, { distance: 20 });
      },
    },
    {
      name: "blueprint-of-an-area",
      async run() {
        const [latitude, longitude] = await place();
        await build(DEPOT, latitude, longitude);
        await build("Tesla Tower", latitude, longitude + 1.5);
        await call("foundation", { latitude, longitude, size: 6, instant: true });
        const copy = await call("save_blueprint", { latitude: latitude - 1, longitude: longitude - 1, toLatitude: latitude + 1, toLongitude: longitude + 3, foundation: true, title: "Try" });
        const [there, east] = await place();
        const pasted = await call("paste_blueprint", { latitude: there, longitude: east, text: copy.text, foundation: copy.foundation, instant: true });
        must(pasted.accepted && pasted.buildings === 2, text(pasted));
        await picture("blueprint", there, east);
      },
    },
    {
      name: "events-of-buildings",
      time: true,
      async run() {
        const [latitude, longitude] = await place();
        const after = await nextEvent();
        const id = await build(ASSEMBLER, latitude, longitude, { recipe: "Gear" });
        evidence(await event(after, "power", "not on a power grid"));
        // The game's own notice of a building shot down, without an enemy to do it.
        await call("call_function", { path: "GameMain.localPlanet.factory.OnKillObject", arguments: [0, id] });
        evidence(await event(after, "destroyed", ""));
        const endless = "2106";
        await call("unlock_research", { names: [endless], withPrerequisites: true });
        evidence(await event(after, "research", "Mecha Core"));
        await call("dismantle", { ids: [id] });
        evidence(await event(after, "removed", ASSEMBLER));
      },
    },
    {
      name: "dyson-sphere",
      time: true,
      async run() {
        await call("unlock_research", { names: ["Dyson Sphere Stress System"], withPrerequisites: true });
        const { layer } = await call("dyson_layer");
        const nodes = [
          { latitude: 0, longitude: 0 },
          { latitude: 0, longitude: 15 },
          { latitude: 13, longitude: 7 },
        ];
        const planned = await call("dyson_structure", { layer, nodes, frames: [[-1, -2], [-2, -3], [-3, -1]], fillShells: true });
        must(planned.refused.length === 0, text(planned));
        evidence(planned);
        await call("dyson_look", { layer, colour: "#ff8800", shellStyle: 2 });
        const code = await call("dyson_blueprint", { kind: "layer", layer });
        const { layer: second } = await call("dyson_layer");
        evidence(await call("dyson_blueprint", { kind: "layer", layer: second, code: code.code }));
        await refuses("dyson_layer", { layer, remove: true });
        await call("call_function", { path: "UIRoot.instance.uiGame.OpenDysonEditor" });
        await sleep(3000);
        await picture("dyson-sphere");
        await call("call_function", { path: "UIRoot.instance.uiGame.ShutDysonEditorImmediately" });
        const { orbit } = await call("swarm_orbit", {});
        const turned = await call("swarm_orbit", { orbit, inclination: 30 });
        must(Math.abs(turned.inclination - 30) < 0.1, text(turned));
        await refuses("swarm_orbit", { orbit, open: false });
        await call("swarm_orbit", { orbit, remove: true });
        await refuses("swarm_orbit", { orbit, inclination: 10 });
      },
    },
    {
      name: "map",
      time: true,
      async run() {
        const { id: planet } = await call("planet");
        const { name } = await call("rename", { planet, name: "" });
        must((await call("rename", { planet, name: "Try" })).name === "Try", "the planet kept its name");
        must((await call("rename", { planet, name: "" })).name === name, "the planet didn't get its own name back");
        must((await call("note", { planet, text: "Mind the gap", reminder: true })).some((n) => n.planet === planet && n.text === "Mind the gap"), "the note wasn't kept");
        await call("pin", { pin: "Show", planet });
        await call("highlight_ore", { ore: "Iron" });
        await call("point_to", { planet });
        await call("call_function", { path: "UIRoot.instance.uiGame.OpenStarmapWithCurrentLocation" });
        await sleep(3000);
        await picture("map-notes");
        await call("call_function", { path: "UIRoot.instance.uiGame.ShutAllFullScreens" });
        await call("point_to");
        const [latitude, longitude] = await place();
        const id = await build("Holo Beacon", latitude, longitude);
        // Without power it shows nothing.
        await power(latitude, longitude + 1.6);
        evidence(await call("marker", { id, name: "Try", word: "HI", icon: "Iron Ore", height: 20, radius: 3, visibility: "LocalPlanet" }));
        await sleep(3000);
        await picture("beacon", latitude, longitude, { distance: 40, tilt: 10 });
      },
    },
    {
      name: "mecha",
      async run() {
        await call("give_items", { item: "Iron Ore", count: 40 });
        const dropped = await call("litter", { item: "Iron Ore", drop: 40 });
        must(dropped.dropped === 40 && dropped.lying["Iron Ore"] >= 40, text(dropped));
        await picture("litter");
        const cleared = await call("litter", { removeAll: true });
        must(!cleared.lying["Iron Ore"], text(cleared));
        evidence(await call("mecha", { drones: false }));
        const working = await call("mecha", { drones: true, shieldSpeed: 3 });
        must(working.drones.working && working.shield.speed === 3, text(working));
        await call("arrange_inventory", { sort: true });
        evidence(await call("logistics_slot"));
        evidence(await call("metadata"));
        evidence(await call("dark_fog"));
        evidence(await call("alarms", { limit: 1 }));
      },
    },
    {
      name: "fleet",
      time: true,
      async run() {
        await call("give_items", { item: "Prototype", count: 12 });
        const seen = await call("fleet", { fleet: 0, fighters: "Prototype" });
        must(seen.ground.fleets[0].fighters.Prototype > 0, text(seen.ground.fleets[0]));
        await call("fleet", { fleet: 0, order: "launch" });
        await sleep(4000);
        const { player } = await call("game_state");
        await call("fleet", { latitude: player.latitude - 5, longitude: player.longitude });
        await sleep(4000);
        // In the player's own view, where the game frames the fleet.
        await picture("fleet");
        await call("fleet", { fleet: 0, order: "recall" });
        await until("the fleet's return", 60, async () => !(await call("fleet")).ground.fleets[0].out);
      },
    },
    {
      name: "fight",
      time: true,
      async run() {
        await call("unlock_research", { names: ["2803"], withPrerequisites: true });
        evidence(await call("fight", { combat: true, laser: true, laserMode: "auto" }));
        evidence(await call("shield_burst", { charge: 40 }));
        await call("fight", { combat: false });
      },
    },
    {
      name: "bombs",
      time: true,
      async run() {
        const { player } = await call("game_state");
        const at = (metres) => ({ latitude: player.latitude + (player.latitude > 0 ? -1 : 1) * (metres / 200) * (180 / Math.PI), longitude: player.longitude });
        await call("give_items", { item: "Explosive Unit", count: 4 });
        await call("put_in_mecha", { item: "Explosive Unit", count: 4 });
        await call("fight", { combat: true });
        let bombs = (await call("fight")).bombs["Explosive Unit"];
        for (const metres of [10, 30, 60]) {
          const thrown = await call("throw_bomb", at(metres));
          must(thrown.lands.metresOff < 5, text(thrown));
          bombs -= 1;
          must((thrown.left["Explosive Unit"] ?? 0) === bombs, text(thrown));
          evidence(thrown);
          await sleep(metres === 30 ? 300 : 1500);
          if (metres === 30) {
            await picture("bomb");
          }
        }
        evidence(await refuses("throw_bomb", at(150)));
        await call("fight", { combat: false });
      },
    },
    {
      name: "supernova",
      time: true,
      async run() {
        const [latitude, longitude] = await place();
        const id = await build("Gauss Turret", latitude, longitude);
        await power(latitude, longitude + 3);
        const refusal = await refuses("supernova", { ids: [id] });
        must(refusal.includes("without ammunition"), refusal);
        await call("give_items", { item: "Magnum Ammo Box", count: 10 });
        await call("load", { ids: [id], item: "Magnum Ammo Box", count: 10 });
        const phase = async () => (await call("turret", { ids: [id] }))[0].supernova;
        evidence(await call("supernova", { ids: [id] }));
        const seen = [await phase()];
        await until("the end of the supernova", 40, async () => {
          const now = await phase();
          if (now !== seen.at(-1)) {
            seen.push(now);
            if (now === "on") {
              await picture("supernova", latitude, longitude, { distance: 20 });
            }
          }
          return now === "off";
        });
        must(text(seen) === text(["charging", "on", "resting", "off"]), text(seen));
        await call("turret", { ids: [id], group: 9 });
        const group = await call("supernova", { group: 9 });
        must(group.supernova.charging > 0, text(group));
        const stopped = await call("supernova", { group: 9, stop: true });
        must(!stopped.supernova.charging, text(stopped));
      },
    },
    {
      name: "vein-runs-out",
      time: true,
      async run() {
        const miner = (await call("buildings", { item: "Mining Machine", limit: 1 })).shown[0];
        must(miner, "the planet has no Mining Machine");
        const factory = "GameMain.localPlanet.factory";
        const number = await value(`${factory}.entityPool[${miner.id}].minerId`);
        const vein = (await value(`${factory}.factorySystem.minerPool[${number}].veins`))[0];
        const after = await nextEvent();
        await set(`${factory}.veinPool[${vein}].amount`, 3);
        evidence(await event(after, "vein", "run out soon"));
        evidence(await event(after, "vein", " ran out: ", 90));
      },
    },
    {
      name: "metadata",
      async run() {
        await giveMetadata();
        const has = async () => (await call("metadata")).has;
        const before = await has();
        evidence(await refuses("metadata_to_items", { item: "Energy Matrix", count: 10 }));
        const taken = await call("metadata_to_items", { item: "Energy Matrix", count: 10, spendMetadata: true });
        evidence(taken);
        await call("metadata_to_items", { item: "", count: 4, spendMetadata: true });
        const after = await has();
        must(after["Energy Matrix"] === before["Energy Matrix"] - 10, text([before, after]));
        must(after["Universe Matrix"] === before["Universe Matrix"] - 4, text([before, after]));
        const { next } = await call("research");
        const cheap = next.find((r) => Object.values(r.cost).every((count) => count < 1000));
        must(cheap, "no research is cheap enough");
        await refuses("buy_research", { name: String(cheap.id) });
        const bought = await call("buy_research", { name: String(cheap.id), spendMetadata: true });
        must(bought.bought, text(bought));
        evidence(bought);
      },
    },
    {
      name: "hive-attacks",
      time: true,
      async run() {
        const at = await hive();
        const after = await nextEvent();
        await set(`${at}.evolve.threat`, await value(`${at}.evolve.maxThreat`));
        evidence(await event(after, "attack", "sends ships"));
        await picture("hive-attacks");
      },
    },
    {
      name: "relay-lands",
      time: true,
      async run() {
        const at = await hive();
        must((await value(`${at}.idleRelayCount`)) > 0, "every relay of the hive is out");
        const relay = `${at}.relays.buffer[${await value(`${at}.idleRelayIds[0]`)}]`;
        const after = await nextEvent();
        must((await call("call_function", { path: `${relay}.TryDispatchFromHive` })).returned, "the relay didn't set out");
        // It leaves its dock, then needs minutes for the way; this puts it near the end of it.
        await until("the relay's departure", 90, async () => (await value(`${relay}.stage`)) === 0);
        // The game gives notice only of a planet with buildings, and the relay may have picked another.
        const planet = (await call("game_state")).player.planet.id;
        await set(`${relay}.targetAstroId`, planet);
        await putShip(await value(`${relay}.enemyId`), `GameMain.galaxy.astrosData[${planet}]`, 35000);
        evidence(await event(after, "attack", "relay station is about to land"));
      },
    },
    {
      name: "seed-arrives",
      time: true,
      async run() {
        const target = await value(`${await hive()}.hiveAstroId`);
        const { star } = (await call("game_state")).player;
        const other = (await call("dark_fog")).hives.find((h) => h.star !== star.id);
        must(other, "the Dark Fog has no hive at another star");
        const from = `GameMain.data.spaceSector.dfHives[${other.star - 1}]`;
        const before = await value(`${from}.tinders.cursor`);
        const after = await nextEvent();
        await call("call_function", { path: `${from}.AddTinderDeferred`, arguments: [0] });
        await until("a new seed", 20, async () => (await value(`${from}.tinders.cursor`)) > before);
        const seed = `${from}.tinders.buffer[${before}]`;
        await call("call_function", { path: `${seed}.DispatchFromHive`, arguments: [{ path: "GameMain.data.spaceSector" }, target] });
        await until("the seed's departure", 60, async () => (await value(`${seed}.stage`)) === 0);
        // Between stars it is under way for an hour; the game gives notice 400 kilometres before the hive.
        await putShip(await value(`${seed}.enemyId`), `GameMain.data.spaceSector.astros[${target - 1000000}]`, 410000);
        evidence(await event(after, "attack", "seed is on its way"));
      },
    },
    {
      name: "save-and-load",
      time: true,
      async run() {
        const before = (await call("buildings")).count;
        await call("save_game", { name: "try-tools" });
        await call("load_game", { name: "try-tools" });
        await sleep(3000);
        const now = (await call("buildings")).count;
        must(now === before, `${before} buildings were saved and ${now} came back`);
      },
    },
    {
      name: "truce",
      time: true,
      async run() {
        await giveMetadata();
        const pay = { pay: "Electromagnetic Matrix", count: 60 };
        if ((await call("game_state")).player.planet) {
          evidence(await refuses("dark_fog_truce", { ...pay, spendMetadata: true }));
        }
        await call("fly_to", { communicator: true, speed: 2000 });
        await until("the arrival at the communicator", 900, async () => {
          const flight = await call("fly_to");
          must(flight.alive, "the mecha was destroyed on the way");
          return flight.beside;
        });
        await refuses("dark_fog_truce", pay);
        const blue = async () => (await call("metadata")).has["Electromagnetic Matrix"];
        const before = await blue();
        const bought = await call("dark_fog_truce", { ...pay, spendMetadata: true });
        must(bought.minutesLeft > 0, text(bought));
        must((await blue()) === before - pay.count, "it cost something else than it said");
        evidence(bought);
        await sleep(60000);
        const { beside, metresLeft } = await call("fly_to");
        must(beside, `the mecha drifted off: ${metresLeft} metres too far`);
        await picture("communicator");
        const ended = await call("dark_fog_truce", { end: true });
        must(ended.minutesLeft === 0, text(ended));
        const more = await call("dark_fog_aggressiveness", { change: "more", spendMetadata: true });
        const less = await call("dark_fog_aggressiveness", { change: "less", spendMetadata: true });
        must(less.aggressiveness === more.was, text([more, less]));
        evidence([more, less]);
      },
    },
    {
      name: "warp",
      time: true,
      async run() {
        await call("unlock_research", { names: ["Drive Engine"], withPrerequisites: true });
        for (let level = 0; level < 5 && (await engine()) < 3; level++) {
          await call("unlock_research", { names: [String(2901 + level)], withPrerequisites: true });
        }
        must((await engine()) >= 3, "no Drive Engine research allows warping");
        await call("give_items", { item: "Space Warper", count: 10 });
        await call("put_in_mecha", { item: "Space Warper", count: 10 });
        const { planet, star } = (await call("game_state")).player;
        const target = (await call("stars", { limit: 3, from: star.id })).find((s) => s.id !== star.id).planets.find((p) => p.type !== "Gas Giant");
        evidence({ from: planet?.name ?? star.name, to: target });
        await call("fly_to", { planet: target.id, warp: true, speed: 1000 });
        let warped = false;
        await until("the landing at another star", 1200, async () => {
          const flight = await call("fly_to");
          warped ||= flight.warping;
          must(flight.alive, "the mecha was destroyed on the way");
          return flight.planet === target.id && !flight.flyingTo;
        });
        must(warped, "it arrived without a warp");
        await picture("after-the-warp");

        async function engine() {
          return (await call("get_value", { path: "GameMain.mainPlayer.mecha.thrusterLevel" })).value;
        }
      },
    },
    {
      name: "sandbox-game",
      time: true,
      async run() {
        await call("new_game", { seed: 12345678, stars: 32, sandbox: true, aggressiveness: "Rampage", startLevel: 3 });
        const fog = await call("dark_fog");
        must(fog.aggressiveness === "Rampage", text(fog));
        const eased = await call("sandbox", { energy: true, soil: true, buildAtOnce: 50 });
        must(eased.energy && eased.soil && eased.buildAtOnce === 50, text(eased));
        const home = (await call("game_state")).player.planet.id;
        const other = (await call("stars", { limit: 1 }))[0].planets.find((p) => p.id !== home && p.type !== "Gas Giant");
        const arrived = await call("fast_travel", { planet: other.id });
        must(arrived.arrived, text(arrived));
        await picture("fast-travel");
      },
    },
    {
      name: "orbital-collectors",
      time: true,
      async run() {
        const { home, planets } = await sandbox();
        const giant = planets.find((p) => p.type === "Gas Giant" || p.type === "Ice Giant");
        must(giant, "the first star has no gas giant");
        await call("unlock_research", { names: ["Interstellar Logistics System", "Gas Giants Exploitation"], withPrerequisites: true });
        await travel(giant.id);
        const { player } = await call("game_state");
        const spot = { item: "Orbital Collector", longitude: player.longitude, instant: true };
        const aside = await call("build", { ...spot, latitude: 10, checkOnly: true });
        must(!aside.accepted && text(aside.objections).includes("BuildInEquator"), text(aside));
        evidence(await refuses("build", { ...spot, item: DEPOT, latitude: 0 }));
        const id = await build(spot.item, 0, spot.longitude);
        const collected = async () => (await call("station", { id })).items;
        await until("the first of what it collects", 60, async () => (await collected()).every((i) => i.count > 0));
        const [first] = await collected();
        evidence(await collected());
        await picture("collector", 0, spot.longitude, { distance: 120, tilt: 30 });
        // Enough for a vessel's load; collecting it takes hours.
        const factory = "GameMain.localPlanet.factory";
        const number = await value(`${factory}.entityPool[${id}].stationId`);
        await set(`${factory}.transport.stationPool[${number}].storage[0].count`, 2000);

        await travel(home);
        const station = await chargedStation(first.item, "Demand");
        await call("station", { id: station, fromCollectors: false });
        await sleep(15000);
        const underWay = async () => (await call("carriers", { id: station })).vessels;
        must((await underWay()).length === 0, text(await underWay()));
        await call("station", { id: station, fromCollectors: true });
        evidence(await until("a vessel to the collector", 60, async () => (await underWay())[0]));
      },
    },
    {
      name: "station-routes",
      time: true,
      async run() {
        const { home, planets } = await sandbox();
        const other = planets.find((p) => p.id !== home && p.type !== "Gas Giant" && p.type !== "Ice Giant");
        await call("unlock_research", { names: ["Interstellar Logistics System"], withPrerequisites: true });
        await travel(home);
        const from = await chargedStation("Iron Ore", "Supply");
        await travel(other.id);
        const to = await chargedStation("Iron Ore", "Demand");
        const settings = [{ id: from, planet: home }, { id: to, planet: other.id }];
        const numbers = [];
        for (const one of settings) {
          numbers.push((await call("station", { ...one, routes: "Designated" })).interstellarNumber);
        }
        const underWay = async () => {
          const all = await Promise.all(settings.map((one) => call("carriers", one)));
          return all.flatMap((one) => one.vessels);
        };
        await sleep(15000);
        must((await underWay()).length === 0, "a vessel left without a route");
        const route = { between: "station", from: numbers[0], to: numbers[1] };
        must((await call("logistics_route", route)).exists, "the route wasn't added");
        evidence(await until("a vessel on the route", 60, async () => (await underWay())[0]));
        must(!(await call("logistics_route", { ...route, remove: true })).exists, "the route wasn't taken away");
        const planetRoute = { between: "planet", from: home, to: other.id, item: "Iron Ore" };
        must((await call("logistics_route", planetRoute)).items.includes("Iron Ore"), "the planets' route wasn't added");
        must((await call("logistics_route", { ...planetRoute, remove: true })).items.length === 0, "the planets' route wasn't taken away");
      },
    },
    {
      name: "death-and-respawn",
      time: true,
      async run() {
        // Coming back costs metadata of the account, except in a sandbox game.
        must((await call("game_state")).galaxy.sandbox, "sandbox-game has to run first");
        const after = await nextEvent();
        await call("call_function", { path: "GameMain.mainPlayer.Kill" });
        evidence(await event(after, "mecha", ""));
        await sleep(6000);
        evidence(await call("respawn"));
        evidence(await call("respawn", { how: "home" }));
        await until("the mecha's return", 60, async () => (await call("mecha")).whole);
        await picture("respawned");
      },
    },
    {
      name: "main-menu",
      time: true,
      async run() {
        await refuses("main_menu");
        await call("main_menu", { leaveUnsaved: true });
        await until("the main menu", 60, async () => (await call("game_state")).open === false);
      },
    },
  ];
}

/** Places near the player with nothing on them, one after the other. */
async function* freePlaces(call) {
  const { player } = await call("game_state");
  for (let ring = 1; ring <= 8; ring++) {
    for (let turn = 0; turn < ring * 6; turn++) {
      const angle = (turn / (ring * 6)) * 2 * Math.PI;
      const latitude = Math.max(-50, Math.min(50, player.latitude + 8 * ring * Math.sin(angle)));
      const longitude = player.longitude + (8 * ring * Math.cos(angle)) / Math.cos((latitude * Math.PI) / 180);
      const near = await call("buildings", { latitude, longitude, within: 24, limit: 1 });
      if (near.shown.length > 0) {
        continue;
      }
      const checks = [
        [latitude, longitude],
        [latitude, longitude + 4],
        [latitude + 2, longitude],
      ];
      let fits = true;
      for (const [north, east] of checks) {
        fits &&= (await call("build", { item: DEPOT, latitude: north, longitude: east, checkOnly: true })).accepted;
      }
      if (fits) {
        yield [latitude, longitude];
      }
    }
  }
}

/**
 * Gives a function that tells the errors the game has written to its log since it was last asked: what the game shows
 * its red box for, in the game's own words or with the error's name in front.
 */
export function errorsIn(log) {
  let seen = 0;
  return () => {
    const all = fs.readFileSync(log);
    // A line that is still being written is read next time.
    const end = all.lastIndexOf("\n") + 1;
    const lines = all.subarray(seen, end).toString("utf8").split(/\r?\n/);
    seen = end;
    // The game shows no error that has an input field anywhere in its stack.
    const stackAfter = (i) => {
      const from = lines.slice(i + 1);
      const stop = from.findIndex((l) => l.trim() === "");
      return from.slice(0, stop < 0 ? undefined : stop).join(" ");
    };
    return lines.flatMap((line, i) => {
      const isError = /^(?:[\w.+`]+)?Exception(?::|$)|The game errored in frame|[\w.]+Exception: /.test(line) && !line.startsWith("  at ");
      const told = `${line} ${lines[i + 1] ?? ""}`;
      return isError && !/InputField|\[DoNotAlert\]/.test(`${line} ${stackAfter(i)}`) ? [told.replace(/frame \[\d+\]/, "a frame").replace(/\s+/g, " ").slice(0, 300)] : [];
    });
  };
}

async function main() {
  const [folder, ...only] = process.argv.slice(2);
  must(folder, "name a folder for the results");
  await proveTestGame();
  const { call, sleep, log } = await import("./live.mjs");
  fs.mkdirSync(folder, { recursive: true });
  const results = [];
  const gameErrors = errorsIn(path.join(path.dirname(process.env.DSP_LIVE_SETTINGS), "../../../unity.log"));
  let current;
  const picture = async (name, latitude, longitude, view = {}) => {
    if (latitude === undefined && (await call("get_value", { path: "UIRoot.instance.uiGame.researchResultTip.active" })).value) {
      // The notice of a finished research stays open over everything until it is closed.
      await call("call_function", { path: "UIRoot.instance.uiGame.researchResultTip._Close" });
    }
    const { picture: bytes } = await call("screenshot", latitude === undefined ? {} : { latitude, longitude, worldOnly: true, ...view });
    const file = `${name}.jpg`;
    fs.writeFileSync(path.join(folder, file), bytes);
    current.pictures.push(file);
  };
  const steps = stepsWith({ call, sleep, picture, evidence: (what) => current.evidence.push(what) });
  for (const name of only) {
    must(steps.some((s) => s.name === name), `there is no step ${name}; there are ${steps.map((s) => s.name).join(", ")}`);
  }
  let ticksBefore = 0;
  /** Failures of the simulation since last asked. The game stops writing them after 100 frames, but goes on counting; a loaded game counts from 0. */
  const failedTicks = async () => {
    if (!(await call("game_state")).open) {
      // The main menu has no simulation.
      ticksBefore = 0;
      return 0;
    }
    const now = (await call("get_value", { path: "GameMain.logic.threadController.threadManager.totalErrorCount" })).value;
    const more = now < ticksBefore ? now : now - ticksBefore;
    ticksBefore = now;
    return more;
  };
  await failedTicks();
  const earlier = gameErrors();
  if (earlier.length > 0) {
    log("before the first step the game wrote:", [...new Set(earlier)].join("; "));
    // Its red box would lie over the pictures.
    await call("call_function", { path: "UIFatalErrorTip.ClearError" });
  }
  for (const step of steps.filter((s) => only.length === 0 || only.includes(s.name))) {
    current = { step: step.name, works: false, pictures: [], evidence: [] };
    results.push(current);
    try {
      await step.run();
      await sleep(500);
      current.works = true;
    } catch (error) {
      current.problem = error.message;
    }
    const errors = gameErrors();
    let inTicks = 0;
    let answers = true;
    try {
      inTicks = await failedTicks();
      if (errors.length > 0 || inTicks > 0) {
        // Its red box would lie over the next pictures.
        await call("call_function", { path: "UIFatalErrorTip.ClearError" });
      }
    } catch (error) {
      answers = false;
      current.works = false;
      current.problem = [current.problem, `the game no longer answers: ${error.message}`].filter(Boolean).join("; ");
    }
    if (errors.length > 0 || inTicks > 0) {
      current.works = false;
      current.problem = [current.problem, `the game itself failed: ${[...new Set(errors)].join("; ")} (${inTicks} times in its simulation)`].filter(Boolean).join("; ");
    }
    log(current.works ? "works " : "FAILED", step.name, current.problem ?? "");
    fs.writeFileSync(path.join(folder, "results.json"), JSON.stringify(results, null, 2));
    if (!answers) {
      break;
    }
  }
  const failed = results.filter((r) => !r.works);
  log(`${results.length - failed.length} of ${results.length} steps work; ${path.join(folder, "results.json")} has the evidence`);
  process.exitCode = failed.length > 0 ? 1 : 0;
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  await main();
}
