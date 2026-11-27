# Open items

What only Jeff can do or decide, gathered while the work runs so it doesn't stop for each
question. See [work-queue.md](work-queue.md) for how the work runs.

## Decisions

| # | Decision | Why it's yours | Work done around it |
|---|---|---|---|
| D1 | Put this repo on GitHub (private), and push the branch? (decisions.md Q6) | Creating a remote publishes the code and your blueprints | Commits stay local on `001-blueprint-tools` |
| D2 | Register the server with Claude Code at user scope | It changes your Claude Code config on this machine | The README gives the command; the end-to-end test runs the server directly |

## Decided without you

Revisit any of these; each names what was passed over.

| Date | Decision | Chosen | Passed over |
|---|---|---|---|
| 2026-11-26 | Where the game's data comes from | Read from the installed game's own asset files and English locale files by a tool in the repo, cached per game build | A community dataset (faster to start, lags game updates); a mod dumping the data (needs a mod loader installed first) |
| 2026-11-26 | When game data is extracted | By the server, the first time it needs data for the installed build | A separate command to run after each game update |
| 2026-11-26 | Where extracted game data lives | `data/` in the repo, not committed | Committed (diffs between game builds, but the game's data in git); a folder outside the repo |
| 2026-11-26 | Unity's class layout file the extractor needs | Committed beside the extractor (`classdata.tpk`, 290 KB, from the UABEA v8 release) | Downloaded on first run; a setting pointing at it |
| 2026-11-26 | The repo's blueprint library | Imported all 180 files from the game's blueprint folder as the master copies, as the README already said | Importing only chosen ones |
| 2026-11-26 | How blueprints are read and written | Own C# code ported from the game's format, tested against every library blueprint | Calling the game's own code from the install at run time (exact, but ties the tools to an installed game) |
| 2026-11-26 | Where the code lives | One solution: `src/` (Core, Extract, Mcp), `tests/` | Satisfactory's `mcp/` and `tools/` split |

## Waiting on you in the game

None yet.
