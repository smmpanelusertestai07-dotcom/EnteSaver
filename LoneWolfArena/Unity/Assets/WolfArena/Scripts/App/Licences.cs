// scripts/licences.gd (smallui lane): the notices the shipped parts' licences ask for, printed to the system log
// (logcat on Android) at start, as the Godot game prints them (its Game autoload calls Licences.publish()); the game has
// no credits screen. What is printed, in this order, is Licences.txt's "THE GAME'S LICENCE NOTICE":
//   the game's own line, the CHARACTER line (CC0), the FONTS line with Resources/Fonts/LICENSE.txt, "Made with Unity"
//   (the engine; Godot's notice names its engine there), then THIRD-PARTY COMPONENTS: every entry Licences.txt marks
//   NOTICE, in its order (ENTRIES; LicencesNoticeTests holds the two alike), each part with its copyright lines, then
//   LICENCE TEXTS: Resources/Licences/LicenceTexts.txt (the Apache License 2.0, its LLVM Exceptions, the MIT licence,
//   NVIDIA's FXAA3_11.h licence, the Boost and zlib licences, word for word from the packages' own LICENSE and Third
//   Party Notices files) and the Unicode License v3 (WolfArena.Core's GodotNotices.UnicodeLicenseV3).
// Logcat keeps some 4 KB of one message, so the notice goes out in pieces of whole lines (CHUNK_BYTES at most each,
// without a stack trace). It is printed once per run (SmalluiHooks, after the first scene) unless the run is an
// automated one, as game.gd prints it only when autotest is "" (SmalluiHooks.PrintsTheNotice).
using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using WolfArena.Core;

namespace WolfArena.App
{
    public static class Licences
    {
        /// <summary>licences.gd FONT_LICENCE: the fonts' licence (Resources/Fonts/LICENSE.txt), printed whole.</summary>
        public const string FONT_LICENCE = "Fonts/LICENSE";
        /// <summary>The licence texts (Resources/Licences/LicenceTexts.txt), printed whole after the parts.</summary>
        public const string TEXTS = "Licences/LicenceTexts";
        /// <summary>The most bytes (UTF-8) one log message of the notice holds.</summary>
        public const int CHUNK_BYTES = 1000;

        /// <summary>licences.gd's first line, word for word (Goldens/App/licences.json holds Godot's).</summary>
        public const string GAME = "LONE WOLF ARENA - an original game. Everything in it (character outfits and animations, guns, "
            + "map, icons, sounds and music) was made for this game with the scripts in its source, except the parts credited below.";
        public const string CHARACTER = "CHARACTER - base body, skin, hair and clothes from the MakeHuman / MPFB2 asset packs, CC0 1.0 "
            + "(public domain dedication), assembled, recoloured, rigged and animated for this game.";
        public const string FONTS = "FONTS - Rajdhani, Teko, Bebas Neue: SIL Open Font License 1.1.";
        public const string ENGINE = "ENGINE - Made with Unity.";
        public const string COMPONENTS = "THIRD-PARTY COMPONENTS";
        public const string LICENCE_TEXTS = "LICENCE TEXTS";
        /// <summary>How Licences.txt's fonts entry begins: it is marked NOTICE, and printed as FONTS and the font licence.</summary>
        public const string FONTS_KEY = "Resources/Fonts/";

        /// <summary>A part made by others, as the notice names it: "name - copyright lines (licence)".</summary>
        public sealed class Part
        {
            public readonly string Name;
            public readonly string Licence;
            public readonly string[] Copyright;

            public Part(string name, string licence, params string[] copyright)
            {
                Name = name;
                Licence = licence;
                Copyright = copyright;
            }

            /// <summary>The part's line of the notice (as licences.gd prints a Godot component: name - who (licence)).</summary>
            public string Line() => Copyright.Length == 0
                ? Name + " (" + Licence + ")"
                : Name + " - " + string.Join(", ", Copyright) + " (" + Licence + ")";
        }

        /// <summary>An entry of Licences.txt marked NOTICE: how it begins there (Key), its heading in the notice and the
        /// parts it prints.</summary>
        public sealed class Entry
        {
            public readonly string Key;
            public readonly string Title;
            public readonly Part[] Parts;

            public Entry(string key, string title, params Part[] parts)
            {
                Key = key;
                Title = title;
                Parts = parts;
            }
        }

        static readonly string[] GodotLines = GodotNotices.Parts[0].Copyright;
        const string PENNER = "Copyright (c) 2001 Robert Penner";
        const string AOSP = "Copyright The Android Open Source Project";
        const string APACHE = "Apache License 2.0";
        const string APACHE_LLVM = "Apache License 2.0 with LLVM Exceptions";

        /// <summary>Licences.txt's entries marked NOTICE, in its order, but its fonts entry (FONTS_KEY: printed first).</summary>
        public static readonly Entry[] ENTRIES =
        {
            new Entry("Code ported from the Godot Engine into the game's C#", "Code ported from the Godot Engine (the game's Godot runtime)",
                Runtime(false)),
            new Entry("com.unity.render-pipelines.universal", "The Universal Render Pipeline and its core (third-party code in their shaders and code)",
                new Part("FXAA 3.11 (FXAA3_11.hlsl)", "the FXAA3_11.h License", "Copyright (c) 2014-2015, NVIDIA CORPORATION. All rights reserved."),
                new Part("RadeonRays 4.1", "MIT", "Copyright (c) 2021 Advanced Micro Devices, Inc. All rights reserved."),
                new Part("Sobol sampler", "MIT", "Copyright (c) 2023 Leonhard Gruenschloss"),
                new Part("Bullet Physics SDK parts (Bullet Continuous Collision Detection and Physics Library)", "zlib")),
            new Entry("com.unity.burst", "Burst (the code it compiles for the game: lib_burst_generated.so)",
                new Part("musl", "MIT", "Copyright (c) 2005-2019 Rich Felker, et al."),
                new Part("SLEEF", "Boost Software License 1.0"),
                new Part("LLVM's runtime", APACHE_LLVM)),
            new Entry("com.unity.cloud.gltfast", "glTFast (com.unity.cloud.gltfast)",
                new Part("Unity glTFast", APACHE, "Copyright 2023 Unity Technologies and the Unity glTFast authors")),
            new Entry("AndroidX (Android Jetpack)", "AndroidX (Android Jetpack), from Unity's Android build",
                new Part("AndroidX", APACHE, AOSP)),
            new Entry("Android Game Development Kit", "Android Game Development Kit, from Unity's Android build",
                new Part("GameActivity, GameTextInput and Frame Pacing (Swappy)", APACHE, AOSP)),
            new Entry("Guava ListenableFuture", "Guava ListenableFuture (used by AndroidX)",
                new Part("Guava ListenableFuture", APACHE, "Copyright The Guava Authors")),
            new Entry("Kotlin standard library", "Kotlin (used by AndroidX)",
                new Part("Kotlin standard library and kotlinx.coroutines", APACHE,
                    "Copyright JetBrains s.r.o. and Kotlin Programming Language contributors")),
            new Entry("JetBrains Java Annotations", "JetBrains Java Annotations (used by AndroidX)",
                new Part("JetBrains Java Annotations", APACHE, "Copyright JetBrains s.r.o.")),
            new Entry("LLVM libc++", "LLVM libc++ (the Android NDK's C++ library)",
                new Part("LLVM libc++ (libc++_shared.so)", APACHE_LLVM, "Copyright the LLVM project's contributors")),
            new Entry("Scripts/Core.Crypto/", "Code ported from the Godot Engine and Mbed TLS (the keys, signatures and ciphers)",
                new Part("Godot Engine", "MIT", GodotLines),
                new Part("Mbed TLS", APACHE, "Copyright The Mbed TLS Contributors")),
            new Entry("Godot Engine (godotengine.org", "Routines of the Godot Engine ported to C# (the screens, the world, the sound, the platform)",
                new Part("Godot Engine", "MIT", GodotLines),
                new Part("Robert Penner's Easing Functions (the Godot Engine's easing equations)", "MIT", PENNER)),
            new Entry("Scripts/Core.Rules/Motion/", "Code ported from the Godot Engine (the player's movement, the camera, the shield wall)",
                Motion()),
            new Entry("Scripts/Game/Arena/FastNoiseLite.cs", "FastNoiseLite (as the Godot Engine bundles it)",
                new Part("FastNoiseLite", "MIT", "Copyright (c) 2023 Jordan Peck and Contributors")),
            new Entry("Scripts/Server/Coins/QrSvg.cs", "ThorVG (as the Godot Engine bundles it)",
                new Part("ThorVG", "MIT", "Copyright (c) 2020-2026 The ThorVG Project")),
        };

        static Part Of(GodotNotices.Part p) => new Part(p.Name, p.Licence, p.Copyright);

        /// <summary>GodotNotices' parts: the Godot runtime's (`motion` false) or the player's movement's (Core.Rules).</summary>
        static Part[] Runtime(bool motion)
        {
            var parts = new List<Part>();
            foreach (GodotNotices.Part p in GodotNotices.Parts)
                if (p.Files.StartsWith("Scripts/Core.Rules", StringComparison.Ordinal) == motion)
                    parts.Add(Of(p));
            return parts.ToArray();
        }

        static Part[] Motion()
        {
            var parts = new List<Part> { new Part("Godot Engine", "MIT", GodotLines) };
            parts.AddRange(Runtime(true));
            parts.Add(new Part("Robert Penner's Easing Functions (the shield wall's rise)", "MIT", PENNER));
            return parts.ToArray();
        }

        /// <summary>licences.gd text(): the notice, with the fonts' licence and the licence texts as loaded (null: left out).</summary>
        public static string Text(string fontLicence, string licenceTexts)
        {
            var sb = new StringBuilder(40000);
            sb.Append(GAME).Append('\n').Append('\n');
            sb.Append(CHARACTER).Append('\n').Append('\n');
            sb.Append(FONTS).Append('\n');
            if (fontLicence != null)
                sb.Append(GStr.StripEdges(fontLicence)).Append('\n');
            sb.Append('\n');
            sb.Append(ENGINE).Append('\n').Append('\n');
            sb.Append(COMPONENTS).Append('\n');
            foreach (Entry e in ENTRIES)
            {
                sb.Append(e.Title).Append(':').Append('\n');
                foreach (Part p in e.Parts)
                    sb.Append("  ").Append(p.Line()).Append('\n');
            }
            sb.Append('\n');
            sb.Append(LICENCE_TEXTS).Append('\n');
            if (licenceTexts != null)
                sb.Append(GStr.StripEdges(licenceTexts)).Append('\n').Append('\n');
            sb.Append(GodotNotices.UnicodeLicenseV3);
            return sb.ToString();
        }

        /// <summary>The notice with its two files from Resources.</summary>
        public static string Text() => Text(Load(FONT_LICENCE), Load(TEXTS));

        static string Load(string path)
        {
            var asset = Resources.Load<TextAsset>(path);
            return asset != null ? asset.text : null;
        }

        /// <summary>`text` in pieces of whole lines, each at most `maxBytes` UTF-8 bytes (a longer line is a piece of its
        /// own); joined with "\n" they are the text again.</summary>
        public static List<string> Chunks(string text, int maxBytes)
        {
            var pieces = new List<string>();
            var sb = new StringBuilder();
            int bytes = 0;
            bool empty = true;               // (the piece has no line yet)
            foreach (string line in text.Split('\n'))
            {
                int n = Encoding.UTF8.GetByteCount(line);
                if (!empty && bytes + 1 + n > maxBytes)
                {
                    pieces.Add(sb.ToString());
                    sb.Clear();
                    bytes = 0;
                    empty = true;
                }
                if (!empty)
                {
                    sb.Append('\n');
                    bytes++;
                }
                sb.Append(line);
                bytes += n;
                empty = false;
            }
            pieces.Add(sb.ToString());
            return pieces;
        }

        static bool published;

        /// <summary>licences.gd publish(): the notice to the system log, once per run.</summary>
        public static void Publish() => Publish(Print);

        /// <summary>Publish with `print` taking each piece (tests).</summary>
        public static void Publish(Action<string> print)
        {
            if (published)
                return;
            published = true;
            foreach (string piece in Chunks(Text(), CHUNK_BYTES))
                print(piece);
        }

        static void Print(string piece) => Debug.LogFormat(LogType.Log, LogOption.NoStacktrace, null, "{0}", piece);

        /// <summary>Tests: the next Publish prints again.</summary>
        public static void ResetForTests() => published = false;
    }
}
