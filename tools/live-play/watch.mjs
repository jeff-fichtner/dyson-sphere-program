// node tools/live-play/watch.mjs <seconds>: lets the game run for a while, then says in short how it stands.
import { call, sleep } from "./live.mjs";

const before = await call("overview");
await sleep(Number(process.argv[2] ?? 0) * 1000);
const now = await call("overview");
const line = (o) => Object.entries(o).map(([k, v]) => `${k} ${v}`).join(", ");
const names = new Set([...Object.keys(before.stock), ...Object.keys(now.stock)]);
const stock = [...names].map((n) => {
  const change = (now.stock[n] ?? 0) - (before.stock[n] ?? 0);
  return `${n} ${now.stock[n] ?? 0}${change ? ` (${change > 0 ? "+" : ""}${change})` : ""}`;
});
console.log(`hour ${now.hours.toFixed(2)}, planet ${now.planet}, mecha energy ${now.energyPercent.toFixed(0)}%, ${now.boxes} boxes, ${now.freeSlots} free slots`);
console.log("stock:", stock.join(", "));
console.log("carried:", line(now.carried));
console.log("crafting:", now.crafting.map((c) => `${c.count} ${c.recipe}`).join(", ") || "nothing");
console.log("research:", now.research.map((r) => `${r.name} ${r.percent.toFixed(0)}%`).join(", ") || "nothing");
for (const p of now.planets) {
  console.log(`${p.name} (${p.id}):`, line(p.machines));
  console.log("  power:", p.power.join(" | "));
  if (p.darkFog) {
    console.log("  dark fog:", p.darkFog.map((b) => `level ${b.level}, threat ${b.threat}${b.attacking ? ", ATTACKING" : ""}`).join(" | "));
  }
}
if (now.foremanProblem) {
  console.log("FOREMAN:", now.foremanProblem);
}
