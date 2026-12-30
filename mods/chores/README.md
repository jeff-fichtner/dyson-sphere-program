# The chores

Keys that do the tedious placing: miners on an ore patch, turrets round an outpost, and launchers and receivers where they work
the longest. You build the factory and its belts. It needs no AI and no other program.

| Key | Point at | It shows |
|---|---|---|
| **F9** | an ore patch | the fewest miners for the most ore, and the towers that bring them power |
| **F10** | a building of an outpost | a ring of turrets round it, and the towers |
| **F3** | the ground | EM-Rail Ejectors where they can shoot the largest part of the time |
| **F4** | the ground | Ray Receivers where they get the most light |

While a category of the build menu is open, these keys pick its buildings, as the game has it: close the category first.

The first press shows it the way the game shows what you are about to build, and says at the cursor what it brings, what it costs and
what you lack. Then:

- **the same key** places it, as plans for your drones. What you can't pay for stays out, with the towers
  that only it would need, and the best places are paid for first. Until there is something to see, the key does nothing.
- **Tab** shows another kind: the advanced miner, or another turret.
- **+** and **-** show one more or one fewer.
- Where there is no ore, no building to guard, or a miner on every vein already, it looks again wherever you point next.
- **Esc** or the **right mouse button** puts it away, as with the game's own tools.

It keeps to the rules you build by: your reach, what you carry, the game's own check of every place, and drones that do the work.
It changes nothing that stands, and lays no belts.

## How it chooses
**Miners.** It tries every place and angle round the patch and picks the set that gets the most ore with the fewest miners. Veins that
have a miner already are left out. The way straight ahead of each miner's outlet stays free for your belt. A miner that would add
fewer than three veins isn't shown until you press **+**. Oil and water are not its work, and veins buried under
foundation don't count.

**Turrets.** An outpost is the buildings that stand close together, up to 60 m from the one you point at; a large factory is guarded a
part at a time. The first turret goes to the side of the nearest Dark Fog base, the next ones wherever the ring is most open, until
neighbours cover each other. Turrets that stand already count. The kind is one you carry, that hits what threatens the planet,
and that you have ammunition for; lasers, which need none, go before missiles, and missiles before Gauss turrets. Jammers
count for nothing here: they slow what comes and kill none of it. Neither do turrets that lie destroyed.

**Launchers and receivers.** It works out the sky over every place in your reach from the planet's tilt, day and orbit, at 2,500 moments
over 200 of the longest rounds in the system. A launcher counts as working when the swarm's orbit stands between 5° and 60° above
the horizon and no planet is in the way; it is set to the orbit it reaches the longest. A receiver counts with its strength, without a lens. The
best places can lie out of sight at the edge of your reach: then it says how far off the nearest stands and which way. It also says how good the best
place on the whole planet is, and which way that lies. Towers keep the distance from launchers that the game wants, so in a crowded place
one or two can stay without power; the text counts them.

## What to know
- Turrets come without ammunition: put it in by hand, or run a belt under them. Without power they do nothing.
- Power is brought by towers from the nearest grid, as long as they stay in your reach. Otherwise it says how far the grid is, and to
  walk closer when that would do. Towers you have planned count as if they stood. It doesn't look at whether the grid has power to spare.
- The towers are Tesla Towers unless you carry none and do carry satellite substations or wireless towers. Launchers get no wireless
  towers: those can't stand near enough to power them.
- The share of the time a launcher or receiver works is right to about two in a hundred, for the long run. On a planet with a long year
  it can be better or worse for hours.

## When something fails
An error while a chore is shown puts it away and is written to the log. An error in the keys themselves stops the chores until the game
starts again. The game goes on in both cases. The log is `BepInEx/LogOutput.log`.

## Installing it
BepInEx has to be in the game's folder, and the game closed. The folder is always named, so that no game gets the chores by accident:

```
pwsh ./publish-chores.ps1 -BepInEx "<game folder>/BepInEx"
```

Taking it out again: delete `BepInEx/plugins/dsp-chores`.

## The code
| Folder | What it does |
|---|---|
| `src/Dsp.Chores` | The reckoning, on plain facts and without the game: `Miners`, `Turrets` and `SkyWork` plan, `Wiring` brings power, `Words` says it. Tested in `tests/Dsp.Core.Tests/Chores`. |
| `src/Dsp.Chores.Mod` | The part inside the game: `GameFacts` reads the running game, `ChoreTool` is a build tool beside the game's own ones. Built against the installed game, in `Dsp.Live.slnx`. |
| `tests/Dsp.Chores.Saves` | Plans the chores at a save and lets the game's own code check and build them. It works on a copy of the save, through `src/Dsp.GameCode`. |
