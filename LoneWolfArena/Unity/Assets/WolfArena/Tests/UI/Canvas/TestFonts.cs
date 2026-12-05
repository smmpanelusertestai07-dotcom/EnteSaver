// Test helper (hud lane): IUiFonts until the ui lane's UiFonts merges (the hud task file): ui.gd's font files from
// Resources/Fonts made into dynamic SDF FontAssets the way UiFonts makes them (FontAsset.CreateFontAsset(font, 90,
// 9, SDFAA, 1024, 1024, Dynamic, multi-atlas)); a derived kind ("heavy", "italic", "number_italic") draws its base
// file, any other kind the bold file, as in ui.gd.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.TextCore.Text;
using TFontAsset = UnityEngine.TextCore.Text.FontAsset;

namespace WolfArena.UI.Tests
{
    sealed class TestFonts : IUiFonts, IDisposable
    {
        static readonly Dictionary<string, string> Files = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "bold", "ui_bold" }, { "semi", "ui_semibold" }, { "title", "title" }, { "number", "number" },
            { "heavy", "title" }, { "italic", "title" }, { "number_italic", "number" },
        };

        readonly Dictionary<string, TFontAsset> assets = new Dictionary<string, TFontAsset>(StringComparer.Ordinal);

        public static string FileOf(string kind) => kind != null && Files.TryGetValue(kind, out var f) ? f : Files["bold"];

        public Font Font(string kind = "bold") => Resources.Load<Font>("Fonts/" + FileOf(kind));

        public TFontAsset FontAsset(string kind = "bold")
        {
            string file = FileOf(kind);
            if (assets.TryGetValue(file, out var found))
                return found;
            var font = Resources.Load<Font>("Fonts/" + file);
            if (font == null)
                throw new InvalidOperationException("no font Resources/Fonts/" + file);
            var asset = TFontAsset.CreateFontAsset(font, 90, 9, GlyphRenderMode.SDFAA, 1024, 1024, AtlasPopulationMode.Dynamic, true);
            asset.name = file;
            assets[file] = asset;
            return asset;
        }

        /// The ui lane's IUiFonts.Style (STEP 1b): the style UiFonts draws a kind with.
        public FontStyle Style(string kind = "bold") => UiFonts.StyleOf(kind);

        public void Dispose()
        {
            foreach (var asset in assets.Values)
            {
                if (asset == null)
                    continue;
                if (asset.atlasTextures != null)
                    foreach (var t in asset.atlasTextures)
                        if (t != null)
                            UnityEngine.Object.DestroyImmediate(t);
                if (asset.material != null)
                    UnityEngine.Object.DestroyImmediate(asset.material);
                UnityEngine.Object.DestroyImmediate(asset);
            }
            assets.Clear();
        }
    }
}
