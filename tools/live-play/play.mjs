// The small moves of playing, for step scripts: carry, craft, wait, look.
import { call, log, sleep } from "./live.mjs";

/** How many of an item the player carries and the boxes hold. */
export async function have(item) {
  const all = await call("overview");
  return (all.carried[item] ?? 0) + (all.stock[item] ?? 0);
}

/** Mines by hand until there are this many of an ore. */
export async function mineTo(item, count) {
  const missing = count - (await have(item));
  if (missing > 0) {
    log("mined", await call("mine_by_hand", { item, count: missing, seconds: 400 }));
  }
}

/** Crafts by hand and waits until it is done. */
export async function make(item, count) {
  log("making", await call("make", { item, count }));
  await crafted();
}

export async function crafted() {
  while ((await call("overview")).crafting.length > 0) {
    await sleep(1000);
  }
}

/** Queues research and waits until it is done. */
export async function research(...names) {
  await call("queue_research", { names });
  await researched(...names);
}

export async function researched(...names) {
  for (const name of names) {
    while (!(await call("research", { name })).research.done) {
      await sleep(2000);
    }
    log("researched", name);
  }
}

export async function brief() {
  const all = await call("overview");
  delete all.hours;
  log(JSON.stringify(all));
}
