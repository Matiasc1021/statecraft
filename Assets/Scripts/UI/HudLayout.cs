using UnityEngine;

namespace Deterrence.UI
{
    /// <summary>
    /// One place for the HUD's geometry, so the map view can ask "is the mouse
    /// over the interface?" without the two drifting apart. Everything is laid out
    /// on a virtual canvas at least 1280×720 and scaled to the real screen.
    /// </summary>
    public static class HudLayout
    {
        public const float RefWidth    = 1280f;
        public const float RefHeight   = 720f;
        public const float TopBar      = 40f;
        public const float LeftWidth   = 240f;
        public const float RightWidth  = 262f;
        public const float BottomStrip = 22f;

        /// <summary>Set by the HUD each frame: side panels are up.</summary>
        public static bool MatchHudVisible;
        /// <summary>Set by the HUD each frame: a context menu or modal owns the mouse.</summary>
        public static bool ModalVisible;

        public static float Scale => Mathf.Clamp(Mathf.Min(Screen.width / RefWidth, Screen.height / RefHeight), 0.75f, 2.5f);
        public static float Width  => Screen.width  / Scale;
        public static float Height => Screen.height / Scale;

        /// <summary>Call at the top of every OnGUI: pixel skin, snapping origin, virtual-canvas matrix.</summary>
        public static void Begin()
        {
            GUI.matrix = Matrix4x4.identity;
            HudPaint.CaptureOrigin();
            Px.UseSkin();
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(Scale, Scale, 1f));
        }

        public static Rect TopRect    => new Rect(0f, 0f, Width, TopBar);
        public static Rect LeftRect   => new Rect(0f, TopBar, LeftWidth, Height - TopBar);
        public static Rect RightRect  => new Rect(Width - RightWidth, TopBar, RightWidth, Height - TopBar);

        /// <summary>Screen pixels (origin bottom-left) to virtual GUI units (origin top-left).</summary>
        public static Vector2 ToVirtual(Vector3 screen) => new Vector2(screen.x / Scale, (Screen.height - screen.y) / Scale);

        public static bool IsOverHud(Vector3 screenPos)
        {
            if (ModalVisible) return true;
            if (!MatchHudVisible) return false;
            var p = ToVirtual(screenPos);
            return TopRect.Contains(p) || LeftRect.Contains(p) || RightRect.Contains(p);
        }
    }
}
