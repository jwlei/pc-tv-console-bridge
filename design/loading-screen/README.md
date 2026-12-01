# Loading screen designs

Shown on the TV while the game hub starts. Made on a Claude design canvas:
https://claude.ai/artifact/XcUhStpVbUVFAWCwnAFPtB (private to the owner). The `.dc.html` files here are copies of its artboards
(Design Component format: HTML + a small `DCLogic` class; open them on the canvas to see them animate).

| File | Draft |
|---|---|
| `Main.dc.html` | 1 · Orbit |
| `LightSweep.dc.html` | 2 · Light sweep (PLAYNITE wordmark) |
| `TileWave.dc.html` | 3 · Tile wave |
| `ControllerGlow.dc.html` | 4 · Controller glow |
| `StatusSteps.dc.html` | 5 · Status steps |
| **`LightSweepEta.dc.html`** | **2b · chosen direction**: "LET'S PLAY" in light grey (#A3A3B8) with a slow white sweep (every 5.5 s, 3.6 s across, right to left), 420 px progress bar, "STARTING" left / ETA right. Tweaks `expected`/`actual` simulate a normal or slow start. |

Note: the canvas doesn't play pure CSS keyframe animations, so 2b drives the sweep from its timer. The real app
draws it in WPF with the same colours and timings.
