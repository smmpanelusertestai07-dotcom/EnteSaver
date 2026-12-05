#!/usr/bin/env python3
"""Unit tests of the rules in Tools/check_project.py that need bad inputs to prove themselves: packages
from outside the Unity registry, forbidden packages at any depth (the NavMesh passes, Unity AI does not),
packages missing from Licences.txt, C# that hands Unity a signing key, the assembly layers and the release
build's keys file in a worktree. Tools/dotnet_test.sh runs them (a second, no Unity).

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
    """The release build's keys file exists only inside a build slot (PLAN 2.11)."""

    def setUp(self):
        self.root = tempfile.mkdtemp(prefix="wa-check-test-")
        self.folder = os.path.join(self.root, cp.RELEASE_KEYS_DIR)
        os.makedirs(self.folder)

    def tearDown(self):
        shutil.rmtree(self.root, ignore_errors=True)

    def test_none_is_fine(self):
        open(os.path.join(self.folder, "BuildKeys.cs"), "w").close()
        self.assertEqual(cp.release_keys_problems(self.root), [])

    def test_the_file_or_its_meta_is_refused(self):
        open(os.path.join(self.folder, "BuildKeys.Release.cs"), "w").close()
        open(os.path.join(self.folder, "BuildKeys.Release.cs.meta"), "w").close()
        found = cp.release_keys_problems(self.root)
        self.assertEqual(len(found), 2)
        self.assertIn("BuildKeys.Release.cs:", found[0])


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


if __name__ == "__main__":
    unittest.main(verbosity=1)
