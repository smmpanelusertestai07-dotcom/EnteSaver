using UnityEngine;

namespace WolfArena.UI
{
    // THE OLD LOOK'S NAMES, each on its nearest new value: only while the pages are turned one by one. This file goes in the last commit;
    // the compiler then shows every place that was forgotten. (Properties, not fields: the parts of a partial class are filled in no fixed order.)
    public static partial class Palette
    {
        public static Color AccentTop => AccentHi;
        public static Color AccentEdge => AccentLo;
        public static Color AccentLine => White;
        public static Color PlayTop => AccentHi;
        public static Color Play => Accent;
        public static Color PlayFoot => AccentLo;
        public static Color PlayLine => White;
        public static Color Gold => White;
        public static Color GoldEdge => Deep;
        public static Color DangerFill => DangerLo;
        public static Color Bad => Danger;
        public static Color Blue => Ours;
        public static Color Orange => Theirs;
        public static Color Ink => Deep;
        public static Color PageTop => Deep;
        public static Color PageBottom => UiColor.WithAlpha(Glass, 0.88f);
        public static Color Card => UiColor.WithAlpha(GlassHi, 0.88f);
        public static Color Panel => UiColor.WithAlpha(Glass, 0.88f);
        public static Color Row => UiColor.WithAlpha(Line, 0.04f);
        public static Color TabDark => UiColor.WithAlpha(Glass, 0.76f);
        public static Color ChatBg => UiColor.WithAlpha(Glass, 0.88f);
        public static Color Bubble => SlateLo;
        public static Color Light => Slate;
        public static Color Off => UiColor.WithAlpha(SlateLo, 0.92f);
        public static Color WaitTop => SlateLo;
        public static Color Wait => SlateLo;
        public static Color WaitText => Dim;
        public static Color Text => White;
        public static Color TextDim => Dim;
        public static Color Amber => Dim;
        public static Color StatusOn => Online;
    }

    public static partial class UiKit
    {
        public static Color ACCENT_TOP => Palette.AccentHi;
        public static Color ACCENT_EDGE => Palette.AccentLo;
        public static Color ACCENT_LINE => Palette.White;
        public static Color GOLD => Palette.White;
        public static Color GOLD_EDGE => Palette.Deep;
        public static Color AMBER => Palette.Dim;
        public static Color BLUE => Palette.Ours;
        public static Color ORANGE => Palette.Theirs;
        public static Color LIGHT => Palette.Slate;
        public static Color BUBBLE => Palette.SlateLo;
        public static Color DANGER => Palette.Hit;
        public static Color DANGER_FILL => Palette.DangerLo;
    }
}
