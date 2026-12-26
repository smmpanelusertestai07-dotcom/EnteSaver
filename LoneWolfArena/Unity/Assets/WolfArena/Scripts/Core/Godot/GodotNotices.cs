// The notices of the third-party parts of WolfArena.Core's Godot runtime (Licences.txt: "Code ported from the
// Godot Engine"), for the game's licence notice: the port of scripts/licences.gd prints each part's copyright
// lines, then the licence texts. The MIT (Expat) and Apache License 2.0 texts come with the project's packages
// (Licences.txt says from where); the two texts no package carries are here, word for word: the Unicode License
// v3, for GodotCaseTable.cs (Godot's case tables are Unicode's simple case mappings, Unicode data), and the Tcl
// licence, for GodotNumbers.cs (its strtod), which the notice prints with that part's copyright lines.
// LicencesTests checks that Licences.txt names every part, licence and copyright holder written here, and that
// every copyright line in a Scripts/Core header is one of these parts'.
namespace WolfArena.Core
{
    public static class GodotNotices
    {
        /// A third-party part in the Godot runtime: what it is, the files it went into, its licence (its name; the Tcl
        /// licence with its whole text) and its copyright lines.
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
            new Part("Tcl's strtod as Godot carries it", "GodotNumbers.cs", "the Tcl licence (BSD-style):\n\n" + TclLicence,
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

        /// The Tcl licence, word for word: the file license.terms that Tcl's own strtod.c names (compat/strtod.c with the two
        /// copyright lines above), of Tcl 8.4.20, without the blanks at three lines' ends. It asks that "this notice is included
        /// verbatim in any distributions". Godot's own copyright data (4.7.2) has no entry for this part.
        public const string TclLicence =
            "This software is copyrighted by the Regents of the University of\n" +
            "California, Sun Microsystems, Inc., Scriptics Corporation, ActiveState\n" +
            "Corporation and other parties.  The following terms apply to all files\n" +
            "associated with the software unless explicitly disclaimed in\n" +
            "individual files.\n" +
            "\n" +
            "The authors hereby grant permission to use, copy, modify, distribute,\n" +
            "and license this software and its documentation for any purpose, provided\n" +
            "that existing copyright notices are retained in all copies and that this\n" +
            "notice is included verbatim in any distributions. No written agreement,\n" +
            "license, or royalty fee is required for any of the authorized uses.\n" +
            "Modifications to this software may be copyrighted by their authors\n" +
            "and need not follow the licensing terms described here, provided that\n" +
            "the new terms are clearly indicated on the first page of each file where\n" +
            "they apply.\n" +
            "\n" +
            "IN NO EVENT SHALL THE AUTHORS OR DISTRIBUTORS BE LIABLE TO ANY PARTY\n" +
            "FOR DIRECT, INDIRECT, SPECIAL, INCIDENTAL, OR CONSEQUENTIAL DAMAGES\n" +
            "ARISING OUT OF THE USE OF THIS SOFTWARE, ITS DOCUMENTATION, OR ANY\n" +
            "DERIVATIVES THEREOF, EVEN IF THE AUTHORS HAVE BEEN ADVISED OF THE\n" +
            "POSSIBILITY OF SUCH DAMAGE.\n" +
            "\n" +
            "THE AUTHORS AND DISTRIBUTORS SPECIFICALLY DISCLAIM ANY WARRANTIES,\n" +
            "INCLUDING, BUT NOT LIMITED TO, THE IMPLIED WARRANTIES OF MERCHANTABILITY,\n" +
            "FITNESS FOR A PARTICULAR PURPOSE, AND NON-INFRINGEMENT.  THIS SOFTWARE\n" +
            "IS PROVIDED ON AN \"AS IS\" BASIS, AND THE AUTHORS AND DISTRIBUTORS HAVE\n" +
            "NO OBLIGATION TO PROVIDE MAINTENANCE, SUPPORT, UPDATES, ENHANCEMENTS, OR\n" +
            "MODIFICATIONS.\n" +
            "\n" +
            "GOVERNMENT USE: If you are acquiring this software on behalf of the\n" +
            "U.S. government, the Government shall have only \"Restricted Rights\"\n" +
            "in the software and related documentation as defined in the Federal\n" +
            "Acquisition Regulations (FARs) in Clause 52.227.19 (c) (2).  If you\n" +
            "are acquiring the software on behalf of the Department of Defense, the\n" +
            "software shall be classified as \"Commercial Computer Software\" and the\n" +
            "Government shall have only \"Restricted Rights\" as defined in Clause\n" +
            "252.227-7013 (c) (1) of DFARs.  Notwithstanding the foregoing, the\n" +
            "authors grant the U.S. Government and others acting in its behalf\n" +
            "permission to use and distribute the software in accordance with the\n" +
            "terms specified in this license.";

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
