// Changes the growth plan: node tools/live-play/plan.mjs <plan.json> '<javascript that changes "plan">'
// The change also has b(name, recipe, item, count, at) to set a group's count, adding the group when it is new.
import fs from "node:fs";

const [file, change] = process.argv.slice(2);
const plan = JSON.parse(fs.readFileSync(file, "utf8"));

/** Sets how many machines make something; a new group goes in at a place in the order, last when left out. */
function b(name, recipe, item, count, { at, before, ...more } = {}) {
  const same = plan.build.find((g) => g.name === name && g.at === at && g.item === item && g.planet === more.planet);
  if (same) {
    same.count = count;
    return;
  }
  const group = { name, recipe, item, count, at, ...more };
  const index = before ? plan.build.findIndex((g) => g.name === before) : -1;
  plan.build.splice(index < 0 ? plan.build.length : index, 0, group);
}

new Function("plan", "b", change)(plan, b);

const lines = Object.entries(plan).map(([key, value]) => {
  if (key === "build") {
    return `  "build": [\n${value.map((g) => `    ${JSON.stringify(g)}`).join(",\n")}\n  ]`;
  }
  if (key === "sites") {
    return `  "sites": {\n${Object.entries(value).map(([n, s]) => `    ${JSON.stringify(n)}: ${JSON.stringify(s)}`).join(",\n")}\n  }`;
  }
  return `  ${JSON.stringify(key)}: ${JSON.stringify(value)}`;
});
fs.writeFileSync(file, `{\n${lines.join(",\n")}\n}\n`);
