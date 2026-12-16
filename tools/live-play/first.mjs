// node tools/live-play/first.mjs <tech> [...]: puts research at the front of the queue, in this order.
// What a research costs that labs don't take (coal, engines…) is fetched from the boxes for the mecha's own lab.
import { call, log } from "./live.mjs";

const wanted = [];
for (const name of process.argv.slice(2)) {
  const { research, cost } = await call("research", { name });
  if (research.done) {
    log(research.name, "is done");
    continue;
  }
  wanted.push(String(research.id));
  for (const [item, count] of Object.entries(cost).filter(([item]) => !item.endsWith("Matrix"))) {
    const boxes = (await call("buildings", { item: "Depot Mk.I", limit: 100 })).shown;
    let missing = count - ((await call("inventory")).items[item] ?? 0);
    for (const box of boxes) {
      if (missing > 0) {
        missing -= (await call("take_from_building", { id: box.id, item, count: missing })).taken;
      }
    }
    log(item, missing > 0 ? `${missing} short` : "carried");
  }
}
const { queue } = await call("research");
for (let i = queue.length - 1; i >= 0; i--) {
  await call("call_function", { path: "GameMain.data.history.RemoveTechInQueue", arguments: [i] });
}
const rest = queue.map((q) => String(q.id)).filter((id) => !wanted.includes(id));
await call("queue_research", { names: [...wanted, ...rest] });
log((await call("research")).queue.map((q) => q.name));
