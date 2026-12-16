# ai-1: Claude plays the save

**Status:** building
**Started:** 2026-12-16

Jeff, 2026-12-16: "here's what I want / 1 mod as effective / 2 you to play a save to tech tree
completion with dyson sphere the way you just played satisfactory. check last session and run i'm
going to bed. the seed you picked is open and running". Later that night: "so if the game needs
restart you can restart yourself now".

## How it is played
- The save is `ai-1`, seed 11669111, Dark Fog on, resources x1. The run's own saves are named
  `ai-1 run …`; a save that has a name already is copied to `Save backups` first.
- Straight: every building and every research is paid from what was mined and made. No
  `give_items`, no `unlock_research`, no `instant` builds that skip the cost.
- As in the Satisfactory run, a script carries the items instead of belts: the live control's
  `foreman` takes what machines make to the storage boxes and brings machines, labs, generators
  and turrets what they need, on every planet. What lies in a box can be built with.
- `place` and `place_miners` put buildings where the game allows them, finished at once, and take
  each one's item from the player or the boxes. Drones don't fly the parts.
- Scripts: `tools/live-play/` (`cli.mjs` calls one tool; `play.mjs` has the small moves).
- Jeff's three autosaves of the 110-hour world are copied to
  `Save backups\before ai run 2026-12-16`, because this game's autosaves take their places.

## The ladder
1. Hand-mined ore to Electromagnetism, then the four starter researches.
2. Storage boxes, smelters and assemblers at the landing site; the foreman starts; a machine for
   every building part, so that nothing is crafted by hand any more.
3. Blue matrix and the blue-only research: steel, thermal power, oil, chemistry.
4. Turrets before the Dark Fog's threat fills.
5. Red matrix; titanium and silicon from the moons next door; yellow matrix.
6. Purple and green matrices: processors, broadband, strange matter, lenses.
7. Sails, ray receivers, antimatter; white matrix; Mission Completed.
8. What is left of the tree.

## Progress
- 01:09 loaded `ai-1`: landed, nothing built.
- 01:12 Electromagnetism, from 10 coils crafted by hand. It gave a miner, a turbine and a tower.
- 01:13 first miner on the iron patch (6 veins), first turbine.
- 01:22 first storage box: the foreman starts and the first blue matrices come out.
- 01:30 outposts for stone and coal, each with its own turbines. Six gauss turrets.
- 01:33 the Dark Fog's first attack ended without damage. Coal power researched.
- 01:38 red matrices, 29 minutes after the start, from four oil seeps.
- 01:43 about 250 machines, 115 turbines and 18 coal plants fill the home island. 112 MW.
- 01:46 the second attack (8 units) held off by 10 turrets.
- 01:51 Drive Engine level 2. The game's fast travel only works in sandbox mode, so the trip is flown by the game's autopilot on the mecha's own engines (tool `fly_to`).
- 01:58 two units left over from the attack sat at the southern stone outpost and shot 26 miners as the script replaced them. Six turrets there ended it; every outpost now gets its own.
- 02:08 X-ray cracking turns spare refined oil into hydrogen; red matrices go from 12 to 20 working labs.
- 02:15 the mecha ran out of energy in orbit, fell 48 m and was destroyed. Loaded the autosave of a minute before take-off. The pilot now keeps 15% to land with.
- 02:27 first landing on Arietis IV (104), flown with the game's own thrust. Titanium, silicon and the yellow-matrix machines go up in 10 seconds from what the boxes hold.
- 02:28 first yellow matrices (hour 1.47).
- 02:38 home again: 17 of the 20 oil seeps and all the coal.
- 02:42 third planet, Arietis III: 246 wind turbines, 250 machines, 50 more labs. The placer was made ten times faster on the way.
- 02:45 first purple matrices (hour 1.74).
