# Deterrence Era — notes for Claude

Read this before changing anything. `docs/GDD.md` explains what each mechanic is for.

## What this project is

An **Age of Empires 2 style RTS** in a hard-sci-fi setting: five civilisations
(Tri-Solaris, Earth, Alpha Centauri, Star-Pluckers, Zero.01) gather Biomass,
Alloy, Energy and Exotic Matter, advance four Eras, fight with countered unit
types, and in the Deterrence Era arm missile silos. A Tesseract may appear
(36% of matches) and grants a Dimensional Strike. Unity 6000.4.1f1, C#.
Render pipeline: **URP today; HDRP is the target** (RAGE-style lighting and
camera, see the `rage-style-*` skills).

It was rebuilt on 2026-11-17 from an OpenFront-style prototype, which replaced
the earlier **Statecraft** RTS. Statecraft's source is archived in
`Backups/statecraft-src-2026-11-17/` (and on GitHub history). Statecraft's
distinctive systems are being ported back in as plain-C# sim systems:

- **Commodity market** (`Sim/MarketSystem.cs`, the Commodity Exchange building):
  Bio, Alloy and Energy trade against Exotic on shared, pressure-driven prices.
- **Espionage** (`Sim/EspionageSystem.cs`, the Intelligence Directorate): Agents
  with cover and skill run six operations; success and detection roll separately.
- **Rival intel** (`Sim/IntelSystem.cs`): rival numbers are estimates whose error
  grows with the age of your last look; Disinformation biases them silently.

Definition of done: the sim compiles and runs under Mono (below), the full
project compiles against the real Unity assemblies, it has been run in Unity,
and it is pushed to `Matiasc1021/statecraft`. Say plainly if a step was skipped.

## Hard rules

1. **The simulation is plain C# in `Assets/Scripts/Sim` and must never reference
   `UnityEngine`.** That is what lets it compile and run under Mono for balance
   tests. Unity talks to it only through `Core/Match.cs` (ticks, events) and the
   UI (reads `World`, calls the order methods).
2. **Simulation logic runs in a SimClock tick handler, never in `Update()`.**
   `Match.Build` subscribes each system with an explicit `TickOrder`.
   `Update()`/`OnGUI()` are for drawing, camera and input only.
3. **Every balance number lives in `Sim/Content.cs`** (`Rules` for tuning, the
   defs for civs, maps, structures, missiles). Never hardcode one elsewhere; the
   help screen and HUD read them from there.
4. **The world is built from code.** No prefabs, no art assets, no dependency on
   a saved scene. `MatchBootstrap.AutoBoot` makes any scene work.
5. **`World` holds state, systems mutate it.** Tiles change hands only through
   `World.SetOwner` (it maintains tile counts, centroids, border sets and the
   view's dirty list).
6. **Bonuses are plain named multipliers.** One per civilisation, one per map,
   shown on the setup screen. No hidden or conditional rules.
7. **Player and AI use the same orders** (`Orders.*` for units, buildings,
   training, research and Eras; `MissileSystem.Launch`; `MarketSystem.Buy/Sell`).
   Each returns `null` on success or the reason as a string; the `*Error`
   variants give the reason without acting, which greys out command-card buttons.
8. **HUD buttons never change state mid-GUI-pass.** Wrap actions in `Do(...)`.

## Style

`// ── Section ─────` separators, XML doc comments on every public type explaining
*why* it exists, aligned field declarations, `Debug.Log` with a `[Deterrence]`
prefix. Namespaces: `Deterrence.Sim`, `Deterrence.Core`, `Deterrence.UI`,
`Deterrence.EditorTools`.

## Verifying a change without opening Unity

The sim alone, with any test harness that has a `Main`:

```
mcs -out:simtest.exe Assets/Scripts/Sim/*.cs YourTest.cs && mono simtest.exe
```

Run all-AI matches by setting `AISystem.Autopilot = true` and calling
`Simulation.Step(world)` in a loop (10 ticks = 1 second).

Everything, against the REAL engine reference assemblies:

```
U="<Unity>/Editor/Data/Managed/UnityEngine"; N="<Unity>/Editor/Data/NetStandard/ref/2.1.0/netstandard.dll"
mcs -nostdlib -target:library -r:$N -r:$U/UnityEngine.CoreModule.dll -r:$U/UnityEngine.IMGUIModule.dll \
    -r:$U/UnityEngine.PhysicsModule.dll -r:$U/UnityEngine.InputLegacyModule.dll -r:$U/UnityEngine.AudioModule.dll \
    -r:$U/UnityEngine.TextRenderingModule.dll -r:$U/UnityEngine.SharedInternalsModule.dll <runtime .cs files>
```

Then compile `Editor/` with `-define:UNITY_EDITOR -r:$U/UnityEditor.CoreModule.dll`.
mcs lacks C# 7 local functions, so avoid them.

Reference EVERY `UnityEngine.*Module.dll`, not just the ones the code seems to
need. Unity does, and that is what surfaces name collisions: `Deterrence.Sim.Terrain`
is ambiguous with `UnityEngine.Terrain` in any file that imports both, which a
trimmed reference set hides. `UI/HUD.cs` and `UI/MapView.cs` carry a
`using Terrain = Deterrence.Sim.Terrain;` alias for exactly that reason — any new
UI file that touches tile terrain needs the same line.

## Where things are

| Want to change | File |
|---|---|
| Any cost, rate, radius, chance, civ or map bonus | `Sim/Content.cs` |
| Tesseract spawn chance (36%) | `Rules.TesseractSpawnChance` in `Sim/Content.cs` |
| Map shapes | `Sim/MapGen.cs` |
| Unit and building state, spatial hash, regions | `Sim/World.cs` |
| Unit orders, building, training, research, Eras | `Sim/Orders.cs`, `Sim/ProductionSystem.cs` |
| Movement, gathering, combat | `Sim/UnitSystem.cs`, `Sim/Pathfinder.cs` |
| Commodity market (Exchange) | `Sim/MarketSystem.cs` |
| Espionage operations, agents, security | `Sim/EspionageSystem.cs` |
| How wrong rival estimates are | `Sim/IntelSystem.cs` |
| Missiles, interception, Tesseract | `Sim/MissileSystem.cs` |
| What the AI prioritises, victory | `Sim/AISystem.cs` — the *order* of the checks is the strategy |
| Tick order, sim → feed, end of match | `Core/Match.cs`, `Core/SimClock.cs` |
| Menu → match → end flow | `Core/GameFlow.cs`, `UI/MenuScreens.cs` |
| Camera, selection, mouse and hotkey orders | `Player/RTSCamera.cs`, `Player/Commander.cs` |
| Command-card buttons for a selection | `Player/CommandCard.cs` |
| HUD panels | `UI/GameHud.cs`, `UI/GameHud.Menus.cs`, `UI/HdSkin.cs` |
| Generated 3D art, terrain, fog of war | `Visuals/` (`BuildingArt`, `UnitArt`, `TerrainView`, `FogOfWar`) |
| Pixel font, text, widgets, palette, icons | `UI/PixelFont.cs`, `PixelText.cs`, `Px.cs`, `HudPaint.cs` |

## Content ids (stable keys; display names are free to change)

| Kind | Ids |
|---|---|
| Civilisations | `trisolaris`, `earth`, `centauri`, `pluckers`, `zero` |
| Maps | `black_domain`, `three_suns`, `pluto` |
| Structures | `City`, `Port`, `DefensePost`, `MissileSilo`, `SamLauncher` |
| Missiles | `Nuclear`, `Hydrogen`, `Thermonuclear`, `Mirv`, `Dimensional` (Tesseract only) |

## The UI kit (16-bit look)

1. **Use `Px` widgets, not `GUILayout.Button/Label`.** They measure their text and
   reserve exactly that much space.
2. **Never hardcode a text box height.** Measure, or let `Px` do it. Fitted
   windows use `Px.FittedWindow` + `Px.RecordContent` (one-frame lag).
3. Call `HudLayout.Begin()` at the top of every OnGUI; draw art through `HudPaint`.
4. Icons are ASCII art in `HudPaint.IconArt`; glyphs are in `PixelFont.Table`.
5. GUI depth: menus -10, HUD 10, map 20. The map ignores the mouse when
   `HudLayout.IsOverHud` or `GameFlow.WorldInputBlocked` says so.

## Current state

Single-player AoE2-style match: title, setup (civ, map, difficulty), play, end
report. All-AI 30-minute test matches run without errors on every map. The
Statecraft's Commodity Exchange, espionage and rival intel are ported in.
Not implemented: multiplayer, save/load. No art assets: everything on screen is
generated in code.
