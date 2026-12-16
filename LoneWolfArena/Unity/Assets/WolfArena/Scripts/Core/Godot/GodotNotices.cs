// The notices of the third-party parts of WolfArena.Core's Godot runtime (Licences.txt: "Code ported from the
// Godot Engine"), for the game's licence notice: the port of scripts/licences.gd prints each part's copyright
// lines, then the licence texts. The MIT (Expat) and Apache License 2.0 texts come with the project's packages
// (Licences.txt says from where); the one text no package carries is here, word for word: the Unicode License
// v3, for GodotCaseTable.cs (Godot's case tables are Unicode's simple case mappings, Unicode data).
// LicencesTests checks that Licences.txt names every part, licence and copyright holder written here, and that
// every copyright line in a Scripts/Core header is one of these parts'.
namespace WolfArena.Core
{
    public static class GodotNotices
    {
        /// A third-party part in the Godot runtime: what it is, the files it went into, its licence and its
        /// copyright lines.
        public sealed class Part
        {
            public readonly string Name;
            public readonly string Files;
            public readonly string Licence;
            public readonly string[] Copyright;

            internal Part(string name, string files, string licence, params string[] copyright)
            {
                Name = name;
                Files = files;
                Licence = licence;
                Copyright = copyright;
            }
        }

        /// Licences.txt's Godot entry, part by part. Godot's own copyright data (Engine.get_copyright_info() in
        /// 4.7.2) lists the Godot Engine, the PCG32 (2014, M.E. O'Neill) and Grisu2 (2009, Florian Loitsch;
        /// 2018-2023, The simdjson authors; Expat and Apache-2.0) parts and Mbed TLS as these do.
        public static readonly Part[] Parts =
        {
            new Part("Godot Engine", "Scripts/Core/Godot", "MIT (Expat)",
                "Copyright (c) 2014-present Godot Engine contributors", "Copyright (c) 2007-2014 Juan Linietsky, Ariel Manzur"),
            new Part("PCG random number generation (Godot's thirdparty/misc/pcg.cpp)", "Pcg32.cs", "Apache License 2.0",
                "Copyright 2014 M.E. O'Neill (Melissa O'Neill)"),
            new Part("Grisu2 (as nlohmann/json and Godot's thirdparty/grisu2 have it)", "Grisu2.cs",
                "MIT (Expat) and Apache License 2.0", "Copyright (c) 2009 Florian Loitsch",
                "Copyright (c) 2013-2022 Niels Lohmann", "Copyright (c) 2018-2023 The simdjson authors"),
            new Part("Tcl's strtod as Godot carries it", "GodotNumbers.cs", "the Tcl licence (BSD-style)",
                "Copyright (c) 1988-1993 The Regents of the University of California",
                "Copyright (c) 1994 Sun Microsystems, Inc."),
            new Part("The Mbed TLS base64 decoder's rules", "GStr.cs", "Apache License 2.0",
                "Copyright The Mbed TLS Contributors"),
            new Part("Unicode's simple case mappings (Godot's case tables)", "GodotCaseTable.cs", "Unicode License v3",
                "Copyright (c) 1991-present Unicode, Inc."),
            new Part("The GJK-EPA solver of the Bullet Continuous Collision Detection and Physics Library, as Godot's "
                + "GodotPhysics3D carries it (the player's movement: GodotCollision.cs)", "Scripts/Core.Rules/Motion", "zlib",
                "Copyright (c) 2003-2008 Erwin Coumans"),
        };

        /// The Unicode License v3 (SPDX Unicode-3.0), word for word as Unicode publishes it (the same text heads
        /// ICU's own LICENSE file, which is where this copy was taken from: a file already on the build machine,
        /// nothing downloaded), with two changes: the copyright line is the Unicode data's (the Character
        /// Database, from 1991; ICU's says 2016) and "(c)" stands for the copyright sign (the text stays ASCII).
        public const string UnicodeLicenseV3 =
            "UNICODE LICENSE V3\n" +
            "\n" +
            "COPYRIGHT AND PERMISSION NOTICE\n" +
            "\n" +
            "Copyright (c) 1991-present Unicode, Inc.\n" +
            "\n" +
            "NOTICE TO USER: Carefully read the following legal agreement. BY\n" +
            "DOWNLOADING, INSTALLING, COPYING OR OTHERWISE USING DATA FILES, AND/OR\n" +
            "SOFTWARE, YOU UNEQUIVOCALLY ACCEPT, AND AGREE TO BE BOUND BY, ALL OF THE\n" +
            "TERMS AND CONDITIONS OF THIS AGREEMENT. IF YOU DO NOT AGREE, DO NOT\n" +
            "DOWNLOAD, INSTALL, COPY, DISTRIBUTE OR USE THE DATA FILES OR SOFTWARE.\n" +
            "\n" +
            "Permission is hereby granted, free of charge, to any person obtaining a\n" +
            "copy of data files and any associated documentation (the \"Data Files\") or\n" +
            "software and any associated documentation (the \"Software\") to deal in the\n" +
            "Data Files or Software without restriction, including without limitation\n" +
            "the rights to use, copy, modify, merge, publish, distribute, and/or sell\n" +
            "copies of the Data Files or Software, and to permit persons to whom the\n" +
            "Data Files or Software are furnished to do so, provided that either (a)\n" +
            "this copyright and permission notice appear with all copies of the Data\n" +
            "Files or Software, or (b) this copyright and permission notice appear in\n" +
            "associated Documentation.\n" +
            "\n" +
            "THE DATA FILES AND SOFTWARE ARE PROVIDED \"AS IS\", WITHOUT WARRANTY OF ANY\n" +
            "KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF\n" +
            "MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT OF\n" +
            "THIRD PARTY RIGHTS.\n" +
            "\n" +
            "IN NO EVENT SHALL THE COPYRIGHT HOLDER OR HOLDERS INCLUDED IN THIS NOTICE\n" +
            "BE LIABLE FOR ANY CLAIM, OR ANY SPECIAL INDIRECT OR CONSEQUENTIAL DAMAGES,\n" +
            "OR ANY DAMAGES WHATSOEVER RESULTING FROM LOSS OF USE, DATA OR PROFITS,\n" +
            "WHETHER IN AN ACTION OF CONTRACT, NEGLIGENCE OR OTHER TORTIOUS ACTION,\n" +
            "ARISING OUT OF OR IN CONNECTION WITH THE USE OR PERFORMANCE OF THE DATA\n" +
            "FILES OR SOFTWARE.\n" +
            "\n" +
            "Except as contained in this notice, the name of a copyright holder shall\n" +
            "not be used in advertising or otherwise to promote the sale, use or other\n" +
            "dealings in these Data Files or Software without prior written\n" +
            "authorization of the copyright holder.\n" +
            "\n" +
            "SPDX-License-Identifier: Unicode-3.0";
    }
}
