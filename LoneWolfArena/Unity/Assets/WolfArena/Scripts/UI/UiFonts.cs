using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.TextCore.Text;
using TFontAsset = UnityEngine.TextCore.Text.FontAsset;

namespace WolfArena.UI
{
    /// <summary>
    /// The app's letters (IUiFonts): three cuts of one family made by Tools/fonts/cut_letters.py, loaded by name from Resources/Fonts,
    /// each made into a dynamic SDF FontAsset at run time (PLAN 2.4: no Editor-made font asset). Made on first use and kept.
    /// <para>The kinds keep the names the pages ask with (ui.gd's). "bold" and "semi" are words, names and sentences (weight 600);
    /// "title", "heavy" and "italic" are titles, tabs and buttons (800; the room between capitals is cut into the letters); "number",
    /// "number_italic" and "light" are numbers (800, every digit as wide as the next); "strong" is a word of that weight as it is
    /// written: a chosen friend, a cup's name, the big word of the results. A kind is its file as it is, with no made-up bold and no
    /// made-up slant: a text is as wide as its letters. Every other kind is "bold".</para>
    /// </summary>
    public sealed class UiFonts : IUiFonts, IDisposable
    {
        /// <summary>kind -> font file: its name under Resources/FONT_DIR.</summary>
        public static readonly IReadOnlyDictionary<string, string> FONT_FILES = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "bold", "ui_semibold" },
            { "semi", "ui_semibold" },
            { "title", "title" },
            { "heavy", "title" },
            { "italic", "title" },
            { "number", "number" },
            { "number_italic", "number" },
            { "light", "number" },
            { "strong", "number" },
        };

        /// <summary>Where the font files are, for Resources.Load (Assets/WolfArena/Resources/Fonts).</summary>
        public const string FONT_DIR = "Fonts/";

        /// <summary>How each file's FontAsset is made: Unity's own defaults for a dynamic font asset
        /// (FontAsset.CreateFontAsset(Font)): glyphs drawn at 90 px into 1024 x 1024 SDF atlases with 9 px between
        /// them, more atlases as the text needs (the letters the game writes fit in one a file).</summary>
        public const int SAMPLING_POINT_SIZE = 90;
        public const int ATLAS_PADDING = 9;
        public const int ATLAS_SIZE = 1024;
        public const GlyphRenderMode RENDER_MODE = GlyphRenderMode.SDFAA;

        /// <summary>What stands between the lines of a text besides the font's own height: 4 px in letters of 18 px (Godot's Label
        /// had as much). A FontAsset has one line height for every size: a text of 22 px has a line each 33 px.</summary>
        const float LINE_ROOM = 4f, LINE_ROOM_SIZE = 18f;

        /// <summary>The engine's own font, when even the "bold" kind's file is missing.</summary>
        const string ENGINE_FONT = "LegacyRuntime.ttf";

        readonly Dictionary<string, Font> fonts = new Dictionary<string, Font>(StringComparer.Ordinal);       // by file
        readonly Dictionary<string, TFontAsset> assets = new Dictionary<string, TFontAsset>(StringComparer.Ordinal);  // by file
        readonly List<TFontAsset> made = new List<TFontAsset>();

        /// <summary>The file a kind is drawn from; an unknown kind is "bold".</summary>
        public static string FileOf(string kind) => FONT_FILES.TryGetValue(kind ?? "", out var file) ? file : FONT_FILES["bold"];

        /// <summary>A kind's font file, as a UnityEngine.Font (the TTF Unity imported).</summary>
        public Font Font(string kind = "bold") => LoadFont(FileOf(kind));

        /// <summary>A kind's dynamic SDF FontAsset (shared by the kinds drawn from one file).</summary>
        public TFontAsset FontAsset(string kind = "bold") => Asset(FileOf(kind));

        /// <summary>Every kind is its file as it is.</summary>
        public FontStyle Style(string kind = "bold") => FontStyle.Normal;

        Font LoadFont(string file)
        {
            if (fonts.TryGetValue(file, out var found)) return found;
            var font = Resources.Load<Font>(FONT_DIR + file);
            if (font == null)
            {
                // a missing file falls back to the bold kind's, and that one, missing, to the engine's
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
            TFontAsset asset = Make(font, file);
            if (asset == null)
            {
                Debug.LogWarning("WolfArena: no font asset from " + FONT_DIR + file
                    + (file != bold ? "; the bold font stands in" : ""));
                if (file != bold) asset = Asset(bold);
                assets[file] = asset;
                return asset;
            }
            assets[file] = asset;
            made.Add(asset);
            return asset;
        }

        /// <summary>A font's dynamic SDF FontAsset under this name, kept for the app's life (a scene change unloads unused assets), its
        /// lines LINE_ROOM apart; null for no font, or where TextCore makes none of it.</summary>
        public static TFontAsset Make(Font font, string name)
        {
            if (font == null) return null;
            TFontAsset asset = TFontAsset.CreateFontAsset(font, SAMPLING_POINT_SIZE, ATLAS_PADDING, RENDER_MODE,
                ATLAS_SIZE, ATLAS_SIZE, AtlasPopulationMode.Dynamic, true);
            if (asset == null) return null;
            asset.name = name;
            Keep(asset);
            var face = asset.faceInfo;
            face.lineHeight = face.ascentLine - face.descentLine + LINE_ROOM * face.pointSize / LINE_ROOM_SIZE;
            asset.faceInfo = face;
            return asset;
        }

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
            Drop(made);
            made.Clear();
            assets.Clear();
            fonts.Clear();
        }

        /// <summary>Destroys font assets that Make made (a test's own fonts, or the first game's: Tests/UI/GodotLetters.cs).</summary>
        public static void Drop(ICollection<TFontAsset> made)
        {
            if (made.Count > 0)
            {
                ApplyPendingAtlases();
                ForgetCharacters(made);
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
        /// of these fonts goes first: it looks for the character again, as a new one does. In the Editor it fails
        /// where this Unity has none of the names (then find where TextCore keeps them now).
        /// </summary>
        static void ForgetCharacters(ICollection<TFontAsset> made)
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
