// CONTRACT (owner: the ui lane): Assets/WolfArena/Scripts/UI/Contracts/UiFontsContracts.cs, assembly
// WolfArena.UI (engine-facing). The fonts are made at run time from the TTF files in Resources/Fonts
// (FontAsset.CreateFontAsset, dynamic), so no Editor-made asset is needed (PLAN 2.4).
using UnityEngine;

namespace WolfArena.UI
{
    /// The kinds of letters, by the names ui.gd gave them: "bold" (default) and "semi" are words, names and sentences,
    /// "title", "heavy" and "italic" titles, tabs and buttons, "number", "number_italic" and "light" numbers; "strong"
    /// (this game's own) is a heavy word as it is written. Any other kind is "bold". Which file each one is:
    /// UiFonts.FONT_FILES. The ui lane owns the implementation (UiFonts, registered by AppRoot's RegisterUi).
    public interface IUiFonts
    {
        /// The kind's font file.
        Font Font(string kind = "bold");

        /// The kind's dynamic SDF font asset, for text in UI Toolkit (style.unityFontDefinition) and
        /// MeshGenerationContext.DrawText. Kinds of one file share its asset.
        UnityEngine.TextCore.Text.FontAsset FontAsset(string kind = "bold");

        /// (ui lane, STEP 1b) The font style the kind is drawn with, set next to the asset
        /// (style.unityFontStyleAndWeight). Normal for each of the app's own kinds; the tests that hold a place against
        /// the first game's have a made-up bold and slant there (Tests/UI/GodotLetters.cs).
        FontStyle Style(string kind = "bold");
    }
}
