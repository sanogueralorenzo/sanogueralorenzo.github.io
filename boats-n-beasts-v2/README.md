# Boats ’n’ Beasts · The Singing Isles

V3 is a peaceful sailing prototype in the existing game folder. Lantern Port remembers your ocean. Open the captain’s journal with J, controller Y or the pause menu to revisit charted islands. Skim the shallows to refill your dash or ride the foam around a whirlpool for a burst of speed.

Circle a sparkling shore in either direction to wake a sky ray. The gold diamond on the speed dial points home. Dock or choose **Return to port** from pause to keep your companion for future voyages. See the [design and playtest plan](DESIGN.md).

## Play on macOS

Use .NET 10 and Godot 4.7.2 .NET with Forward+. Set `GODOT_BIN` if needed. The launcher can also find the engine in the original game’s local toolchain.

```sh
./run.command
```

| Action | Keyboard | Controller | Mouse |
| --- | --- | --- | --- |
| Steer | WASD or arrows | Left stick or D-pad | Hold left click |
| Dash | Space | A | Right click |
| Dock at low speed | E | X | Click the pier |

Release to coast. Turn sharply to drift. Press Esc or Start to pause and access settings. Choose a sail with left and right at port.

For a fresh session without saved progress or discovery hints, run `./run.command -- --playtest`. Quit and relaunch between players. See the [blind session guide](DESIGN.md#running-the-blind-sessions).

Slow down by a named shore and press E, controller X or click the crossing prompt to enter Three Bells Cove. Walk over the crests to ring the bells. Esc or controller B returns you to your ship.

The bell song grants Echo, a second dash recharged by skimming or riding a whirlpool. Earn a note from each of the three landmarks to unlock Wind sail. Hold dash while steering to carry speed.

After meeting the Star Carrier, give a star a home by slowing beside a quiet island and pressing E, controller X or clicking the prompt. Use the **Star atlas** at port to start from a haven. Sail between calf and ray havens to create fair winds.
