using WolfArena.Core;

namespace WolfArena.Core.Rules
{
    /// <summary>What a colour of the look is FOR. A place asks for a name, never for a number.</summary>
    public enum Tone
    {
        /// <summary>The dark plate behind words and buttons, and the light at its upper edge (always with an opacity).</summary>
        Glass, GlassHi,
        /// <summary>A window over the page, and an open list: nothing shines through.</summary>
        Window,
        /// <summary>The darkest: the ground while no picture is there, words and signs on a white plate, the edge under a white mark.</summary>
        Deep,
        /// <summary>A quiet button from its upper to its lower edge; the lower one alone: a button that cannot be pressed.</summary>
        Slate, SlateLo,
        /// <summary>The wall behind the picture of a thing one can own, from above to below.</summary>
        Shelf, ShelfLo,
        /// <summary>Thin lines, ticks and quiet fills, always with an opacity.</summary>
        Line,
        /// <summary>Words, signs, the plate under the finger, how far something is; words that matter less; what rests (and a common
        /// thing's line).</summary>
        White, Dim, Grey,
        /// <summary>"Press me" or "chosen", and nothing else: a fill, a bar 4 wide, a frame. Never a word. Its light and its deep end on
        /// the main button; the accent under a word smaller than 28; the word and the sign on it.</summary>
        Accent, AccentHi, AccentLo, AccentFill, OnAccent,
        /// <summary>The two sides of a match, only in the fight and in its tables: a bar, a mark; and a plate with a white word on it.</summary>
        Ours, Theirs, OursFill, TheirsFill,
        /// <summary>The members of a group by their number: the line-up, the list of the team, the small map.</summary>
        Mate1, Mate2, Mate3, Mate4,
        /// <summary>The two moneys: only on their signs.</summary>
        Coin, Diamond,
        /// <summary>The steps of a rare thing: a thin line and a soft light behind it, never a plate.</summary>
        Rare1, Rare2, Rare3, Rare4,
        /// <summary>The small red dot with its number, and the word NEW: something is waiting.</summary>
        Dot,
        /// <summary>Somebody is there, somebody talks.</summary>
        Online,
        /// <summary>A word or a sign that warns; the ground of the few filled ones; the thin marks of a hit on the world.</summary>
        Danger, DangerLo, Hit,
        /// <summary>Water on the small map.</summary>
        MapWater,
    }

    /// <summary>
    /// The look's colours in ONE table for every layer of the app (UI's Palette, the ping, the line-up, the saved choices). A column is a
    /// whole set; SET is the line that says which one the app wears. The numbers are sRGB, as the look team's sheet has them (its darkest
    /// blues one or two steps greener, so that the loading pages stay free of purple). TonesTests and PaletteTests measure every column.
    /// </summary>
    public static class Tones
    {
        /// <summary>THE ONE LINE: 1 = golden hour, 2 = floodlight, 3 = bright day. (First in the class: what stands below it is made with it.
        /// Not a const: the compiler would call the other sets' code unreachable.)</summary>
        public static readonly int SET = 3;

        public const int SETS = 3;

        static readonly int[,] TABLE =
        {
            { 0x161210, 0x0F151C, 0x0A121B },     // Glass
            { 0x2E2723, 0x242E3A, 0x141F2D },     // GlassHi
            { 0x1E1916, 0x151D26, 0x111923 },     // Window
            { 0x110E0C, 0x0B1016, 0x0C1219 },     // Deep
            { 0x4A423D, 0x3D454E, 0x4A5768 },     // Slate
            { 0x322C29, 0x282F37, 0x2E3948 },     // SlateLo
            { 0x6E635B, 0x66768A, 0x66768A },     // Shelf
            { 0x463E38, 0x3A4758, 0x3A4758 },     // ShelfLo
            { 0xFFECDC, 0xDEECFF, 0xFFFFFF },     // Line
            { 0xFFFFFF, 0xFFFFFF, 0xFFFFFF },     // White
            { 0xCFC9C3, 0xC3C9D2, 0xC0C1C3 },     // Dim        (white .72 as it looks on glass: a full colour, so every fade keeps it)
            { 0xA8A098, 0x9AA6B5, 0x9AA6B5 },     // Grey
            { 0xFF5A1F, 0xF0303F, 0xFF5A1F },     // Accent
            { 0xFF8A57, 0xFF6A72, 0xFF6D35 },     // AccentHi
            { 0xE8470F, 0xD31F31, 0xEA4A12 },     // AccentLo
            { 0xFF5A1F, 0xD31F31, 0xC93B0B },     // AccentFill (where the word on it is white: deep enough for 4.5 : 1, also under the finger)
            { 0x1A0D07, 0xFFFFFF, 0xFFFFFF },     // OnAccent
            { 0x5B9BE6, 0x5B9BE6, 0x4A9BFF },     // Ours
            { 0xD96A6A, 0xE5796F, 0xF2525C },     // Theirs
            { 0x1F6FD8, 0x1F6FD8, 0x1F6FD8 },     // OursFill
            { 0xC9303C, 0xC9303C, 0xC9303C },     // TheirsFill
            { 0xFFFFFF, 0xFFFFFF, 0xFFFFFF },     // Mate1
            { 0x7CC4FF, 0x7CC4FF, 0x7CC4FF },     // Mate2
            { 0xFFB08F, 0xFFB08F, 0xFFB08F },     // Mate3
            { 0x3E7BE0, 0x3E7BE0, 0x3E7BE0 },     // Mate4
            { 0xE3B08A, 0xE0B291, 0xEBB65C },     // Coin
            { 0xA9C9F5, 0xB3D0F7, 0x5FB2FF },     // Diamond
            { 0x3E8BFF, 0x3E8BFF, 0x3E8BFF },     // Rare1      (blue)
            { 0x9A62FF, 0x9A62FF, 0x9A62FF },     // Rare2      (violet)
            { 0xFF4567, 0xFF4567, 0xFF4567 },     // Rare3      (crimson)
            { 0xE9B949, 0xE9B949, 0xE9B949 },     // Rare4      (gold)
            { 0xDE2F45, 0xDE2F45, 0xDE2F45 },     // Dot
            { 0x8EC5FF, 0x8EC5FF, 0x7CC4FF },     // Online
            { 0xFF9A94, 0xFF9A94, 0xFF8A92 },     // Danger
            { 0x8E2A2F, 0x8E2A2F, 0x8E2A2F },     // DangerLo
            { 0xFF5238, 0xFF5238, 0xFF5238 },     // Hit
            { 0x4C6378, 0x4C6378, 0x4C6378 },     // MapWater
        };

        /// <summary>The colour in the look the app wears.</summary>
        public static GColor Of(Tone tone, float alpha = 1f) => In(SET, tone, alpha);

        /// <summary>The colour in the set asked for (1 to SETS).</summary>
        public static GColor In(int set, Tone tone, float alpha = 1f)
        {
            int h = TABLE[(int)tone, set - 1];
            return new GColor((h >> 16) / 255f, (h >> 8 & 255) / 255f, (h & 255) / 255f, alpha);
        }
    }
}
