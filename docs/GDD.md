# Deterrence Era — game design

## Pitch

OpenFront.io's territory war, moved to the scale of civilisations. You never
move a unit. You decide how much of your population fights, where your border
pushes, what you build behind it, and when to spend a fortune on a missile.

## The loop

1. **Spawn.** Rivals pick first; you click a land tile with room around it.
2. **Expand.** Unclaimed land is cheap. Left click it: 30% of your troops (the
   attack slider) spread out from your border.
3. **Grow.** Population rises toward a cap of `60K + 1.8K × tiles^0.6 + 200K per
   city level`. Growth is fastest near half the cap, so spending troops is
   partly free. The first slider splits population into troops and workers;
   workers pay 0.1 gold per second each.
4. **Fight.** Attacking a player costs `terrain base + defender density × 0.85`
   troops per tile, times terrain (highland 1.3, mountain 1.7), a defense post
   nearby (×4) and fallout (×2). The defender loses its density per tile. Speed
   scales with the length of the front and the odds.
5. **Build.** Cities raise the cap, ports trade on their own, defense posts hold
   a border, silos launch, SAMs intercept.
6. **Deter.** Missiles reach the whole map. A blast returns land to nobody,
   kills the people on it and leaves fallout.
7. **Win** at 80% of all land, or as the last one standing.

## Civilisations

One named multiplier each, shown on the setup card. Nothing hidden.

| Civilisation | Bonus |
|---|---|
| Tri-Solaris | Fleet doctrine: -15% troops lost when attacking |
| Earth | Deterrence industry: -20% missile cost |
| Alpha Centauri | Home stars: +15% population cap |
| Star-Pluckers | Stellar harvest: +20% gold from workers |
| Zero.01 | Reset protocol: +15% defence |

## Battlefields

Generated from a seed each match (240 × 150 tiles).

| Map | Shape | Modifier |
|---|---|---|
| Black Domain | One sealed disc of slow space with dark lakes | Attacks 25% slower; missiles and transports at half speed |
| Three-Sun System | Three impassable suns, debris rings, thin bridges | +20% gold |
| Pluto Surroundings | Pluto, Charon and Kuiper bodies | -15% population growth |

## Structures

| Structure | Cost (first) | Effect |
|---|---|---|
| City | 125K, doubling to 1M | +200K population cap per level (5 levels) |
| Port | 125K, doubling to 1M | Trade ships pay both ports; must touch the void |
| Defense Post | 50K to 250K | Attackers within 12 tiles lose 4× troops, advance slower |
| Missile Silo | 1M | Launches missiles; levels shorten the reload |
| SAM Launcher | 1.5M to 3M | Fires at missiles aimed within 22 tiles |

## Missiles

| Missile | Cost | Blast (certain / fading) | SAM hit chance |
|---|---|---|---|
| Nuclear | 750K | 5 / 9 tiles | 75% |
| Hydrogen | 5M | 11 / 17 | 60% |
| Thermonuclear | 12M | 17 / 25 | 45% |
| MIRV | 25M | 10–60 warheads of 3 / 5.5 across the target nation | cannot be intercepted |
| Dimensional Strike | Tesseract | 19 / 27, instant | cannot be intercepted |

## The Tesseract

Each match rolls once: **36%** have a Tesseract. It surfaces 90–300 seconds in,
on unclaimed land if any is left, otherwise on a contested border. Everyone is
told. Whoever owns that tile for 40 seconds without interruption claims it and
gets one Dimensional Strike. The HUD never mentions it until it exists.

## Diplomacy

Alliances last 5 minutes. Allies cannot attack each other and can send 10% of
their troops or gold. Breaking an alliance, or hitting an ally with a missile,
makes you a traitor for 45 seconds: defence halved, AI relations wrecked.

## AI

Rivals use the player's orders and no hidden income beyond the era setting
(-25% / even / +25%). Priority: free land, economy, silo and SAM, punish
whoever hurt them or cut down a runaway leader, eat a weak neighbour, invade
across the void when landlocked.

## Deliberately left out (for now)

Warships and naval combat, factories and trains, embargoes, emojis and target
markers, team modes, multiplayer, save/load.
