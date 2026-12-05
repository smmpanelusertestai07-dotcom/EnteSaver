using UnityEngine;

namespace WolfArena.UI
{
    /// <summary>
    /// The game's colours: scripts/ui.gd's tokens (design/STYLE_SPEC.txt section 6), the same numbers.
    /// Godot's and Unity's UI colours are both given in sRGB, so equal numbers look the same.
    /// </summary>
    public static class Palette
    {
        public static readonly Color Accent = new Color(0.976f, 0.749f, 0.024f);         // main yellow (#F9BF06)
        public static readonly Color AccentEdge = new Color(0.737f, 0.51f, 0.0f);        // its darker lower edge (#BC8200)
        public static readonly Color Gold = new Color(0.965f, 0.71f, 0.0f);              // victory gold
        public static readonly Color Amber = new Color(0.89f, 0.667f, 0.16f);            // casual mode names
        public static readonly Color Blue = new Color(0.106f, 0.569f, 0.851f);           // own side
        public static readonly Color Orange = new Color(0.875f, 0.447f, 0.216f);         // enemy side
        public static readonly Color Ink = new Color(0.07f, 0.065f, 0.05f);              // text on yellow / light buttons
        public static readonly Color Panel = new Color(0.067f, 0.059f, 0.071f, 0.9f);    // near-black translucent panels (#110F12)
        public static readonly Color Row = new Color(0.13f, 0.094f, 0.114f, 0.62f);      // list and setting rows (#21181D, translucent)
        public static readonly Color Light = new Color(0.847f, 0.847f, 0.847f);          // secondary buttons (#D8D8D8)
        public static readonly Color TabDark = new Color(0.059f, 0.031f, 0.063f, 0.92f); // side tabs and page columns (#0F0810)
        public static readonly Color PageTop = new Color(0.122f, 0.094f, 0.125f);        // full pages: a dark purple-brown ramp (#1F1820 ..
        public static readonly Color PageBottom = new Color(0.2f, 0.15f, 0.27f);         // .. #33264A)
        public static readonly Color ChatBg = new Color(0.086f, 0.055f, 0.098f);         // the chat panel (#160E19)
        public static readonly Color Bubble = new Color(0.078f, 0.071f, 0.082f);         // a chat message bubble (#141215)
        public static readonly Color StatusOn = new Color(1.0f, 0.71f, 0.13f);           // ONLINE / IN A MATCH in player lists
        public static readonly Color Text = new Color(0.97f, 0.97f, 0.96f);
        public static readonly Color TextDim = new Color(0.64f, 0.64f, 0.66f);
        public static readonly Color Bad = new Color(0.95f, 0.30f, 0.24f);

        /// <summary>The boot screen's background (project.godot boot_splash/bg_color).</summary>
        public static readonly Color BootBackground = new Color(0.05f, 0.05f, 0.07f);

        /// <summary>The clear colour behind everything (project.godot environment/defaults/default_clear_color).</summary>
        public static readonly Color ClearColor = new Color(0.02f, 0.02f, 0.03f);
    }
}
