using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.TextCore.Text;
using WolfArena.UI;

namespace WolfArena.UI.Tests
{
    /// <summary>UiFonts against Goldens/UI/ui_kit.json "fonts" (ui.gd font(kind) for every kind it knows and
    /// some it does not, as Godot 4.7.2 resolves them).</summary>
    public class UiFontsTests
    {
        // Text the menus draw in each face: caps, digits, lower case and the punctuation of the screens.
        const string SAMPLE = "WOLF ARENA 0123456789 abcxyz %+-:.,!?";

        UiFonts fonts;

        [SetUp]
        public void MakeFonts() => fonts = new UiFonts();

        [TearDown]
        public void DropFonts() => fonts.Dispose();

        static Dictionary<string, object> GodotFonts() => Golden.Obj(Golden.Load("ui_kit.json")["fonts"]);

        static string KindOf(string goldenName) => goldenName == "(empty)" ? "" : goldenName;

        /// <summary>The file Godot draws a kind with: its own, or its FontVariation's base font's.</summary>
        static string GodotFile(Dictionary<string, object> entry)
        {
            if (entry.ContainsKey("base")) entry = Golden.Obj(entry["base"]);
            return (string)entry["file"];
        }

        [Test]
        public void EveryKindLoads()
        {
            var godot = GodotFonts();
            Assert.That(godot.Count, Is.EqualTo(12), "the kinds make_ui.gd asked Godot about");
            foreach (var pair in godot)
            {
                string kind = KindOf(pair.Key);
                string file = GodotFile(Golden.Obj(pair.Value));
                Assert.That(UiFonts.FileOf(kind) + ".ttf", Is.EqualTo(file), "kind '" + kind + "'");
                var font = fonts.Font(kind);
                Assert.That(font, Is.Not.Null, "kind '" + kind + "': its font file loads");
                Assert.That(font.name + ".ttf", Is.EqualTo(file), "kind '" + kind + "'");
                var asset = fonts.FontAsset(kind);
                Assert.That(asset, Is.Not.Null, "kind '" + kind + "': its font asset is made");
                Assert.That(asset.sourceFontFile, Is.SameAs(font), "kind '" + kind + "': made from its file");
                Assert.That(asset.atlasPopulationMode, Is.EqualTo(AtlasPopulationMode.Dynamic), "kind '" + kind + "': dynamic");
                Assert.That(asset.atlasRenderMode, Is.EqualTo(GlyphRenderMode.SDFAA));
                Assert.That(asset.faceInfo.pointSize, Is.EqualTo(UiFonts.SAMPLING_POINT_SIZE).Within(0.5f));
                Assert.That(asset.atlasPadding, Is.EqualTo(UiFonts.ATLAS_PADDING));
                string missing = null;
                Assert.That(asset.TryAddCharacters(SAMPLE, out missing, false), Is.True,
                    "kind '" + kind + "' draws the menus' characters; missing: '" + missing + "'");
                Assert.That(asset.HasCharacters(SAMPLE), Is.True, "kind '" + kind + "'");
                Assert.That(asset.hideFlags & HideFlags.DontUnloadUnusedAsset, Is.EqualTo(HideFlags.DontUnloadUnusedAsset),
                    "kept over scene changes");
            }
        }

        [Test]
        public void KindsOfOneFileShareItsAsset()
        {
            Assert.That(fonts.FontAsset(), Is.SameAs(fonts.FontAsset("bold")), "bold by default");
            foreach (var kind in new[] { "", "regular", "semibold", "light", "number_light", "font", "no such kind" })
            {
                Assert.That(fonts.FontAsset(kind), Is.SameAs(fonts.FontAsset("bold")), "'" + kind + "' is bold, as in ui.gd");
                Assert.That(fonts.Font(kind), Is.SameAs(fonts.Font("bold")));
                Assert.That(fonts.Style(kind), Is.EqualTo(FontStyle.Normal));
            }
            Assert.That(fonts.FontAsset(null), Is.SameAs(fonts.FontAsset("bold")));
            Assert.That(fonts.FontAsset("heavy"), Is.SameAs(fonts.FontAsset("title")));
            Assert.That(fonts.FontAsset("italic"), Is.SameAs(fonts.FontAsset("title")));
            Assert.That(fonts.FontAsset("number_italic"), Is.SameAs(fonts.FontAsset("number")));
            Assert.That(fonts.FontAsset("semi"), Is.Not.SameAs(fonts.FontAsset("bold")));
            Assert.That(fonts.FontAsset("number"), Is.Not.SameAs(fonts.FontAsset("title")));
            Assert.That(fonts.FontAsset("title"), Is.SameAs(fonts.FontAsset("title")), "made once");
        }

        [Test]
        public void TheDerivedKindsAreGodotsVariations()
        {
            var godot = GodotFonts();
            int derived = 0;
            foreach (var pair in godot)
            {
                var entry = Golden.Obj(pair.Value);
                string kind = KindOf(pair.Key);
                if (!entry.ContainsKey("base"))
                {
                    Assert.That(UiFonts.VARIATIONS.ContainsKey(kind), Is.False, "'" + kind + "' is a plain file kind");
                    Assert.That(fonts.Style(kind), Is.EqualTo(FontStyle.Normal), "'" + kind + "'");
                    continue;
                }
                derived++;
                Assert.That(UiFonts.VARIATIONS.TryGetValue(kind, out var v), Is.True, "'" + kind + "' is a variation");
                float embolden = Golden.F(entry["variation_embolden"]);
                var transform = Golden.List(entry["variation_transform"]);   // Transform2D(x.x, x.y, y.x, y.y, o.x, o.y)
                float slant = Golden.F(transform[1]);
                Assert.That(v.Embolden, Is.EqualTo(embolden), "'" + kind + "' embolden");
                Assert.That(v.Slant, Is.EqualTo(slant), "'" + kind + "' slant");
                Assert.That(UiFonts.FileOf(v.Base) + ".ttf", Is.EqualTo(GodotFile(entry)), "'" + kind + "' base font");
                var expected = embolden > 0f && slant != 0f ? FontStyle.BoldAndItalic
                    : embolden > 0f ? FontStyle.Bold : slant != 0f ? FontStyle.Italic : FontStyle.Normal;
                Assert.That(fonts.Style(kind), Is.EqualTo(expected), "'" + kind + "' style");
                var asset = fonts.FontAsset(kind);
                Assert.That(asset.boldStyleSpacing, Is.EqualTo(embolden * 100f / 64f).Within(1e-5f),
                    "'" + kind + "': Godot advances an emboldened glyph embolden / 64 em further");
                if (slant != 0f)
                    Assert.That((int)asset.italicStyleSlant, Is.EqualTo(Mathf.RoundToInt(slant * 100f)), "'" + kind + "' slant");
            }
            Assert.That(derived, Is.EqualTo(3), "heavy, italic, number_italic");
            Assert.That(fonts.Style("heavy"), Is.EqualTo(FontStyle.Bold));
            Assert.That(fonts.Style("italic"), Is.EqualTo(FontStyle.BoldAndItalic));
            Assert.That(fonts.Style("number_italic"), Is.EqualTo(FontStyle.BoldAndItalic));
        }

        [Test]
        public void TheRegisteredFontsAreUiFonts()
        {
            Core.Services.Reset();
            try
            {
                UiServices.Register();
                Assert.That(Core.Services.Get<IUiFonts>(), Is.InstanceOf<UiFonts>());
                Assert.That(Core.Services.Get<IUiFonts>().Font("title").name, Is.EqualTo("title"));
            }
            finally
            {
                if (Core.Services.TryGet<IUiFonts>(out var made)) ((UiFonts)made).Dispose();
                Core.Services.Reset();
            }
        }
    }
}
