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
                bool caps = v.Base == "title";      // the condensed caps have a thinner bold of their own, with more room
                Assert.That(asset.boldStyleSpacing, Is.EqualTo(caps ? UiFonts.CAPS_SPACING : embolden * 100f / 64f).Within(1e-5f),
                    "'" + kind + "': Godot advances an emboldened glyph embolden / 64 em further");
                Assert.That(asset.boldStyleSpacing, Is.EqualTo(UiFonts.BoldSpacing(kind)), "'" + kind + "': what the kit measures with");
                Assert.That(asset.boldStyleWeight, Is.EqualTo(caps ? UiFonts.CAPS_WEIGHT : 0.75f), "'" + kind + "': how thick bold is");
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

        /// <summary>
        /// A test's fonts go without leaving TextCore anything to do with them. Text laid out on a live panel adds its
        /// glyphs to the font's dynamic atlas and leaves the atlas's Apply waiting in TextCore's static queue (run at UI
        /// Toolkit's next update or event); an atlas destroyed while it waited there made every later run of the queue
        /// throw (MissingReferenceException), so a field's focus and a press failed in every test after it. Dispose
        /// applies it first (UiFonts.ApplyPendingAtlases), and a field on another panel takes the focus afterwards.
        /// </summary>
        [Test]
        public void DisposedFontsLeaveTextCoreNothingWaiting()
        {
            var own = new UiFonts();
            var host = new GameObject("FontsHost");
            try
            {
                var root = UiRoot.Create(host.transform, own).rootVisualElement;
                var label = new UnityEngine.UIElements.Label("Glyphs drawn here first: QJZ qjz 7% ~");
                label.style.unityFontDefinition = UnityEngine.UIElements.FontDefinition.FromSDFFont(own.FontAsset("semi"));
                root.Add(label);
                ScreenTree.LayOut(root);
                Assert.That(Waiting(), Is.GreaterThan(0), "the layout left the atlas's Apply waiting in TextCore's queue");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
            }
            own.Dispose();
            Assert.That(Waiting(), Is.EqualTo(0), "Dispose applied it before destroying the atlas");
            Assert.DoesNotThrow(UiFonts.ApplyPendingAtlases, "TextCore's next run of its queue");
            var next = new GameObject("FontsHost");
            try
            {
                var root = UiRoot.Create(next.transform, fonts).rootVisualElement;
                var field = new UiLineEdit { name = "Field" };
                root.Add(field);
                ScreenTree.LayOut(root);
                Assert.DoesNotThrow(field.Focus, "a field's focus on the next panel");
                Assert.That(field.HasFocus, Is.True);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(next);
            }
        }

        /// <summary>
        /// Nor does TextCore keep a character of theirs. Each of its text generators keeps the "..." of the last text it
        /// found one for, with that text's font asset, and ends a later cut-off text with it while that text's own font has
        /// not drawn one. An asset destroyed meanwhile made the next cut-off label throw in the panel's update
        /// (NullReferenceException), and the panel drew nothing more: the menus' tests failed after any test whose own
        /// panel was drawn before them in the same Editor. Dispose makes the generators forget them (ForgetCharacters).
        /// </summary>
        [Test]
        public void DisposedFontsLeaveTextCoreNoCharacterOfTheirs()
        {
            var own = new UiFonts();
            var semi = own.FontAsset("semi");
            var host = new GameObject("FontsHost");
            try
            {
                var root = UiRoot.Create(host.transform, own).rootVisualElement;
                var label = UiKit.Ellipsis(new UnityEngine.UIElements.Label("A NAME THAT IS TOO LONG FOR ITS PLACE"));
                label.style.unityFontDefinition = UnityEngine.UIElements.FontDefinition.FromSDFFont(semi);
                label.style.width = 60;
                root.Add(label);
                ScreenTree.LayOut(root);
                Assert.That(KeptFonts(), Does.Contain(semi), "a text generator keeps the characters it found in the label's font");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
            }
            own.Dispose();
            foreach (var kept in KeptFonts())
                Assert.That(kept != null, Is.True, "a character a text generator keeps still has its font asset");
        }

        /// <summary>The font assets of the characters TextCore's text generators keep (internal: UiFonts.ForgetCharacters
        /// says where), destroyed ones too.</summary>
        static List<FontAsset> KeptFonts()
        {
            const System.Reflection.BindingFlags ANY = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Instance
                | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
            var assembly = typeof(FontAsset).Assembly;
            var generator = assembly.GetType("UnityEngine.TextCore.Text.TextGenerator", true);
            var generators = new List<object> { generator.GetField("s_TextGenerator", ANY).GetValue(null) };
            var threads = (System.Array)assembly.GetType("UnityEngine.TextCore.Text.TextHandle", true).GetField("s_Generators", ANY).GetValue(null);
            if (threads != null)
                foreach (object g in threads)
                    generators.Add(g);
            var fonts = new List<FontAsset>();
            foreach (object g in generators)
            {
                if (g == null) continue;
                foreach (string name in new[] { "m_Ellipsis", "m_Underline" })
                {
                    object kept = generator.GetField(name, ANY).GetValue(g);
                    var asset = (FontAsset)kept.GetType().GetField("fontAsset", ANY).GetValue(kept);
                    if (!(asset is null)) fonts.Add(asset);
                }
            }
            return fonts;
        }

        /// <summary>The atlases waiting for their Apply in TextCore's queue (FontAsset's internal
        /// k_FontAssets_AtlasTexturesUpdateQueue, found by name).</summary>
        static int Waiting()
        {
            var queue = typeof(FontAsset).GetField("k_FontAssets_AtlasTexturesUpdateQueue",
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
            Assert.That(queue, Is.Not.Null, "TextCore's atlas queue in this Unity (FontAsset.k_FontAssets_AtlasTexturesUpdateQueue)");
            return ((System.Collections.ICollection)queue.GetValue(null)).Count;
        }
    }
}
