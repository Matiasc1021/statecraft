using System.Collections.Generic;
using UnityEngine;
using Deterrence.Sim;
using static Deterrence.Visuals.ArtKit;

namespace Deterrence.Visuals
{
    /// <summary>
    /// ── BUILDING MODELS ─────────────────────────────────────────────────
    /// Fifteen structures in one architectural language: dark armoured plinths,
    /// light hull plating with seams that glow in the civilisation's colour,
    /// team-painted trim and lit glass. Moving parts (the Nexus ring, the
    /// extractor drill, turret heads, the silo's missile) are separate parts so
    /// the view can animate them. Model origin = footprint centre at ground level.
    /// </summary>
    public static class BuildingArt
    {
        public sealed class Model
        {
            public Part body;
            public Part spinner;       // rotates continuously (ring, drill, crane)
            public float spinRate;
            public Part head;          // aims (turret)
            public Part missile;       // silo payload, shown when armed
            public Part crop;          // farm crop, scales with what is left
            public Vector3 smoke;      // plume origin (zero = none)
            public float height;
        }

        static readonly Dictionary<BuildingKind, Model> _models = new Dictionary<BuildingKind, Model>();

        public static Model Get(BuildingKind k)
        {
            if (_models.TryGetValue(k, out var m)) return m;
            m = Build(k);
            _models[k] = m;
            return m;
        }

        static Model Build(BuildingKind k)
        {
            float half = Content.Building(k).size * 0.5f - 0.08f;
            var mb = new MeshBuilder();
            var m = new Model();
            // Plinth: every building sits on a low armoured pad that hides the terrain seam.
            if (k != BuildingKind.Farm)
            {
                mb.Box(S(Slot.Dark), new Vector3(0f, -0.6f, 0f), new Vector3(half * 2f, 0.78f, half * 2f), 0f, null, false);
                BoxC(mb, Slot.TeamGlow, new Vector3(half - 0.02f, 0.12f, 0f), new Vector3(0.02f, 0.04f, half * 1.2f));
                BoxC(mb, Slot.TeamGlow, new Vector3(-half + 0.02f, 0.12f, 0f), new Vector3(0.02f, 0.04f, half * 1.2f));
            }
            switch (k)
            {
                case BuildingKind.Nexus:
                {
                    mb.Lathe(S(Slot.Dark), new Vector3(0f, 0.18f, 0f), new[] { new Vector2(1.95f, 0f), new Vector2(1.85f, 0.3f), new Vector2(1.7f, 0.32f) }, 8, true);
                    mb.Lathe(S(Slot.Hull), new Vector3(0f, 0.5f, 0f), new[] { new Vector2(1.6f, 0f), new Vector2(1.55f, 1.2f), new Vector2(1.3f, 1.5f) }, 8, true, false, S(Slot.Dark));
                    mb.Lathe(S(Slot.Glass), new Vector3(0f, 1.25f, 0f), new[] { new Vector2(1.565f, 0f), new Vector2(1.56f, 0.18f) }, 8, false);
                    mb.Lathe(S(Slot.Hull), new Vector3(0f, 2.0f, 0f), new[] { new Vector2(1.05f, 0f), new Vector2(1.0f, 0.9f), new Vector2(0.8f, 1.1f) }, 8, true, false, S(Slot.Team));
                    mb.Cylinder(S(Slot.Dark), new Vector3(0f, 3.1f, 0f), 0.42f, 1.4f, 12, false);
                    mb.Lathe(S(Slot.Glass), new Vector3(0f, 3.7f, 0f), new[] { new Vector2(0.44f, 0f), new Vector2(0.44f, 0.35f) }, 12, false);
                    mb.Dome(S(Slot.Team), new Vector3(0f, 4.5f, 0f), 0.46f, 14, 0.7f);
                    mb.Beam(S(Slot.Metal), new Vector3(0f, 4.8f, 0f), new Vector3(0f, 6.2f, 0f), 0.06f);
                    BoxC(mb, Slot.TeamGlow, new Vector3(0f, 6.25f, 0f), Vector3.one * 0.12f);
                    for (int i = 0; i < 4; i++)
                    {
                        float a = i * Mathf.PI * 0.5f + Mathf.PI * 0.25f;
                        var d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                        mb.Box(S(Slot.Dark), d * 1.55f + Vector3.up * 0.2f, new Vector3(0.6f, 1.1f, 0.6f), a * Mathf.Rad2Deg);
                        mb.Box(S(Slot.Team), d * 1.55f + Vector3.up * 1.3f, new Vector3(0.45f, 0.12f, 0.45f), a * Mathf.Rad2Deg);
                        BoxC(mb, Slot.Glow, d * 1.86f + Vector3.up * 0.8f, new Vector3(0.05f, 0.5f, 0.05f));
                    }
                    BoxC(mb, Slot.Glow, new Vector3(0f, 0.9f, 1.58f), new Vector3(0.7f, 0.7f, 0.04f));
                    var ring = new MeshBuilder();
                    ring.Lathe(S(Slot.TeamGlow), Vector3.zero, new[] { new Vector2(1.35f, -0.03f), new Vector2(1.38f, 0f), new Vector2(1.35f, 0.03f) }, 32, false);
                    for (int i = 0; i < 3; i++) { float a = i * 2.094f; ring.Beam(S(Slot.Metal), Vector3.zero, new Vector3(Mathf.Cos(a) * 1.36f, 0f, Mathf.Sin(a) * 1.36f), 0.04f); }
                    m.spinner = Make("NexusRing", ring, new Vector3(0f, 3.45f, 0f)); m.spinRate = 25f;
                    m.height = 6.3f;
                    break;
                }
                case BuildingKind.Habitat:
                {
                    for (int i = 0; i < 2; i++)
                    {
                        var c = new Vector3(i == 0 ? -0.2f : 0.25f, 0.18f + i * 0.85f, i == 0 ? 0.1f : -0.15f);
                        mb.Lathe(S(Slot.Hull), c, new[] { new Vector2(0.55f, 0f), new Vector2(0.62f, 0.25f), new Vector2(0.6f, 0.6f), new Vector2(0.4f, 0.82f) }, 10, true, false, S(Slot.Team));
                        mb.Lathe(S(Slot.Glow), c + Vector3.up * 0.42f, new[] { new Vector2(0.625f, 0f), new Vector2(0.62f, 0.08f) }, 10, false);
                    }
                    mb.Beam(S(Slot.Metal), new Vector3(0.45f, 1.8f, -0.1f), new Vector3(0.45f, 2.4f, -0.1f), 0.03f);
                    m.height = 2.4f;
                    break;
                }
                case BuildingKind.Refinery:
                {
                    Block(mb, Slot.Hull, new Vector3(-0.3f, 0.18f, 0f), new Vector3(1.9f, 1.4f, 2.4f));
                    mb.Extrude(S(Slot.Team), new Vector3(-0.3f, 1.58f, -1.2f), Vector3.right, Vector3.up, Vector3.forward,
                               new[] { new Vector2(-0.95f, 0f), new Vector2(0.95f, 0f), new Vector2(0f, 0.55f) }, 2.4f, S(Slot.Dark));
                    BoxC(mb, Slot.Glow, new Vector3(-0.3f, 0.75f, 1.21f), new Vector3(1.0f, 0.9f, 0.03f));
                    for (int i = 0; i < 3; i++)
                    for (int j = 0; j < 2; j++)
                        mb.Box(S(Slot.Metal), new Vector3(1.05f, 0.18f + j * 0.2f, -0.8f + i * 0.45f + j * 0.1f), new Vector3(0.5f, 0.18f, 0.3f));
                    mb.Cylinder(S(Slot.Dark), new Vector3(1.0f, 0.18f, 0.9f), 0.12f, 2.2f, 8, true);
                    var crane = new MeshBuilder();
                    crane.Beam(S(Slot.Team), Vector3.zero, new Vector3(-1.4f, 0.1f, 0f), 0.12f);
                    crane.Beam(S(Slot.Metal), new Vector3(-1.3f, 0.05f, 0f), new Vector3(-1.3f, -0.8f, 0f), 0.02f);
                    BoxC(crane, Slot.Dark, new Vector3(-1.3f, -0.85f, 0f), new Vector3(0.18f, 0.1f, 0.18f));
                    m.spinner = Make("Crane", crane, new Vector3(1.0f, 2.35f, 0.9f)); m.spinRate = 12f;
                    m.height = 2.5f;
                    break;
                }
                case BuildingKind.Extractor:
                {
                    mb.Box(S(Slot.Metal), new Vector3(0f, 0.18f, 0f), new Vector3(2.6f, 0.2f, 2.6f));
                    for (int i = 0; i < 4; i++)
                    {
                        float a = i * Mathf.PI * 0.5f + 0.785f;
                        var foot = new Vector3(Mathf.Cos(a) * 0.9f, 0.38f, Mathf.Sin(a) * 0.9f);
                        mb.Beam(S(Slot.Team), foot, new Vector3(Mathf.Cos(a) * 0.25f, 3.0f, Mathf.Sin(a) * 0.25f), 0.1f);
                    }
                    for (int h = 1; h < 4; h++) mb.Lathe(S(Slot.Metal), new Vector3(0f, h * 0.7f, 0f), new[] { new Vector2(0.9f - h * 0.2f, 0f), new Vector2(0.9f - h * 0.2f, 0.06f) }, 4, false);
                    BoxC(mb, Slot.Dark, new Vector3(0f, 3.05f, 0f), new Vector3(0.6f, 0.3f, 0.6f));
                    for (int t = -1; t <= 1; t += 2)
                    {
                        mb.Cylinder(S(Slot.Hull), new Vector3(0.85f * t, 0.38f, -0.85f), 0.36f, 0.9f, 12, false);
                        mb.Dome(S(Slot.Hull), new Vector3(0.85f * t, 1.28f, -0.85f), 0.36f, 12, 0.6f);
                        mb.Lathe(S(Slot.TeamGlow), new Vector3(0.85f * t, 0.9f, -0.85f), new[] { new Vector2(0.365f, 0f), new Vector2(0.365f, 0.06f) }, 12, false);
                    }
                    var drill = new MeshBuilder();
                    drill.Lathe(S(Slot.Metal), Vector3.zero, new[] { new Vector2(0.28f, 0f), new Vector2(0.24f, 0.8f), new Vector2(0.05f, 1.6f) }, 6, false);
                    drill.Lathe(S(Slot.Glow), Vector3.up * 0.3f, new[] { new Vector2(0.27f, 0f), new Vector2(0.26f, 0.08f) }, 6, false);
                    var dp = Make("Drill", drill, new Vector3(0f, 0.38f, 0f));
                    m.spinner = dp; m.spinRate = 160f;
                    m.height = 3.3f;
                    break;
                }
                case BuildingKind.BioDome:
                {
                    mb.Lathe(S(Slot.Hull), new Vector3(0f, 0.18f, 0f), new[] { new Vector2(1.4f, 0f), new Vector2(1.35f, 0.35f) }, 16, true, false, S(Slot.Dark));
                    mb.Dome(S(Slot.Glass), new Vector3(0f, 0.53f, 0f), 1.25f, 20, 0.85f);
                    for (int i = 0; i < 8; i++)
                    {
                        float a = i * Mathf.PI / 4f;
                        Vector3 prev = new Vector3(Mathf.Cos(a) * 1.27f, 0.53f, Mathf.Sin(a) * 1.27f);
                        for (int s = 1; s <= 6; s++)
                        {
                            float t = s / 6f * Mathf.PI * 0.5f;
                            var p = new Vector3(Mathf.Cos(a) * Mathf.Cos(t) * 1.27f, 0.53f + Mathf.Sin(t) * 1.27f * 0.85f, Mathf.Sin(a) * Mathf.Cos(t) * 1.27f);
                            mb.Beam(S(Slot.Team), prev, p, 0.05f);
                            prev = p;
                        }
                    }
                    for (int i = 0; i < 5; i++) mb.Blob(S(Slot.Green), new Vector3(Mathf.Cos(i * 1.3f) * 0.6f, 0.75f, Mathf.Sin(i * 1.3f) * 0.6f), 0.28f, i, 0.3f, 1f, 5, 8);
                    m.height = 1.7f;
                    break;
                }
                case BuildingKind.Farm:
                {
                    mb.Box(S(Slot.Dark), new Vector3(0f, -0.3f, 0f), new Vector3(half * 2f, 0.38f, half * 2f), 0f, S(Slot.Metal), false);
                    for (int r = -1; r <= 1; r++)
                    {
                        mb.Box(S(Slot.Hull), new Vector3(r * 0.92f, 0.08f, 0f), new Vector3(0.7f, 0.12f, 2.6f));
                        BoxC(mb, Slot.TeamGlow, new Vector3(r * 0.92f + 0.36f, 0.16f, 0f), new Vector3(0.02f, 0.03f, 2.5f));
                    }
                    var crop = new MeshBuilder();
                    for (int r = -1; r <= 1; r++)
                    for (int j = 0; j < 7; j++)
                        crop.Blob(S(Slot.Green), new Vector3(r * 0.92f, 0.12f, -1.1f + j * 0.37f), 0.2f, r * 11 + j, 0.4f, 1.1f, 4, 6);
                    m.crop = Make("Crop", crop, new Vector3(0f, 0.2f, 0f));
                    m.height = 0.6f;
                    break;
                }
                case BuildingKind.Barracks:
                {
                    var prof = new[] { new Vector2(-1.25f, 0f), new Vector2(1.25f, 0f), new Vector2(1.0f, 1.3f), new Vector2(-1.0f, 1.3f) };
                    mb.Extrude(S(Slot.Hull), new Vector3(0f, 0.18f, -1.2f), Vector3.right, Vector3.up, Vector3.forward, prof, 2.4f, S(Slot.Dark));
                    Block(mb, Slot.Dark, new Vector3(0f, 1.48f, 0f), new Vector3(1.6f, 0.35f, 1.8f));
                    BoxC(mb, Slot.Glow, new Vector3(0f, 0.65f, 1.21f), new Vector3(0.8f, 0.8f, 0.03f));
                    BoxC(mb, Slot.Team, new Vector3(0f, 1.15f, 1.22f), new Vector3(1.6f, 0.18f, 0.03f));
                    for (int s = -1; s <= 1; s += 2)
                    {
                        mb.Beam(S(Slot.Metal), new Vector3(1.0f * s, 1.83f, 0.6f), new Vector3(1.0f * s, 2.9f, 0.6f), 0.05f);
                        mb.Card(S(Slot.Team), new Vector3(1.0f * s, 2.85f, 0.6f), new Vector3(1.0f * s, 2.85f, 1.15f), new Vector3(1.0f * s, 2.25f, 1.1f), new Vector3(1.0f * s, 2.25f, 0.6f));
                    }
                    m.height = 2.9f;
                    break;
                }
                case BuildingKind.Range:
                {
                    Block(mb, Slot.Hull, new Vector3(-0.4f, 0.18f, 0f), new Vector3(1.6f, 1.1f, 2.6f));
                    BoxC(mb, Slot.Team, new Vector3(-0.4f, 1.22f, 0f), new Vector3(1.65f, 0.12f, 2.65f));
                    BoxC(mb, Slot.Glass, new Vector3(0.405f, 0.8f, 0f), new Vector3(0.03f, 0.35f, 2.0f));
                    for (int i = 0; i < 3; i++)
                    {
                        var p = new Vector3(1.0f, 0.18f, -0.9f + i * 0.9f);
                        mb.Beam(S(Slot.Metal), p, p + Vector3.up * 0.7f, 0.04f);
                        mb.Disc(S(Slot.TeamGlow), p + new Vector3(0.03f, 0.85f, 0f), 0.16f, 12, true);
                        mb.Lathe(S(Slot.Dark), p + Vector3.up * 0.7f, new[] { new Vector2(0.18f, 0f), new Vector2(0.18f, 0.32f) }, 12, true, false, S(Slot.Team));
                    }
                    var dish = new MeshBuilder();
                    dish.Beam(S(Slot.Metal), Vector3.zero, Vector3.up * 0.9f, 0.05f);
                    dish.Lathe(S(Slot.Hull), Vector3.up * 0.9f, new[] { new Vector2(0.05f, 0f), new Vector2(0.45f, 0.18f) }, 14, false);
                    m.spinner = Make("Dish", dish, new Vector3(-0.8f, 1.28f, -0.7f)); m.spinRate = 30f;
                    m.height = 2.4f;
                    break;
                }
                case BuildingKind.MechBay:
                {
                    var prof = new[] { new Vector2(-1.3f, 0f), new Vector2(1.3f, 0f), new Vector2(1.3f, 1.5f), new Vector2(0.7f, 2.2f), new Vector2(-0.7f, 2.2f), new Vector2(-1.3f, 1.5f) };
                    mb.Extrude(S(Slot.Hull), new Vector3(0f, 0.18f, -1.25f), Vector3.right, Vector3.up, Vector3.forward, prof, 2.5f, S(Slot.Dark));
                    BoxC(mb, Slot.Dark, new Vector3(0f, 1.0f, 1.26f), new Vector3(1.6f, 1.6f, 0.04f));
                    for (int i = 0; i < 4; i++) BoxC(mb, Slot.Team, new Vector3(0f, 0.35f + i * 0.38f, 1.285f), new Vector3(1.6f, 0.06f, 0.02f));
                    BoxC(mb, Slot.Glow, new Vector3(0f, 1.9f, 1.27f), new Vector3(1.2f, 0.08f, 0.02f));
                    for (int s = -1; s <= 1; s += 2) mb.Beam(S(Slot.Metal), new Vector3(1.2f * s, 2.0f, -1.0f), new Vector3(0.6f * s, 2.9f, -1.0f), 0.08f);
                    mb.Beam(S(Slot.Team), new Vector3(-0.6f, 2.9f, -1.0f), new Vector3(0.6f, 2.9f, -1.0f), 0.1f);
                    m.height = 3f;
                    break;
                }
                case BuildingKind.Armory:
                {
                    Block(mb, Slot.Dark, new Vector3(0f, 0.18f, 0f), new Vector3(2.4f, 0.9f, 2.4f));
                    Block(mb, Slot.Hull, new Vector3(0f, 1.08f, 0f), new Vector3(1.9f, 0.9f, 1.9f));
                    mb.Lathe(S(Slot.Team), new Vector3(0f, 1.98f, 0f), new[] { new Vector2(0.6f, 0f), new Vector2(0.5f, 0.4f), new Vector2(0.2f, 0.5f) }, 8, true);
                    BoxC(mb, Slot.TeamGlow, new Vector3(0f, 0.6f, 1.21f), new Vector3(1.0f, 0.35f, 0.03f));
                    for (int i = 0; i < 4; i++) mb.Beam(S(Slot.Metal), new Vector3(-0.9f + i * 0.25f, 0.2f, 1.3f), new Vector3(-0.8f + i * 0.25f, 0.95f, 1.25f), 0.04f);
                    mb.Cylinder(S(Slot.Metal), new Vector3(0.8f, 1.98f, -0.6f), 0.15f, 0.9f, 8, true);
                    m.smoke = new Vector3(0.8f, 2.95f, -0.6f);
                    m.height = 2.9f;
                    break;
                }
                case BuildingKind.Foundry:
                {
                    Block(mb, Slot.Hull, new Vector3(-0.3f, 0.18f, 0.2f), new Vector3(3.0f, 2.0f, 3.2f));
                    mb.Extrude(S(Slot.Dark), new Vector3(-0.3f, 2.18f, -1.4f), Vector3.right, Vector3.up, Vector3.forward,
                               new[] { new Vector2(-1.5f, 0f), new Vector2(1.5f, 0f), new Vector2(1.5f, 0.3f), new Vector2(0f, 0.7f), new Vector2(-1.5f, 0.3f) }, 3.2f, S(Slot.Team));
                    BoxC(mb, Slot.TeamGlow, new Vector3(-0.3f, 0.9f, 1.81f), new Vector3(1.8f, 1.2f, 0.03f));
                    for (int s = 0; s < 2; s++)
                    {
                        var p = new Vector3(1.45f, 0.18f, -1.0f + s * 0.9f);
                        mb.Cylinder(S(Slot.Dark), p, 0.28f, 3.8f, 12, true);
                        mb.Lathe(S(Slot.Team), p + Vector3.up * 3.3f, new[] { new Vector2(0.29f, 0f), new Vector2(0.29f, 0.12f) }, 12, false);
                    }
                    m.smoke = new Vector3(1.45f, 4.0f, -1.0f);
                    m.height = 4f;
                    break;
                }
                case BuildingKind.Turret:
                {
                    mb.Lathe(S(Slot.Dark), new Vector3(0f, 0.18f, 0f), new[] { new Vector2(0.8f, 0f), new Vector2(0.62f, 0.9f), new Vector2(0.5f, 1.0f) }, 8, true);
                    mb.Lathe(S(Slot.TeamGlow), new Vector3(0f, 0.75f, 0f), new[] { new Vector2(0.67f, 0f), new Vector2(0.65f, 0.06f) }, 8, false);
                    var head = new MeshBuilder();
                    Block(head, Slot.Hull, Vector3.zero, new Vector3(0.8f, 0.45f, 0.9f), 0.06f);
                    BoxC(head, Slot.Team, new Vector3(0f, 0.3f, -0.1f), new Vector3(0.6f, 0.2f, 0.6f));
                    for (int s = -1; s <= 1; s += 2)
                    {
                        BoxC(head, Slot.Metal, new Vector3(0.18f * s, 0.22f, 0.8f), new Vector3(0.09f, 0.09f, 0.9f));
                        BoxC(head, Slot.Glow, new Vector3(0.18f * s, 0.22f, 1.255f), new Vector3(0.05f, 0.05f, 0.01f));
                    }
                    BoxC(head, Slot.TeamGlow, new Vector3(0f, 0.25f, 0.455f), new Vector3(0.3f, 0.06f, 0.01f));
                    m.head = Make("TurretHead", head, new Vector3(0f, 1.18f, 0f));
                    m.height = 1.7f;
                    break;
                }
                case BuildingKind.Directorate:
                {
                    // A windowless block with a single dark glass band and a turning sensor mast.
                    Block(mb, Slot.Dark, new Vector3(0f, 0.18f, 0f), new Vector3(2.5f, 1.5f, 2.5f));
                    BoxC(mb, Slot.Glass, new Vector3(0f, 1.2f, 1.26f), new Vector3(2.1f, 0.18f, 0.03f));
                    BoxC(mb, Slot.TeamGlow, new Vector3(0f, 0.5f, 1.26f), new Vector3(0.7f, 0.06f, 0.02f));
                    Block(mb, Slot.Hull, new Vector3(0f, 1.68f, -0.2f), new Vector3(1.4f, 0.5f, 1.4f));
                    BoxC(mb, Slot.Team, new Vector3(0f, 1.95f, -0.2f), new Vector3(1.45f, 0.08f, 1.45f));
                    mb.Beam(S(Slot.Metal), new Vector3(0f, 2.18f, -0.2f), new Vector3(0f, 3.4f, -0.2f), 0.05f);
                    var mast = new MeshBuilder();
                    mast.Beam(S(Slot.Metal), new Vector3(-0.5f, 0f, 0f), new Vector3(0.5f, 0f, 0f), 0.04f);
                    BoxC(mast, Slot.Glow, new Vector3(0.5f, 0.06f, 0f), new Vector3(0.12f, 0.12f, 0.12f));
                    BoxC(mast, Slot.Dark, new Vector3(-0.5f, 0.06f, 0f), new Vector3(0.12f, 0.12f, 0.12f));
                    m.spinner = Make("Mast", mast, new Vector3(0f, 3.3f, -0.2f)); m.spinRate = 40f;
                    m.height = 3.5f;
                    break;
                }
                case BuildingKind.Exchange:
                {
                    // A low trading hall with a glass front and a tower whose ticker ring turns.
                    Block(mb, Slot.Hull, new Vector3(0f, 0.18f, 0.3f), new Vector3(2.6f, 0.9f, 1.8f));
                    BoxC(mb, Slot.Glass, new Vector3(0f, 0.65f, 1.21f), new Vector3(2.2f, 0.5f, 0.03f));
                    BoxC(mb, Slot.Team, new Vector3(0f, 1.12f, 0.3f), new Vector3(2.65f, 0.1f, 1.85f));
                    for (int i = 0; i < 3; i++)
                        BoxC(mb, Slot.TeamGlow, new Vector3(-0.8f + i * 0.8f, 0.95f, 1.225f), new Vector3(0.5f, 0.06f, 0.02f));
                    mb.Cylinder(S(Slot.Dark), new Vector3(0f, 0.18f, -0.85f), 0.42f, 2.9f, 10, true);
                    mb.Lathe(S(Slot.Glass), new Vector3(0f, 2.4f, -0.85f), new[] { new Vector2(0.44f, 0f), new Vector2(0.44f, 0.35f) }, 10, false);
                    mb.Lathe(S(Slot.Team), new Vector3(0f, 3.08f, -0.85f), new[] { new Vector2(0.45f, 0f), new Vector2(0.3f, 0.2f), new Vector2(0.05f, 0.3f) }, 10, true);
                    var ticker = new MeshBuilder();
                    ticker.Ring(S(Slot.Dark), Vector3.zero, 0.6f, 0.78f, 24);
                    ticker.Lathe(S(Slot.Glow), Vector3.zero, new[] { new Vector2(0.79f, 0f), new Vector2(0.79f, 0.12f) }, 24, false);
                    m.spinner = Make("Ticker", ticker, new Vector3(0f, 1.9f, -0.85f)); m.spinRate = 25f;
                    m.height = 3.4f;
                    break;
                }
                case BuildingKind.Silo:
                {
                    mb.Lathe(S(Slot.Hull), new Vector3(0f, 0.18f, 0f), new[] { new Vector2(1.35f, 0f), new Vector2(1.3f, 0.5f), new Vector2(1.1f, 0.6f) }, 16, false);
                    mb.Ring(S(Slot.Dark), new Vector3(0f, 0.78f, 0f), 0.62f, 1.1f, 24);
                    mb.Disc(S(Slot.Metal), new Vector3(0f, 0.2f, 0f), 0.62f, 16, true);
                    mb.Lathe(S(Slot.TeamGlow), new Vector3(0f, 0.78f, 0f), new[] { new Vector2(0.64f, 0f), new Vector2(0.64f, 0.04f) }, 20, false);
                    for (int i = 0; i < 6; i++)
                    {
                        float a = i * Mathf.PI / 3f;
                        mb.Box(S(Slot.Team), new Vector3(Mathf.Cos(a) * 1.15f, 0.7f, Mathf.Sin(a) * 1.15f), new Vector3(0.25f, 0.15f, 0.12f), -a * Mathf.Rad2Deg);
                    }
                    for (int s = -1; s <= 1; s += 2)
                    {
                        BoxC(mb, Slot.Dark, new Vector3(1.0f * s, 0.6f, 1.0f), new Vector3(0.35f, 0.8f, 0.35f));
                        BoxC(mb, Slot.Glow, new Vector3(1.0f * s, 1.05f, 1.0f), new Vector3(0.12f, 0.08f, 0.12f));
                    }
                    var missile = new MeshBuilder();
                    missile.Lathe(S(Slot.Hull), Vector3.zero, new[] { new Vector2(0.18f, 0f), new Vector2(0.3f, 0.3f), new Vector2(0.3f, 2.6f), new Vector2(0.22f, 3.1f), new Vector2(0.001f, 3.5f) }, 14, false);
                    missile.Lathe(S(Slot.Team), Vector3.up * 2.2f, new[] { new Vector2(0.305f, 0f), new Vector2(0.305f, 0.3f) }, 14, false);
                    for (int f = 0; f < 4; f++) { float a = f * Mathf.PI * 0.5f; missile.Card(S(Slot.Dark), new Vector3(Mathf.Cos(a) * 0.3f, 0.2f, Mathf.Sin(a) * 0.3f), new Vector3(Mathf.Cos(a) * 0.3f, 0.9f, Mathf.Sin(a) * 0.3f), new Vector3(Mathf.Cos(a) * 0.62f, 0.5f, Mathf.Sin(a) * 0.62f), new Vector3(Mathf.Cos(a) * 0.62f, 0.15f, Mathf.Sin(a) * 0.62f)); }
                    m.missile = Make("Missile", missile, new Vector3(0f, -1.8f, 0f));
                    m.height = 1.5f;
                    break;
                }
            }
            m.body = Make(k.ToString(), mb);
            return m;
        }

        /// <summary>The scaffold shown over a foundation: four posts and two rings of beams.</summary>
        static Part _scaffold;
        public static Part Scaffold
        {
            get
            {
                if (_scaffold != null) return _scaffold;
                var mb = new MeshBuilder();
                for (int i = 0; i < 4; i++)
                {
                    float x = i % 2 == 0 ? -0.5f : 0.5f, z = i < 2 ? -0.5f : 0.5f;
                    mb.Beam(S(Slot.Metal), new Vector3(x, 0f, z), new Vector3(x, 1f, z), 0.04f);
                }
                for (int h = 0; h < 2; h++)
                {
                    float y = 0.45f + h * 0.5f;
                    mb.Beam(S(Slot.Team), new Vector3(-0.5f, y, -0.5f), new Vector3(0.5f, y, -0.5f), 0.03f);
                    mb.Beam(S(Slot.Team), new Vector3(0.5f, y, -0.5f), new Vector3(0.5f, y, 0.5f), 0.03f);
                    mb.Beam(S(Slot.Team), new Vector3(0.5f, y, 0.5f), new Vector3(-0.5f, y, 0.5f), 0.03f);
                    mb.Beam(S(Slot.Team), new Vector3(-0.5f, y, 0.5f), new Vector3(-0.5f, y, -0.5f), 0.03f);
                }
                _scaffold = Make("Scaffold", mb);
                return _scaffold;
            }
        }
    }
}
