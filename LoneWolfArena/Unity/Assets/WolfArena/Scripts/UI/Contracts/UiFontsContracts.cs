// CONTRACT (owner: the ui lane): Assets/WolfArena/Scripts/UI/Contracts/UiFontsContracts.cs, assembly
// WolfArena.UI (engine-facing). The fonts are made at run time from the Godot TTF files
// (FontAsset.CreateFontAsset, dynamic), so no Editor-made asset is needed (PLAN 2.4).
using UnityEngine;

namespace WolfArena.UI
{
    /// ui.gd UI.font(kind): "bold" (default), "semibold", "regular", "title", "number", "italic" ... the same
    /// font files as Godot (Assets/WolfArena/Fonts). The ui lane owns the implementation.
    public interface IUiFonts
    {
        Font Font(string kind = "bold");
        UnityEngine.TextCore.Text.FontAsset FontAsset(string kind = "bold");
    }
}
