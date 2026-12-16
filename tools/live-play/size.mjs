// node tools/live-play/size.mjs '{"Electromagnetic Matrix":240,"Structure Matrix":120}' [assembler speed] [game data file]:
// how many machines each recipe needs to make that much per minute, and what must be mined.
import fs from "node:fs";

const [target, speed = "0.75", file = "data/game-0.10.35.29659.json"] = process.argv.slice(2);
const data = JSON.parse(fs.readFileSync(file, "utf8"));
const name = Object.fromEntries(data.items.map((i) => [i.id, i.name]));
const chosen = [1, 2, 3, 4, 5, 6, 9, 11, 12, 17, 18, 23, 24, 25, 26, 27, 28, 30, 31, 33, 36, 37, 38, 40, 50, 51, 52, 53, 55, 57, 59, 60, 63, 65, 66, 68, 70, 74, 75, 97, 98, 99, 101, 102, 103, 104];
const recipes = new Map(data.recipes.filter((r) => chosen.includes(r.id)).map((r) => [name[r.outputs[0].item], r]));
const need = {};
const runs = {};
const want = (item, perMinute) => {
  need[item] = (need[item] ?? 0) + perMinute;
  const recipe = recipes.get(item);
  if (!recipe) {
    return;
  }
  const crafts = perMinute / recipe.outputs[0].count;
  runs[item] = (runs[item] ?? 0) + crafts;
  for (const input of recipe.inputs) {
    want(name[input.item], input.count * crafts);
  }
};
for (const [item, perMinute] of Object.entries(JSON.parse(target))) {
  want(item, perMinute);
}
// Refining gives 2 refined oil and 1 hydrogen; cracking turns 1 refined oil into 1 hydrogen and 1 graphite.
const refined = need["Refined Oil"] ?? 0;
const hydrogen = need.Hydrogen ?? 0;
const refining = Math.max((refined + hydrogen) / 3, refined / 2);
const cracking = Math.max(hydrogen - refining, 0);
const spared = Math.min(cracking, runs["Energetic Graphite"] ?? 0);
runs["Energetic Graphite"] -= spared;
need.Coal -= 2 * spared;
need["Crude Oil"] = 2 * refining;
const factor = { Smelt: 1, Assemble: Number(speed), Chemical: 1, Refine: 1, Research: 1, Particle: 1 };
const machines = (item, crafts, seconds, type) => console.log(`${String(Math.ceil((crafts * seconds) / 60 / (factor[type] ?? 1))).padStart(4)} ${item} (${type}), ${Math.round(need[item] ?? 0)}/min`);
for (const [item, crafts] of Object.entries(runs)) {
  const recipe = recipes.get(item);
  machines(item, crafts, recipe.seconds, item.endsWith("Matrix") ? "Research" : recipe.type);
}
machines("Plasma Refining", refining, 4, "Refine");
machines("X-ray Cracking", cracking, 4, "Refine");
console.log("mined per minute:", Object.entries(need).filter(([item]) => !recipes.has(item) && !["Refined Oil", "Hydrogen"].includes(item)).map(([item, n]) => `${item} ${Math.round(n)}`).join(", "));
