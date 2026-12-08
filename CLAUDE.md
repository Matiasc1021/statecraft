# Deterrence Era (repo: Statecraft) — notes for Claude

Read this before changing anything. Read `docs/ARCHITECTURE.md` for the reasoning
behind these rules.

## What this project is

A modern-era RTS built on Age of Empires' structure, where the differentiators
are an **economy with real supply chains and a live commodity market** and
**espionage as the core mechanic**. Unity 6000.4.1f1, C#.

The game is being reworked as **Deterrence Era**: an Age of Empires 2 style RTS
with sci-fi civilisations (Tri-solaris, Earth, Alpha Centauri, Star-Pluckers,
zero.01), maps (Black Domain, 3 suns System, Pluto surroundings), a Tesseract
relic and missile silos. Folder, namespace and type names still say
`Statecraft`; do not rename them as a side effect of other work.

**Render pipeline: the target is HDRP; the project is still on URP 17.4**
(`Packages/manifest.json`, `Core/MaterialFactory.cs`) until the HDRP migration
lands. New visual work should be written so it ports to HDRP. Lighting and
camera follow Rockstar's RAGE look (see the `rage-style-*` skills). Art is CC0
(Poly Haven) plus Mixamo, vertical slice first.

## Hard rules

1. **Simulation logic goes in a `SimClock.OnTick` handler, never in `Update()`.**
   Rates are per second. `Update()` is only for movement and input.
2. **All balance numbers live in `Assets/Scripts/Data/Content.cs`.** Never
   hardcode a cost, rate or probability anywhere else.
3. **Never call `FindObjectsByType` in per-tick code.** Ask `FactionRegistry`.
4. **The world is built from code** (`MatchBootstrap`, `Spawner`). Do not
   introduce a dependency on a saved `.scene` file or on prefabs.
5. **`Faction` holds state, systems mutate it.** Do not put world-mutating logic
   on `Faction`.
6. **Bonuses are plain named multipliers.** No hidden or conditional rules — a
   player must be able to reason about why they lost.

## Style

Matches the author's existing Unity work: `// ── Section ─────` separators, XML
doc comments on every public type explaining *why* the thing exists, aligned
field declarations, `[Header]` groupings, `Debug.Log` with a `[Tag]` prefix.

Unlike the earlier Shadow Moses project, this one **does use namespaces**
(`Statecraft.*`) — at this file count they prevent collisions with Asset Store
imports.

## Definition of done

A change is done when it compiles (stub check below), has been run in Unity
(through Unity MCP, or batchmode EditMode/PlayMode tests on the author's PC),
and is pushed to `Matiasc1021/statecraft`. If it could not be run in Unity, say
so explicitly instead of calling it tested.

## Verifying a change without opening Unity

The scripts type-check against a stub of the UnityEngine API (MonoBehaviour,
GameObject, Vector3, Mathf, GUI/GUILayout, and so on). Rebuild that stub and run
`mcs -target:library` over `Assets/Scripts` to catch type errors before Unity
opens. It has already caught real mistakes; it is worth maintaining.

## Where things are

| Want to change | File |
|---|---|
| Any cost, rate, probability, civ bonus | `Data/Content.cs` |
| How production works | `Economy/EconomySystem.cs` |
| How prices move | `Economy/MarketSystem.cs` |
| Operation odds and effects | `Espionage/EspionageSystem.cs` |
| How wrong rival numbers are | `Espionage/IntelSystem.cs` |
| What the AI prioritises | `AI/AIController.cs` — the *order* of the checks is the strategy |
| The HUD | `UI/HUD.cs` (IMGUI) |
| What a match starts with | `Core/MatchBootstrap.cs` |

## Current state

Playable economic sandbox. No combat, no win condition, no art. See
`docs/ROADMAP.md` — do not start M3 (combat) before M1 (legibility) is done.
