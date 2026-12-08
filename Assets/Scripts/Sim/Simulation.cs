namespace Deterrence.Sim
{
    /// <summary>
    /// The whole simulation step in its fixed order. Unity's Match subscribes the
    /// same calls to the SimClock one by one (TickOrder); tests call Step directly.
    /// </summary>
    public static class Simulation
    {
        public static World Create(MapDef map, DifficultyDef diff, int seed, CivDef humanCiv, int rivals, bool humanIsAI = false)
        {
            var w = new World(map, seed, diff);
            w.AddPlayer(humanCiv.displayName, humanCiv, humanIsAI ? PlayerKind.AI : PlayerKind.Human, humanCiv.colour);
            int added = 0;
            foreach (var c in Content.Civs)
            {
                if (c == humanCiv || added >= rivals) continue;
                w.AddPlayer(c.displayName, c, PlayerKind.AI, c.colour);
                added++;
            }
            MapGen.Generate(w);
            TesseractSystem.Init(w);
            MissileSystem.ClearPending();
            return w;
        }

        public static void Step(World w)
        {
            if (w.phase == Phase.Over) return;
            w.tick++;
            ProductionSystem.Tick(w);
            MarketSystem.Tick(w);
            EspionageSystem.Tick(w);
            IntelSystem.Tick(w);
            UnitSystem.Tick(w);
            MissileSystem.Tick(w);
            TesseractSystem.Tick(w);
            AISystem.Tick(w);
            VictorySystem.Tick(w);
        }
    }
}
