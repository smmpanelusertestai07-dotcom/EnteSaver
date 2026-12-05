// CONTRACT (owner: the ui lane): Assets/WolfArena/Scripts/UI/Contracts/UiFontsContracts.cs, assembly
// WolfArena.UI (engine-facing). The fonts are made at run time from the Godot TTF files
// (FontAsset.CreateFontAsset, dynamic), so no Editor-made asset is needed (PLAN 2.4).
using UnityEngine;

namespace WolfArena.UI
{
    /// ui.gd UI.font(kind): "bold" (default), "semi", "title", "number" (the font files, under
    /// Assets/WolfArena/Resources/Fonts with the Godot names) and the kinds ui.gd derives from them, "heavy",
    /// "italic" and "number_italic"; any other kind is "bold", as in ui.gd. The ui lane owns the implementation
    /// (UiFonts, registered by AppRoot's RegisterUi).
    public interface IUiFonts
    {
        /// The kind's font file (a derived kind gives the file it is drawn from: "heavy" gives title).
        Font Font(string kind = "bold");

        /// The kind's dynamic SDF font asset, for text in UI Toolkit (style.unityFontDefinition) and
        /// MeshGenerationContext.DrawText. Derived kinds share their file's asset.
        UnityEngine.TextCore.Text.FontAsset FontAsset(string kind = "bold");

        /// (ui lane, STEP 1b) The font style the kind is drawn with: Normal for a file kind; Bold where ui.gd's
        /// FontVariation emboldens ("heavy"), BoldAndItalic where it also slants ("italic", "number_italic").
        /// Text of a derived kind sets it next to the asset (style.unityFontStyleAndWeight): the asset alone
        /// (as DrawText takes it) draws the plain file.
        FontStyle Style(string kind = "bold");
    }
}
