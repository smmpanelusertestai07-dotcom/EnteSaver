// HudFonts (hud lane): the faces HudDraw draws text in, by the kinds' names (UiFonts). It wraps the app's fonts and gives them as
// they are: the first game had one face more, "light", the number face's light cut; here "light" is a kind of UiFonts, drawn from
// the numbers' own file.
using System;
using UnityEngine;
using TFontAsset = UnityEngine.TextCore.Text.FontAsset;

namespace WolfArena.UI
{
    public sealed class HudFonts : IUiFonts
    {
        /// hud_draw.gd face()'s own kind.
        public const string LIGHT = "light";

        /// The app's fonts.
        public IUiFonts Inner { get; }

        public HudFonts(IUiFonts inner)
        {
            Inner = inner ?? throw new ArgumentNullException(nameof(inner));
        }

        /// `fonts` with HudDraw's faces: itself when it has them already, null for no fonts.
        public static IUiFonts Of(IUiFonts fonts) => fonts == null || fonts is HudFonts ? fonts : new HudFonts(fonts);

        public Font Font(string kind = "bold") => Inner.Font(kind);

        public TFontAsset FontAsset(string kind = "bold") => Inner.FontAsset(kind);

        public FontStyle Style(string kind = "bold") => Inner.Style(kind);
    }
}
