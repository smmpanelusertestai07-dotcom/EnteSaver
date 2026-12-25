#!/usr/bin/env python3
"""Unit tests of the rules in Tools/check_project.py that need bad inputs to prove themselves: packages
from outside the Unity registry, forbidden packages at any depth (the NavMesh passes, Unity AI does not),
packages missing from Licences.txt, C# that hands Unity a signing key, the assembly layers, the release
build's keys file in any folder of a worktree, a shell script's unchecked mktemp, a version that differs from
the Godot game's, a row of the port meter's map that names no function of that game, the culture rule (C# that
reads, writes, cases, compares or sorts by the phone's language or by .NET's own tables), the release build's
hardening (settings, link.xml, manifest values, addresses) and the one release switch (the live-writes define, the
test app's project, the Godot releases' table). Tools/dotnet_test.sh runs them (a second, no Unity).

    python3 Tools/test_check_project.py
"""
import json
import os
import shutil
import sys
import tempfile
import unittest

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import check_project as cp  # noqa: E402
import port_meter  # noqa: E402

LICENCES = """com.unity.ugui 2.0.0 (uGUI), com.unity.burst 1.8.31 (used by Collections)
com.unity.test-framework.performance 3.7.0
com.unity.ai.navigation 2.0.9 (the NavMesh)."""


def entry(source="registry", url=cp.UNITY_REGISTRY, depth=1):
    e = {"version": "1.0.0", "depth": depth, "source": source, "dependencies": {}}
    if url is not None:
        e["url"] = url
    return e


def lock(**entries):
    return json.dumps({"dependencies": {k.replace("_", "."): v for k, v in entries.items()}})


class Manifest(unittest.TestCase):
    def problems(self, deps, **extra):
        return cp.manifest_problems(json.dumps(dict({"dependencies": deps}, **extra)))

    def test_registry_versions_pass(self):
        self.assertEqual(self.problems({"com.unity.ugui": "2.0.0", "com.unity.cloud.gltfast": "6.21.0",
                                        "com.unity.ai.navigation": "2.0.9", "com.unity.x": "1.0.0-pre.3"}), [])

    def test_git_file_and_tarball_refused(self):
        for value in ("https://github.com/example/a.git", "git@github.com:example/a.git", "file:../a",
                      "file:a.tgz", "1.0", "latest"):
            self.assertEqual(len(self.problems({"com.example.a": value})), 1, value)

    def test_scoped_registry_refused(self):
        found = self.problems({}, scopedRegistries=[{"name": "x", "url": "https://package.openupm.com", "scopes": ["com"]}])
        self.assertEqual(len(found), 1)

    def test_services_cloud_and_ai_refused(self):
        for name in ("com.unity.services.core", "com.unity.remote-config-runtime", "com.unity.muse.chat",
                     "com.unity.purchasing.udp", "com.unity.ai.assistant", "com.unity.ai.generators", "com.unity.ai",
                     "com.unity.analytics", "com.unity.modules.unityanalytics", "com.unity.collab-proxy",
                     "com.unity.cloud.diagnostics", "com.unity.multiplayer.center"):
            self.assertEqual(len(self.problems({name: "1.0.0"})), 1, name)


class Lock(unittest.TestCase):
    def test_unity_packages_pass(self):
        text = lock(com_unity_ugui=entry("builtin", None), com_unity_burst=entry(),
                    com_unity_modules_audio=entry("builtin", None))
        self.assertEqual(cp.lock_problems(text, LICENCES), [])

    def test_other_sources_refused(self):
        for e in (entry("git", None), entry("local", None), entry("embedded", None), entry("local-tarball", None),
                  entry("registry", "https://package.openupm.com"), entry("registry", None)):
            found = cp.lock_problems(lock(com_unity_ugui=e), LICENCES)
            self.assertEqual(len(found), 1, e)

    def test_forbidden_dependency_refused(self):
        found = cp.lock_problems(lock(com_unity_services_core=entry(depth=2)), LICENCES + " com.unity.services.core")
        self.assertEqual(len(found), 1)
        self.assertIn("even as a dependency", found[0])

    def test_package_missing_from_licences_refused(self):
        found = cp.lock_problems(lock(com_unity_mathematics=entry()), LICENCES)
        self.assertEqual(len(found), 1)
        self.assertIn("Licences.txt", found[0])

    def test_a_longer_name_does_not_count(self):
        # com.unity.test-framework.performance is listed, com.unity.test-framework is not.
        found = cp.lock_problems(lock(com_unity_test_framework=entry("builtin", None)).replace(
            "com.unity.test.framework", "com.unity.test-framework"), LICENCES)
        self.assertEqual(len(found), 1)


class AiPackages(unittest.TestCase):
    """com.unity.ai.navigation (the NavMesh) passes; Unity AI (every other com.unity.ai.*) never does."""
    UNITY_AI = ("com.unity.ai", "com.unity.ai.assistant", "com.unity.ai.generators", "com.unity.ai.inference",
                "com.unity.ai.toolkit", "com.unity.ai.navigation.extra")

    def test_the_navmesh_passes(self):
        self.assertEqual(cp.manifest_problems(json.dumps({"dependencies": {"com.unity.ai.navigation": "2.0.17"}})), [])
        self.assertEqual(cp.lock_problems(lock(com_unity_ai_navigation=entry()), LICENCES), [])

    def test_unity_ai_is_refused_in_the_manifest_and_at_any_depth(self):
        for name in self.UNITY_AI:
            found = cp.manifest_problems(json.dumps({"dependencies": {name: "1.0.0"}}))
            self.assertEqual(len(found), 1, name)
            found = cp.lock_problems(json.dumps({"dependencies": {name: entry(depth=2)}}), LICENCES + " " + name)
            self.assertEqual(len(found), 1, name)
            self.assertIn("not allowed", found[0])


class AssemblyLayers(unittest.TestCase):
    """Core 0 < Save 1 < Server 2, Net.Protocol 2 < Net 3 < Game 4 < UI 5 < App 6 (PLAN 2.1)."""

    def test_each_assembly_has_its_layer(self):
        names = ("Core", "Core.Crypto", "Core.Rules", "Save", "Server", "Net.Protocol", "Net", "Game", "UI",
                 "UI.Hud", "App")
        self.assertEqual([cp.area("WolfArena." + n)[1] for n in names], [0, 0, 0, 1, 2, 2, 3, 4, 5, 5, 6])
        self.assertTrue(all(cp.engine_free("WolfArena." + n) for n in names[:6]))
        self.assertFalse(any(cp.engine_free("WolfArena." + n) for n in names[6:]))

    def test_lower_layers_and_the_own_area_are_allowed(self):
        for name, ref in (("Save", "Core.Rules"), ("Server", "Save"), ("Server", "Core.Crypto"),
                          ("Net.Protocol", "Save"), ("Net", "Server"), ("Net", "Net.Protocol"), ("Core.Crypto", "Core"),
                          ("UI.Hud", "UI"), ("UI.Hud", "Game"), ("App", "UI.Hud")):
            self.assertIsNone(cp.layer_problem("WolfArena." + name, "WolfArena." + ref), (name, ref))

    def test_the_same_or_a_higher_layer_is_refused(self):
        for name, ref in (("Save", "Server"), ("Server", "Net.Protocol"), ("Net.Protocol", "Server"),
                          ("Core", "Save"), ("Core.Rules", "Save"), ("Core.Crypto", "Server"), ("Game", "UI"),
                          ("UI.Hud", "App"), ("Net", "Game")):
            why = cp.layer_problem("WolfArena." + name, "WolfArena." + ref)
            self.assertIsNotNone(why, (name, ref))
            self.assertIn(cp.LAYER_TEXT, why)


class ReleaseKeys(unittest.TestCase):
    """The release build's keys file exists only inside a build slot (PLAN 2.11): in no folder of a worktree."""

    def setUp(self):
        self.root = tempfile.mkdtemp(prefix="wa-check-test-")
        self.folder = os.path.join(self.root, "Assets", "WolfArena", "Scripts", "App")
        os.makedirs(self.folder)

    def tearDown(self):
        shutil.rmtree(self.root, ignore_errors=True)

    def touch(self, *parts):
        path = os.path.join(self.root, *parts)
        os.makedirs(os.path.dirname(path), exist_ok=True)
        open(path, "w").close()

    def test_none_is_fine(self):
        open(os.path.join(self.folder, "BuildKeys.cs"), "w").close()
        self.assertEqual(cp.release_keys_problems(self.root), [])

    def test_the_file_or_its_meta_is_refused(self):
        open(os.path.join(self.folder, "BuildKeys.Release.cs"), "w").close()
        open(os.path.join(self.folder, "BuildKeys.Release.cs.meta"), "w").close()
        found = cp.release_keys_problems(self.root)
        self.assertEqual(len(found), 2)
        self.assertIn("BuildKeys.Release.cs:", found[0])

    def test_in_any_folder_and_the_ignored_ones_too(self):
        # (a copy beside an APK, in Logs/ or Builds/, which git ignores, or anywhere else: all found)
        self.touch(".build_apk.abc123", "BuildKeys.Release.cs")
        self.touch("Logs", "BuildKeys.Release.cs.old")
        self.touch("Builds", "keys", "BuildKeys.Release.cs")
        self.touch("Assets", "WolfArena", "Scripts", "Game", "BuildKeys.Release.cs")
        found = cp.release_keys_problems(self.root)
        self.assertEqual(len(found), 4, found)
        for where in (os.path.join(".build_apk.abc123", "BuildKeys.Release.cs"), os.path.join("Logs", "BuildKeys.Release.cs.old"),
                      os.path.join("Builds", "keys", "BuildKeys.Release.cs"),
                      os.path.join("Assets", "WolfArena", "Scripts", "Game", "BuildKeys.Release.cs")):
            self.assertTrue(any(line.startswith(where + ":") for line in found), (where, found))


class Mktemp(unittest.TestCase):
    """A shell script's mktemp handles its failure on its line: with no folder, "$T/bin/python3" would be the
    machine's own /bin/python3 (the lanes run as root)."""

    def test_an_unchecked_mktemp_is_found(self):
        for text in ('T="$(mktemp -d)"', 'WORK="$( mktemp -d -t x.XXXXXX )"', "T=`mktemp -d`",
                     'mktemp -d > "$list"', '  local f="$(mktemp)"'):
            found = cp.mktemp_problems("#!/bin/bash\n" + text + "\n")
            self.assertEqual([n for n, _ in found], [2], text)
            self.assertIn("|| exit 3", found[0][1])

    def test_a_checked_one_comments_and_messages_pass(self):
        for text in ('T="$(mktemp -d)" || exit 3', 'T="$(mktemp -d)" || { echo "no folder"; exit 3; }',
                     '# T="$(mktemp -d)" (a comment)', 'echo "no temporary folder (mktemp failed)"',
                     'say "cannot make a folder (mktemp; TMPDIR)"'):
            self.assertEqual(cp.mktemp_problems(text + "\n"), [], text)

    def test_the_projects_own_scripts_pass(self):
        tools = os.path.dirname(os.path.abspath(__file__))
        for name in sorted(os.listdir(tools)):
            if name.endswith(".sh"):
                with open(os.path.join(tools, name), encoding="utf-8") as f:
                    self.assertEqual(cp.mktemp_problems(f.read()), [], name)


class KeystoreSetter(unittest.TestCase):
    def test_setting_a_key_refused(self):
        for line in ("PlayerSettings.Android.keystorePass = pass;", "PlayerSettings.Android.keyaliasPass=pass;",
                     "PlayerSettings.Android.keystoreName = keystore;", "PlayerSettings.Android.keyaliasName = alias;",
                     "PlayerSettings.Android.useCustomKeystore = true;"):
            self.assertTrue(cp.KEYSTORE_SETTER.search(line), line)

    def test_clearing_and_reading_allowed(self):
        for line in ('PlayerSettings.Android.keystoreName = "";', "PlayerSettings.Android.keystorePass = string.Empty;",
                     "PlayerSettings.Android.useCustomKeystore = false;",
                     "if (!string.IsNullOrEmpty(PlayerSettings.Android.keystoreName))",
                     "Assert.That(PlayerSettings.Android.keyaliasPass, Is.Empty);",
                     "bool custom = PlayerSettings.Android.useCustomKeystore == false;"):
            self.assertFalse(cp.KEYSTORE_SETTER.search(line), line)


class GodotVersion(unittest.TestCase):
    """BuildInfo.cs's version, version code and package against the Godot game around the Unity folder."""

    BUILD_INFO = (
        'namespace WolfArena.Core\n{\n    public static class BuildInfo\n    {\n'
        '        public const string Version = "1.14.0";\n        public const int VersionCode = 31;\n'
        '        public const string UnityVersionName = Version + "-unity.1";\n'
        '        public const string ReleasePackage = "com.lonewolf.arena";\n    }\n}\n')
    PROJECT = '[application]\n\nconfig/name="Wolf Arena"\nconfig/version="1.14.0"\nrun/main_scene="res://scenes/loading.tscn"\n'
    PRESET = ('[preset.%d]\n\nname="Android"\nplatform="Android"\n\n[preset.%d.options]\n\n'
              'gradle_build/min_sdk=""\nversion/code=%s\nversion/name="%s"\npackage/unique_name="%s"\n'
              'package/name=""\n\n')
    API = ('extends Node\n\nconst BASE_URL := "https://example.invalid"\nconst VERSION_CODE := 31\n'
           'const STATUS_PATH := "/v1/status"\n')

    def setUp(self):
        self.godot = tempfile.mkdtemp(prefix="wa-check-test-")
        self.unity = os.path.join(self.godot, "Unity")
        os.makedirs(os.path.dirname(os.path.join(self.unity, cp.BUILD_INFO)))
        os.makedirs(os.path.join(self.godot, "scripts"))
        self.write(os.path.join(self.unity, cp.BUILD_INFO), self.BUILD_INFO)
        self.write(os.path.join(self.godot, "project.godot"), self.PROJECT)
        self.presets()
        self.write(os.path.join(self.godot, "scripts", "server_api.gd"), self.API)

    def tearDown(self):
        shutil.rmtree(self.godot, ignore_errors=True)

    @staticmethod
    def write(path, text):
        with open(path, "w", encoding="utf-8") as f:
            f.write(text)

    def presets(self, *changed):
        """Three Android presets as export_presets.cfg has them; `changed` replaces some: (index, code, name, package)."""
        values = {i: ("31", "1.14.0", "com.lonewolf.arena") for i in range(3)}
        for index, code, name, package in changed:
            values[index] = (code, name, package)
        self.write(os.path.join(self.godot, "export_presets.cfg"),
                   "".join(self.PRESET % ((i, i) + values[i]) for i in range(3)))

    def test_the_same_version_passes(self):
        self.assertEqual(cp.godot_version_problems(self.unity), [])

    def test_this_worktree_passes(self):
        self.assertEqual(cp.godot_version_problems(cp.ROOT), [])

    def test_a_new_godot_version_name_fails(self):
        self.write(os.path.join(self.godot, "project.godot"), self.PROJECT.replace("1.14.0", "1.15.0"))
        found = cp.godot_version_problems(self.unity)
        self.assertEqual(len(found), 1, found)
        self.assertIn("Version is 1.14.0, but the Godot game's project.godot config/version is 1.15.0", found[0])
        self.assertIn("Tools/ported_from/core.txt", found[0])

    def test_one_preset_that_differs_fails(self):
        self.presets((1, "32", "1.14.0", "com.lonewolf.arena"))
        found = cp.godot_version_problems(self.unity)
        self.assertEqual(len(found), 1, found)
        self.assertIn("VersionCode is 31, but the Godot game's export_presets.cfg [preset.1.options] version/code is 32",
                      found[0])
        self.presets((2, "31", "1.14.1", "com.lonewolf.arena.beta"))
        found = cp.godot_version_problems(self.unity)
        self.assertEqual(len(found), 2, found)
        self.assertIn("[preset.2.options] version/name is 1.14.1", found[0])
        self.assertIn("ReleasePackage is com.lonewolf.arena, but the Godot game's export_presets.cfg [preset.2.options] "
                      "package/unique_name is com.lonewolf.arena.beta", found[1])

    def test_server_api_version_code_counts(self):
        self.write(os.path.join(self.godot, "scripts", "server_api.gd"),
                   self.API.replace("VERSION_CODE := 31", "VERSION_CODE := 32  # bumped"))
        found = cp.godot_version_problems(self.unity)
        self.assertEqual(len(found), 1, found)
        self.assertIn("the Godot game's scripts/server_api.gd VERSION_CODE is 32", found[0])

    def test_a_value_it_cannot_find_fails(self):
        self.write(os.path.join(self.godot, "scripts", "server_api.gd"), "extends Node\n")
        found = cp.godot_version_problems(self.unity)
        self.assertEqual(len(found), 1, found)
        self.assertIn("scripts/server_api.gd VERSION_CODE is not there", found[0])
        os.remove(os.path.join(self.godot, "export_presets.cfg"))
        found = cp.godot_version_problems(self.unity)
        self.assertEqual(len(found), 1, found)
        self.assertIn("../export_presets.cfg: cannot read it", found[0])

    def test_a_unity_folder_on_its_own_is_skipped(self):
        os.remove(os.path.join(self.godot, "project.godot"))
        self.assertEqual(cp.godot_version_problems(self.unity), [])


class PortMap(unittest.TestCase):
    """Tools/port_map.tsv's rows against the Godot game around the Unity folder: the port meter looks a verdict up by the
    function's name, so a row that names a signal, a variable or a function since renamed counts for nothing."""

    HEAD = "godot file\tfunc\tstatus\twhere\n"
    GUARD = """extends Node
signal tampered(reason: String)
var flags := []

func flag(reason: String) -> void:
	tampered.emit(reason)
static func digests() -> Array:
	return []

class Row extends Control:
	# func dropped(x: int) -> void:
	func _draw() -> void:
		pass
"""

    def setUp(self):
        self.godot = tempfile.mkdtemp(prefix="check_project_test_")
        self.addCleanup(shutil.rmtree, self.godot)
        self.unity = os.path.join(self.godot, "Unity")
        self.write("project.godot", "[application]\n")
        self.write("autoload/guard.gd", self.GUARD)
        self.write("scripts/arena.gd", "func _on_tampered(reason: String) -> void:\n\tpass\n")

    def write(self, path, text):
        full = os.path.join(self.godot, *path.split("/"))
        os.makedirs(os.path.dirname(full), exist_ok=True)
        with open(full, "w", encoding="utf-8") as f:
            f.write(text)

    def found(self, *rows):
        self.write("Unity/Tools/port_map.tsv", self.HEAD + "".join("\t".join(row) + "\n" for row in rows))
        return cp.port_map_problems(self.unity)

    def test_functions_that_are_there_pass(self):
        self.assertEqual(self.found(("autoload/guard.gd", "flag", "PORTED", "Save/Guard.cs:240"),
                                    ("autoload/guard.gd", "digests", "SKIP", "-"),
                                    ("autoload/guard.gd", "_draw", "NOT", ""),
                                    ("scripts/arena.gd", "_on_tampered", "PART", "Game/Arena/Arena.Net.cs:1064")), [])

    def test_a_signal_a_variable_and_a_commented_function_fail(self):
        for name in ("tampered", "flags", "dropped", "Flag", ""):
            found = self.found(("scripts/arena.gd", "_on_tampered", "PART", "x"), ("autoload/guard.gd", name, "PORTED", "x"))
            self.assertEqual(len(found), 1, (name, found))
            self.assertIn("port_map.tsv:3: autoload/guard.gd has no function " + name, found[0])

    def test_a_file_that_is_not_there_fails(self):
        for name in ("scripts/guard.gd", "tests/guard.gd", "guard.gd", "scripts/../autoload/guard.gd"):
            found = self.found((name, "flag", "PORTED", "x"))
            self.assertEqual(len(found), 1, (name, found))
            self.assertIn("port_map.tsv:2: the Godot game has no " + name, found[0])

    def test_a_function_named_twice_fails(self):
        found = self.found(("autoload/guard.gd", "flag", "PORTED", "x"), ("autoload/guard.gd", "flag", "PART", "x"))
        self.assertEqual(len(found), 1, found)
        self.assertIn("port_map.tsv:3: autoload/guard.gd flag has a row already (line 2)", found[0])

    def test_a_row_without_its_four_cells_fails(self):
        found = self.found(("autoload/guard.gd", "flag", "PORTED"))
        self.assertEqual(len(found), 1, found)
        self.assertIn("port_map.tsv:2: not a row", found[0])

    def test_a_map_that_is_not_there_fails(self):
        self.assertEqual(len(cp.port_map_problems(self.unity)), 1)

    def test_a_unity_folder_on_its_own_is_skipped(self):
        os.remove(os.path.join(self.godot, "project.godot"))
        self.assertEqual(self.found(("autoload/guard.gd", "tampered", "PORTED", "x")), [])

    def test_this_worktree_passes(self):
        self.assertEqual(cp.port_map_problems(cp.ROOT), [])

    def test_it_reads_the_functions_the_meter_reads(self):
        godot = os.path.join(cp.ROOT, "..")
        if not os.path.isfile(os.path.join(godot, "project.godot")):
            self.skipTest("a Unity folder on its own")
        for folder in ("scripts", "autoload"):
            for name in sorted(os.listdir(os.path.join(godot, folder))):
                if name.endswith(".gd"):
                    with open(os.path.join(godot, folder, name), encoding="utf-8") as f:
                        text = f.read()
                    self.assertEqual({f[0] for f in port_meter.parse_gd(text)[1]}, set(cp.GDSCRIPT_FUNC.findall(text)), name)


class CultureLexer(unittest.TestCase):
    """The culture rule reads only code: comments and the inside of string and char literals become spaces
    (same length, same line breaks), an interpolated string's holes stay code."""

    def test_comments_and_strings_are_blanked(self):
        text = 'a = "x // y"; // double.Parse(s)\nb = /* float.Parse(s)\n */ c;'
        self.assertEqual(cp.blank_csharp(text),
                         'a = "' + " " * 6 + '"; ' + " " * len("// double.Parse(s)") + "\n"
                         + "b = " + " " * len("/* float.Parse(s)") + "\n" + " " * 3 + " c;")

    def test_verbatim_and_char_literals(self):
        text = r'''x = @"a ""q"" \"; y = '"'; z = '\''; w = "esc \" in";'''
        self.assertEqual(cp.blank_csharp(text),
                         'x = @"' + " " * 9 + '"; y = \' \'; z = \'  \'; w = "' + " " * 9 + '";')

    def test_a_verbatim_string_keeps_its_line_breaks(self):
        text = 'x = @"one\ntwo"; y.ToUpper();'
        self.assertEqual(cp.blank_csharp(text), 'x = @"   \n   "; y.ToUpper();')

    def test_interpolation_holes_stay_code(self):
        text = r'''s = $"{name.ToUpper()} {{x}} {d["k"]:F2} {v,5}";'''
        self.assertEqual(cp.blank_csharp(text),
                         's = $"{name.ToUpper()}' + " " * 7 + '{d[" "]' + " " * 3 + "} {v,5}\";")


class CultureRule(unittest.TestCase):
    """The culture rule (PLAN 2.9) on C# text: each culture-sensitive call is found once, on its line; the
    invariant and ordinal forms, numbers and Godot's own routes (GStr, GodotJson) pass."""

    def found(self, text):
        return cp.culture_problems(text)

    def bad(self, text, *words, line=None):
        found = self.found(text)
        self.assertEqual(len(found), 1, (text, found))
        number, message = found[0]
        for word in words + ("PLAN 2.9",):
            self.assertIn(word, message, text)
        if line is not None:
            self.assertEqual(number, line, text)
        return message

    def good(self, text):
        self.assertEqual(self.found(text), [], text)

    def test_number_parse_needs_the_invariant_culture(self):
        for text in ("double v = double.Parse(text);", "float.Parse(s)", "decimal.TryParse(s, out var d)",
                     "System.Double.Parse(s)", "Single.TryParse(s, out float f)", "Convert.ToDouble(text)",
                     "double.TryParse(s, NumberStyles.Float, CultureInfo.CurrentCulture, out var v)",
                     "Convert.ToSingle(o)"):
            self.bad(text, "CultureInfo.InvariantCulture", "de-DE")
        for text in ("double.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture)",
                     "float.Parse(s, System.Globalization.CultureInfo.InvariantCulture)",
                     "decimal.Parse(s, NumberFormatInfo.InvariantInfo)",
                     "double.TryParse(s, NumberStyles.Float,\n    CultureInfo.InvariantCulture, out var v)",
                     "int.Parse(s)", "GodotJson.TryParse(text, out var data, out int line, out string message)",
                     "Convert.ToDouble(o, CultureInfo.InvariantCulture)", "// double.Parse(s) is not allowed",
                     "/* float.Parse(s)\n */", 'Log("double.Parse(s)");', r'''Log(@"float.Parse(""s"")");'''):
            self.good(text)

    def test_string_format_needs_the_invariant_culture_first(self):
        for text in ('string.Format("{0:F2}", x)', "String.Format(format, a, b)", 'sb.AppendFormat("{0}", x)',
                     'string.Format(CultureInfo.CurrentCulture, "{0}", x)', '$"{string.Format("{0}", x)}"'):
            self.bad(text, "CultureInfo.InvariantCulture")
        for text in ('string.Format(CultureInfo.InvariantCulture, "{0:F2}", x)',
                     'string.Format(\n    CultureInfo.InvariantCulture, "{0}", x)', 'GStr.Format("%d", n)',
                     'sb.AppendFormat(CultureInfo.InvariantCulture, "{0}", x)', '$"name {n}"'):
            self.good(text)

    def test_upper_and_lower_case_only_through_gstr(self):
        # Godot cases letters by its own tables: the phone's language, a CultureInfo's and .NET's invariant
        # tables all differ from them (.NET leaves the dotless i as it is, Godot gives "I"; PLAN 2.9)
        for text in ("name.ToUpper()", "s.ToLower()", "char.ToUpper(c)", "s.ToUpper(CultureInfo.CurrentCulture)",
                     '$"{name.ToLower()}"', "name.ToUpperInvariant()", "s.ToLowerInvariant()", "char.ToLowerInvariant(c)",
                     "char.ToUpperInvariant(c)", "s.ToUpper(CultureInfo.InvariantCulture)",
                     "s.ToLower(System.Globalization.CultureInfo.InvariantCulture)",
                     "CultureInfo.InvariantCulture.TextInfo.ToUpper(s)", "title?.ToUpperInvariant()",
                     'Label(title.ToUpperInvariant(), size, TEXT, "bold")'):
            message = self.bad(text, "GStr.ToUpper", "Godot's own tables")
            self.assertNotIn("or ToUpperInvariant", message)
        self.assertIn("ToUpperInvariant()", self.bad("x.ToUpperInvariant()", "GStr"))
        for text in ("GStr.ToUpper(name)", "WolfArena.Core.Godot.GStr.ToLower(s)", "GStr . ToUpper(s)",
                     "public static string ToUpper(string s) => s;", "string ToLowerInvariant(string s) => s;",
                     "// name.ToUpperInvariant() is not allowed", 'Log("s.ToLowerInvariant()");'):
            self.good(text)

    def test_ordinal_messages_name_the_code_point_exception(self):
        # (ordinal is UTF-16 order: a character past U+FFFF sorts before U+E000..U+FFFF in .NET, after it in Godot)
        for text in ("string.Compare(a, b)", "List<string> names = Load();\nnames.Sort();", "new SortedSet<string>()"):
            message = self.bad(text, "PLAN 2.9")
            self.assertIn("except for characters past U+FFFF", message)
            self.assertNotIn("Godot compares code points;", message)

    def test_string_compare_and_culture_comparers(self):
        for text in ("string.Compare(a, b)", "String.Compare(a, b, true)", "string.Compare(a, 0, b, 0, 3)",
                     "string.Compare(a, b, StringComparison.CurrentCulture)",
                     "a.Equals(b, StringComparison.InvariantCultureIgnoreCase)",
                     "new Dictionary<string, int>(StringComparer.CurrentCulture)", "Comparer<string>.Default",
                     "CultureInfo.CurrentCulture.CompareInfo.IndexOf(a, b)"):
            self.bad(text, "Ordinal")
        for text in ("string.Compare(a, b, StringComparison.Ordinal)", "string.CompareOrdinal(a, b)",
                     "string.Compare(a, b, StringComparison.OrdinalIgnoreCase)",
                     "new Dictionary<string, int>(StringComparer.Ordinal)",
                     "a.Equals(b, StringComparison.OrdinalIgnoreCase)", "KeyCodec.Compare(x, y)"):
            self.good(text)

    def test_sorted_collections_of_strings_need_an_ordinal_comparer(self):
        for text in ("var d = new SortedDictionary<string, int>();", 'var s = new SortedSet<string> { "a" };',
                     "SortedList<string, int> l = new();", "new SortedDictionary<string, List<int>>(other)"):
            self.bad(text, "StringComparer.Ordinal")
        for text in ("new SortedDictionary<int, string>()", "new SortedDictionary<string, int>(StringComparer.Ordinal)",
                     "SortedSet<string> s = new(StringComparer.Ordinal);",
                     "new SortedDictionary<string, (int, int)>(StringComparer.Ordinal)"):
            self.good(text)
        self.bad("new SortedDictionary<string, (int, int)>()", "StringComparer.Ordinal")

    def test_compare_to_on_strings(self):
        for text, line in (('"abc".CompareTo(x)', 1), ('x.CompareTo("abc")', 1),
                           ("string name = Get();\nint c = name.CompareTo(other);", 2),
                           ("public string Name;\nint C(T a, T b) => a.Name.CompareTo(b.Name);", 2),
                           ("string Key() => k;\nint c = Key().CompareTo(o);", 2),
                           ("int c = x.ToString().CompareTo(y.ToString());", 1),
                           ("string[] names = Load();\nint c = names[0].CompareTo(names[1]);", 2),
                           ("Comparison<string> order = (a, b) => a.CompareTo(b);", 1),
                           ("List<string> names = Load();\nforeach (var n in names) total += n.CompareTo(last);", 2)):
            self.bad(text, "string.CompareOrdinal", line=line)
        for text in ("return a.Length.CompareTo(b.Length);", "output.Sort((a, b) => ((long)a).CompareTo((long)b));",
                     "public float Dist;\nint C(T a, T b) => a.Dist.CompareTo(b.Dist);",
                     "int c = string.CompareOrdinal(a, b);", "int c = count.CompareTo(other.count);"):
            self.good(text)

    def test_sort_of_strings_needs_an_ordinal_comparer(self):
        for text in ("List<string> keys = Load();\nkeys.Sort();", "var ids = new List<string>();\nids.Sort();",
                     "string[] names = Load();\nArray.Sort(names);", "var parts = s.Split(',');\nArray.Sort(parts);"):
            self.bad(text, "StringComparer.Ordinal", line=2)
        self.bad("List<string> keys = Load();\nkeys.Sort((a, b) => a.CompareTo(b));", "string.CompareOrdinal", line=2)
        for text in ("List<string> keys = Load();\nkeys.Sort(StringComparer.Ordinal);",
                     "List<string> keys = Load();\nkeys.Sort(string.CompareOrdinal);",
                     "List<string> keys = Load();\nkeys.Sort((a, b) => string.CompareOrdinal(a, b));",
                     "List<double> busy = Load();\nbusy.Sort();", "var list = new List<int>();\nlist.Sort();",
                     "string[] names = Load();\nArray.Sort(names, StringComparer.Ordinal);",
                     "List<string> keys = Load();\nkeys.Sort(CodePointOrder);"):
            self.good(text)

    def test_order_by_a_string_key_needs_an_ordinal_comparer(self):
        for text in ("List<string> names = Load();\nvar o = names.OrderBy(n => n);",
                     "public string Name { get; set; }\nvar o = players.OrderBy(p => p.Name);",
                     "int x;\nvar o = items.ThenByDescending(i => i.Id.ToString());",
                     "Dictionary<string, int> d = Load();\nvar k = d.Keys.OrderBy(x => x);",
                     "string KeyOf(T t) => t.Name;\nvar o = items.OrderBy(KeyOf);"):
            self.bad(text, "StringComparer.Ordinal", line=2)
        for text in ("List<string> names = Load();\nvar o = names.OrderBy(n => n, StringComparer.Ordinal);",
                     "public int Score;\nvar o = players.OrderBy(p => p.Score);",
                     "List<string> names = Load();\nvar o = names.OrderBy(n => n.Length);",
                     "var o = players.OrderByDescending(p => p.Kills).ThenBy(p => p.Slot);"):
            self.good(text)

    def test_string_search_needs_ordinal(self):
        for text, line in (('s.StartsWith("x")', 1), ('path.EndsWith(".json")', 1),
                           ('string text = Read();\nint at = text.IndexOf("\\n");', 2),
                           ('string line = Read();\nint at = line.LastIndexOf(": ", 5);', 2),
                           ("string prefix = P();\nbool b = s.StartsWith(prefix);", 2)):
            self.bad(text, "StringComparison.Ordinal", line=line)
        for text in ('s.StartsWith("x", StringComparison.Ordinal)', "s.StartsWith('x')",
                     "string text = Read();\nint at = text.IndexOf('\\n');", 'Array.IndexOf(names, "tl")',
                     'List<string> names = Load();\nint at = names.IndexOf("x");', "int at = s.IndexOf(c);",
                     'int at = unknown.IndexOf("x");'):
            self.good(text)

    def test_what_a_file_declares_as_strings(self):
        for text in ("if (o is string s && s.CompareTo(t) > 0) {}",
                     "switch (o) { case string s: return s.CompareTo(t); }",
                     "Dictionary<string, List<string>> map = Load();\nvar k = map.Keys.OrderBy(x => x);",
                     "IEnumerable<string> Names() => all;\nvar o = Names().ToList().OrderBy(n => n);",
                     "List<string> ids = Load();\nvar o = ids.Where(i => i != \"\").OrderBy(i => i);"):
            self.assertEqual(len(self.found(text)), 1, text)
        for text in ("Dictionary<int, string> map = Load();\nvar k = map.Keys.OrderBy(x => x);",
                     "IEnumerable<int> Ids() => all;\nvar o = Ids().ToList().OrderBy(n => n);",
                     '$"{(ok ? "yes" : "no")} {c == \'{\'}"'):
            self.good(text)

    def test_a_call_over_several_lines_counts_on_its_first_line(self):
        self.bad('int a = 0;\nvar s = string.Format(\n    "{0}", a);\n', "string.Format", line=2)

    def test_a_reasoned_exception_on_the_line_passes(self):
        self.good("name.ToUpper(); // culture-ok: the rule's own test")
        self.bad("name.ToUpper(); // culture-ok:", "ToUpper")
        self.bad("// culture-ok: only its own line counts\nname.ToUpper();", "ToUpper", line=2)


class CharInPlace(unittest.TestCase):
    """A char[]'s element is never changed in place: the phone's compiler (strict aliasing) may read another element
    before the change is stored, and no test on this machine can see it."""

    def test_every_form_is_found_on_its_line(self):
        for change in ("r[i]++;", "r[i]--;", "r [ i ] ++;", "++r[i];", "--this.r[i];", "r[i] += (char)1;", "r[i] -= x;",
                       "r[i] |= x;", "r[i] ^= x;", "r[i] <<= 1;", "r[at[i] + f(2)]++;", "r[n - 1]--;", "Raise(ref r[i]);",
                       "Get(out r[0]);", "x = r[i]++ == '9' ? 1 : 0;"):
            for made in ("char[] r = Make();", "char[] r;", "char [ ] r;", "var r = new char[8];", "r = new char[n + 1];",
                         "var r = s.ToCharArray();", "void M(char[] r, int i) {", "void M(int i, char[] r) {"):
                text = made + "\n" + change + "\n"
                found = cp.char_in_place_problems(text)
                self.assertEqual([line for line, _ in found], [2], text)
                self.assertIn("r[i] = (char)(r[i] + 1)", found[0][1])

    def test_everything_else_passes(self):
        for text in ("char[] r = Make();\nr[i] = (char)(r[i] + 1);", "char[] r;\nif (r[i] == '9' && r[i] >= '0') i++;",
                     "char[] r;\nwhile (r[i] <= '9') { r[i] = '0'; i--; }", "int[] r = new int[4];\nr[i]++;",
                     "float[] r;\nr[i] += 1f;", "char[] r;\n// r[i]++ is not allowed\n", "char[] r;\nLog(\"r[i]++\");",
                     "char[] r;\nint[] pr = P();\npr[i]++;", "char[] r;\nint n = r[i] - '0';\nn++;",
                     "char c = s[i];\nc++;", "char[] r;\nr[i] = r[i + 1]; ++i;"):
            self.assertEqual(cp.char_in_place_problems(text), [], text)

    def test_the_scan_reports_it(self):
        root = tempfile.mkdtemp(prefix="wa-check-test-")
        try:
            path = os.path.join(root, "Assets", "WolfArena", "Scripts", "Core", "Bad.cs")
            os.makedirs(os.path.dirname(path))
            with open(path, "w", encoding="utf-8") as f:
                f.write("class A\n{\n    void M(char[] r) { r[0]++; }\n}\n")
            found = cp.culture_scan(root)
            self.assertEqual(len(found), 1, found)
            self.assertIn(os.path.join("Core", "Bad.cs") + ":3: r[...] is a char[]'s element changed in place", found[0])
        finally:
            shutil.rmtree(root, ignore_errors=True)


class HalfCharacter(unittest.TestCase):
    """No text of the source holds half a character: the phone's build stores it as UTF-8, with U+FFFD in its place, so
    a test (or the game) says something else there than on this machine."""

    def text(self, value):
        return "class A\n{\n    var s = " + value + ";\n}\n"

    def test_every_half_in_a_text_is_found_on_its_line(self):
        for bad, halves in ((r'"a\ud800b"', 1), (r'"\uDC00"', 1), (r'"\ude00\ud83d"', 2), (r'"\ud83d\ud83e\ude00"', 1),
                            (r'"a\ud800b\udc00"', 2), (r'$"{x}\ud800"', 1), (r'"\\\ud800"', 1), (r'"\"\ud800"', 1),
                            (r"""'\ud800' + "b" """, 1), (r"""x + "a" + '\uDFFF'""", 1), (r'F("ok", "\ud800")', 1)):
            found = cp.half_character_problems(self.text(bad))
            self.assertEqual([line for line, _ in found], [3] * halves, (bad, found))
            self.assertIn("new string('", found[0][1])

    def test_everything_else_passes(self):
        for good in (r'"\ud83d\ude00"', r'"a\ud83d\ude00b\uD83C\uDFC6"', r"new string('\ud800', 1)",
                     r"new string(new[] { 'a', '\ud800', 'b' })", r"c >= '\ud800' && c <= '\udfff'",
                     r"(char)('\ud800' + (at >> 10))", r'"{\"t\":\"\\ud800\"}"', r'@"\ud800"', r'$@"\ud800"',
                     r'"a"; // "a\ud800b"', r'"a"; /* "\ud800" */', r'"\u00e9\u20ac\uffff\ue000"',
                     r"""  "a" + new string('\ud800', 1) + "b" """):
            self.assertEqual(cp.half_character_problems(self.text(good)), [], good)

    def test_the_scan_reads_the_tests_too(self):
        root = tempfile.mkdtemp(prefix="wa-check-test-")
        try:
            for part in ("Scripts", "Tests"):
                path = os.path.join(root, "Assets", "WolfArena", part, "Core", "Bad.cs")
                os.makedirs(os.path.dirname(path))
                with open(path, "w", encoding="utf-8") as f:
                    f.write(self.text(r'"a\ud800"'))
            found = cp.half_character_scan(root)
            self.assertEqual(len(found), 2, found)
            self.assertIn(os.path.join("Scripts", "Core", "Bad.cs") + ":3: a text holds half a character", found[0])
            self.assertIn(os.path.join("Tests", "Core", "Bad.cs") + ":3: a text holds half a character", found[1])
        finally:
            shutil.rmtree(root, ignore_errors=True)


class CultureScan(unittest.TestCase):
    """check_project.py scans Assets/WolfArena/Scripts/** (the code that ships and the Editor's), not Tests."""

    def setUp(self):
        self.root = tempfile.mkdtemp(prefix="wa-check-test-")

    def tearDown(self):
        shutil.rmtree(self.root, ignore_errors=True)

    def write(self, *parts):
        path = os.path.join(self.root, "Assets", "WolfArena", *parts)
        os.makedirs(os.path.dirname(path), exist_ok=True)
        with open(path, "w", encoding="utf-8") as f:
            f.write("namespace X\n{\n    class A { void M(string s) { s.ToUpper(); } }\n}\n")

    def test_scripts_are_scanned_and_tests_are_not(self):
        self.write("Scripts", "Game", "Bad.cs")
        self.write("Tests", "Game", "BadTests.cs")
        found = cp.culture_scan(self.root)
        self.assertEqual(len(found), 1, found)
        self.assertTrue(found[0].startswith(os.path.join("Assets", "WolfArena", "Scripts", "Game", "Bad.cs") + ":3: "),
                        found[0])


SETTINGS_OK = """PlayerSettings:
  stripEngineCode: 1
  scriptingBackend:
    Android: 1
  il2cppCompilerConfiguration: {}
  il2cppCodeGeneration:
    Android: 1
  il2cppStacktraceInformation: {}
  managedStrippingLevel: {}
  insecureHttpOption: 0
"""


class ReleaseSettings(unittest.TestCase):
    """ProjectSettings' part of the release build's hardening (the sp-secure lane)."""

    def test_the_projects_settings_pass(self):
        self.assertEqual(cp.release_settings_problems(SETTINGS_OK), [])

    def test_http_allowed_or_engine_code_kept_fails(self):
        found = cp.release_settings_problems(SETTINGS_OK.replace("insecureHttpOption: 0", "insecureHttpOption: 2")
                                             .replace("stripEngineCode: 1", "stripEngineCode: 0"))
        self.assertEqual(len(found), 2, found)
        self.assertIn("insecureHttpOption", found[0])
        self.assertIn("stripEngineCode", found[1])

    def test_mono_fails(self):
        found = cp.release_settings_problems(SETTINGS_OK.replace("scriptingBackend:\n    Android: 1", "scriptingBackend:\n    Android: 0"))
        self.assertEqual(len(found), 1, found)
        self.assertIn("IL2CPP", found[0])

    def test_file_names_in_stack_traces_or_a_debug_compiler_fail(self):
        # Unity's Il2CppCompilerConfiguration: Debug = 0, Release = 1, Master = 2.
        found = cp.release_settings_problems(SETTINGS_OK.replace("il2cppStacktraceInformation: {}", "il2cppStacktraceInformation:\n    Android: 1")
                                             .replace("il2cppCompilerConfiguration: {}", "il2cppCompilerConfiguration: {Android: 0}"))
        self.assertEqual(len(found), 2, found)
        self.assertIn("il2cppStacktraceInformation", found[0])
        self.assertIn("il2cppCompilerConfiguration", found[1])
        self.assertIn("Android: 0 (Debug", found[1])

    def test_a_debug_compiler_in_a_block_map_fails(self):
        found = cp.release_settings_problems(SETTINGS_OK.replace("il2cppCompilerConfiguration: {}",
                                                                 "il2cppCompilerConfiguration:\n    Android: 0\n    Standalone: 2"))
        self.assertEqual(len(found), 1, found)
        self.assertIn("il2cppCompilerConfiguration", found[0])

    def test_release_and_master_compilers_pass(self):
        for value in ("1", "2"):
            for text in (SETTINGS_OK.replace("il2cppCompilerConfiguration: {}", "il2cppCompilerConfiguration: {Android: %s}" % value),
                         SETTINGS_OK.replace("il2cppCompilerConfiguration: {}", "il2cppCompilerConfiguration:\n    Android: %s" % value)):
                self.assertEqual(cp.release_settings_problems(text), [], value)

    def test_a_debug_compiler_for_another_platform_passes(self):
        text = SETTINGS_OK.replace("il2cppCompilerConfiguration: {}", "il2cppCompilerConfiguration: {Standalone: 0}")
        self.assertEqual(cp.release_settings_problems(text), [])

    def test_master_and_method_only_pass(self):
        text = SETTINGS_OK.replace("il2cppStacktraceInformation: {}", "il2cppStacktraceInformation:\n    Android: 0\n    Standalone: 1") \
            .replace("il2cppCompilerConfiguration: {}", "il2cppCompilerConfiguration:\n    Android: 2")
        self.assertEqual(cp.release_settings_problems(text), [])

    def test_a_platform_value_is_read_from_its_own_map(self):
        text = "  a:\n    iPhone: 1\n  b:\n    Android: 3\n  c: {}\n  d: {Standalone: 1, Android: 4}\n"
        self.assertIsNone(cp.platform_value(text, "a"))
        self.assertEqual(cp.platform_value(text, "b"), "3")
        self.assertIsNone(cp.platform_value(text, "c"))
        self.assertEqual(cp.platform_value(text, "d"), "4")
        self.assertIsNone(cp.platform_value(text, "e"))

    def test_this_worktree_passes(self):
        path = os.path.join(cp.ROOT, "ProjectSettings", "ProjectSettings.asset")
        if os.path.isfile(path):
            with open(path, encoding="utf-8", errors="replace") as f:
                self.assertEqual(cp.release_settings_problems(f.read()), [])


class Hardening(unittest.TestCase):
    """link.xml for JsonUtility's classes, the manifest values, the addresses and the hardening's files (sp-secure)."""

    def setUp(self):
        self.root = tempfile.mkdtemp(prefix="wa-check-test-")

    def tearDown(self):
        shutil.rmtree(self.root, ignore_errors=True)

    def write(self, rel, text):
        path = os.path.join(self.root, *rel.split("/"))
        os.makedirs(os.path.dirname(path), exist_ok=True)
        with open(path, "w", encoding="utf-8") as f:
            f.write(text)

    LINK = """<linker>
  <assembly fullname="WolfArena.Net"><type fullname="WolfArena.Net.StatusResult/Answer" preserve="all"/></assembly>
  <assembly fullname="WolfArena.Game"><type fullname="WolfArena.Game.World.Boxes" preserve="fields"/></assembly>
</linker>
"""

    def test_a_json_class_needs_its_link_xml_line(self):
        self.write("Assets/WolfArena/link.xml", self.LINK)
        self.write("Assets/WolfArena/Scripts/Net/StatusProbe.cs", "class S { void M() { var a = JsonUtility.FromJson<Answer>(b); } }\n")
        self.write("Assets/WolfArena/Scripts/Game/Map.cs",
                   "class M {\n  // JsonUtility.FromJson<InAComment>(x)\n  void N() { var d = JsonUtility.FromJson< World.Boxes >(t); }\n}\n")
        self.write("Assets/WolfArena/Scripts/Editor/Tool.cs", "class T { void M() { JsonUtility.FromJson<EditorOnly>(x); } }\n")
        found = cp.json_types_problems(self.root)
        self.assertEqual(len(found), 1, found)
        self.assertTrue(found[0].startswith(os.path.join("Assets", "WolfArena", "Scripts", "Game", "Map.cs") + ":3: "), found)
        self.assertIn("World.Boxes", found[0])

    def test_a_link_xml_that_does_not_parse_fails(self):
        self.write("Assets/Plugins/link.xml", "<linker><assembly></linker>")
        found = cp.json_types_problems(self.root)
        self.assertEqual(len(found), 1, found)
        self.assertIn("not valid XML", found[0])

    def test_manifest_values_that_undo_the_hardening_fail(self):
        self.write("Assets/Plugins/Android/AndroidManifest.xml",
                   '<manifest>\n<!-- never android:debuggable="true" -->\n<application android:usesCleartextTraffic="true"\n'
                   ' android:allowBackup="true" android:debuggable="true" />\n</manifest>\n')
        self.write("Assets/Plugins/Android/res/xml/network.xml",
                   '<network-security-config><base-config cleartextTrafficPermitted="true"><trust-anchors>\n'
                   '<certificates src="user" /></trust-anchors></base-config></network-security-config>\n')
        self.write("Assets/WolfArena/Scripts/Editor/Step.cs",
                   '// android:debuggable="true" in a comment\nclass S { const string X = "<application android:debuggable=\\"true\\">"; }\n')
        self.write("Assets/WolfArena/Tests/Editor/StepTests.cs", 'class T { const string X = "android:debuggable=\\"true\\""; }\n')
        found = cp.manifest_value_problems(self.root)
        where = sorted(line.split(": ")[0] for line in found)
        self.assertEqual(where, sorted([
            os.path.join("Assets", "Plugins", "Android", "AndroidManifest.xml") + ":3",
            os.path.join("Assets", "Plugins", "Android", "AndroidManifest.xml") + ":4",
            os.path.join("Assets", "Plugins", "Android", "AndroidManifest.xml") + ":4",
            os.path.join("Assets", "Plugins", "Android", "res", "xml", "network.xml") + ":1",
            os.path.join("Assets", "Plugins", "Android", "res", "xml", "network.xml") + ":2",
            os.path.join("Assets", "WolfArena", "Scripts", "Editor", "Step.cs") + ":2",
        ]), found)

    def test_plain_addresses_only_to_this_machine(self):
        self.write("Assets/WolfArena/Scripts/Server/Config.cs", "\n".join([
            'const string Live = "https://wa-api.example.com";',
            'const string Dead = "http://127.0.0.1:9";',
            'const string Mock = "ws://localhost:47865/relay";',
            'const string V6 = "http://[::1]:8080";',
            'const string Ns = "http://schemas.android.com/apk/res/android";',
            'bool Plain(string u) => u.StartsWith("http://", StringComparison.Ordinal);',
            '/// a doc comment may say "http://example.com"',
            'const string Bad = "http://wa-api.example.com/v1";',
            'string Sock(string h) => $"ws://{h}/relay";',
        ]) + "\n")
        found = cp.url_problems(self.root)
        self.assertEqual(len(found), 2, found)
        self.assertTrue(found[0].startswith(os.path.join("Assets", "WolfArena", "Scripts", "Server", "Config.cs") + ":8: "), found)
        self.assertTrue(found[1].startswith(os.path.join("Assets", "WolfArena", "Scripts", "Server", "Config.cs") + ":9: "), found)

    def test_the_hardenings_files_must_be_there(self):
        self.write("Assets/WolfArena/Scripts/Editor/BuildTools.cs", "class B { void M() { /* ReleaseHardening.Prepare( */ } }\n")
        found = cp.hardening_problems(self.root)
        self.assertEqual(len(found), 3, found)
        self.write("Assets/WolfArena/Scripts/Editor/SecurityManifestSetup.cs", "class S {}\n")
        self.write("Assets/WolfArena/Scripts/Editor/ReleaseHardening.cs", "class R {}\n")
        self.write("Assets/WolfArena/Scripts/Editor/BuildTools.cs", "class B { void M() { what = ReleaseHardening.Prepare(h, d, f, g); } }\n")
        self.assertEqual(cp.hardening_problems(self.root), [])

    def test_this_worktree_passes(self):
        for check in (cp.json_types_problems, cp.manifest_value_problems, cp.url_problems, cp.hardening_problems):
            self.assertEqual(check(cp.ROOT), [], check.__name__)


class ReleaseSwitch(unittest.TestCase):
    """THE ONE RELEASE SWITCH (sp-release): ServerConfig.LiveWrites is the define's, the define is the release mode's
    alone, BuildTools stamps every build through ReleaseMode, the project holds the test app."""

    CONFIG = ("namespace WolfArena.Server\n{\n    public static class ServerConfig\n    {\n"
              "        /// LiveWrites: true only in the release (WA_LIVE_WRITES)\n"
              "#if WA_LIVE_WRITES\n        public const bool LiveWrites = true;\n#else\n"
              "        public const bool LiveWrites = false;\n#endif\n    }\n}\n")
    INFO = ("namespace WolfArena.Core\n{\n    public static class BuildInfo\n    {\n"
            "        public const int TestCodeBase = 1000;\n"
            '        public const string LiveWritesDefine = "WA_LIVE_WRITES";\n'
            "        public static readonly ShippedVersion[] GodotReleases =\n        {\n"
            '            new ShippedVersion("1.14.0", 31),\n            new ShippedVersion("1.14.1", 32),\n        };\n'
            "        public static readonly ShippedVersion[] UnityReleases = { };\n    }\n}\n")
    TOOLS = ("class B { void M() { var plan = ReleaseMode.Decide(k, g, f, d, c, n); what = ReleaseMode.Apply(plan, s);\n"
             "  o.extraScriptingDefines = ReleaseMode.WithDefines(o.extraScriptingDefines, plan); ReleaseMode.Restore(s); } }\n")
    SETTINGS = ("PlayerSettings:\n  bundleVersion: 1.14.1-unity.2\n  applicationIdentifier:\n    Android: com.lonewolf.arena.unity\n"
                "  AndroidBundleVersionCode: 1002\n  scriptingDefineSymbols: {}\n")

    def setUp(self):
        self.root = tempfile.mkdtemp(prefix="wa-check-test-")
        self.write(cp.SERVER_CONFIG, self.CONFIG)
        self.write(cp.BUILD_INFO, self.INFO)
        self.write("Assets/WolfArena/Scripts/Editor/BuildTools.cs", self.TOOLS)
        self.write("ProjectSettings/ProjectSettings.asset", self.SETTINGS)
        self.write(cp.LIVE_WRITES_TESTS, "<Project><PropertyGroup><DefineConstants>$(DefineConstants);WA_LIVE_WRITES"
                                         "</DefineConstants></PropertyGroup></Project>\n")
        self.write("Dotnet/WolfArena.Server/WolfArena.Server.csproj", "<Project></Project>\n")

    def tearDown(self):
        shutil.rmtree(self.root, ignore_errors=True)

    def write(self, rel, text):
        path = os.path.join(self.root, *rel.replace(os.sep, "/").split("/"))
        os.makedirs(os.path.dirname(path), exist_ok=True)
        with open(path, "w", encoding="utf-8") as f:
            f.write(text)

    def found(self):
        return cp.release_switch_problems(self.root)

    def test_the_switch_as_it_should_be_passes(self):
        self.assertEqual(self.found(), [])

    def test_this_worktree_passes(self):
        self.assertEqual(cp.release_switch_problems(cp.ROOT), [])
        self.assertEqual(cp.release_table_problems(cp.ROOT), [])

    def test_live_writes_that_is_not_the_defines_fails(self):
        for text in (self.CONFIG.replace("#if WA_LIVE_WRITES", "#if WA_SOMETHING"),
                     self.CONFIG.replace("LiveWrites = false;", "LiveWrites = true;"),
                     self.CONFIG.replace("#endif\n", "#endif\n        static bool X => LiveWrites = true;\n"),
                     "class ServerConfig { public const bool LiveWrites = true; }\n"):
            self.write(cp.SERVER_CONFIG, text)
            found = self.found()
            self.assertEqual(len(found), 1, (text, found))
            self.assertIn("ServerConfig.LiveWrites must be exactly", found[0])

    def test_the_define_name_and_buildtools_calls_are_needed(self):
        self.write(cp.BUILD_INFO, self.INFO.replace('"WA_LIVE_WRITES"', '"WA_LIVE"'))
        self.write("Assets/WolfArena/Scripts/Editor/BuildTools.cs", self.TOOLS.replace("ReleaseMode.Restore(s);",
                                                                                     "/* ReleaseMode.Restore(s); */"))
        found = self.found()
        self.assertEqual(len(found), 2, found)
        self.assertIn("no `const string LiveWritesDefine = \"WA_LIVE_WRITES\"`", found[0])
        self.assertIn("no ReleaseMode.Restore", found[1])

    def test_the_project_holds_the_test_app_without_the_define(self):
        self.write("ProjectSettings/ProjectSettings.asset", self.SETTINGS.replace("Android: com.lonewolf.arena.unity",
                                                                                   "Android: com.lonewolf.arena")
                   .replace("AndroidBundleVersionCode: 1002", "AndroidBundleVersionCode: 33")
                   .replace("scriptingDefineSymbols: {}", "scriptingDefineSymbols:\n    Android: WA_LIVE_WRITES"))
        found = self.found()
        self.assertEqual(len(found), 3, found)
        self.assertIn("holds WA_LIVE_WRITES", found[0])
        self.assertIn("the Android package is com.lonewolf.arena: a project always holds the test app's", found[1])
        self.assertIn("AndroidBundleVersionCode 33 is no test build's", found[2])

    def test_the_define_is_set_nowhere_else(self):
        self.write("Assets/csc.rsp", "-define:WA_LIVE_WRITES\n")
        self.write("Assets/WolfArena/Scripts/Game/WolfArena.Game.asmdef",
                   '{"name": "WolfArena.Game", "versionDefines": [{"name": "x", "expression": "1", "define": "WA_LIVE_WRITES"}]}\n')
        self.write("Assets/WolfArena/Scripts/Game/Live.cs", "#define WA_LIVE_WRITES\nclass L { }\n")
        self.write("Assets/WolfArena/Scripts/Editor/Sneak.cs",
                   'class S {\n  // "WA_LIVE_WRITES" in a comment is fine\n  string[] d = { "A", "WA_LIVE_WRITES" };\n}\n')
        self.write("Assets/WolfArena/Tests/Editor/SneakTests.cs", 'class T { string d = "WA_LIVE_WRITES"; }\n')
        self.write("Dotnet/WolfArena.Server.Tests/WolfArena.Server.Tests.csproj",
                   "<Project><PropertyGroup><DefineConstants>WA_LIVE_WRITES</DefineConstants></PropertyGroup></Project>\n")
        found = self.found()
        where = sorted(line.split(": ")[0] for line in found)
        self.assertEqual(where, sorted([
            "Assets" + os.sep + "csc.rsp",
            os.path.join("Assets", "WolfArena", "Scripts", "Game", "WolfArena.Game.asmdef"),
            os.path.join("Assets", "WolfArena", "Scripts", "Game", "Live.cs") + ":1",
            os.path.join("Assets", "WolfArena", "Scripts", "Editor", "Sneak.cs") + ":3",
            os.path.join("Dotnet", "WolfArena.Server.Tests", "WolfArena.Server.Tests.csproj"),
        ]), found)

    def test_the_release_builds_own_tests_are_needed(self):
        os.remove(os.path.join(self.root, cp.LIVE_WRITES_TESTS))
        found = self.found()
        self.assertEqual(len(found), 1, found)
        self.assertIn("WolfArena.ReleaseBuild.Tests.csproj is missing", found[0])

    def godot(self, presets_code="32", presets_name="1.14.1", info=None):
        """A Godot game around a Unity folder: (the Unity folder)."""
        unity = os.path.join(self.root, "Unity")
        os.makedirs(os.path.dirname(os.path.join(unity, cp.BUILD_INFO)), exist_ok=True)
        with open(os.path.join(unity, cp.BUILD_INFO), "w", encoding="utf-8") as f:
            f.write(info if info is not None else self.INFO)
        with open(os.path.join(self.root, "project.godot"), "w", encoding="utf-8") as f:
            f.write('[application]\nconfig/version="%s"\n' % presets_name)
        with open(os.path.join(self.root, "export_presets.cfg"), "w", encoding="utf-8") as f:
            f.write("".join('[preset.%d.options]\nversion/code=%s\nversion/name="%s"\n' % (i, presets_code, presets_name)
                            for i in range(3)))
        return unity

    def test_the_godot_releases_end_with_the_godot_games(self):
        self.assertEqual(cp.release_table_problems(self.godot()), [])
        found = cp.release_table_problems(self.godot("33", "1.14.2"))
        self.assertEqual(len(found), 1, found)
        self.assertIn("GodotReleases lacks the Godot game's 1.14.2 (versionCode 33", found[0])
        found = cp.release_table_problems(self.godot("31", "1.14.0"))
        self.assertEqual(len(found), 1, found)
        self.assertIn("GodotReleases goes above the Godot game's 1.14.0 (versionCode 31", found[0])
        found = cp.release_table_problems(self.godot(info=self.INFO.replace("GodotReleases", "OtherReleases")))
        self.assertEqual(len(found), 1, found)
        self.assertIn("no GodotReleases table", found[0])
        os.remove(os.path.join(self.root, "project.godot"))
        self.assertEqual(cp.release_table_problems(os.path.join(self.root, "Unity")), [])



class LiveTestSwitch(unittest.TestCase):
    """THE LIVE-TEST BUILD (sp-release): ServerConfig.LiveTest is the define's, and nothing in the project sets the define
    (the release mode alone does, for the one live-test build) but that build's own dotnet tests."""

    CONFIG = ("namespace WolfArena.Server\n{\n    public static class ServerConfig\n    {\n"
              "        /// LiveTest: true only in the live-test build (WA_LIVE_TEST)\n"
              "#if WA_LIVE_TEST\n        public const bool LiveTest = true;\n#else\n"
              "        public const bool LiveTest = false;\n#endif\n"
              "        static bool A(bool liveTest) => liveTest && LiveTestBuild.PathAllowed(\"GET\", \"/v1/me\");\n    }\n}\n")
    INFO = ("namespace WolfArena.Core\n{\n    public static class BuildInfo\n    {\n"
            '        public const string LiveTestDefine = "WA_LIVE_TEST";\n    }\n}\n')
    SETTINGS = "PlayerSettings:\n  scriptingDefineSymbols: {}\n"

    def setUp(self):
        self.root = tempfile.mkdtemp(prefix="wa-check-test-")
        self.write(cp.SERVER_CONFIG, self.CONFIG)
        self.write(cp.BUILD_INFO, self.INFO)
        self.write("ProjectSettings/ProjectSettings.asset", self.SETTINGS)
        self.write(cp.LIVE_TEST_TESTS, "<Project><PropertyGroup><DefineConstants>$(DefineConstants);UNITY_5_3_OR_NEWER;"
                                       "WA_LIVE_TEST</DefineConstants></PropertyGroup></Project>\n")
        self.write("Dotnet/WolfArena.Server/WolfArena.Server.csproj", "<Project></Project>\n")

    def tearDown(self):
        shutil.rmtree(self.root, ignore_errors=True)

    def write(self, rel, text):
        path = os.path.join(self.root, *rel.replace(os.sep, "/").split("/"))
        os.makedirs(os.path.dirname(path), exist_ok=True)
        with open(path, "w", encoding="utf-8") as f:
            f.write(text)

    def found(self):
        return cp.live_test_switch_problems(self.root)

    def test_the_switch_as_it_should_be_passes(self):
        self.assertEqual(self.found(), [])

    def test_this_worktree_passes(self):
        self.assertEqual(cp.live_test_switch_problems(cp.ROOT), [])

    def test_live_test_that_is_not_the_defines_fails(self):
        for text in (self.CONFIG.replace("#if WA_LIVE_TEST", "#if WA_SOMETHING"),
                     self.CONFIG.replace("LiveTest = false;", "LiveTest = true;"),
                     self.CONFIG.replace("#endif\n", "#endif\n        static bool X => LiveTest = true;\n"),
                     "class ServerConfig { public const bool LiveTest = true; }\n"):
            self.write(cp.SERVER_CONFIG, text)
            found = self.found()
            self.assertEqual(len(found), 1, (text, found))
            self.assertIn("ServerConfig.LiveTest must be exactly", found[0])

    def test_the_define_name_is_needed(self):
        self.write(cp.BUILD_INFO, self.INFO.replace('"WA_LIVE_TEST"', '"WA_LIVE"'))
        found = self.found()
        self.assertEqual(len(found), 1, found)
        self.assertIn("no `const string LiveTestDefine = \"WA_LIVE_TEST\"`", found[0])

    def test_the_project_never_holds_it(self):
        self.write("ProjectSettings/ProjectSettings.asset",
                   self.SETTINGS.replace("scriptingDefineSymbols: {}", "scriptingDefineSymbols:\n    Android: A;WA_LIVE_TEST"))
        found = self.found()
        self.assertEqual(len(found), 1, found)
        self.assertIn("holds WA_LIVE_TEST", found[0])
        # (another name that starts with it is another define)
        self.write("ProjectSettings/ProjectSettings.asset",
                   self.SETTINGS.replace("scriptingDefineSymbols: {}", "scriptingDefineSymbols:\n    Android: WA_LIVE_TESTS"))
        self.assertEqual(self.found(), [])

    def test_the_define_is_set_nowhere_else(self):
        self.write("Assets/csc.rsp", "-define:WA_LIVE_TEST\n")
        self.write("Assets/WolfArena/Scripts/Game/WolfArena.Game.asmdef",
                   '{"name": "WolfArena.Game", "versionDefines": [{"name": "x", "expression": "1", "define": "WA_LIVE_TEST"}]}\n')
        self.write("Assets/WolfArena/Scripts/Game/Live.cs", "#define WA_LIVE_TEST\nclass L { }\n")
        self.write("Assets/WolfArena/Scripts/Editor/Sneak.cs",
                   'class S {\n  // "WA_LIVE_TEST" in a comment is fine\n  string[] d = { "A", "WA_LIVE_TEST" };\n}\n')
        self.write("Assets/WolfArena/Tests/Editor/SneakTests.cs", 'class T { string d = "WA_LIVE_TEST"; }\n')
        self.write("Dotnet/WolfArena.Server.Tests/WolfArena.Server.Tests.csproj",
                   "<Project><PropertyGroup><DefineConstants>WA_LIVE_TEST</DefineConstants></PropertyGroup></Project>\n")
        found = self.found()
        where = sorted(line.split(": ")[0] for line in found)
        self.assertEqual(where, sorted([
            "Assets" + os.sep + "csc.rsp",
            os.path.join("Assets", "WolfArena", "Scripts", "Game", "WolfArena.Game.asmdef"),
            os.path.join("Assets", "WolfArena", "Scripts", "Game", "Live.cs") + ":1",
            os.path.join("Assets", "WolfArena", "Scripts", "Editor", "Sneak.cs") + ":3",
            os.path.join("Dotnet", "WolfArena.Server.Tests", "WolfArena.Server.Tests.csproj"),
        ]), found)

    def test_the_live_test_builds_accounts_are_never_in_the_project(self):
        self.write("Assets/WolfArena/Resources/LiveTestAccounts.txt", "0123456789abcdef0123456789abcdef\n")
        self.write("Assets/WolfArena/Resources/LiveTestAccounts.txt.meta", "fileFormatVersion: 2\n")
        self.write("Assets/WolfArena/Data/LiveTestAccounts.json", "[]\n")
        self.write("Assets/WolfArena/Resources/LiveTestAccountsOld.txt", "a name that only starts with it\n")
        found = self.found()
        where = sorted(line.split(": ")[0] for line in found)
        self.assertEqual(where, sorted([
            os.path.join("Assets", "WolfArena", "Resources", "LiveTestAccounts.txt"),
            os.path.join("Assets", "WolfArena", "Resources", "LiveTestAccounts.txt.meta"),
            os.path.join("Assets", "WolfArena", "Data", "LiveTestAccounts.json"),
        ]), found)
        self.assertIn("never in the project", found[0])

    def test_the_grievance_officers_name_is_never_in_the_project(self):
        self.assertEqual(cp.officers_name_problems(cp.ROOT), [])
        self.assertEqual(cp.officers_name_problems(self.root), [])
        self.write("Assets/WolfArena/Resources/LegalOfficer.txt", "Asha Example\n")
        self.write("Assets/WolfArena/Resources/LegalOfficer.txt.meta", "fileFormatVersion: 2\n")
        self.write("Assets/WolfArena/Resources/LegalOfficers.txt", "a name that only starts with it\n")
        found = cp.officers_name_problems(self.root)
        self.assertEqual([line.split(": ")[0] for line in found], [
            os.path.join("Assets", "WolfArena", "Resources", "LegalOfficer.txt"),
            os.path.join("Assets", "WolfArena", "Resources", "LegalOfficer.txt.meta"),
        ])
        self.assertNotIn("Asha", "".join(found))

    def test_the_live_test_builds_own_tests_are_needed(self):
        os.remove(os.path.join(self.root, cp.LIVE_TEST_TESTS))
        found = self.found()
        self.assertEqual(len(found), 1, found)
        self.assertIn("WolfArena.LiveTestBuild.Tests.csproj is missing", found[0])

    def test_each_builds_tests_set_their_own_define_alone(self):
        # (the release's tests never build the live-test build, nor its tests the release)
        self.write(cp.LIVE_WRITES_TESTS, "<Project><PropertyGroup><DefineConstants>WA_LIVE_WRITES;WA_LIVE_TEST"
                                         "</DefineConstants></PropertyGroup></Project>\n")
        found = self.found()
        self.assertEqual(len(found), 1, found)
        self.assertIn("WolfArena.ReleaseBuild.Tests.csproj: sets WA_LIVE_TEST", found[0])
        self.write(cp.LIVE_TEST_TESTS, "<Project><PropertyGroup><DefineConstants>WA_LIVE_TEST;WA_LIVE_WRITES"
                                       "</DefineConstants></PropertyGroup></Project>\n")
        self.assertTrue(any("WolfArena.LiveTestBuild.Tests.csproj: sets WA_LIVE_WRITES" in line
                            for line in cp.release_switch_problems(self.root)))


class TestWorldSwitch(unittest.TestCase):
    """THE TEST-WORLD BUILD: ServerConfig.TestWorld and RelayConfig.TestWorld are the define's, nothing in the project sets
    the define (the release mode alone does, for the one test-world build) but that build's own dotnet tests, and its
    world's address is never in the project."""

    SWITCH = ("#if WA_TEST_WORLD\n        public const bool TestWorld = true;\n#else\n"
              "        public const bool TestWorld = false;\n#endif\n")
    CONFIG = ("namespace WolfArena.Server\n{\n    public static class ServerConfig\n    {\n" + SWITCH
              + "        public static bool MayOpenPage => !TestWorld;\n    }\n}\n")
    RELAY = ("namespace WolfArena.Net.Protocol\n{\n    public static class RelayConfig\n    {\n" + SWITCH
             + "        static bool W() { bool world = TestWorld; return world; }\n    }\n}\n")
    INFO = ("namespace WolfArena.Core\n{\n    public static class BuildInfo\n    {\n"
            '        public const string TestWorldDefine = "WA_TEST_WORLD";\n    }\n}\n')
    SETTINGS = "PlayerSettings:\n  scriptingDefineSymbols: {}\n"

    def setUp(self):
        self.root = tempfile.mkdtemp(prefix="wa-check-test-")
        self.write(cp.SERVER_CONFIG, self.CONFIG)
        self.write(cp.RELAY_CONFIG, self.RELAY)
        self.write(cp.BUILD_INFO, self.INFO)
        self.write("ProjectSettings/ProjectSettings.asset", self.SETTINGS)
        self.write(cp.TEST_WORLD_TESTS, "<Project><PropertyGroup><DefineConstants>$(DefineConstants);UNITY_5_3_OR_NEWER;"
                                        "WA_TEST_WORLD</DefineConstants></PropertyGroup></Project>\n")
        self.write("Dotnet/WolfArena.Server/WolfArena.Server.csproj", "<Project></Project>\n")

    def tearDown(self):
        shutil.rmtree(self.root, ignore_errors=True)

    def write(self, rel, text):
        path = os.path.join(self.root, *rel.replace(os.sep, "/").split("/"))
        os.makedirs(os.path.dirname(path), exist_ok=True)
        with open(path, "w", encoding="utf-8") as f:
            f.write(text)

    def found(self):
        return cp.test_world_switch_problems(self.root)

    def test_the_switches_as_they_should_be_pass(self):
        self.assertEqual(self.found(), [])

    def test_this_worktree_passes(self):
        self.assertEqual(cp.test_world_switch_problems(cp.ROOT), [])
        for path in (cp.SERVER_CONFIG, cp.RELAY_CONFIG, cp.BUILD_INFO, cp.TEST_WORLD_TESTS):
            self.assertTrue(os.path.isfile(os.path.join(cp.ROOT, path)), path)

    def test_a_switch_that_is_not_the_defines_fails(self):
        for path, good, name in ((cp.SERVER_CONFIG, self.CONFIG, "ServerConfig"), (cp.RELAY_CONFIG, self.RELAY, "RelayConfig")):
            for text in (good.replace("#if WA_TEST_WORLD", "#if WA_SOMETHING"),
                         good.replace("TestWorld = false;", "TestWorld = true;"),
                         good.replace("#endif\n", "#endif\n        static bool X => TestWorld = true;\n"),
                         good.replace(self.SWITCH, "        public const bool TestWorld = true;\n"),
                         good.replace(self.SWITCH, "")):
                self.write(path, text)
                found = self.found()
                self.assertEqual(len(found), 1, (text, found))
                self.assertIn(name + ".TestWorld must be exactly", found[0])
            self.write(path, good)

    def test_the_define_name_is_needed(self):
        self.write(cp.BUILD_INFO, self.INFO.replace('"WA_TEST_WORLD"', '"WA_WORLD"'))
        found = self.found()
        self.assertEqual(len(found), 1, found)
        self.assertIn("no `const string TestWorldDefine = \"WA_TEST_WORLD\"`", found[0])

    def test_the_project_never_holds_it(self):
        self.write("ProjectSettings/ProjectSettings.asset",
                   self.SETTINGS.replace("scriptingDefineSymbols: {}", "scriptingDefineSymbols:\n    Android: A;WA_TEST_WORLD"))
        found = self.found()
        self.assertEqual(len(found), 1, found)
        self.assertIn("holds WA_TEST_WORLD", found[0])
        self.write("ProjectSettings/ProjectSettings.asset",
                   self.SETTINGS.replace("scriptingDefineSymbols: {}", "scriptingDefineSymbols:\n    Android: WA_TEST_WORLDS"))
        self.assertEqual(self.found(), [], "another name that starts with it is another define")

    def test_the_define_is_set_nowhere_else(self):
        self.write("Assets/csc.rsp", "-define:WA_TEST_WORLD\n")
        self.write("Assets/WolfArena/Scripts/Game/WolfArena.Game.asmdef",
                   '{"name": "WolfArena.Game", "versionDefines": [{"name": "x", "expression": "1", "define": "WA_TEST_WORLD"}]}\n')
        self.write("Assets/WolfArena/Scripts/Game/World.cs", "#define WA_TEST_WORLD\nclass W { }\n")
        self.write("Assets/WolfArena/Scripts/Editor/Sneak.cs",
                   'class S {\n  // "WA_TEST_WORLD" in a comment is fine\n  string[] d = { "A", "WA_TEST_WORLD" };\n}\n')
        self.write("Assets/WolfArena/Tests/Editor/SneakTests.cs", 'class T { string d = "WA_TEST_WORLD"; }\n')
        self.write("Dotnet/WolfArena.Server.Tests/WolfArena.Server.Tests.csproj",
                   "<Project><PropertyGroup><DefineConstants>WA_TEST_WORLD</DefineConstants></PropertyGroup></Project>\n")
        found = self.found()
        where = sorted(line.split(": ")[0] for line in found)
        self.assertEqual(where, sorted([
            "Assets" + os.sep + "csc.rsp",
            os.path.join("Assets", "WolfArena", "Scripts", "Game", "WolfArena.Game.asmdef"),
            os.path.join("Assets", "WolfArena", "Scripts", "Game", "World.cs") + ":1",
            os.path.join("Assets", "WolfArena", "Scripts", "Editor", "Sneak.cs") + ":3",
            os.path.join("Dotnet", "WolfArena.Server.Tests", "WolfArena.Server.Tests.csproj"),
        ]), found)

    def test_the_worlds_address_is_never_in_the_project_and_never_in_the_message(self):
        address = "https://world.invalid/0123456789abcdefghijklmn\n"
        self.write("Assets/WolfArena/Resources/TestWorldAddress.txt", address)
        self.write("Assets/WolfArena/Resources/TestWorldAddress.txt.meta", "fileFormatVersion: 2\n")
        self.write("Assets/WolfArena/Data/TestWorldAddress.json", "[]\n")
        self.write("Assets/WolfArena/Resources/TestWorldAddressOld.txt", "a name that only starts with it\n")
        found = self.found()
        where = sorted(line.split(": ")[0] for line in found)
        self.assertEqual(where, sorted([
            os.path.join("Assets", "WolfArena", "Resources", "TestWorldAddress.txt"),
            os.path.join("Assets", "WolfArena", "Resources", "TestWorldAddress.txt.meta"),
            os.path.join("Assets", "WolfArena", "Data", "TestWorldAddress.json"),
        ]), found)
        self.assertIn("never in the project", found[0])
        self.assertNotIn("world.invalid", "\n".join(found))

    def test_the_test_world_builds_own_tests_are_needed(self):
        os.remove(os.path.join(self.root, cp.TEST_WORLD_TESTS))
        found = self.found()
        self.assertEqual(len(found), 1, found)
        self.assertIn("WolfArena.TestWorldBuild.Tests.csproj is missing", found[0])

    def test_each_builds_tests_set_their_own_define_alone(self):
        for path, define in ((cp.LIVE_WRITES_TESTS, "WA_LIVE_WRITES"), (cp.LIVE_TEST_TESTS, "WA_LIVE_TEST")):
            self.write(path, "<Project><PropertyGroup><DefineConstants>%s;WA_TEST_WORLD</DefineConstants></PropertyGroup></Project>\n" % define)
            found = self.found()
            self.assertEqual(len(found), 1, found)
            self.assertIn(path + ": sets WA_TEST_WORLD", found[0])
            self.write(path, "<Project><PropertyGroup><DefineConstants>%s</DefineConstants></PropertyGroup></Project>\n" % define)
        self.write(cp.TEST_WORLD_TESTS, "<Project><PropertyGroup><DefineConstants>WA_TEST_WORLD;WA_LIVE_WRITES;WA_LIVE_TEST"
                                        "</DefineConstants></PropertyGroup></Project>\n")
        for problems, define in ((cp.release_switch_problems, "WA_LIVE_WRITES"), (cp.live_test_switch_problems, "WA_LIVE_TEST")):
            self.assertTrue(any("WolfArena.TestWorldBuild.Tests.csproj: sets " + define in line for line in problems(self.root)), define)


class TestMoneySwitch(TestWorldSwitch):
    """THE TEST-WORLD BUILD WITH MONEY: ServerConfig.TestWorldMoney is its define's; nothing in the project sets the define but
    that build's own dotnet tests, which alone set both; and TestWorldBuild.cs does not compile with it alone."""

    MONEY = TestWorldSwitch.SWITCH.replace("WA_TEST_WORLD", "WA_TEST_WORLD_MONEY").replace("TestWorld =", "TestWorldMoney =")
    CONFIG = TestWorldSwitch.CONFIG.replace("        public static bool MayOpenPage", MONEY + "        public static bool MayOpenPage")
    INFO = TestWorldSwitch.INFO.replace("    }\n}\n", '        public const string TestWorldMoneyDefine = "WA_TEST_WORLD_MONEY";\n    }\n}\n')
    RULES = "#if WA_TEST_WORLD_MONEY && !WA_TEST_WORLD\n#error never alone\n#endif\nnamespace WolfArena.Server { class T { } }\n"
    PROJECT = "<Project><PropertyGroup><DefineConstants>%s</DefineConstants></PropertyGroup></Project>\n"

    def setUp(self):
        super().setUp()
        self.write(cp.TEST_WORLD_RULES, self.RULES)
        self.write(cp.TEST_MONEY_TESTS, self.PROJECT % "UNITY_5_3_OR_NEWER;WA_TEST_WORLD;WA_TEST_WORLD_MONEY")

    # (the inherited tests run with the second kind's files beside the first's: its rules stay what they were)
    def money(self):
        return cp.test_money_switch_problems(self.root)

    def test_the_money_switch_as_it_should_be_passes(self):
        self.assertEqual(self.money(), [])
        self.assertEqual(cp.test_money_switch_problems(cp.ROOT), [])

    def test_a_money_switch_that_is_not_the_defines_fails(self):
        for text in (self.CONFIG.replace("#if WA_TEST_WORLD_MONEY", "#if WA_TEST_WORLD"),
                     self.CONFIG.replace("TestWorldMoney = false;", "TestWorldMoney = true;"),
                     self.CONFIG.replace(self.MONEY, "")):
            self.write(cp.SERVER_CONFIG, text)
            found = self.money()
            self.assertEqual(len(found), 1, (text, found))
            self.assertIn("ServerConfig.TestWorldMoney must be exactly", found[0])

    def test_the_money_define_is_set_nowhere_else(self):
        self.write("ProjectSettings/ProjectSettings.asset",
                   self.SETTINGS.replace("scriptingDefineSymbols: {}", "scriptingDefineSymbols:\n    Android: A;WA_TEST_WORLD_MONEY"))
        self.write("Assets/csc.rsp", "-define:WA_TEST_WORLD_MONEY\n")
        self.write("Assets/WolfArena/Scripts/Editor/Sneak.cs", 'class S { string d = "WA_TEST_WORLD_MONEY"; }\n')
        self.write(cp.TEST_WORLD_TESTS, self.PROJECT % "WA_TEST_WORLD;WA_TEST_WORLD_MONEY")
        self.write(cp.LIVE_WRITES_TESTS, self.PROJECT % "WA_LIVE_WRITES;WA_TEST_WORLD_MONEY")
        found = self.money()
        self.assertEqual(len(found), 5, found)
        self.assertTrue(all("WA_TEST_WORLD_MONEY" in line for line in found), found)
        self.assertEqual(self.found(), [], "and none of them holds the first kind's define by another's name")

    def test_the_money_define_never_stands_alone(self):
        for text in ("", self.RULES.replace("&& !WA_TEST_WORLD", ""), self.RULES.replace("#error never alone\n", ""), "// " + self.RULES):
            self.write(cp.TEST_WORLD_RULES, text)
            found = self.money()
            self.assertEqual(len(found), 1, (text, found))
            self.assertIn("never stands alone", found[0])

    def test_the_money_builds_own_tests_are_needed(self):
        os.remove(os.path.join(self.root, cp.TEST_MONEY_TESTS))
        found = self.money()
        self.assertEqual(len(found), 1, found)
        self.assertIn("WolfArena.TestWorldMoneyBuild.Tests.csproj is missing", found[0])


if __name__ == "__main__":
    unittest.main(verbosity=1)
