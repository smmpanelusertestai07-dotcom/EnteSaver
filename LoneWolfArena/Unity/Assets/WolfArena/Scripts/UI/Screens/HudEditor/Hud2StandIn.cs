// TODO(hud2): a stand-in for the HUD lane's WolfArena.Save.HudLayout (Scripts/Save/HudLayout/HudLayout.cs:
// scripts/hud_layout.gd), which is not in this branch's base: only the members the HUD editor (HudEditor.cs) and its
// tests use, with hud2's names and signatures, so the editor compiles here as it will against hud2's class. The
// constants are hud_layout.gd's; everything else throws (the editor's tests skip themselves then). Delete this file
// (and its .meta) when hud2's HudLayout is merged in (main has it): the two declare the same type, so the merge does not
// compile until this one goes (CS0433). With it goes Hud2StandIn, the call in App/SmalluiHooks.cs Install that stands
// where the HUD's hooks go: that call stops compiling then, until the hook lines under it take its place.
using System;
using System.Collections.Generic;
using WolfArena.Core;

namespace WolfArena.Save
{
    public static class HudLayout
    {
        /// <summary>Editor size range relative to the default (50 .. 200 %).</summary>
        public const double SIZE_MIN = 0.5;
        public const double SIZE_MAX = 2.0;
        /// <summary>Editor opacity range 10 .. 100 %.</summary>
        public const double OPACITY_MIN = 0.1;
        /// <summary>Smallest touch radius (screen heights) of a round button.</summary>
        public const double MIN_TOUCH = 0.036;

        /// <summary>The screen's sides a camera cutout covers, in canvas pixels (x left, y right).</summary>
        public static GVec2 Inset = GVec2.ZERO;

        static NotImplementedException Todo() =>
            new NotImplementedException("TODO(hud2): HudLayout (hud_layout.gd) is the HUD lane's");

        public static IReadOnlyList<string> ORDER => throw Todo();
        public static IReadOnlyList<string> NET => throw Todo();
        public static GDict DEFAULTS => throw Todo();
        public static GDict LABELS => throw Todo();

        public static string Kind(string id) => throw Todo();
        public static GDict Resolve(GDict overrides) => throw Todo();
        public static GDict Current(GDict saved) => throw Todo();
        public static GDict ToSave(GDict layout) => throw Todo();
        public static double Unit(GVec2 vs) => throw Todo();
        public static double TouchRadius(GDict w, GVec2 vs) => throw Todo();
        public static GVec2 Center(GDict w, GVec2 vs) => throw Todo();
        public static void Place(GDict w, GVec2 pos, GVec2 vs) => throw Todo();
        public static GRect2 WeaponMain(GDict w, GVec2 vs) => throw Todo();
        public static GRect2 MinimapRect(GDict w, GVec2 vs) => throw Todo();
        public static GRect2 HitRect(string id, GDict w, GVec2 vs) => throw Todo();
    }
}

namespace WolfArena.UI
{
    /// <summary>TODO(hud2): App/SmalluiHooks.cs Install calls HooksGoHere where it hands the HUD lane's HUD to the HUD
    /// editor and the in-match menu (HudEditor.NewHud, PauseMenu.HudShown, PauseMenu.ShowHud): their lines, under the
    /// call there, are commented, as they name hud2's HUD. This class goes with this file, so the merge with hud2 stops at
    /// that call until those lines take its place, uncommented (with `using WolfArena.UI.Hud;`).</summary>
    public static class Hud2StandIn
    {
        public static void HooksGoHere() { }
    }
}
