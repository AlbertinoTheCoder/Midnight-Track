<div align="center">

# Midnight Track

### Keep the train alive.

[![Watch the Midnight Track cinematic trailer](docs/media/midnight-track-cover.jpg)](https://albertinothecoder.github.io/Midnight-Track/)

**[Watch the 22-second trailer · 1080p60](https://albertinothecoder.github.io/Midnight-Track/)**

</div>

You’re the night-shift mechanic on a train that won’t stop. The lights cut out, the PA starts calling stations you’ve never heard of, and a loose seat just bounced down the aisle. Keep the train running long enough to make it to the next station.

## What you do

- **Find the fault.** Follow the signs through three carriages, from a blackout to a ghost announcement or a vent running hot.
- **Fix it by hand.** Pop stubborn fasteners, reconnect cables, align signal waves, and carry runaway luggage back to its rack.
- **Build a crew.** Earn credits at stations and hire specialists to take repairs off your hands.
- **Survive the next shift.** Normal mode introduces new kinds of faults as you progress. Hard Mode brings them in early, with red cabin lights and a full train.

## Run locally

1. Install **Unity 6.3 (`6000.3.24f1`)** through Unity Hub.
2. Clone or download this repository, then add its root folder to Unity Hub.
3. Allow the packages to import and open `Assets/MidnightTrack/Prototype.unity`. Press **Play**, then **Start Shift** or **Tutorial**.

| Action | Default |
| --- | --- |
| Move | WASD |
| Sprint / crouch | Shift / Ctrl or C |
| Jump | Space |
| Interact / torch | E / F |
| Pause | Esc |
| Release or capture cursor | V or Alt |

Controls and audio can be changed in Settings. Normal-mode progress, credits, and hired crew save at station checkpoints, not halfway through a shift.

## Project map

- `Assets/MidnightTrack/` — gameplay, repair panels, passengers, and the playable scene
- `Packages/` — Unity package manifest and lockfile
- `ProjectSettings/` — editor, rendering, input, and build configuration
- `docs/media/` — cinematic trailer and cover

The trailer was captured in Unity using the game’s models, lighting, and animations.
