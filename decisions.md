# Decisions

Choices for this repo. Every question under **Open** was answered for Satisfactory (in its
`decisions.md`, constitution, and the advisor and builder specs), and every one is open again
here. Satisfactory's answer is shown for reference only. It is not a default.

When a question is answered, move it to **Decided** with the date, what was chosen, and
what was passed over.

## Open

### The AI and the player

| # | Question | Satisfactory's answer (reference only) |
|---|---|---|
| Q1 | What counts as the end of the run? | Launching the space elevator's final phase |
| Q2 | Does the AI get a body in the game (a bot), or does it only build? | No body: the AI builds, it doesn't walk around. Passed over: a visible companion character |

### The repo and the stack

| # | Question | Satisfactory's answer (reference only) |
|---|---|---|
| Q6 | Repo visibility | Private now, public once it builds something; check imported work first |
| Q8 | How saves and blueprints are read and written | A community parser library (`@etothepii/satisfactory-file-parser`) |
| Q9 | Where item, recipe and research data come from | The game's own data export shipped in the install, not wikis or calculators |
| Q10 | Where world data (every resource spot) comes from | Extracted from the installed game by a tool in the repo, one file per game build |
| Q12 | How blueprints fit together | Start from the existing in-game blueprints and standardize later. Passed over: a standard grid of same-size blocks from the start; custom builds per product |

### Reading the game (the advisor)

| # | Question | Satisfactory's answer (reference only) |
|---|---|---|
| Q13 | When several recipes make an item, how does a plan choose? | By goal: fewest raw resources by default; fewest machines or least power on request |
| Q14 | Which recipes does a plan use by default? | Every recipe; only the save's unlocked ones when asked |
| Q15 | Does the AI know content the player hasn't unlocked? | Yes: the whole game, with costs and prerequisites |
| Q16 | Does it understand what installed mods add? | Yes: base game plus installed mods, labelled by mod |
| Q17 | Does it know every resource spot in the world, or only tapped ones? | Every one, with type, purity, and tapped or free |
| Q18 | Does it know what the player holds? | Yes: storage, inventory, the dimensional depot, deliveries |
| Q19 | While you play, does it move to the newest save on its own? | Yes: the newest save of the same session; each answer names its save |
| Q20 | Does it flag belts too slow for what's meant to flow through them? | Yes, and pipes too |
| Q21 | Power: totals, or grid by grid? | Grid by grid, with how close each is to tripping |
| Q22 | What does the map show? | Everything placed, in categories that can be shown or hidden |
| Q23 | How does the map handle builds stacked in height? | Top views limited to one floor or height range, plus side views |
| Q24 | Does it understand vehicle and long-distance logistics? | Yes: routes, stations, cargo, estimated rate per minute |
| Q25 | Does it know where the uncollected pickups are? | Yes: every collectible, on the map and searchable by distance |
| Q26 | Does blueprint search cover the game's folders, the repo's library, or both? | Both, marking where each blueprint lives |
| Q27 | When picking a blueprint, scores or just facts? | Facts plus three scores: output per foundation, machine capacity left unused, build cost per unit of output |
| Q28 | Where are free resource spots marked? | On the AI's map images; markers in the game's own map wait for a later stage |
| Q29 | Is turning a goal into a build plan part of the first stage? | No: it is the next feature |
| Q30 | How does a past run become the model build order? | The first stage compares two saves; a later one walks the whole save history |
| Q31 | In what order do the first stage's abilities arrive? | By game stage: early game first (including starting loot and coupon sinks), then mid game (fluids, vehicles, side views), late game (trains, nuclear), mods last |
| Q32 | What build style does planning start from? | The style of the user's latest run: stage-by-stage vertical builds, good-looking and optimized from the start, drawn from blueprints, with local resources as options rather than rules |

### Building (the builder)

| # | Question | Satisfactory's answer (reference only) |
|---|---|---|
| Q33 | When something isn't unlocked, or the player lacks the materials? | Build only what is unlocked; take the cost from what the player holds; say what is missing |
| Q34 | Which buildings does the builder handle first? | What the run uses, as it reaches it: everything through Tier 2 first, then tier by tier |
| Q35 | How is a row of machines fed? | One belt past every machine, a splitter at each input, outputs joined through mergers |
| Q36 | How much structure does a build get, and how does it look? | Every structural piece the save has unlocked (walls, roofs), gaps where belts pass; storeys in whole walls clearing the tallest machine, a flat roof only when asked |
| Q37 | Where does power for a new line come from? | Connect to existing power and add generators beside the existing ones when short; later, a power plant sized ahead for the factory |

### New in Dyson Sphere Program

These have no Satisfactory counterpart.

| # | Question |
|---|---|
| Q38 | Does the AI work across planets and star systems, or one planet at a time? |
| Q40 | Does the AI plan the Dyson swarms and spheres themselves? |

## Decided

| Date | Decision | Chosen | Passed over |
|---|---|---|---|
| 2026-11-26 | Q3, Q4: which stage comes first, and how the AI builds | Blueprints first: Claude reads the blueprints and the game's recipes, plans production, and builds by writing new blueprints you paste in the game. Reading saves comes after | Reading the game first, as in Satisfactory (saves, then building) |
| 2026-11-26 | Q7: language and runtime | C# throughout, on .NET 10: the game is C#, a mod has to be, and the game's own code shows the exact formats | C#, reviewed later; a TypeScript server like Satisfactory's with C# only for a mod |
| 2026-11-26 | How the first stretch of work is run | Built directly, without Spec Kit, with tests and a green check gate; Spec Kit once a feature is big enough to need it | Spec Kit as usual (spec, plan, tasks, then build) |
| 2026-11-29 | What the advisor's "best" means | The fastest path to a finish line Jeff names; whenever the game's state changes, it plans again from where he is. The plan is built in sections along a normal playthrough, starting from a new game; the first section is the opening, through blue and red science fully automated | Always pushing to the next color of science with no finish line; one plan from a new game all the way to mission complete |
| 2026-11-29 | Handcraft or automate | The race decides: for each item, whichever way reaches the finish line sooner, counting the time to make and place a line's machines against the mecha's crafting time | A fixed rule (handcraft one-off buildings, automate anything needed nonstop or by the hundreds) |
| 2026-11-29 | Where to build | Planned from the start: once there's a save of the new game, the plan places each line by the real ore positions on the home planet, which the save holds; before that, it says what to build and in what order, including what to handcraft first | Leaving it until a section needs another planet's ore |
| 2026-11-29 | How the advisor is built | Directly, shaped as it goes, with tests and the green check gate, like the first stretch | Spec Kit first (spec, plan, tasks, then build) |
| 2026-12-14 | Q41: the live control starts from an existing mod or our own | Our own, borrowing the building code of Spherewright (MIT, credited in `mods/CREDITS.md`) | Forking Spherewright and taking out its limits: it is further along, but it bans teleporting, instant building and giving items by design, and is untested with the Dark Fog on. Dyson-MCP (`matthewsnow2/mcp-dsp`): aimed at factory analysis, and its source could not be found |
| 2026-12-14 | Q42, Q43, Q11: the mod loader, how Claude reaches the mod, where its code lives | BepInEx 5.4.17, the game's usual loader; the mod serves MCP itself over HTTP on this machine; the code is in this repo (`src/Dsp.Live.*`), since a DSP mod is an ordinary C# project | A separate MCP program talking to the mod; a repo or folder of its own, as Satisfactory's Unreal project needs |
| 2026-12-21 | Q5, Q39: how much the mod does in Jeff's own games, and how he talks to it | The mod coaches and does the chores (miners on ore patches, turret rings round outposts, sail launchers and ray receivers placed where they fire and see light longest); Jeff builds the factory with belts. All of it inside the game: chores on keys, a coach panel (what is short, what to research next, low power and mecha energy), and a chat box relayed to a Claude session running beside the game. His new game has the Dark Fog on, so the AI accounts for it. Asked again after his first session (open-items, "Revisit after use") | Coach only; the full foreman of the ai-1 run (no belts, items carried, buildings placed finished); Dark Fog off |
