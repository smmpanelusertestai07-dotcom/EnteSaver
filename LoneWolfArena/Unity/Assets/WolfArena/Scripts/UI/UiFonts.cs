using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.TextCore.Text;
using TFontAsset = UnityEngine.TextCore.Text.FontAsset;

namespace WolfArena.UI
{
    /// <summary>
    /// scripts/ui.gd font(kind) (pin 19eeff1) as IUiFonts: the game's own TTF files (Godot's assets/fonts, copied
    /// with the same names to Resources/Fonts) loaded by name, each made into a dynamic SDF FontAsset at run
    /// time (PLAN 2.4: no Editor-made font asset). Made on first use and kept, as ui.gd's _fonts cache.
    /// <para>ui.gd's kinds: "bold" / "semi" (UI text), "title" (condensed caps), "number" (digits), and the
    /// derived "heavy" (emboldened title: main buttons), "italic" (heavy + slant: banners) and "number_italic"
    /// (slanted digits), which Godot makes as FontVariations. Here a derived kind draws its file's asset with
    /// TextCore's synthesized style (IUiFonts.Style): bold for the embolden, italic for the slant, set on each
    /// font asset to Godot's numbers (VARIATIONS), but the condensed caps' bold is the game's own (CAPS_WEIGHT). Every
    /// other kind is "bold", as in ui.gd.</para>
    /// </summary>
    public sealed class UiFonts : IUiFonts, IDisposable
    {
        /// <summary>ui.gd FONT_FILES: kind -> font file ("res://assets/fonts/ui_bold" ...), here the file's name
        /// under Resources/FONT_DIR.</summary>
        public static readonly IReadOnlyDictionary<string, string> FONT_FILES = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "bold", "ui_bold" },
            { "semi", "ui_semibold" },
            { "title", "title" },
            { "number", "number" },
        };

        /// <summary>Where the font files are, for Resources.Load (Assets/WolfArena/Resources/Fonts).</summary>
        public const string FONT_DIR = "Fonts/";

        /// <summary>One of ui.gd font()'s derived kinds: Godot's FontVariation over a file kind's font.</summary>
        public readonly struct Variation
        {
            /// <summary>The kind whose font it varies (fv.base_font).</summary>
            public readonly string Base;
            /// <summary>fv.variation_embolden: FreeType widens the outline by embolden * size / 16 px, and Godot
            /// advances each glyph embolden * size / 64 px further (measured with Godot 4.7.2).</summary>
            public readonly float Embolden;
            /// <summary>The x shift per unit of height of fv.variation_transform (Transform2D(1, slant, 0, 1, 0, 0)).</summary>
            public readonly float Slant;

            public Variation(string baseKind, float embolden, float slant)
            {
                Base = baseKind;
                Embolden = embolden;
                Slant = slant;
            }
        }

        /// <summary>ui.gd font(): "heavy", "italic" and "number_italic" as Godot makes them.</summary>
        public static readonly IReadOnlyDictionary<string, Variation> VARIATIONS = new Dictionary<string, Variation>(StringComparer.Ordinal)
        {
            { "heavy", new Variation("title", 0.5f, 0f) },
            { "italic", new Variation("title", 0.5f, 0.2f) },
            { "number_italic", new Variation("number", 0.3f, 0.2f) },
        };

        /// <summary>How each file's FontAsset is made: Unity's own defaults for a dynamic font asset
        /// (FontAsset.CreateFontAsset(Font)): glyphs drawn at 90 px into 1024 x 1024 SDF atlases with 9 px between
        /// them, more atlases as the text needs (the Latin subsets fit in one).</summary>
        public const int SAMPLING_POINT_SIZE = 90;
        public const int ATLAS_PADDING = 9;
        public const int ATLAS_SIZE = 1024;
        public const GlyphRenderMode RENDER_MODE = GlyphRenderMode.SDFAA;

        /// <summary>What Godot's Label puts between the lines of a text besides the font's own height: 3 px (its theme's
        /// line_spacing), and about one more, because it rounds a line's ascent and descent up. A FontAsset has one line height
        /// for every size, so this is right at LINE_ROOM_SIZE, in the middle of the sizes the game wraps texts in (13 to 22), and
        /// within a pixel and a half at the others.</summary>
        const float LINE_ROOM = 4f, LINE_ROOM_SIZE = 18f;

        /// <summary>ui.gd's fallback when even the bold file is missing (Godot: ThemeDB.fallback_font).</summary>
        const string ENGINE_FONT = "LegacyRuntime.ttf";

        readonly Dictionary<string, Font> fonts = new Dictionary<string, Font>(StringComparer.Ordinal);       // by file
        readonly Dictionary<string, TFontAsset> assets = new Dictionary<string, TFontAsset>(StringComparer.Ordinal);  // by file
        readonly List<TFontAsset> made = new List<TFontAsset>();

        /// <summary>The file a kind is drawn from: a derived kind's base file, a FONT_FILES kind's file, else the
        /// bold file (ui.gd: an unknown kind is font("bold")).</summary>
        public static string FileOf(string kind)
        {
            kind ??= "";
            if (VARIATIONS.TryGetValue(kind, out var v)) kind = v.Base;
            return FONT_FILES.TryGetValue(kind, out var file) ? file : FONT_FILES["bold"];
        }

        /// <summary>The style a kind is drawn with: bold for a Godot embolden, italic for a slant.</summary>
        public static FontStyle StyleOf(string kind)
        {
            if (kind == null || !VARIATIONS.TryGetValue(kind, out var v)) return FontStyle.Normal;
            bool bold = v.Embolden > 0f, italic = v.Slant != 0f;
            return bold && italic ? FontStyle.BoldAndItalic : bold ? FontStyle.Bold : italic ? FontStyle.Italic : FontStyle.Normal;
        }

        /// <summary>ui.gd font(kind)'s file, as a UnityEngine.Font (the TTF Unity imported).</summary>
        public Font Font(string kind = "bold") => LoadFont(FileOf(kind));

        /// <summary>ui.gd font(kind) as a dynamic SDF FontAsset (shared by the kinds drawn from one file).</summary>
        public TFontAsset FontAsset(string kind = "bold") => Asset(FileOf(kind));

        public FontStyle Style(string kind = "bold") => StyleOf(kind);

        Font LoadFont(string file)
        {
            if (fonts.TryGetValue(file, out var found)) return found;
            var font = Resources.Load<Font>(FONT_DIR + file);
            if (font == null)
            {
                // ui.gd: a missing file falls back to the bold font, and a missing bold font to the engine's.
                string bold = FONT_FILES["bold"];
                Debug.LogWarning("WolfArena: font file " + FONT_DIR + file + " is missing; "
                    + (file != bold ? "the bold font" : "the engine's font") + " stands in");
                font = file != bold ? LoadFont(bold) : Resources.GetBuiltinResource<Font>(ENGINE_FONT);
            }
            fonts[file] = font;
            return font;
        }

        TFontAsset Asset(string file)
        {
            if (assets.TryGetValue(file, out var found)) return found;
            string bold = FONT_FILES["bold"];
            var font = LoadFont(file);
            if (file != bold && font == LoadFont(bold))
            {
                // The file is missing and the bold font stands in (LoadFont): its kinds are the bold kind.
                found = Asset(bold);
                assets[file] = found;
                return found;
            }
            TFontAsset asset = null;
            if (font != null)
            {
                asset = TFontAsset.CreateFontAsset(font, SAMPLING_POINT_SIZE, ATLAS_PADDING, RENDER_MODE,
                    ATLAS_SIZE, ATLAS_SIZE, AtlasPopulationMode.Dynamic, true);
            }
            if (asset == null)
            {
                Debug.LogWarning("WolfArena: no font asset from " + FONT_DIR + file
                    + (file != bold ? "; the bold font stands in" : ""));
                if (file != bold) asset = Asset(bold);
                assets[file] = asset;
                return asset;
            }
            asset.name = file;
            // Made at run time and kept for the app's life (a scene change unloads unused assets).
            Keep(asset);
            SpreadLines(asset);
            ApplyVariations(asset, file);
            assets[file] = asset;
            made.Add(asset);
            return asset;
        }

        /// <summary>The lines of a wrapped text as far apart as Godot's (LINE_ROOM); a text of one line stays as high as it is.</summary>
        static void SpreadLines(TFontAsset asset)
        {
            var face = asset.faceInfo;
            face.lineHeight = face.ascentLine - face.descentLine + LINE_ROOM * face.pointSize / LINE_ROOM_SIZE;
            asset.faceInfo = face;
        }

        /// <summary>The bold of the condensed caps (kinds "heavy" and "italic": titles, tabs, main buttons): how much TextCore
        /// thickens their strokes (it takes 0.75 where nobody says) and the room after each letter in hundredths of an em. At
        /// 0.75 and Godot's 0.8 the letters of TRAINING and OUTFIT ran together on a phone.</summary>
        public const float CAPS_WEIGHT = 0.35f, CAPS_SPACING = 3f;

        /// <summary>
        /// The derived kinds drawn from this file get their numbers on its asset (all of them act only on
        /// bold / italic text, so the file's own kind is unchanged): the extra advance of a bold glyph
        /// (TextCore's boldStyleSpacing: BoldSpacing), how much bold thickens the strokes (boldStyleWeight, an SDF
        /// dilation), and the slant of italic text, in hundredths (italicStyleSlant: Godot's Transform2D
        /// shifts x by slant per unit of height).
        /// </summary>
        static void ApplyVariations(TFontAsset asset, string file)
        {
            foreach (var pair in VARIATIONS)
            {
                var v = pair.Value;
                if (FileOf(v.Base) != file) continue;
                if (v.Embolden > 0f) asset.boldStyleSpacing = BoldSpacing(pair.Key);
                if (v.Embolden > 0f && v.Base == "title") asset.boldStyleWeight = CAPS_WEIGHT;
                if (v.Slant != 0f) asset.italicStyleSlant = SlantPercent(v.Slant);
            }
        }

        /// <summary>The room after each glyph of a kind that is drawn bold (TextCore's boldStyleSpacing, hundredths of an em): the
        /// caps' own, else as Godot advances an emboldened glyph, embolden / 64 em further; 0 for a kind that is not bold.</summary>
        public static float BoldSpacing(string kind) =>
            kind == null || !VARIATIONS.TryGetValue(kind, out var v) || !(v.Embolden > 0f) ? 0f
                : v.Base == "title" ? CAPS_SPACING : v.Embolden * 100f / 64f;

        /// <summary>TextCore italicStyleSlant (hundredths) for a Godot slant.</summary>
        public static byte SlantPercent(float slant) => (byte)Mathf.RoundToInt(slant * 100f);

        static void Keep(TFontAsset asset)
        {
            asset.hideFlags = HideFlags.DontUnloadUnusedAsset;
            if (asset.material != null) asset.material.hideFlags = HideFlags.DontUnloadUnusedAsset;
            var atlases = asset.atlasTextures;
            if (atlases == null) return;
            foreach (var t in atlases)
                if (t != null) t.hideFlags = HideFlags.DontUnloadUnusedAsset;
        }

        /// <summary>Tests: destroys the font assets this instance made (the app keeps its fonts for its life), once
        /// TextCore has done what it still had to do with them (ApplyPendingAtlases) and keeps nothing of them
        /// (ForgetCharacters).</summary>
        public void Dispose()
        {
            if (made.Count > 0)
            {
                ApplyPendingAtlases();
                ForgetCharacters();
            }
            foreach (var asset in made)
            {
                if (asset == null) continue;
                var atlases = asset.atlasTextures;
                if (atlases != null)
                    foreach (var t in atlases)
                        if (t != null) Destroy(t);
                if (asset.material != null) Destroy(asset.material);
                Destroy(asset);
            }
            made.Clear();
            assets.Clear();
            fonts.Clear();
        }

        /// <summary>
        /// TextCore's FontAsset.UpdateFontAssetsInUpdateQueue (internal: found by name), which UI Toolkit runs at its
        /// next update or event: a dynamic atlas's new glyphs wait for their texture's Apply, and a font's for its
        /// feature tables, in static queues. An atlas destroyed while it waits there makes every later run of the queue
        /// throw (MissingReferenceException on the destroyed texture, and the queue is never emptied: every panel's
        /// next focus or press fails from then on), so a test's fonts are destroyed only after this. In the Editor it
        /// fails where this Unity has no such method (then find how TextCore applies its atlases now).
        /// </summary>
        public static void ApplyPendingAtlases()
        {
            var update = typeof(TFontAsset).GetMethod("UpdateFontAssetsInUpdateQueue",
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic,
                null, Type.EmptyTypes, null);
            if (update == null)
            {
#if UNITY_EDITOR
                throw new InvalidOperationException("TextCore's FontAsset has no UpdateFontAssetsInUpdateQueue() in this Unity: "
                    + "find how it applies its atlases now (UiFonts.ApplyPendingAtlases)");
#else
                return;
#endif
            }
            update.Invoke(null, null);
        }

        /// <summary>
        /// TextCore's text generators (TextHandle.s_Generators, one for each job thread, and TextGenerator's own) keep the
        /// characters they end a cut-off text and underline with (m_Ellipsis, m_Underline: internal, found by name), each
        /// with the font asset it came from, from text to text: where the next text's font has not drawn its "..." yet, a
        /// job goes on with the one it has. With that asset destroyed, the next cut-off label throws in the panel's update
        /// (a NullReferenceException on the asset's material) and the panel draws nothing more. So what a generator keeps
        /// of this instance's fonts goes first: it looks for the character again, as a new one does. In the Editor it fails
        /// where this Unity has none of the names (then find where TextCore keeps them now).
        /// </summary>
        void ForgetCharacters()
        {
            const System.Reflection.BindingFlags ANY = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Instance
                | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
            Type generator = typeof(TFontAsset).Assembly.GetType("UnityEngine.TextCore.Text.TextGenerator");
            Type handle = typeof(TFontAsset).Assembly.GetType("UnityEngine.TextCore.Text.TextHandle");
            var own = generator?.GetField("s_TextGenerator", ANY);
            var each = handle?.GetField("s_Generators", ANY);
            var ellipsis = generator?.GetField("m_Ellipsis", ANY);
            var underline = generator?.GetField("m_Underline", ANY);
            var font = ellipsis?.FieldType.GetField("fontAsset", ANY);
            if (own == null || each == null || underline == null || underline.FieldType != ellipsis.FieldType || font == null)
            {
#if UNITY_EDITOR
                throw new InvalidOperationException("TextCore's text generators keep their characters elsewhere in this Unity: "
                    + "find where (UiFonts.ForgetCharacters)");
#else
                return;
#endif
            }
            var generators = new List<object> { own.GetValue(null) };
            if (each.GetValue(null) is Array threads)
                foreach (object g in threads)
                    generators.Add(g);
            foreach (object g in generators)
            {
                if (g == null) continue;
                foreach (var kept in new[] { ellipsis, underline })
                    if (font.GetValue(kept.GetValue(g)) is TFontAsset asset && made.Contains(asset))
                        kept.SetValue(g, Activator.CreateInstance(kept.FieldType));
            }
        }

        static void Destroy(UnityEngine.Object o)
        {
            if (Application.isPlaying) UnityEngine.Object.Destroy(o);
            else UnityEngine.Object.DestroyImmediate(o);
        }
    }
}
