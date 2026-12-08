using System.Collections.Generic;
using UnityEngine;
using Deterrence.Sim;

namespace Deterrence.Visuals
{
    /// <summary>
    /// Shared plumbing for unit and building art. Models are built ONCE per kind
    /// with placeholder "slot" materials; each civilisation then gets its own set
    /// of real materials (hull plating with glowing seams in the civ colour, team
    /// paint, neutral glow) and a renderer simply maps slot → team material.
    /// One mesh per part, a few materials per civ: cheap to draw, SRP-batcher friendly.
    /// </summary>
    public static class ArtKit
    {
        public enum Slot { Hull = 0, Dark = 1, Team = 2, Glow = 3, Metal = 4, Glass = 5, TeamGlow = 6, Green = 7, Count = 8 }

        static Material[] _slots;

        /// <summary>The placeholder material for a slot (never rendered directly).</summary>
        public static Material S(Slot s)
        {
            if (_slots == null)
            {
                _slots = new Material[(int)Slot.Count];
                for (int i = 0; i < _slots.Length; i++) _slots[i] = new Material(MaterialFactory.LitShader) { name = "slot_" + (Slot)i };
            }
            return _slots[(int)s];
        }

        static readonly Dictionary<int, Material[]> _team = new Dictionary<int, Material[]>();

        public static Color Col(Rgb c) => new Color(c.r / 255f, c.g / 255f, c.b / 255f, 1f);

        /// <summary>Real materials for a team colour, indexed by Slot.</summary>
        public static Material[] Team(Color team)
        {
            int key = ColorUtility.ToHtmlStringRGB(team).GetHashCode();
            if (_team.TryGetValue(key, out var set) && set[0] != null) return set;
            set = new Material[(int)Slot.Count];
            set[(int)Slot.Hull]     = Surfaces.Glowing("hull_lit", new Color(0.78f, 0.8f, 0.84f), team * 2.2f);
            set[(int)Slot.Dark]     = Surfaces.Get("hull_dark", new Color(0.55f, 0.57f, 0.62f));
            set[(int)Slot.Team]     = Surfaces.Paint(Color.Lerp(team, Color.black, 0.15f), 0.62f, 0.35f, 0f);
            set[(int)Slot.Glow]     = Surfaces.Paint(new Color(0.7f, 0.95f, 1f), 0.9f, 0f, 1.8f);
            set[(int)Slot.Metal]    = Surfaces.Paint(new Color(0.22f, 0.23f, 0.26f), 0.7f, 0.9f, 0f);
            set[(int)Slot.Glass]    = Surfaces.Paint(new Color(0.05f, 0.09f, 0.14f), 0.97f, 0.1f, 0f);
            set[(int)Slot.TeamGlow] = Surfaces.Paint(team, 0.9f, 0f, 2.2f);
            set[(int)Slot.Green]    = Surfaces.Paint(new Color(0.35f, 1f, 0.45f), 0.6f, 0f, 1.6f);
            _team[key] = set;
            return set;
        }

        /// <summary>Swap the slot placeholders of a built mesh for one team's materials.</summary>
        public static Material[] Map(Material[] slots, Material[] team)
        {
            var r = new Material[slots.Length];
            for (int i = 0; i < slots.Length; i++)
            {
                int idx = System.Array.IndexOf(_slots, slots[i]);
                r[i] = idx >= 0 ? team[idx] : slots[i];
            }
            return r;
        }

        /// <summary>A built part: mesh plus the slot materials of its submeshes.</summary>
        public sealed class Part
        {
            public Mesh mesh;
            public Material[] slots;
            public Vector3 pivot;   // where the part attaches in its parent
        }

        public static Part Make(string name, MeshBuilder mb, Vector3 pivot = default(Vector3))
            => new Part { mesh = mb.BuildMesh(name), slots = mb.Materials, pivot = pivot };

        /// <summary>Instantiate a part under a parent with a team's materials.</summary>
        public static Transform Spawn(Part p, Transform parent, Material[] team, string name, bool shadows = true)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = p.pivot;
            go.AddComponent<MeshFilter>().sharedMesh = p.mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterials = Map(p.slots, team);
            r.shadowCastingMode = shadows ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
            return go.transform;
        }

        // ── Small shape helpers ───────────────────────────────────────────

        /// <summary>A box centred on a point (MeshBuilder.Box takes the base centre).</summary>
        public static void BoxC(MeshBuilder mb, Slot s, Vector3 centre, Vector3 size, float yaw = 0f)
            => mb.Box(S(s), centre - Vector3.up * size.y * 0.5f, size, yaw, null, true);

        /// <summary>A bevelled block: a box with a slightly smaller box on top, for a chamfered silhouette.</summary>
        public static void Block(MeshBuilder mb, Slot s, Vector3 basePos, Vector3 size, float bevel = 0.08f)
        {
            mb.Box(S(s), basePos, new Vector3(size.x, size.y - bevel, size.z), 0f, null, false);
            mb.Box(S(s), basePos + Vector3.up * (size.y - bevel), new Vector3(size.x - bevel * 2f, bevel, size.z - bevel * 2f));
        }
    }
}
