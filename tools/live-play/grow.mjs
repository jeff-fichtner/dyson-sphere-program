// Grows the factory towards a plan: node tools/live-play/grow.mjs <plan.json>
// The plan is read again every round, so it can be changed while this runs. What can't be built yet,
// for want of research or of the machine itself, waits; everything placed is paid for by the live control.
import fs from "node:fs";
import { call, log, sleep } from "./live.mjs";

const ROUND_MS = 4000;
const recipes = new Map();
const problems = new Map();
/** Groups whose site has no room left, and when that was found: they are tried again after a while. */
const full = new Map();
const FULL_MS = 300_000;
let settings = "";

const read = () => JSON.parse(fs.readFileSync(process.argv[2], "utf8"));

/** Whether research has opened a recipe; machines must never be set to one that it hasn't. */
async function open(recipe) {
  if (recipes.get(recipe) !== true) {
    const id = (await call("get_value", { path: `GameMain.data.history.RecipeUnlocked(${recipe})` })).value;
    recipes.set(recipe, id);
  }
  return recipes.get(recipe);
}

/** Says something once, and again only when it changes. */
function say(key, what) {
  const text = JSON.stringify(what);
  if (problems.get(key) !== text) {
    problems.set(key, text);
    log(key, what);
  }
}

const counts = (planet) => Object.fromEntries(Object.entries(planet?.machines ?? {}).map(([k, v]) => [k, Number(v.split(" of ")[1])]));

/** The whole factory, after making sure the foreman works with the settings of the plan: a reloaded mod forgets them. */
async function look(plan) {
  const all = await call("overview");
  const { limits, keep, defaultLimit, fuels, ammo, research, first, spray, sprayed } = plan;
  const wanted = JSON.stringify([limits, keep, defaultLimit, fuels, ammo, research, first, spray, sprayed]);
  if (wanted !== settings || !all.foremanWorking) {
    await call("foreman", { working: true, limits, keep, defaultLimit, fuels, ammo, research, first, spray, sprayed });
    settings = wanted;
    log("settings sent");
  }
  return all;
}

async function round(plan) {
  let all = await look(plan);
  if (all.foremanProblem) {
    say("foreman", all.foremanProblem);
  }
  const here = all.planet;
  const planet = all.planets.find((p) => p.id === here);
  const has = (item) => (all.stock[item] ?? 0) + (all.carried[item] ?? 0);
  const standing = counts(planet);
  const buildings = (await call("buildings", { planet: here })).kinds;
  const dark = (await call("buildings", { planet: here, problems: true, limit: 100 })).shown.filter((b) => b.problem === "not connected to power").map((b) => b.id);
  if (dark.length > 0 && has("Tesla Tower") > 0) {
    const connected = await call("connect_power", { ids: dark });
    say("connecting", { buildings: dark.length, towers: connected.towers, stopped: connected.stopped });
  }
  if (standing["lab with nothing to do"] > 0) {
    // A lab set to research while nothing is being researched forgets it.
    const labs = (await call("buildings", { item: "Matrix Lab", planet: here, limit: 500 })).shown;
    const idle = labs.filter((l) => !l.recipe && !l.researching).map((l) => l.id);
    if (idle.length > 0 && all.research.length > 0) {
      await call("set_recipe", { ids: idle, recipe: "research" });
    }
  }
  for (const group of plan.build) {
    if ((group.planet ?? plan.home) !== here) {
      continue;
    }
    const key = JSON.stringify(group);
    if (Date.now() - (full.get(key) ?? 0) < FULL_MS) {
      continue;
    }
    const site = plan.sites[group.at ?? "works"];
    const name = group.ore ? `mining ${group.ore}` : (group.name ?? group.item);
    if (group.grid) {
      // Generators: as many as the grid that has consumers asks for, with some to spare.
      const grid = (await call("power", { planet: here })).grids.reduce((a, b) => (a.neededMW > b.neededMW ? a : b), { neededMW: 0, capacityMW: 0 });
      if (grid.capacityMW > grid.neededMW * group.spare + 0.5 || (buildings[group.item] ?? 0) >= group.most) {
        continue;
      }
      if (has(group.item) === 0) {
        say(name, `short of power: ${grid.capacityMW} of ${grid.neededMW} MW, and no ${group.item}`);
        continue;
      }
      const built = await call("place", { item: group.item, count: Math.min(has(group.item), group.step ?? 10), ...site });
      say(name, { built: built.built.length, stopped: built.stopped });
      all = await look(plan);
      continue;
    }
    let missing;
    if (group.ore || group.near) {
      const near = (await call("buildings", { item: group.item, latitude: site.latitude, longitude: site.longitude, within: site.within, limit: 1 })).count;
      missing = group.count - near;
    } else if (group.recipe || group.name === "research") {
      if (group.recipe && !(await open(group.recipe))) {
        continue;
      }
      missing = group.count - (standing[group.name] ?? 0);
    } else {
      missing = group.count - (buildings[group.item] ?? 0);
    }
    const can = Math.min(missing, has(group.item));
    if (can <= 0) {
      continue;
    }
    const built = group.ore
      ? await call("place_miners", { ore: group.ore, count: can, miner: group.item, ...site })
      : await call("place", { item: group.item, count: can, recipe: group.recipe?.toString(), ...site });
    if (group.name === "research" && built.built.length > 0) {
      await call("set_recipe", { ids: built.built, recipe: "research" });
    }
    if (group.item === "EM-Rail Ejector" && built.built.length > 0) {
      await call("sail_orbit", { orbit: 1, ejectors: built.built });
    }
    if (built.stopped?.startsWith("no ")) {
      full.set(key, Date.now());
    }
    say(name, { built: built.built.length, veins: built.veins, towers: built.towers, stopped: built.stopped });
    all = await look(plan);
  }
}

for (;;) {
  try {
    await round(read());
  } catch (e) {
    say("round failed", e.message);
  }
  await sleep(ROUND_MS);
}
