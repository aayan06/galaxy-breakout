# Galaxy Breakout

**Asteroid Belt Run.** Fly forward through a neon asteroid belt, splitting rock trains apart and setting off chain reactions of glowing core rocks. Survive long enough to fill the distance bar, then punch through the exit gate into a faster, denser sector.

**Play it in the browser:** https://aayan06.itch.io/project3

## Controls

| Action | Keys |
| --- | --- |
| Move | WASD / Arrow keys |
| Shoot | Space / Left mouse (hold) |
| Start / play again | Space (R also restarts after game over) |

## How it plays

- **Rock trains:** chains of 10–16+ linked asteroids, joined by glowing tethers, fly in from the far end and weave toward you on a sine path. Shoot any rock to split the train in two; the rear half's new front rock weaves the other way.
- **Loose asteroids:** rocks drift toward you at different speeds across every lane. Small ones take 1 hit; large ones take 2 and break into two small rocks. Touching any rock destroys your ship.
- **Core rocks and chain reactions:** a destroyed train rock can leave a glowing orange-white core rock (at most 2 per train, shown as CHARGES on the HUD). One shot makes it explode, destroying nearby rocks and train links and setting off other core rocks in a chain. Each link raises the score multiplier (CHAIN x2, x3, ...). Don't be too close when it goes off.
- **Distance bar:** each sector has a DISTANCE bar that fills as you fly. When it's full you pass through the exit gate, see SECTOR CLEARED, and the next wave starts faster, with more and longer trains and more asteroids. You have 3 lives.

## Open the project

1. Install **Unity 6000.6.2f1** (Unity Hub; add the WebGL Build Support module if you want to build for the web).
2. Open this folder as a project in Unity Hub.
3. Open any scene (an empty one is fine) and press **Play**. The whole game is built from code at runtime by `Assets/Scripts/Bootstrap.cs`; there are no art assets or prefabs.

To build for the web from the command line, run `WebBuild.Build` (in `Assets/Editor/WebBuild.cs`) with Unity in batchmode.

## History

The git tag **`v1-centipede`** marks the earlier prototype: a Centipede-style arcade shooter that this game grew out of.
