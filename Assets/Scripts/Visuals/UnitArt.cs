using System.Collections.Generic;
using UnityEngine;
using Deterrence.Sim;
using static Deterrence.Visuals.ArtKit;

namespace Deterrence.Visuals
{
    /// <summary>
    /// ── UNIT MODELS ─────────────────────────────────────────────────────
    /// Every unit is a machine — hover drones, power-armoured infantry, a
    /// four-legged walker, a tracked siege crawler — built from code out of a few
    /// parts so that legs can walk, turrets can turn and bodies can hover. Parts
    /// are meshed once per unit kind and shared; each civilisation only swaps
    /// materials (see <see cref="ArtKit"/>).
    /// </summary>
    public static class UnitArt
    {
        public sealed class Model
        {
            public Part body;
            public Part head;             // turret / head: aims at targets
            public Part[] legs;           // swing while walking
            public float[] legPhase;
            public Vector3 muzzle;        // in head (or body) space
            public bool hover;            // bobs instead of walking
            public float scale = 1.35f;
        }

        static readonly Dictionary<UnitKind, Model> _models = new Dictionary<UnitKind, Model>();

        public static Model Get(UnitKind k)
        {
            if (_models.TryGetValue(k, out var m)) return m;
            switch (k)
            {
                case UnitKind.Drone:       m = Drone(); break;
                case UnitKind.Scout:       m = Skiff(); break;
                case UnitKind.Strider:     m = Strider(); break;
                case UnitKind.Breaker:     m = Breaker(); break;
                default:                   m = Biped(k); break;
            }
            _models[k] = m;
            return m;
        }

        // ── Drone ─────────────────────────────────────────────────────────

        static Model Drone()
        {
            var mb = new MeshBuilder();
            mb.Blob(S(Slot.Hull), new Vector3(0f, 0.72f, 0f), 0.26f, 3, 0.02f, 0.85f, 8, 14);
            mb.Lathe(S(Slot.Team), new Vector3(0f, 0.66f, 0f), new[] { new Vector2(0.3f, 0f), new Vector2(0.31f, 0.06f), new Vector2(0.3f, 0.12f) }, 16, false);
            mb.Lathe(S(Slot.Dark), new Vector3(0f, 0.38f, 0f), new[] { new Vector2(0.05f, 0f), new Vector2(0.14f, 0.12f), new Vector2(0.18f, 0.3f) }, 10, false);
            mb.Disc(S(Slot.Glow), new Vector3(0f, 0.385f, 0f), 0.09f, 10, false);
            BoxC(mb, Slot.Glass, new Vector3(0f, 0.78f, 0.22f), new Vector3(0.22f, 0.1f, 0.08f));
            BoxC(mb, Slot.Glow, new Vector3(0f, 0.78f, 0.262f), new Vector3(0.14f, 0.03f, 0.01f));
            // Arms with claws.
            for (int s = -1; s <= 1; s += 2)
            {
                var sh = new Vector3(0.24f * s, 0.65f, 0.08f);
                var el = new Vector3(0.3f * s, 0.5f, 0.3f);
                var cl = new Vector3(0.18f * s, 0.42f, 0.42f);
                mb.Beam(S(Slot.Metal), sh, el, 0.05f);
                mb.Beam(S(Slot.Metal), el, cl, 0.04f);
                BoxC(mb, Slot.Team, cl, new Vector3(0.06f, 0.06f, 0.08f));
            }
            // Antenna.
            mb.Beam(S(Slot.Metal), new Vector3(-0.1f, 0.94f, -0.05f), new Vector3(-0.14f, 1.18f, -0.12f), 0.015f);
            BoxC(mb, Slot.TeamGlow, new Vector3(-0.14f, 1.19f, -0.12f), Vector3.one * 0.035f);
            return new Model { body = Make("Drone", mb), hover = true };
        }

        // ── Scout skiff ───────────────────────────────────────────────────

        static Model Skiff()
        {
            var mb = new MeshBuilder();
            var prof = new[] { new Vector2(-0.28f, 0f), new Vector2(0.28f, 0f), new Vector2(0.2f, 0.22f), new Vector2(-0.2f, 0.22f) };
            mb.Extrude(S(Slot.Hull), new Vector3(0f, 0.45f, -0.7f), Vector3.right, Vector3.up, Vector3.forward, prof, 1.1f);
            var nose = new[] { new Vector2(-0.28f, 0f), new Vector2(0.28f, 0f), new Vector2(0.0f, 0.12f) };
            mb.Extrude(S(Slot.Team), new Vector3(0f, 0.45f, 0.4f), Vector3.right, Vector3.up, Vector3.forward, nose, 0.45f);
            mb.Dome(S(Slot.Glass), new Vector3(0f, 0.66f, 0.05f), 0.17f, 12, 0.8f);
            for (int s = -1; s <= 1; s += 2)
            {
                BoxC(mb, Slot.Dark, new Vector3(0.38f * s, 0.5f, -0.35f), new Vector3(0.16f, 0.14f, 0.55f));
                mb.Disc(S(Slot.TeamGlow), new Vector3(0.38f * s, 0.5f, -0.63f), 0.06f, 8, false);
                BoxC(mb, Slot.Glow, new Vector3(0.38f * s, 0.5f, -0.64f), new Vector3(0.1f, 0.1f, 0.01f));
                mb.Card(S(Slot.Team), new Vector3(0.12f * s, 0.67f, -0.6f), new Vector3(0.12f * s, 0.67f, -0.3f), new Vector3(0.14f * s, 0.9f, -0.5f), new Vector3(0.14f * s, 0.9f, -0.62f));
            }
            mb.Disc(S(Slot.Glow), new Vector3(0f, 0.44f, -0.1f), 0.18f, 12, false);
            return new Model { body = Make("Skiff", mb), hover = true, muzzle = new Vector3(0f, 0.55f, 0.85f) };
        }

        // ── Bipeds ────────────────────────────────────────────────────────

        static Model Biped(UnitKind k)
        {
            var body = new MeshBuilder();
            bool slim = k == UnitKind.Marksman;
            float w = slim ? 0.42f : 0.5f;
            // Pelvis, torso, chest plate, backpack.
            BoxC(body, Slot.Dark, new Vector3(0f, 0.78f, 0f), new Vector3(w * 0.7f, 0.14f, 0.26f));
            Block(body, Slot.Hull, new Vector3(0f, 0.86f, 0f), new Vector3(w, 0.46f, 0.32f), 0.06f);
            BoxC(body, Slot.Team, new Vector3(0f, 1.12f, 0.17f), new Vector3(w * 0.7f, 0.22f, 0.04f));
            BoxC(body, Slot.Dark, new Vector3(0f, 1.08f, -0.22f), new Vector3(w * 0.75f, 0.36f, 0.16f));
            BoxC(body, Slot.Glow, new Vector3(0f, 1.0f, -0.305f), new Vector3(w * 0.4f, 0.04f, 0.01f));
            // Shoulders.
            for (int s = -1; s <= 1; s += 2)
            {
                BoxC(body, Slot.Team, new Vector3((w * 0.5f + 0.08f) * s, 1.27f, 0f), new Vector3(0.2f, 0.12f, 0.26f));
                body.Beam(S(Slot.Metal), new Vector3((w * 0.5f + 0.08f) * s, 1.22f, 0f), new Vector3((w * 0.5f + 0.06f) * s, 0.98f, 0.12f), 0.08f);
            }
            // Head with visor.
            BoxC(body, Slot.Dark, new Vector3(0f, 1.42f, 0.02f), new Vector3(0.2f, 0.2f, 0.22f));
            BoxC(body, Slot.TeamGlow, new Vector3(0f, 1.44f, 0.135f), new Vector3(0.16f, 0.05f, 0.01f));
            Vector3 muzzle;
            switch (k)
            {
                case UnitKind.Lancer:
                {
                    var a = new Vector3(0.32f, 0.95f, 0.25f);
                    body.Beam(S(Slot.Metal), a - new Vector3(0.05f, 0.45f, 0.35f), a + new Vector3(0.08f, 0.9f, 0.55f), 0.05f);
                    var tip = a + new Vector3(0.08f, 0.9f, 0.55f);
                    body.Beam(S(Slot.TeamGlow), tip, tip + new Vector3(0.02f, 0.28f, 0.17f), 0.07f);
                    // Arm shield.
                    BoxC(body, Slot.Team, new Vector3(-0.38f, 1.0f, 0.18f), new Vector3(0.06f, 0.42f, 0.3f));
                    muzzle = tip;
                    break;
                }
                case UnitKind.Marksman:
                {
                    BoxC(body, Slot.Metal, new Vector3(0.18f, 1.1f, 0.42f), new Vector3(0.07f, 0.09f, 0.95f));
                    BoxC(body, Slot.Dark, new Vector3(0.18f, 1.18f, 0.3f), new Vector3(0.05f, 0.06f, 0.24f));
                    body.Disc(S(Slot.Glow), new Vector3(0.18f, 1.18f, 0.42f), 0.025f, 8, true);
                    // Sensor antenna.
                    body.Beam(S(Slot.Metal), new Vector3(-0.08f, 1.5f, -0.05f), new Vector3(-0.12f, 1.85f, -0.12f), 0.015f);
                    muzzle = new Vector3(0.18f, 1.1f, 0.92f);
                    break;
                }
                case UnitKind.Interceptor:
                {
                    for (int s = -1; s <= 1; s += 2)
                    {
                        BoxC(body, Slot.Dark, new Vector3(0.28f * s, 1.48f, -0.05f), new Vector3(0.16f, 0.16f, 0.36f));
                        BoxC(body, Slot.TeamGlow, new Vector3(0.28f * s, 1.48f, 0.135f), new Vector3(0.1f, 0.1f, 0.01f));
                    }
                    BoxC(body, Slot.Metal, new Vector3(0.3f, 0.98f, 0.3f), new Vector3(0.06f, 0.06f, 0.4f));
                    muzzle = new Vector3(0.28f, 1.48f, 0.2f);
                    break;
                }
                default: // Trooper
                {
                    BoxC(body, Slot.Metal, new Vector3(0.24f, 1.02f, 0.36f), new Vector3(0.09f, 0.12f, 0.6f));
                    BoxC(body, Slot.Dark, new Vector3(0.24f, 0.94f, 0.3f), new Vector3(0.06f, 0.14f, 0.08f));
                    BoxC(body, Slot.Glow, new Vector3(0.24f, 1.02f, 0.665f), new Vector3(0.04f, 0.04f, 0.01f));
                    muzzle = new Vector3(0.24f, 1.02f, 0.68f);
                    break;
                }
            }

            var legs = new Part[2];
            for (int i = 0; i < 2; i++)
            {
                float s = i == 0 ? -1f : 1f;
                var lb = new MeshBuilder();
                lb.Beam(S(Slot.Metal), Vector3.zero, new Vector3(0f, -0.36f, 0.04f), 0.12f);
                BoxC(lb, Slot.Team, new Vector3(0f, -0.2f, 0.07f), new Vector3(0.13f, 0.2f, 0.06f));
                lb.Beam(S(Slot.Dark), new Vector3(0f, -0.36f, 0.04f), new Vector3(0f, -0.66f, -0.04f), 0.1f);
                BoxC(lb, Slot.Dark, new Vector3(0f, -0.68f, 0.04f), new Vector3(0.13f, 0.06f, 0.26f));
                legs[i] = Make("Leg" + i, lb, new Vector3(0.13f * s, 0.74f, 0f));
            }
            return new Model { body = Make(k.ToString(), body), legs = legs, legPhase = new[] { 0f, Mathf.PI }, muzzle = muzzle };
        }

        // ── Strider ───────────────────────────────────────────────────────

        static Model Strider()
        {
            var body = new MeshBuilder();
            Block(body, Slot.Hull, new Vector3(0f, 0.95f, -0.05f), new Vector3(0.85f, 0.42f, 1.15f), 0.1f);
            BoxC(body, Slot.Team, new Vector3(0f, 1.2f, 0.52f), new Vector3(0.6f, 0.2f, 0.12f));
            BoxC(body, Slot.Dark, new Vector3(0f, 0.9f, -0.62f), new Vector3(0.6f, 0.3f, 0.2f));
            BoxC(body, Slot.Glow, new Vector3(0f, 0.9f, -0.725f), new Vector3(0.4f, 0.06f, 0.01f));
            var head = new MeshBuilder();
            Block(head, Slot.Dark, new Vector3(0f, 0f, 0f), new Vector3(0.52f, 0.26f, 0.6f), 0.06f);
            BoxC(head, Slot.TeamGlow, new Vector3(0f, 0.14f, 0.305f), new Vector3(0.36f, 0.05f, 0.01f));
            for (int s = -1; s <= 1; s += 2)
            {
                head.Lathe(S(Slot.Metal), new Vector3(0.14f * s, 0.1f, 0.25f), new[] { new Vector2(0.05f, 0f), new Vector2(0.05f, 0.01f) }, 8, false);
                BoxC(head, Slot.Metal, new Vector3(0.14f * s, 0.1f, 0.55f), new Vector3(0.07f, 0.07f, 0.6f));
                BoxC(head, Slot.Glow, new Vector3(0.14f * s, 0.1f, 0.855f), new Vector3(0.04f, 0.04f, 0.01f));
            }
            var legs = new Part[4];
            var phase = new float[4];
            for (int i = 0; i < 4; i++)
            {
                float sx = (i % 2 == 0) ? -1f : 1f, sz = i < 2 ? 1f : -1f;
                var lb = new MeshBuilder();
                var knee = new Vector3(0.38f * sx, 0.35f, 0.22f * sz);
                var foot = new Vector3(0.48f * sx, -0.88f, 0.3f * sz);
                lb.Beam(S(Slot.Metal), Vector3.zero, knee, 0.12f);
                BoxC(lb, Slot.Team, knee, new Vector3(0.16f, 0.16f, 0.16f));
                lb.Beam(S(Slot.Dark), knee, foot, 0.1f);
                lb.Lathe(S(Slot.Dark), foot - Vector3.up * 0.04f, new[] { new Vector2(0.12f, 0f), new Vector2(0.08f, 0.08f) }, 8, true);
                legs[i] = Make("StriderLeg" + i, lb, new Vector3(0.36f * sx, 0.92f, 0.4f * sz));
                phase[i] = (i == 0 || i == 3) ? 0f : Mathf.PI;
            }
            var hp = Make("StriderHead", head, new Vector3(0f, 1.42f, 0.05f));
            return new Model { body = Make("Strider", body), head = hp, legs = legs, legPhase = phase, muzzle = new Vector3(0.14f, 0.1f, 0.86f) };
        }

        // ── Breaker ───────────────────────────────────────────────────────

        static Model Breaker()
        {
            var body = new MeshBuilder();
            for (int s = -1; s <= 1; s += 2)
            {
                var prof = new[] { new Vector2(-0.82f, 0.1f), new Vector2(0.82f, 0.1f), new Vector2(0.95f, 0.35f), new Vector2(0.75f, 0.55f), new Vector2(-0.75f, 0.55f), new Vector2(-0.95f, 0.35f) };
                body.Extrude(S(Slot.Dark), new Vector3(0.55f * s - 0.13f, 0f, 0f), Vector3.forward, Vector3.up, Vector3.right, prof, 0.26f);
                for (int k = -3; k <= 3; k++)
                    body.Lathe(S(Slot.Metal), new Vector3(0.55f * s - 0.14f, 0.28f, k * 0.24f), new[] { new Vector2(0.11f, 0f), new Vector2(0.11f, 0.28f) }, 8, true);
            }
            Block(body, Slot.Hull, new Vector3(0f, 0.45f, 0f), new Vector3(0.9f, 0.4f, 1.5f), 0.08f);
            BoxC(body, Slot.Team, new Vector3(0f, 0.72f, 0.6f), new Vector3(0.7f, 0.12f, 0.25f));
            var head = new MeshBuilder();
            head.Lathe(S(Slot.Dark), Vector3.zero, new[] { new Vector2(0.42f, 0f), new Vector2(0.4f, 0.22f), new Vector2(0.28f, 0.32f) }, 12, true);
            // Arc cannon: a barrel wrapped in glowing coils.
            head.Box(S(Slot.Metal), new Vector3(0f, 0.12f, 0.75f), new Vector3(0.16f, 0.16f, 1.2f));
            for (int c = 0; c < 4; c++)
                head.Lathe(S(Slot.TeamGlow), new Vector3(0f, 0.2f, 0.45f + c * 0.22f), new[] { new Vector2(0.15f, -0.06f), new Vector2(0.15f, 0.06f) }, 10, false);
            head.Lathe(S(Slot.Glow), new Vector3(0f, 0.2f, 1.42f), new[] { new Vector2(0.11f, -0.03f), new Vector2(0.11f, 0.03f) }, 10, true);
            var hp = Make("BreakerHead", head, new Vector3(0f, 0.85f, -0.15f));
            return new Model { body = Make("Breaker", body), head = hp, muzzle = new Vector3(0f, 0.2f, 1.45f), scale = 1.4f };
        }
    }
}
