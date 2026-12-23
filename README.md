# Handball Legend — Unity project

A full 3D indoor handball game: 7 v 7, the IHF rules enforced in code, a 6-0 zone defence,
a 3-3 attack, a goalkeeper with a human read delay, and the court and goals generated from the
official IHF dimensions.

## Open it

1. Unity **6000.0.32f1** (Unity 6 LTS), Built-in Render Pipeline, no extra packages needed.
2. Open the folder `HandballLegend` as a project, then open `Assets/Scenes/Main.unity` and press Play.
   The game builds itself at runtime: court, goals, players, ball, camera, HUD. Nothing needs wiring.
3. Menu **Handball ▸ Configure Player Settings**, then **Handball ▸ Build Android APK**
   (or **Build WebGL**). CLI: `-executeMethod Handball.EditorTools.HandballBuild.CliBuildAndroid`.

## How it is built

- `Assets/Scripts/Core/` — the whole game, engine-agnostic C# (no UnityEngine references):
  - `HandballSpec` — every dimension and constant, straight from the IHF rule book.
  - `CourtGeometry` — the 6 m D, the 9 m line, goal mouth tests, arc points.
  - `RulesEngine` — 3 steps / 3 seconds, the goal area, the warning → 2 min → red ladder, passive play.
  - `TeamAI` — 3-3 attacking shape and 6-0 zone with ball-side shift and pressing.
  - `PlayerBrain` — carrier decisions (shoot / pass / drive), off-ball movement, blocking, tackling.
  - `GoalkeeperAI` — arc positioning, a 190 ms expert read delay, commitment and reach.
  - `MatchEngine` — clock, phases, every restart, goals, saves, interceptions, substitutions.
- `Assets/Scripts/Unity/` — presentation only: `CourtBuilder`, `PlayerView`, `HandballGame`, `HudView`.
- `simtools/` (outside the Unity project) — headless harness that plays full matches for testing.

## Controls

- Touch: on-screen Shoot (hold to wind up, release to throw), Pass, Tackle; **PLAY / AI** toggles control.
- Keyboard for testing: WASD / arrows to move, Shift to sprint, Space to shoot, E to pass, Q to tackle.

## Testing without Unity

```
bash build.sh          # compiles the core + headless harness with Roslyn
/workspace/.dotnet/dotnet exec build/sim.dll 4      # plays 4 matches, prints the stats
bash unitycheck.sh     # type-checks the Unity layer against UnityEngine stubs
```
