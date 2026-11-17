# Deterrence Era

A territory-war game with OpenFront.io's mechanics in deep space. Five
civilisations — **Tri-Solaris, Earth, Alpha Centauri, Star-Pluckers and Zero.01**
— grow a population, split it between troops and workers, eat each other's
borders tile by tile, and settle the late game with missile silos. Hold 80% of
all land to win.

Unity 6 (6000.4.1f1) · URP · C# · no art assets: everything is drawn from code.

## Run it

1. Open the project in Unity **6000.4.1f1**.
2. Press **Play** in any scene (the game boots itself), or use
   **Deterrence Era ▸ Open Game Scene**.
3. Press any key, pick a civilisation, a battlefield and an era, then **Start match**.
4. Click a land tile to choose where you start.

Build an executable with **Deterrence Era ▸ Build Windows Game**.

## Controls

| Action | Input |
|---|---|
| Attack a neighbour or unclaimed land | Left click it |
| Attack land you do not touch (transport) | Left click it |
| Order menu: build, missiles, alliance | Right click a tile |
| Pan | Drag, `WASD`, arrows |
| Zoom | Mouse wheel |
| Home / pause / menu / help | `H` / `Space` / `Esc` / `F1` |

## What is in the game

| | |
|---|---|
| **Civilisations** | Tri-Solaris (-15% attack losses), Earth (-20% missile cost), Alpha Centauri (+15% population cap), Star-Pluckers (+20% gold), Zero.01 (+15% defence) |
| **Battlefields** | Black Domain (one landmass; attacks 25% slower, missiles and transports at half speed), Three-Sun System (three impassable suns; +20% gold), Pluto Surroundings (islands; -15% growth) |
| **Economy** | One population growing toward a cap; a slider splits it into troops and workers; workers earn gold |
| **Combat** | Commit a share of your troops against a neighbour; terrain, defender density, defense posts and fallout set the price |
| **Transports** | Cross the void to land on another coast, three at a time |
| **Structures** | City, Port (automatic trade), Defense Post, Missile Silo, SAM Launcher; upgradable, capturable |
| **Missiles** | Nuclear, Hydrogen, Thermonuclear, MIRV (cannot be intercepted); blasts leave fallout |
| **Tesseract** | Appears in **36%** of matches. Hold its tile 40 s for one Dimensional Strike: no silo, instant, cannot be intercepted |
| **Diplomacy** | Timed alliances, aid, and a traitor penalty for breaking them |
| **Opponents** | Four AI civilisations plus 10–12 small powers, on three difficulty settings |

Not implemented from OpenFront: warships, factories and trains, embargoes, team
modes, multiplayer, save/load.

## Repository layout

```
Assets/Scripts/
  Sim/     the whole game as plain C# (no UnityEngine): World, Content (+ Rules),
           MapGen, Population, Combat, Structure, Missile, Diplomacy, AI systems
  Core/    SimClock, Match (Unity <-> sim bridge), GameFlow, MatchBootstrap, EventLog, Sfx
  UI/      MapView, HUD, MenuScreens, StarBackdrop and the pixel UI kit
  Editor/  DeterrenceSceneSetup
docs/      GDD.md; statecraft-archive/ holds the previous game's documents
Backups/   the previous game (Statecraft) in full
```

Every balance number is in `Assets/Scripts/Sim/Content.cs`. See `CLAUDE.md` for
the rules of the codebase and `docs/GDD.md` for the design.
