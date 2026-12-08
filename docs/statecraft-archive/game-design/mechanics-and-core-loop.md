# StateCraft — Mechanics and Core Loop Blueprint

## Game descriptor

StateCraft is a single-player strategy action game about guiding a small civilization through rapid cycles of development, crisis, diplomacy, and conflict. Every investment changes the resources, technologies, factions, and international relationships available in the next cycle.

## Core fantasy

Feel like a decisive state manager balancing prosperity, security, innovation, public stability, and international influence while watching each decision create new opportunities and consequences.

## Core verbs

Allocate resources → Develop technologies → Manage relationships → Deploy power

## Design pillars

- **Every decision reshapes the state:** Major investments alter available resources, policies, technologies, population needs, and future choices instead of simply increasing isolated numbers.
- **Prosperity creates vulnerability:** Economic growth and technological leadership generate power but also increase consumption, inequality, diplomatic suspicion, and the value of the state as a target.
- **Power has multiple forms:** Victory can be pursued through military force, economic dependence, technological leverage, or political influence, with each approach creating different risks and reactions.

## Mechanics

- **Resource geography:** The starting map provides limited deposits such as food, fuel, minerals, and rare materials. The player chooses where to expand or establish extraction, trading immediate costs for long-term production and strategic exposure.
- **Four-track development:** The player spends research and production on Economy, Science, Military, or Governance projects. Advancing one track unlocks benefits while making neglected problems and rival counterplay more severe.
- **State policy cards:** At the start of each cycle, choose one temporary policy such as rationing, open trade, conscription, subsidies, or censorship. Each policy solves one pressure while changing population approval, production, diplomacy, and future events.
- **Population factions:** Three broad factions—Workers, Elites, and Reformers—react to policies, war, shortages, and inequality. Their approval modifies production and stability, while severe neglect triggers strikes, unrest, or political demands.
- **Rival response model:** Each rival tracks fear, dependence, trust, and ideological alignment. Player actions update these values and cause rivals to trade, sanction, spy, form alliances, fund unrest, or attack according to their interests.
- **Climate and crisis pressure:** A changing climate periodically modifies regional yields and creates crises such as drought, flooding, migration, or disease. The player chooses a costly response or accepts lasting damage that changes later decisions.

## Moment-to-moment core loop

1. **Survey the state:** Review resources, faction approval, rival intentions, climate conditions, and current shortages to identify the most dangerous pressure.
2. **Set priorities:** Choose a policy and select one primary development project, deciding whether to pursue growth, resilience, military power, or influence.
3. **Allocate production:** Assign limited labor and materials to infrastructure, research, military units, or trade goods, accepting that one improvement delays another.
4. **Take an action:** Perform one decisive action such as opening a trade route, negotiating a treaty, establishing an outpost, exposing a rival, or launching an operation.
5. **Resolve reactions:** Process production, population approval, rival responses, and climate effects so the chosen strategy visibly changes the state.
6. **Handle a crisis:** Respond to a shortage, faction demand, diplomatic ultimatum, or environmental event by paying resources, changing policy, or accepting a permanent consequence.
7. **Reassess the balance of power:** Compare dominance, stability, technology, economy, and diplomatic reach before selecting the next cycle's priority.

## Session loop

1. Found a settlement on a resource-defined map and choose an initial development focus.
2. Complete three to five short development cycles while balancing growth, stability, and rival reactions.
3. Survive a major mid-session crisis that tests the consequences of the chosen economy and technology path.
4. Use military, economic, technological, or political power to secure a decisive advantage over at least one rival.
5. Win by holding dominant influence for the required cycles or lose when stability collapses, the capital falls, or every viable recovery path is exhausted.

## Core playtest question

> Can players make a meaningful choice between growth, security, diplomacy, and public stability every two to three minutes, then clearly understand how that choice changed the next cycle?

## Scope rules

- Prototype one small map, three rivals, four resources, four development tracks, and fewer than twelve crisis or policy cards.
- Use abstract production, diplomacy, and combat resolution rather than simulating individual citizens, detailed logistics, or real-time battles.
- Make the first playable session last 15 minutes with one victory condition and one loss condition before adding eras, campaigns, procedural maps, or metaprogression.


---

## Approved decisions preserved from the existing design

The blueprint is layered **on top of** the real-time RTS in `docs/GDD.md`; it
does not replace it. These existing decisions stand:

- Age of Empires structure: workers gather and haul, bases are built, four ages.
- Economy as a supply chain (labour and energy constraints) with a live market.
- Espionage is the core mechanic; rival books are hidden behind decaying intel.
- Every bonus is a plain named multiplier. No hidden rules.
- The world is built from code; all balance numbers live in `Data/Content.cs`.

## How the blueprint is implemented

| Blueprint | Implementation |
|---|---|
| Resource geography (four resources) | Materials, Energy, Components, Data plus Capital as money. Home deposits, a Data site near each base, contested Materials fields between bases and Data sites in the centre (`MatchBootstrap`). |
| Four-track development | `Track` Economy / Science / Military / Governance, 3 levels each (`Content.BuildTracks`). One project a cycle, paid at the briefing, completes at cycle end (`CycleSystem`). Each track has a pressure: Economy above Governance angers Workers (inequality), Military angers Reformers (militarism) and raises rival fear. |
| State policy cards | 6 policies, 3 offered each cycle plus "keep current" (`Content.BuildPolicies`). Each carries an ideology that rivals judge. |
| Population factions | Workers, Elites, Reformers (`PopulationSystem`). Approval drifts toward a target built from named drivers. Stability scales all output ×0.75–1.10. Below 22 a faction revolts: strike, capital flight or protests. |
| Rival response model | Fear, trust, dependence and alignment per pair (`RivalSystem`). At each cycle end every AI takes one action: trade pact, alliance, sanction, funded unrest, ultimatum or strike. |
| Climate and crisis pressure | 5 crises plus the major Climate Shock in cycle 3 (`Content.BuildCrises`). Pay now or accept lasting damage. |
| Moment-to-moment loop | Briefing (survey, policy, project), then play (allocate, act), crisis at +60s, then cycle end (reactions, dominance scoring). |
| Session loop | 6 cycles × 150s = 15 minutes. Found, develop, survive the major crisis, then secure dominance. |
| Win / lose | Win: ≥40% of world influence at 2 consecutive cycle ends, the most influence after cycle 6, or last state standing. Lose: stability < 15 for 60s, Capitol destroyed, debt past −2500 for 60s, or a rival dominates (`VictorySystem`). |
| Abstract combat | Security Details form military power. Strikes resolve in one roll: power vs defence (`MilitarySystem`). |
| Three rivals | Every match is you against the other three civilisations. |

## Scope check against the rules

- One map, three rivals, four goods resources, four tracks. ✅
- Cards: 6 policies and 6 crises (5 regular + 1 major). ✅ Each deck stays under twelve.
- Abstract production, diplomacy and combat. No individual citizens, logistics or real-time battles. ✅
- 15-minute session. The primary victory condition is influence dominance; the primary loss condition is collapse. The capital-falls and bankruptcy losses, the final-cycle verdict and last-state-standing are backstops so every match ends. ✅
