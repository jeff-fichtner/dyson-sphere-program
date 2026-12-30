# Open items

What only Jeff can do or decide, gathered while the work runs so it doesn't stop for each
question. See [work-queue.md](work-queue.md) for how the work runs.

## Decisions

| # | Decision | Why it's yours | Work done around it |
|---|---|---|---|
| D1 | Put this repo on GitHub (private), and push the branch? (decisions.md Q6) | Creating a remote publishes the code and your blueprints | Commits stay local on `001-blueprint-tools` |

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
| 2026-11-27 | The planner's default machines | Plane Smelter, Assembling Machine Mk.III, Chemical Plant, Oil Refinery, Miniature Particle Collider, Matrix Lab, Fractionator; any can be named per plan | The fastest of each (Negentropy Smelter, Re-composing Assembler, Quantum Chemical Plant, Self-evolution Lab); the first tier; the tier most used in your blueprints |
| 2026-11-27 | Which recipe the planner uses for an item | Mined resources raw; else the game's own main-recipe rule, skipping alternatives picked by name and recipes that use what they make; items with only alternatives are raw when they can be mined (hydrogen), else made (refined oil by plasma refining). Any recipe can be named per plan | Always the game's own rule (it picks reformed refinement for refined oil, which needs refined oil); fewest raw resources, as Satisfactory chose |
| 2026-11-27 | How fractionators are sized | 18 deuterium a minute each: a full Mk.III belt through it, unstacked, with a note | Asking for the belt speed each time |
| 2026-11-27 | Proliferator in plans | One proliferator for the whole plan, sprayed on every input; "extra" falls back to speed where a recipe allows no extra products; fractionators unsprayed | Choosing spray per step; leaving the fallback to the caller |
| 2026-11-27 | Where the builder writes | A new file in an `AI` folder inside the game's blueprint folder, never over a file | Beside the source blueprint; also into the repo's `wip/` (the sync script brings AI blueprints into the repo instead) |
| 2026-11-27 | How building is confirmed | Two steps: `retarget_blueprint` previews and returns an id, `write_blueprint` writes that preview | One call with a write flag |
| 2026-11-27 | How written blueprints are checked | Read back from disk by our code and by the installed game's own blueprint code (loaded from its assembly) before the file is named | Our code only (no tie to the installed game's code) |
| 2026-11-27 | Which blueprint build_plan uses for a step | Your own stretchable row blueprints of the right machine kind (never the AI folder), ranked by fewest warnings, then already on the recipe, then least stretching, then same machine tier | Generating layouts from nothing; asking which template each time |
| 2026-11-27 | How a save's research is read | The header and galaxy by our code; achievements and preferences by the installed game's own code; the unlocked-recipe list by our code. The game's preference reader checks an item filter against its item table, so it is handed an empty one made without engine constructors | Porting the preference reader (500 lines, no tie to the game's code); reading research states (needs more of the history ported) |
| 2026-11-27 | What research_path counts as needed | Every recipe a plan for the item uses with the first machine of each kind (Arc Smelter, Assembling Machine Mk.I and so on), plus the recipes for those machines, and all their prerequisites | Only the item's own recipe; the default (faster) machines, which need more research |
| 2026-11-27 | What "unlocked" means for plans | A recipe in the save's unlocked list; a machine is available when a recipe that makes it is unlocked; the default machine is the fastest available of each kind; an item with no unlocked recipe is taken as an input with the research named; no machine of a needed kind stops the plan by name | Planning handcrafting when no machine is unlocked |
| 2026-11-27 | Where the sync puts blueprints from the game | The game's `AI` folder into `wip/AI` (they are candidates until you adopt them), everything else into `library` at the same path; differing copies and repo-only blueprints are only reported | Everything into `library`; settling differences by the newer copy |
| 2026-11-27 | What retargeting changes besides recipes | Sorter filters move from the old recipe's items to the new one's in order; icons and name follow the new recipe; stations' item slots are left and warned about | Clearing filters that have no counterpart; changing station slots |
| 2026-11-27 | How a save's factories are read | Our own code, ported from the game's readers for the player, the logistics and every factory system, checked by landing on the Dyson sphere block with one entry per star | Calling the game's own code (it builds Unity objects and copies memory through the engine, which can't run outside the game) |
| 2026-11-27 | How planets are named in answers | By id (star number × 100 + planet number, so 102 is the home star's second planet), as `resources` already did | The game's names: they come from regenerating the whole galaxy from its seed (over 2,000 lines of the game's generator to port), and only you could check them in the game |
| 2026-11-27 | What "carried" means in `stock` | The inventory and the logistics package | Also counting the mecha's fuel, warper, ammunition and fleet slots |
| 2026-11-27 | When `whats_built` gives a machine group's share of full speed | Only when the group is the planet's only maker of its main product (otherwise the planet's statistics can't say which group made what); it can pass 1 with proliferator | A share for every group, splitting the planet's output by full speed |
| 2026-11-27 | What `plan_power` plans for | Megawatts you give; with a save it shows the save's power generated and used beside the options | Planning for the save's shortfall on its own (the statistics may count only the power delivered, not what was asked for, so a shortfall could read as none) |
| 2026-12-23 | How a save is edited | Our own code: each editable part read into its values and written back, the rest of the file copied as it is, the copy read back and checked before it gets its name | Writing the whole save from a full model of it (hundreds of parts to keep right for no edit); the game's own writer (it needs the running game) |
| 2026-12-23 | What a changed recipe does with a machine's contents | They go to the inventory, as in the game; the edit is refused when they don't fit | Dropping what doesn't fit on the ground, as the game does |
| 2026-12-24 | How a save gets buildings, loses them, and moves the player | The installed game's own code does it, loaded outside the game: it loads the save, builds with its own checks and saves again. Every edit is held against the same save written by that code without edits | Porting the game's placement, belts, power and traffic to our own code (thousands of lines, and wrong with the next update); through the running game only |
| 2026-12-24 | What an added building costs | Nothing when it stands at once; left planned, its item comes out of the inventory, as in the game | Always paid from the inventory; planned only |
| 2026-12-24 | What happens to what a removed building gives back | It goes to the inventory, and the edit is refused when it doesn't fit, unless it is told to discard | Leaving the rest on the ground, as the game does |

## Revisit after use

Asked again once Jeff has played with the result: did we want it, did it turn out as imagined,
or was what was passed over better? An entry stays until Jeff retires it.

| Since | Decision | Chosen | Passed over | Ask when |
|---|---|---|---|---|
| 2026-12-21 | How much the mod does in Jeff's own games (decisions.md, Q5 and Q39) | Coach and chores, all inside the game; Jeff builds the factory | Coach only; the full foreman | After his first session with it |

## Checked in the game

Jeff pasted all four test blueprints on 2026-11-29 (in save-dark-4, which has the research they
need). All four pasted; they prove the format and the builder's changes, not finished designs.
What he saw set the rules in [blueprint-rules.md](../blueprint-rules.md).

| # | Blueprint | Result |
|---|---|---|
| G1 | `AI test - Motors 12 mk3` | Pastes; too many exits: the source is a general template with 6 belt lines and motors use 4. No belt labels |
| G2 | `AI test - Gears from Circuits 360` | Pastes; works but untidy. No belt labels |
| G3 | `AI test - Gears 8 mk3 (stretched Assembler 2)` | Pastes; same notes (labels, power, completeness) |
| G4 | `AI test - Iron Ingot 9 per row (stretched Iron Ingot 360)` | Good. Stretching dropped the source's 3 belt labels (a bug, fixed separately) |

The four files stay in the game's `AI` folder until Jeff says to remove them.
