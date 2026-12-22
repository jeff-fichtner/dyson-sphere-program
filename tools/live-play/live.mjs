// Client for the live control inside the running game. The address and the token come from the
// mod's own settings file: the one named by DSP_LIVE_SETTINGS (a test game's), else the one in the
// game's folder, found through DSP_INSTALL in .env.
import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "../..");
const line = fs
  .readFileSync(path.join(root, ".env"), "utf8")
  .split(/\r?\n/)
  .find((l) => l.startsWith("DSP_INSTALL="));
if (!line) {
  throw new Error("DSP_INSTALL is not set in .env");
}
const install = line.slice("DSP_INSTALL=".length).replace(/^["']|["']$/g, "");
const settings = process.env.DSP_LIVE_SETTINGS ?? path.join(install, "BepInEx/plugins/dsp-live/live.json");
if (!fs.existsSync(settings)) {
  throw new Error(`The live control's settings file ${settings} does not exist`);
}
const live = JSON.parse(fs.readFileSync(settings, "utf8").replace(/^\uFEFF/, ""));

/** Calls one live tool; a tool's error is thrown. Pictures come back as { picture: Buffer }. */
export async function call(name, args = {}) {
  const response = await fetch(`http://127.0.0.1:${live.port}/mcp`, {
    method: "POST",
    headers: {
      "content-type": "application/json",
      accept: "application/json, text/event-stream",
      authorization: `Bearer ${live.token}`,
    },
    body: JSON.stringify({ jsonrpc: "2.0", id: 1, method: "tools/call", params: { name, arguments: args } }),
  });
  const answer = await response.json();
  if (answer.error) {
    throw new Error(`${name}: ${answer.error.message}`);
  }
  const image = answer.result.content.find((c) => c.type === "image");
  if (image) {
    return { picture: Buffer.from(image.data, "base64") };
  }
  const text = answer.result.content.map((c) => c.text).join("\n");
  if (answer.result.isError) {
    throw new Error(`${name}: ${text}`);
  }
  try {
    return JSON.parse(text);
  } catch {
    return text;
  }
}

export const sleep = (ms) => new Promise((done) => setTimeout(done, ms));

export function log(...what) {
  const shown = what.map((w) => (typeof w === "string" ? w : JSON.stringify(w)));
  console.log(new Date().toTimeString().slice(0, 8), ...shown);
}
