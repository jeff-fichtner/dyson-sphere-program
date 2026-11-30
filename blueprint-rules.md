# Blueprint rules

What every blueprint the builder makes follows, unless Jeff says otherwise for that blueprint.
The list grows as the first blueprints are shaped; what makes a blueprint good is partly a matter
of taste, so the rules are written down here rather than left to each build.

## Complete

A blueprint is complete by default:

1. **Paths:** every input and output is a belt line that reaches the edge of the blueprint. No line
   carries something the blueprint's recipes don't use.
2. **Labels:** every line coming in or going out carries its item's icon on one of its last
   segments.
3. **Power:** every machine is powered.

## Throughput

Nothing that moves items is ever the bottleneck: every sorter feeding a machine or taking from it,
every belt, and everything else that carries items is fast enough that the machines set the pace.
The only limits are the ones the design means to have.
