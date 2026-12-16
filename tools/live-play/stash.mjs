// node tools/live-play/stash.mjs: puts what the player carries into the storage boxes, except fuel for the mecha.
import { call, log } from "./live.mjs";

const { carried } = await call("overview");
const { shown } = await call("buildings", { item: "Depot Mk.I", limit: 50 });
for (const [item, count] of Object.entries(carried)) {
  let left = count;
  for (const box of shown) {
    if (left <= 0) {
      break;
    }
    left -= (await call("put_in_building", { id: box.id, item, count: left })).moved;
  }
  log(`${item} ${count - left} of ${count}`);
}
