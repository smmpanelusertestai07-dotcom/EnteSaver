// The first game's letters, for the few tests that hold a place or a width against a golden: Godot laid those pages out with Rajdhani,
// Bebas Neue and Teko, and a place there comes from how wide a word is. The app has letters of its own (UiFonts), so these files stand
// beside the tests, outside Resources: no APK holds them. A test of the app's own words (that they fit, that none is cut) never uses
// them: it reads what a player reads.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using WolfArena.Core;
using TFontAsset = UnityEngine.TextCore.Text.FontAsset;

namespace WolfArena.UI.Tests
{
    public sealed class GodotLetters : IUiFonts, IDisposable
    {
        const string DIR = "Assets/WolfArena/Tests/UI/GodotFonts/";

        /// <summary>ui.gd font(): kind -> font file; the last three are FontVariations of another kind's file.</summary>
        static readonly Dictionary<string, (string file, FontStyle style)> KINDS = new Dictionary<string, (string, FontStyle)>(StringComparer.Ordinal)
        {
            { "bold", ("ui_bold", FontStyle.Normal) },
            { "semi", ("ui_semibold", FontStyle.Normal) },
            { "title", ("title", FontStyle.Normal) },
            { "number", ("number", FontStyle.Normal) },
            { "light", ("number_light", FontStyle.Normal) },
            { "heavy", ("title", FontStyle.Bold) },
            { "italic", ("title", FontStyle.BoldAndItalic) },
            { "number_italic", ("number", FontStyle.BoldAndItalic) },
        };

        /// <summary>The room after each letter of the made-up bold, in hundredths of an em: the caps' as this game had it until its letters
        /// changed, Godot's own (embolden 0.5 / 64 em) for the same letters, and the digits' (0.3 / 64 em).</summary>
        public const float CAPS_SPACING = 3f, HIS_CAPS_SPACING = 0.5f * 100f / 64f, DIGITS_SPACING = 0.3f * 100f / 64f;
        const float CAPS_WEIGHT = 0.35f;
        const byte SLANT = 20;

        readonly Dictionary<string, TFontAsset> assets = new Dictionary<string, TFontAsset>(StringComparer.Ordinal);      // by file

        IUiFonts before;

        /// <summary>For one test against such a golden: every page measures and draws with these letters until they are disposed, then with the
        /// app's own again (`using var his = GodotLetters.InPlace();`).</summary>
        public static GodotLetters InPlace()
        {
            var letters = new GodotLetters { before = Services.Get<IUiFonts>() };
            Services.Register<IUiFonts>(letters);
            return letters;
        }

        static (string file, FontStyle style) Of(string kind) => KINDS.TryGetValue(kind ?? "", out var k) ? k : KINDS["bold"];

        public Font Font(string kind = "bold")
        {
            string path = DIR + Of(kind).file + ".ttf";
            var font = AssetDatabase.LoadAssetAtPath<Font>(path);
            Assert.That(font, Is.Not.Null, path);
            return font;
        }

        public TFontAsset FontAsset(string kind = "bold")
        {
            string file = Of(kind).file;
            if (assets.TryGetValue(file, out var asset)) return asset;
            asset = UiFonts.Make(Font(kind), file);
            asset.boldStyleSpacing = file == "title" ? CAPS_SPACING : DIGITS_SPACING;
            if (file == "title") asset.boldStyleWeight = CAPS_WEIGHT;
            asset.italicStyleSlant = SLANT;
            assets[file] = asset;
            return asset;
        }

        public FontStyle Style(string kind = "bold") => Of(kind).style;

        public void Dispose()
        {
            if (before != null && Services.TryGet<IUiFonts>(out IUiFonts now) && ReferenceEquals(now, this))
                Services.Register<IUiFonts>(before);
            before = null;
            UiFonts.Drop(assets.Values);
            assets.Clear();
        }
    }
}
