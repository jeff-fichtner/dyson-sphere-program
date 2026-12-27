// Proves that the game a script is about to change is a test game that keeps to itself.
import fs from "node:fs";
import path from "node:path";

const same = (one, other) => path.relative(path.resolve(one), path.resolve(other)) === "";

const isWithin = (folder, file) => {
  const way = path.relative(path.resolve(folder), path.resolve(file));
  return way !== "" && !way.startsWith("..") && !path.isAbsolute(way);
};

/**
 * Throws unless DSP_LIVE_SETTINGS names the settings of a test game with saves of its own inside its own folder, and
 * the game that answers says that nothing of it goes out and that it uses those saves.
 */
export async function proveTestGame() {
  const refuse = (why) => {
    throw new Error(`This changes the open game, so it runs only against a test game, which try-live-tools.ps1 starts: ${why}`);
  };
  const settings = process.env.DSP_LIVE_SETTINGS;
  if (!settings) {
    refuse("DSP_LIVE_SETTINGS names no test game");
  }
  if (!fs.existsSync(settings)) {
    refuse(`${settings} doesn't exist`);
  }
  const live = JSON.parse(fs.readFileSync(settings, "utf8").replace(/^\uFEFF/, ""));
  // <test game's folder>/BepInEx/plugins/dsp-live/live.json
  const folder = path.resolve(path.dirname(settings), "../../..");
  if (fs.existsSync(path.join(folder, "DSPGAME.exe"))) {
    refuse(`${settings} belongs to the player's own game`);
  }
  if (!live.documentsFolder || !isWithin(folder, live.documentsFolder)) {
    refuse(`the game of ${settings} has no saves of its own inside ${folder}`);
  }
  const health = await fetch(`http://127.0.0.1:${live.port}/health`).then(
    (r) => r.json(),
    () => refuse(`no game answers on port ${live.port}`),
  );
  if (health.nothingGoesOut !== true) {
    refuse("the game that answers would report to Steam and the Milky Way");
  }
  const { call } = await import("./live.mjs");
  const { value: saves } = await call("get_value", { path: "GameConfig.gameSaveFolder" });
  if (!saves || !same(saves, path.join(live.documentsFolder, "Dyson Sphere Program/Save"))) {
    refuse("the game that answers keeps its saves elsewhere");
  }
  const { value: account } = await call("get_value", { path: "GameConfig.propertyFolder" });
  if (!account || !same(account, path.join(live.documentsFolder, "Dyson Sphere Program/Property"))) {
    refuse("the game that answers spends the player's metadata");
  }
}
