// node tools/live-play/seeds.mjs <how many> <results file>
// Starts a new game for each of a number of random seeds and records, for the home star and every
// star within RANGE light-years, each planet's ore, rare ores and gases, and the stars' types and
// light. Each seed is one line of JSON in the results file, written as soon as it is read, so a
// stopped scan keeps what it found. Starting a game loses the open one: run it in a test game.
import fs from "node:fs";
import { randomInt } from "node:crypto";
import { call, sleep, log } from "./live.mjs";

const RANGE = 8;
const [count, out] = process.argv.slice(2);
if (!count || !out) {
  throw new Error("Usage: seeds.mjs <how many> <results file>");
}

async function scanned(star) {
  await call("call_function", {
    path: "PlanetModelingManager.RequestScanStar",
    arguments: [{ path: `GameMain.galaxy.stars[${star.id - 1}]` }],
  });
  for (let tries = 0; ; tries++) {
    const planets = [];
    for (const p of star.planets) {
      planets.push(await call("planet", { planet: p.id }));
    }
    if (planets.every((p) => p.scanned) || tries === 20) {
      return planets;
    }
    await sleep(500);
  }
}

for (let n = 0; n < Number(count); n++) {
  const seed = randomInt(1, 100_000_000);
  const game = await call("new_game", { seed });
  const stars = (await call("stars", {})).filter((s) => s.lightYears <= RANGE);
  const found = [];
  for (const star of stars) {
    const planets = await scanned(star);
    found.push({
      id: star.id,
      name: star.name,
      type: star.type,
      luminosity: star.luminosity,
      lightYears: star.lightYears,
      planets: planets.map((p) => ({
        id: p.id,
        name: p.name,
        type: p.type,
        scanned: p.scanned,
        ocean: p.ocean,
        ore: Object.fromEntries((p.ore ?? []).map((o) => [o.kind, o.amount])),
        gases: Object.fromEntries((p.gases ?? []).map((g) => [g.item, g.perSecond])),
      })),
    });
  }
  fs.appendFileSync(out, JSON.stringify({ seed, home: game.galaxy.home, stars: found }) + "\n");
  log(`${n + 1}/${count} seed ${seed}: ${found.length} stars within ${RANGE} ly`);
}
