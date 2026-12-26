using UnityEngine;

namespace WolfArena.UI
{
    /// <summary>
    /// The game's colours (design/STYLE_SPEC.txt): a flooded evening. Almost everything is quiet, ink water, wet clay, old cream;
    /// three colours may be loud and each has one meaning: teal is us and everything that can be pressed, vermilion is danger,
    /// marigold is a reward. Every text on every ground it is used on reaches a contrast of 4.5 (PaletteTests measures the pairs):
    /// a small phone in the sun has to be readable.
    /// The numbers are sRGB, as UI Toolkit takes them. The game's first look came from scripts/ui.gd; which of its colours became
    /// which is in Tools/ported_from/look.txt.
    /// </summary>
    public static class Palette
    {
        // --- the loud ones
        /// <summary>Flood teal: the main button, what is chosen, what is ours. Words on it are Ink.</summary>
        public static readonly Color Accent = Rgb(0x0F, 0xA6, 0x9B);
        /// <summary>The main teal in the light: the top of the big button.</summary>
        public static readonly Color AccentTop = Rgb(0x1C, 0xC7, 0xB8);
        /// <summary>Its darker foot: the lower edge of a teal plate.</summary>
        public static readonly Color AccentEdge = Rgb(0x0A, 0x6F, 0x68);
        /// <summary>The same teal in light: thin lines and small words on dark (Accent is too dark for words on a card).</summary>
        public static readonly Color AccentLine = Rgb(0x3F, 0xE0, 0xC5);
        /// <summary>PLAY alone, the brightest plate of a page: its upper edge, where its water stands, the water at its foot, the wave's
        /// line. The same teal as Accent with more light in it; its word is Ink.</summary>
        public static readonly Color PlayTop = Rgb(0x45, 0xF0, 0xDA);
        public static readonly Color Play = Rgb(0x1F, 0xCD, 0xBB);
        public static readonly Color PlayFoot = Rgb(0x0C, 0x83, 0x79);
        public static readonly Color PlayLine = Rgb(0xA8, 0xFF, 0xF0);
        /// <summary>Marigold: a small mark of a reward (coins, a level up, a victory). Never a button, a tab, a frame or a headline.</summary>
        public static readonly Color Gold = Rgb(0xF0, 0xA2, 0x1C);
        /// <summary>Its darker rim: the edge and the mark of a coin.</summary>
        public static readonly Color GoldEdge = Rgb(0xA8, 0x66, 0x0A);
        /// <summary>Vermilion: danger. For marks, bars and lines; words on it do not read (DangerFill).</summary>
        public static readonly Color Danger = Rgb(0xE8, 0x45, 0x2C);
        /// <summary>The same, deeper: the ground of a button or badge with light words on it.</summary>
        public static readonly Color DangerFill = Rgb(0xB1, 0x2F, 0x1A);
        /// <summary>The same, lighter: words that say what went wrong.</summary>
        public static readonly Color Bad = Rgb(0xFF, 0x7D, 0x66);

        // --- the two sides of a match
        public static readonly Color Blue = new Color(0.106f, 0.569f, 0.851f);           // own side
        public static readonly Color Orange = new Color(0.875f, 0.447f, 0.216f);         // enemy side

        // --- the quiet ones
        /// <summary>Ink: the pages, and the words on teal and on cream.</summary>
        public static readonly Color Ink = Rgb(0x0E, 0x23, 0x29);
        /// <summary>A full page: ink above, a little deeper below.</summary>
        public static readonly Color PageTop = Ink;
        public static readonly Color PageBottom = Rgb(0x0A, 0x1A, 0x1F);
        /// <summary>A card, a dark button, what is chosen in a list of cards.</summary>
        public static readonly Color Card = Rgb(0x0E, 0x3B, 0x43);
        /// <summary>The plate of a popup, over the game or the lobby.</summary>
        public static readonly Color Panel = Rgb(0x0E, 0x23, 0x29, 0.9f);
        /// <summary>List and setting rows on a page.</summary>
        public static readonly Color Row = Rgb(0x0E, 0x34, 0x3B, 0.62f);
        /// <summary>Side tabs and page columns.</summary>
        public static readonly Color TabDark = Rgb(0x0A, 0x1B, 0x20, 0.92f);
        /// <summary>The chat panel and a message in it.</summary>
        public static readonly Color ChatBg = Rgb(0x0B, 0x1C, 0x21);
        public static readonly Color Bubble = Rgb(0x0E, 0x2A, 0x31);
        /// <summary>Secondary buttons and the chosen part of a choice: worn cream enamel, words in Ink.</summary>
        public static readonly Color Light = Rgb(0xE3, 0xDA, 0xC5);
        /// <summary>A button that cannot be pressed now, of any kind; TextDim on it.</summary>
        public static readonly Color Off = Rgb(0x2B, 0x3A, 0x3F);
        /// <summary>PLAY while a match is looked for (UiKit.DrawHero's "waiting"): the plate's upper edge, the plate where its water stands,
        /// and its word. It sleeps: the search's own plate is the one bright teal one then.</summary>
        public static readonly Color WaitTop = Rgb(0x0B, 0x5A, 0x55), Wait = Rgb(0x0A, 0x46, 0x43), WaitText = Rgb(0x9F, 0xB5, 0xAC);
        /// <summary>Text: cream, not white. TextDim: what is less important.</summary>
        public static readonly Color Text = Rgb(0xF3, 0xEB, 0xD8);
        public static readonly Color TextDim = Rgb(0xA9, 0xB3, 0xAE);
        /// <summary>A mode's name on the loading and profile pages: old cream.</summary>
        public static readonly Color Amber = Rgb(0xCF, 0xC4, 0xAB);
        /// <summary>ONLINE and IN A MATCH in the lists of players.</summary>
        public static readonly Color StatusOn = AccentLine;

        /// <summary>The ground of the start's picture, and what stands behind everything while a page comes: the pages' own ink, so no
        /// other colour flashes up from the tap on the icon to the first page. (Godot's: boot_splash/bg_color, a near-black, and
        /// default_clear_color, darker still.)</summary>
        public static readonly Color BootBackground = Ink, ClearColor = Ink;

        static Color Rgb(int r, int g, int b, float a = 1f) => new Color(r / 255f, g / 255f, b / 255f, a);
    }
}
