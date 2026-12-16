# ai-1: Claude plays the save

**Status:** finished at 104 of 109, 2026-12-16 06:26 (save "ai-1 tree 104 of 109")
**Started:** 2026-12-16
**Page:** [ai-1 playthrough audit](https://claude.ai/artifact/3rtsNr4vMWQNDmLGLNm1oJ), from `artifacts/ai-1-run/`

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
- 02:50 pumps at home, two more iron patches; 02:53 the first research that uses all 80 labs.
- 02:55 the Dark Fog on Arietis III took 43 turbines and, on Arietis IV, 13 buildings of a silicon mine. Turret groups stand at both places since.
- 03:02 second campus on Arietis III, with solar sails; quantum chips and deuterium.
- 03:06 the first sails reach orbit. Launchers near the equator hardly ever see the orbit at the right angle; at 58 to 60 degrees they fire nearly half the day. 67 of them by 03:15.
- 03:14 first gravity matrices (hour 2.2).
- 03:17 the production tool counted 10 seconds as a minute; corrected, it shows half of all coal going into generators.
- 03:22 the foreman gets a list of what to feed first: red matrices go from 0 to 500 a minute.
- 03:25 900 wind turbines at home; its 56 coal plants come down, and graphite goes from 2200 to 3500 a minute.
- 03:29 a second green-matrix line at home. Hydrogen is now what everything waits for.
- 03:31 the coal plants go up again on Arietis III, where there was no more room for wind and coal is now to spare.
- 03:35 fractionators turn hydrogen into deuterium one for one; the foreman feeds them the way a loop of belts does.
- 03:41 proliferators. The foreman sprays what it carries: it uses the proliferators up, and sprays no more than the coaters in the boxes could. Green goes from 92 to 172 a minute and yellow from 144 to 620, from the same oil.
- 03:53 Planetary Ionosphere Utilization and Dirac Inversion: photons and antimatter open.
- 04:01 60 ray receivers near the north pole of Arietis III, in light all day, make critical photons: 31 a minute.
- 04:05 first white matrices.
- 04:07 the mecha landed 60 metres from the Dark Fog's base at home and was shot. The save of 03:57 was loaded, so about ten minutes were played again. The game was restarted too: a broken leftover of the first pilot had kept its error flag on, and with it the autosaves off. The pilot now flies clear of bases before it comes down, and works itself free when it is wedged between buildings.
- 04:13 54 water pumps at home; acid, and with it graphene and purple matrices, waited for water.
- 04:19 Universe Matrix and Miniature Fusion Power Generation are done. 04:23 the first fusion plants; by 04:42 there are 84, fed with deuteron rods made here.
- 04:30 Mission Completed moves to the end of the list: it waits for white matrices, and the labs stood idle behind it. The other techs then go ten times as fast.
- 04:33 two sail orbits over the star's poles, 21,500 m out. Their aim point lies 35 degrees north or south of the star, so a launcher at 60 degrees can fire all day instead of one eighth of it. 540 sails a minute become 3,600, more than are made, so the sail line is doubled.
- 04:37 a ring of Gauss Turrets 60 m from a Dark Fog base on Arietis III. It reaches the units and not the base, so the base keeps sending them: from about 40 points of experience an hour to 80 a minute. Level 1 at 04:37.
- 04:38 research stands still for four minutes: proliferators came before yellow matrices and took every diamond. Yellow first, from 0 to 670 a minute.
- 04:43 24 more machines make graphene from fire ice, which had been lying at its limit.
- The Dark Fog techs (1509, 1901 to 1904) cost 5,600 Dark Fog Matrices. A kill drops one in a hundred times, 2.5 at a time, and only from level 4: about 190,000 kills.
- 04:50 turret rings on three sides of that base and one at the planet's other base: 220 kills a minute, and points come faster with every level.
- 04:54 green matrices take all the hydrogen and red ones stop. Mission Completed needs only white ones, so it runs while red recovers.
- 04:57 Mission Completed, at 3 h 38 min of game time (save "ai-1 mission completed"). 97 of 109 techs. White matrices stop: each uses up a green one, and the last seven ordinary techs need those.
- 05:02 twelve fusion plants on Arietis IV and turret rings round its two bases; 05:11 rings round the home base. All five bases at level 3 by 05:30. Battlefield Analysis Bases collect what falls.
- 05:27 Dyson Sphere Stress System has six levels, so it costs 180k to 1,080k hash each, not 180k once. Crackers, sprayed refineries, quantum chip and titanium glass machines at home take green matrices from 110 to over 500 a minute.
- 05:36 104 of 109 but for that one.
- 05:40 the first estimate for the Dark Fog techs was far too high: the stations gather 78 Energy Shards a minute, and the Dark Fog Matrix falls about as often once a base is at level 4.
- The mecha researches these five itself, not the labs. Four are hidden in the tech tree until their own item has been picked up: Matter Recombinator (level 5), Silicon-based Neuron (6), Negentropy Singularity (7), Core Element (8). The game's queue would take them earlier; this run waits for the items, as a player has to.
- 05:46 the first base reaches level 4, and no matrix falls. The game's own drop roll (`RandomDropItemOnce`), called 1,500 times per level, shows why: the level in the item table is a third of the one an enemy needs. The Dark Fog Matrix starts at level 12, the hidden techs' items at 15 (Matter Recombinator), 18 (Silicon-based Neuron), 21 (Negentropy Singularity) and 24 (Core Element). The two estimates above are both wrong because of it.
- A base at level 4 gains about 130 points a minute and needs about 255,000 more for level 12: some 33 hours for the first of the five techs, hundreds for the last. This run ends at 104 of 109.
- 05:59 the last technology's levels use 490 of every matrix a minute, and red runs out because green has first call on hydrogen. Red first brings it from 0 to 1,186 a minute; green and yellow then set the pace.
- 06:26 Dyson Sphere Stress System finishes its sixth level, at 5 h 5 min of game time. That is every technology but the five from the Dark Fog: 104 of 109. The grower is stopped. The game is left running, with the foreman feeding the turret farms; all five bases are at level 4.
