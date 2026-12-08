using UnityEngine;
using Deterrence.Core;
using Deterrence.Sim;
using Deterrence.Visuals;

namespace Deterrence.UI
{
    /// <summary>The in-match pause menu, How to Play, and the end-of-match report (HD).</summary>
    public partial class GameHud
    {
        Vector2 _helpScroll;
        bool _confirmResign;

        void Menus(GameFlow flow)
        {
            HdSkin.Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0.01f, 0.015f, 0.03f, 0.72f));
            if (flow.helpOpen) { Help(flow); return; }
            if (flow.state == GameFlow.State.Ended) { End(flow); return; }
            Pause(flow);
        }

        void Pause(GameFlow flow)
        {
            float w = 420f * S, h = 470f * S;
            var r = new Rect(Screen.width * 0.5f - w * 0.5f, Screen.height * 0.5f - h * 0.5f, w, h);
            HdSkin.Panel(r, true);
            HdSkin.Label(new Rect(r.x, r.y + 18f * S, w, 40f * S), "PAUSED", 32f, HdSkin.Accent, true, TextAnchor.MiddleCenter);
            HdSkin.Label(new Rect(r.x, r.y + 58f * S, w, 24f * S), _w.Human.civ.displayName + "  ·  " + _w.map.displayName + "  ·  " + Fmt.Time(_w.Time), 15f, HdSkin.Muted, false, TextAnchor.MiddleCenter);
            float bw = w - 80f * S, bh = 46f * S, y = r.y + 100f * S;
            var bx = r.x + 40f * S;
            if (HdSkin.Button(new Rect(bx, y, bw, bh), "RESUME", 19f)) flow.TogglePauseMenu(); y += bh + 10f * S;
            if (HdSkin.Button(new Rect(bx, y, bw, bh), "HOW TO PLAY", 19f)) flow.helpOpen = true; y += bh + 10f * S;
            if (HdSkin.Button(new Rect(bx, y, bw, bh), "RESTART MATCH", 19f)) flow.Restart(); y += bh + 10f * S;
            if (!_confirmResign) { if (HdSkin.Button(new Rect(bx, y, bw, bh), "RESIGN", 19f, true, HdSkin.Bad)) _confirmResign = true; }
            else if (HdSkin.Button(new Rect(bx, y, bw, bh), "CONFIRM — RESIGN THE MATCH", 17f, true, HdSkin.Bad)) { _confirmResign = false; Orders.Resign(_w, _w.humanId); flow.TogglePauseMenu(); }
            y += bh + 10f * S;
            if (HdSkin.Button(new Rect(bx, y, bw, bh), "MAIN MENU", 19f)) flow.ToMainMenu(); y += bh + 10f * S;
            if (HdSkin.Button(new Rect(bx, y, bw, bh), "QUIT", 19f, true, HdSkin.Bad)) GameFlow.Quit();
            if (Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Escape) { flow.TogglePauseMenu(); Event.current.Use(); }
        }

        void Help(GameFlow flow)
        {
            float w = Mathf.Min(Screen.width - 80f * S, 1100f * S), h = Screen.height - 120f * S;
            var r = new Rect(Screen.width * 0.5f - w * 0.5f, 60f * S, w, h);
            HdSkin.Panel(r, true);
            HdSkin.Label(new Rect(r.x, r.y + 14f * S, w, 40f * S), "HOW TO PLAY", 30f, HdSkin.Accent, true, TextAnchor.MiddleCenter);
            string text = HelpText();
            var inner = new Rect(r.x + 30f * S, r.y + 64f * S, w - 60f * S, h - 140f * S);
            float th = HdSkin.Height(text, 16f, inner.width - 24f * S);
            _helpScroll = GUI.BeginScrollView(inner, _helpScroll, new Rect(0, 0, inner.width - 24f * S, th + 20f * S));
            HdSkin.Label(new Rect(0, 0, inner.width - 24f * S, th), text, 16f, HdSkin.Ink, false, TextAnchor.UpperLeft, true, false);
            GUI.EndScrollView();
            if (HdSkin.Button(new Rect(r.x + w * 0.5f - 120f * S, r.yMax - 64f * S, 240f * S, 46f * S), "BACK", 19f)) flow.helpOpen = false;
            if (Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Escape) { flow.helpOpen = false; Event.current.Use(); }
        }

        public static string HelpText()
        {
            string H(string s) => "<color=#56dcff><b>" + s + "</b></color>\n";
            var sb = new System.Text.StringBuilder();
            sb.Append(H("GOAL"));
            sb.Append("Destroy every building and Drone of every rival civilisation. The last civilisation standing wins.\n\n");
            sb.Append(H("ECONOMY"));
            sb.Append("Drones gather four resources and carry them to a drop-off: <b>Biomass</b> (Bio Blooms, then Hydro Farms), <b>Alloy</b> (Alloy Spire forests), <b>Energy</b> (veins) and <b>Exotic Matter</b> (clusters). " +
                      "The Command Nexus takes everything; the Refinery takes Alloy, the Extractor Hub Energy and Exotic, the Bio Dome Biomass. Build drop-offs next to what you gather. " +
                      "Habitats house " + (_sw != null ? Mathf.RoundToInt(5 * _sw.Human.HousingMul) : 5) + " population; you cannot train while housed.\n\n");
            sb.Append(H("ERAS"));
            for (int i = 1; i < 4; i++)
            {
                var e = Content.Eras[i];
                sb.Append("<b>" + e.roman + " " + e.displayName + "</b> — " + e.cost + ", " + e.seconds + "s, needs " + e.buildingsRequired + " different buildings.\n");
            }
            sb.Append("\n");
            sb.Append(H("UNITS AND COUNTERS"));
            foreach (var u in Content.Units)
            {
                sb.Append("<b>" + u.displayName + "</b> (" + Content.EraOf(u.era).roman + ", " + Content.Building(u.trainedAt).displayName + ", " + u.cost + ") — " + u.description + "\n");
            }
            sb.Append("\nLancers beat Striders. Striders beat Marksmen, Interceptors and Breakers. Interceptors beat Marksmen. Marksmen beat Troopers and Lancers. Breakers flatten buildings and crowds.\n\n");
            sb.Append(H("DETERRENCE"));
            sb.Append("In the Deterrence Era a Missile Silo arms one missile at a time and fires it anywhere. Turrets near the impact point may shoot it down (MIRVs cannot be stopped). The blast hits everything — including your own units.\n");
            foreach (var m in Content.SiloMissiles) { var d = Content.Missile(m); sb.Append("• <b>" + d.displayName + "</b> — " + d.cost + ". " + d.description + "\n"); }
            sb.Append("\n");
            sb.Append(H("THE TESSERACT"));
            sb.Append("In " + Mathf.RoundToInt(Rules.TesseractSpawnChance * 100f) + "% of matches a Tesseract appears near the centre between minutes " + (Rules.TesseractMinSeconds / 60f) + " and " + (Rules.TesseractMaxSeconds / 60f) +
                      ". Keep units next to it, with no enemy beside it, for " + Rules.TesseractHoldSeconds + " seconds to claim a <b>Dimensional Strike</b>: instant, unstoppable, anywhere (X).\n\n");
            sb.Append(H("CONTROLS"));
            sb.Append("Left-click / drag: select.  Shift: add.  Double-click: all of that type on screen.\nRight-click: move, gather, build, repair, attack; with a building selected, set its rally point.\n" +
                      "Command card letters are hotkeys.  A: attack-move.  S/Z: stop.  H: Command Nexus.  .: next idle Drone.  Space: last alert.  Delete: destroy selected.\n" +
                      "Ctrl+1–9: make a group, 1–9: select it (twice: jump to it).\nArrows / screen edge / middle-drag: pan.  Wheel: zoom.  Alt+middle-drag or [ ]: rotate.  Home: reset view.  F10 / Esc: menu.\n");
            return sb.ToString();
        }

        static World _sw => Match.Instance != null ? Match.Instance.world : null;

        void End(GameFlow flow)
        {
            float w = Mathf.Min(Screen.width - 80f * S, 1150f * S), h = Mathf.Min(Screen.height - 100f * S, 640f * S);
            var r = new Rect(Screen.width * 0.5f - w * 0.5f, Screen.height * 0.5f - h * 0.5f, w, h);
            HdSkin.Panel(r, true);
            HdSkin.Label(new Rect(r.x, r.y + 20f * S, w, 60f * S), flow.playerWon ? "VICTORY" : "DEFEAT", 54f, flow.playerWon ? HdSkin.Gold : HdSkin.Bad, true, TextAnchor.MiddleCenter);
            HdSkin.Label(new Rect(r.x, r.y + 84f * S, w, 28f * S), flow.endHeadline + " — " + flow.endDetail + "  (" + Fmt.Time(flow.endTime) + ")", 18f, HdSkin.Ink, false, TextAnchor.MiddleCenter);

            string[] cols = { "Civilisation", "Era", "Gathered", "Trained", "Lost", "Kills", "Built", "Missiles", "Spy ops", "Trading", "Result" };
            float[] widths = { 0.18f, 0.06f, 0.11f, 0.08f, 0.07f, 0.07f, 0.07f, 0.08f, 0.08f, 0.08f, 0.12f };
            float tx = r.x + 30f * S, tw = w - 60f * S, y = r.y + 136f * S;
            float cx = tx;
            for (int i = 0; i < cols.Length; i++) { HdSkin.Label(new Rect(cx, y, widths[i] * tw, 24f * S), cols[i].ToUpperInvariant(), 13f, HdSkin.Muted, true); cx += widths[i] * tw; }
            y += 30f * S;
            foreach (var p in _w.players)
            {
                cx = tx;
                var c = Color.Lerp(ArtKit.Col(p.colour), Color.white, 0.35f);
                float total = p.gathered.bio + p.gathered.alloy + p.gathered.energy + p.gathered.exotic;
                string result = p.alive ? (p.id == _w.winnerId ? "Winner" : "Standing") : p.resigned ? "Resigned " + Fmt.Time(p.eliminatedAt) : "Eliminated " + Fmt.Time(p.eliminatedAt);
                string[] vals = { p.name + (p.IsHuman ? " (you)" : ""), Content.EraOf(p.era).roman, Fmt.Int(total), p.unitsTrained.ToString(), p.unitsLost.ToString(), p.kills.ToString(), p.buildingsBuilt.ToString(), p.missilesLaunched.ToString(), p.opsSucceeded + "/" + p.opsRun, (p.exoticFromMarket >= 0f ? "+" : "") + Fmt.Int(p.exoticFromMarket), result };
                for (int i = 0; i < vals.Length; i++) { HdSkin.Label(new Rect(cx, y, widths[i] * tw, 26f * S), vals[i], 16f, i == 0 ? c : HdSkin.Ink, i == 0); cx += widths[i] * tw; }
                y += 32f * S;
            }
            float bw = 220f * S, bh = 48f * S, by = r.yMax - 74f * S;
            float bx = r.x + w * 0.5f - (bw * 3f + 24f * S) * 0.5f;
            if (HdSkin.Button(new Rect(bx, by, bw, bh), "PLAY AGAIN", 19f, true, HdSkin.Gold)) flow.Restart();
            if (HdSkin.Button(new Rect(bx + bw + 12f * S, by, bw, bh), "MAIN MENU", 19f)) flow.ToMainMenu();
            if (HdSkin.Button(new Rect(bx + 2f * (bw + 12f * S), by, bw, bh), "QUIT", 19f, true, HdSkin.Bad)) GameFlow.Quit();
        }
    }
}
