// node tools/live-play/cli.mjs <tool> [json arguments] [most characters] [picture file]
import fs from "node:fs";
import { call } from "./live.mjs";

const [tool, args = "{}", most = "3000"] = process.argv.slice(2);
const answer = await call(tool, JSON.parse(args));
if (answer.picture) {
  const file = process.argv[5] ?? `shot-${Date.now()}.jpg`;
  fs.writeFileSync(file, answer.picture);
  console.log(file);
} else {
  console.log((typeof answer === "string" ? answer : JSON.stringify(answer)).slice(0, Number(most)));
}
