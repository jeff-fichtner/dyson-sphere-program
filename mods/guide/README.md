# The guide

A panel in the running game with the three things to do now. Each shows its bigger goal, the step, what it needs and how
much of that you carry, where it is, and why. It needs no AI and no other program. It reads and shows; it changes nothing
in the game.

**F8** shortens it to the titles, then hides it, then brings it back.

It sits at the top left, under the research queue and beside the list of Dark Fog bases, and moves aside with that list.
While the game's attack alarm shows, it goes below it, as far as the build bar leaves room. The mouse goes through it and the
game's windows open over it. It is gone while the tech tree, star map, dashboard, Dyson editor or menu is open, while you lay
a blueprint, on the combat screen, and when the mecha is down.

## How it chooses
Every five seconds it looks over the factory and goes through these, in this order. It shows the best of each before a second of any.

1. **Now**: a grid that is all but down, an attack on a side nothing holds, a mecha that is out of energy, warpers before a flight to another star.
2. **Science**: what the current research waits for, followed down to its cause: a machine without a line, one that starves, one that is full, veins that ran out, or something nothing makes yet. With nothing to research, the next technology on the way to Mission Completed.
3. **Power**: generators without fuel, a grid that gives too little, a night the accumulators won't last, a grid that is nearly in full use.
4. **Safety**, with the Dark Fog on: the planet and side that is threatened, with the turrets to put there; turrets without ammunition or power; destroyed buildings; planetary shields; the research that keeps up with their level.
5. **Supply**: veins and wells that run out within hours, buildings still crafted by hand.
6. **Mission**: the next milestone, when science has all it needs.

All of its judgment is in one file, [playbook.json](../../src/Dsp.Guide/playbook.json): the order, the way to Mission Completed, how many of
what to build, when to worry, how often to look. It can be edited beside the plugin; the change counts from the next start of the
game. A value that is missing or unknown stops the guide, with its name in the log, and leaves the game alone.

## What it says, and what it leaves out
It tells only what the game shows you: vein amounts, and veins further off than you can see, once Cosmic Exploration shows them;
Dark Fog bases on planets you have built on or stand on; hives at the stars where you have a factory. While a truce holds, it
counts no threat.

It does not know:
- where belts run. When something is made but doesn't arrive, it says so and where, not which belt is wrong.
- what logistics stations are set to carry.
- what a miner on used-up veins once dug, when that was before the game was loaded: the game forgets it.
- where there is room to build.
- your own plans. It leads to Mission Completed, and after that only speaks up when something goes wrong.

## When something fails
An error in a look at the game is written to the log once, and the last advice stands until the next look. An error in the panel
itself stops the guide until the game starts again. The game goes on in both cases. The log is `BepInEx/LogOutput.log`.

## Installing it
BepInEx has to be in the game's folder, and the game closed. The folder is always named, so that no game gets the guide by accident:

```
pwsh ./publish-guide.ps1 -BepInEx "<game folder>/BepInEx"
```

Taking it out again: delete `BepInEx/plugins/dsp-guide`.

## The code
| Folder | What it does |
|---|---|
| `src/Dsp.Guide` | The judgment, on plain facts and without the game: `Judge` chooses, `Panel` words it, `Watch` spreads the work and keeps errors in. Tested in `tests/Dsp.Core.Tests/Guide`. |
| `src/Dsp.Guide.Mod` | The part inside the game: `GameReader` turns the running factory into facts, `GuidePlugin` and `GuidePanel` show the advice. Built against the installed game, in `Dsp.Live.slnx`. |
| `tests/Dsp.Guide.Saves` | Says what the guide would show at a save, what a look costs, and that looking changed nothing. It runs the game's own code on a copy of the save, through `src/Dsp.GameCode`. |
