using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules;

namespace WolfArena.UI
{
    /// <summary>
    /// The look's colours as Unity takes them (sRGB). The numbers stand in one place, Core.Rules' Tones, a column for each set, and one line there
    /// chooses the set. A name says what a colour is for: Accent is "press me" or "chosen" and nothing else; Ours and Theirs are the two
    /// sides of a match; coin and diamond colours are only on their signs, a rare thing's colour is only its line. An opacity is given where it is drawn (UiColor.WithAlpha).
    /// Every word on every ground it stands on reaches 4.5 : 1, a large one 3 : 1, in every set (PaletteTests measures the pairs).
    /// </summary>
    public static partial class Palette
    {
        public static readonly Color Glass = Of(Tone.Glass), GlassHi = Of(Tone.GlassHi), Window = Of(Tone.Window), Deep = Of(Tone.Deep);
        public static readonly Color Slate = Of(Tone.Slate), SlateLo = Of(Tone.SlateLo), Shelf = Of(Tone.Shelf), ShelfLo = Of(Tone.ShelfLo);
        public static readonly Color Line = Of(Tone.Line), White = Of(Tone.White), Dim = Of(Tone.Dim), Grey = Of(Tone.Grey);
        public static readonly Color Accent = Of(Tone.Accent), AccentHi = Of(Tone.AccentHi), AccentLo = Of(Tone.AccentLo);
        public static readonly Color AccentFill = Of(Tone.AccentFill), OnAccent = Of(Tone.OnAccent);
        public static readonly Color Ours = Of(Tone.Ours), Theirs = Of(Tone.Theirs), OursFill = Of(Tone.OursFill), TheirsFill = Of(Tone.TheirsFill);
        public static readonly Color Coin = Of(Tone.Coin), Diamond = Of(Tone.Diamond), Dot = Of(Tone.Dot);
        public static readonly Color Rare1 = Of(Tone.Rare1), Rare2 = Of(Tone.Rare2), Rare3 = Of(Tone.Rare3), Rare4 = Of(Tone.Rare4);
        public static readonly Color Online = Of(Tone.Online), Danger = Of(Tone.Danger), DangerLo = Of(Tone.DangerLo), Hit = Of(Tone.Hit);
        public static readonly Color MapWater = Of(Tone.MapWater);

        /// <summary>The ground of the start's picture, and what stands behind everything while a page comes: no other colour flashes up from
        /// the tap on the icon to the first page. (ProjectSettings.asset's splash ground is this colour too: ProjectSetup writes it.)</summary>
        public static readonly Color BootBackground = Deep, ClearColor = Deep;

        /// <summary>A name of the table as Unity's colour (the ping's and the line-up's come through here too).</summary>
        public static Color Of(Tone tone) => From(Tones.Of(tone));

        public static Color From(GColor c) => new Color(c.r, c.g, c.b, c.a);
    }
}
