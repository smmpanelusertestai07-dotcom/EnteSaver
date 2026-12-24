#!/usr/bin/env python3
"""Tests of what must stop a release build (tools/build_apk.sh), of tools/save_secret.sh, of
tools/qa/check_libs.py, of the lists of the versions that went out (tools/qa/release_codes.py) and of
the release's package and certificate (tools/qa/release_identity.py), without Godot, an Android SDK
or a key: the real scripts run in a copy of their folder, with stand-ins for godot, keytool,
bundletool and the build-tools; godot and keytool write down how they were called. Run by
tools/qa/run_checks.sh (step release).

  python3 tools/qa/test_release_tools.py
"""
import hashlib
import os
import re
import secrets
import shutil
import struct
import subprocess
import sys
import tempfile
import unittest
import zipfile

sys.dont_write_bytecode = True
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import release_identity  # noqa: E402
GAME = os.path.normpath(os.path.join(HERE, "..", ".."))
SIGNER = ":".join(["AB"] * 32)

GODOT = """#!/usr/bin/env bash
# A stand-in for godot: says how it was called; an export fails, or gives the build the test made.
echo "godot $*" >> "$STANDIN_LOG"
for last; do :; done
for word; do
  [ "$word" = --export-release ] || continue
  [ -n "${STANDIN_BUILD:-}" ] || exit 9
  cp "$STANDIN_BUILD" "$last"
done
"""
KEYTOOL = """#!/usr/bin/env bash
echo "keytool $1" >> "$STANDIN_LOG"
[ "$1" != -genkeypair ] || { while [ "$1" != -keystore ]; do shift; done; echo key > "$2"; }
echo "         SHA256: %s"
""" % SIGNER
JAVA = """#!/usr/bin/env bash
# A stand-in for java -jar bundletool.jar validate | dump manifest | dump config --bundle=<aab>
[ "$1" = -jar ] && [ -f "$2" ] || exit 1
[ "$3" != dump ] || unzip -p "${5#--bundle=}" "standin/$4"
"""
ZIPALIGN = """#!/usr/bin/env bash
echo "Usage: zipalign [-f] [-p] [-P <pagesize_kb>] [-v] [-z] <align> infile.zip outfile.zip" >&2
exit 2
"""
PAGE16, LOAD, RELRO = 0x4000, 1, 0x6474E552


def digest(secret):
    return hashlib.sha256(secret.encode("ascii")).hexdigest()


def library(*segments):
    """A 64-bit library as far as its program headers go: (type, address, size in memory, alignment) each."""
    head = b"\x7fELF\x02\x01\x01" + bytes(9)
    head += struct.pack("<HHIQQQIHHHHHH", 3, 183, 1, 0, 64, 0, 0, 64, 56, len(segments), 0, 0, 0)
    for kind, at, size, align in segments:
        head += struct.pack("<IIQQQQQQ", kind, 4, at, at, at, size, size, align)
    return head


GOOD_LIB = library((LOAD, 0, 0xCFAF0, PAGE16), (LOAD, 0xDFAF0, 0x3510, PAGE16), (RELRO, 0xDFAF0, 0x510, 1))


class Folder(unittest.TestCase):
    """The game's folder as far as a release build reads it, and a key folder, both made here."""

    def setUp(self):
        self.top = tempfile.mkdtemp(prefix="release_tools.")
        self.addCleanup(shutil.rmtree, self.top, True)
        self.game = os.path.join(self.top, "game")
        os.makedirs(self.game)
        for name in ("export_presets.cfg", "project.godot"):
            shutil.copy(os.path.join(GAME, name), self.game)
        shutil.copytree(os.path.join(GAME, "tools"), os.path.join(self.game, "tools"),
                        ignore=shutil.ignore_patterns("agents", "anim", "character", "ci", "match", "media",
                                                      "props", "cloudphone", "__pycache__", "save_secret.sha256"))
        self.recorded = os.path.join(self.game, "tools", "save_secret.sha256")
        self.identity = os.path.join(self.game, "tools", "release_identity.txt")
        self.write(self.identity, "# whose release\npackage com.lonewolf.arena\ncertificate %s\n" % SIGNER.replace(":", "").lower())
        self.keys = os.path.join(self.top, "keys")
        os.makedirs(self.keys)
        self.secret = secrets.token_hex(24)
        self.write(os.path.join(self.keys, "release.keystore"), "a stand-in\n")
        self.write(os.path.join(self.keys, "save_secret"), self.secret)
        self.bin = os.path.join(self.top, "bin")
        os.makedirs(self.bin)
        self.log = os.path.join(self.top, "log.txt")
        self.program("godot", GODOT)
        self.program("keytool", KEYTOOL)
        self.program("java", JAVA)
        self.home = os.path.join(self.top, "home")
        self.sdk = os.path.join(self.top, "sdk")
        self.settings = os.path.join(self.home, ".config", "godot", "editor_settings-4.7.tres")
        self.write(self.settings, '[resource]\nexport/android/android_sdk_path = "%s"\n' % self.sdk)
        self.build_tools("36.0.0")
        self.templates = os.path.join(self.home, ".local", "share", "godot", "export_templates", "4.7.2.stable")
        self.write(os.path.join(self.templates, "android_release.apk"), "a stand-in\n")
        with open(os.path.join(self.game, "export_presets.cfg"), encoding="utf-8") as f:
            presets = f.read()
        self.code = int(re.search(r"^version/code=(\d+)$", presets, re.M).group(1))
        self.named = re.search(r'^version/name="([^"]+)"$', presets, re.M).group(1)
        self.codes = os.path.join(self.game, "tools", "version_codes.txt")
        self.write(self.codes, "# given out\n%d 0.9.1 2026-01-02\n%d 0.9.0 2026-01-01\n" % (self.code - 1, self.code - 2))

    def write(self, path, text):
        os.makedirs(os.path.dirname(path), exist_ok=True)
        with open(path, "w", encoding="utf-8") as f:
            f.write(text)

    def program(self, name, text, folder=None):
        path = os.path.join(folder or self.bin, name)
        self.write(path, text)
        os.chmod(path, 0o755)

    def tools_at(self, version):
        return os.path.join(self.sdk, "build-tools", version)

    def build_tools(self, version, zipalign=ZIPALIGN):
        for name in ("apksigner", "aapt", "aapt2"):
            self.program(name, "#!/bin/sh\n", self.tools_at(version))
        self.program("zipalign", zipalign, self.tools_at(version))

    CHANGES = "layoutDirection|locale|orientation|keyboardHidden|screenSize|density|uiMode"

    def bundle_machine(self):
        """What an App Bundle needs besides: the Gradle template, its SDK packages and bundletool."""
        self.jar = os.path.join(self.home, ".cache", "lonewolf", "bundletool.jar")
        self.write(self.jar, "a stand-in\n")
        self.build_tools("36.1.0")
        os.makedirs(os.path.join(self.sdk, "platforms", "android-36"))
        with zipfile.ZipFile(os.path.join(self.templates, "android_source.zip"), "w") as z:
            z.writestr("config.gradle", "ext.versions = [\n    compileSdk         : 36,\n    buildTools         : '36.1.0',\n]\n")
            z.writestr("src/main/AndroidManifest.xml", """<?xml version="1.0" encoding="utf-8"?>
<manifest xmlns:android="http://schemas.android.com/apk/res/android">
    <application android:allowBackup="false" >
        <activity android:name=".GodotApp" android:configChanges="%s" />
    </application>
</manifest>
""" % self.CHANGES)

    def run_tool(self, *command, **env):
        full = {k: v for k, v in os.environ.items() if not k.startswith(("LW_", "GODOT", "ANDROID_", "XDG_"))}
        full.update(HOME=self.home, PATH=self.bin + os.pathsep + full["PATH"], STANDIN_LOG=self.log)
        full.update(env)
        run = subprocess.run(["bash"] + list(command), cwd=self.game, env=full, text=True,
                             stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
        self.assertNotIn(self.secret, run.stdout)   # (whatever happens, the secret is never shown)
        return run

    def record(self, secret=None):
        self.write(self.recorded, digest(secret or self.secret) + "\n")

    def calls(self, program="godot"):
        if not os.path.exists(self.log):
            return []
        with open(self.log, encoding="utf-8") as f:
            return [line.strip() for line in f if line.startswith(program + " ")]

    def build(self, *args, **env):
        keys = dict(LW_KEYSTORE=os.path.join(self.keys, "release.keystore"), LW_KEY_ALIAS="a", LW_KEY_PASS="b")
        keys.update(env)
        return self.run_tool("tools/build_apk.sh", *args, **{k: v for k, v in keys.items() if v is not None})


class SaveSecret(Folder):
    def save_secret(self, *args, **env):
        return self.run_tool("tools/save_secret.sh", *args, **env)

    def test_record_writes_the_hash_alone_and_check_wants_that_secret(self):
        path = os.path.join(self.keys, "save_secret")
        run = self.save_secret("record", path)
        self.assertEqual(run.returncode, 0, run.stdout)
        with open(self.recorded, encoding="utf-8") as f:
            self.assertEqual(f.read(), digest(self.secret) + "\n")
        self.assertEqual(self.save_secret("check", path).returncode, 0)
        self.write(path, " %s \n%s\n\n" % (self.secret[:20], self.secret[20:]))
        self.assertEqual(self.save_secret("check", path).returncode, 0, "spaces and newlines do not count, as in the builds")
        for wrong in (secrets.token_hex(24), self.secret[:-1], self.secret[:40], self.secret[::-1], self.secret + "0",
                      self.secret.upper() + "A", "", "not hex at all, but long enough to be one"):
            self.write(path, wrong)
            run = self.save_secret("check", path)
            self.assertEqual(run.returncode, 1, len(wrong))
            self.assertIn("ERROR", run.stdout)
            if len(wrong) > 8:
                self.assertNotIn(wrong, run.stdout)
        os.remove(path)
        self.assertIn("restore the owner's backup", self.save_secret("check", path).stdout)

    def test_the_default_place_is_the_key_folder_of_the_build(self):
        self.write(os.path.join(self.home, ".lonewolf", "save_secret"), self.secret)
        self.assertEqual(self.save_secret("record").returncode, 0)
        self.assertEqual(self.save_secret("check").returncode, 0)
        other = os.path.join(self.top, "other")
        self.write(other, secrets.token_hex(24))
        self.assertEqual(self.save_secret("check", LW_SAVE_SECRET=other).returncode, 1)

    def test_record_runs_once_a_second_secret_is_refused(self):
        path = os.path.join(self.keys, "save_secret")
        self.record()
        run = self.save_secret("record", path)
        self.assertEqual(run.returncode, 0)
        self.assertIn("recorded already", run.stdout)
        self.write(path, secrets.token_hex(24))
        run = self.save_secret("record", path)
        self.assertEqual(run.returncode, 1)
        self.assertIn("another secret", run.stdout)
        with open(self.recorded, encoding="utf-8") as f:
            self.assertEqual(f.read(), digest(self.secret) + "\n")

    def test_without_a_recorded_hash_or_with_a_broken_one_nothing_passes(self):
        path = os.path.join(self.keys, "save_secret")
        run = self.save_secret("check", path)
        self.assertEqual(run.returncode, 1)
        self.assertIn("tools/save_secret.sh record", run.stdout)
        self.write(self.recorded, digest(self.secret)[:63] + "\n")
        self.assertEqual(self.save_secret("check", path).returncode, 1)
        self.assertEqual(self.save_secret("nothing").returncode, 2)
        self.assertEqual(self.save_secret().returncode, 2)

    def apk(self, secret, name="released.apk", unity=False):
        """An APK as far as the check reads it: Godot's compiled key file or IL2CPP's metadata."""
        text = ('x SIGNERS SAVE_SECRET %s x' % secret).encode("ascii")
        path = os.path.join(self.top, name)
        with zipfile.ZipFile(path, "w", zipfile.ZIP_DEFLATED) as z:
            if unity:
                z.writestr("assets/bin/Data/Managed/Metadata/global-metadata.dat", b"\x00\x01" + text)
            else:
                z.writestr("assets/build_keys.gdc", b"GDSC" + (101).to_bytes(4, "little") + (0).to_bytes(4, "little") + text)
        return path

    def test_record_with_the_released_apk_wants_the_secret_it_was_built_with(self):
        path = os.path.join(self.keys, "save_secret")
        for unity in (False, True):
            run = self.save_secret("record", "--apk", self.apk(secrets.token_hex(24), unity=unity), path)
            self.assertEqual(run.returncode, 1)
            self.assertIn("was not built with", run.stdout)
            self.assertFalse(os.path.exists(self.recorded))
            run = self.save_secret("record", "--apk", self.apk(self.secret, unity=unity), path)
            self.assertEqual(run.returncode, 0, run.stdout)
            self.assertTrue(os.path.exists(self.recorded))
            os.remove(self.recorded)
        for broken in ("no.apk", self.recorded):
            self.assertEqual(self.save_secret("record", "--apk", broken, path).returncode, 1)
            self.assertFalse(os.path.exists(self.recorded))
        with zipfile.ZipFile(os.path.join(self.top, "empty.apk"), "w") as z:
            z.writestr("x", "x")
        self.assertIn("no key file", self.save_secret("record", "--apk", os.path.join(self.top, "empty.apk"), path).stdout)

    def test_a_key_file_as_godot_really_writes_it(self):
        """Godot 4.7 packs it with zstd: read with Python's own zstd (3.14), the zstd program or node 22.15."""
        packed = None
        for tool in (["zstd", "-qc"], ["node", "-e", "const z=require('zlib');process.stdout.write(z.zstdCompressSync(require('fs').readFileSync(0)))"]):
            try:
                run = subprocess.run(tool, input=("SAVE_SECRET " + self.secret).encode("ascii"), capture_output=True)
            except OSError:
                continue
            if run.returncode == 0:
                packed = run.stdout
                break
        if packed is None:
            self.skipTest("no zstd program and no node 22.15 or newer here")
        path = os.path.join(self.top, "real.apk")
        with zipfile.ZipFile(path, "w") as z:
            z.writestr("assets/build_keys.gdc", b"GDSC" + (101).to_bytes(4, "little") + (60).to_bytes(4, "little") + packed)
        run = self.save_secret("record", "--apk", path, os.path.join(self.keys, "save_secret"))
        self.assertEqual(run.returncode, 0, run.stdout)
        self.assertIn("was built with this secret", run.stdout)


class BuildStops(Folder):
    def assertStopsEarly(self, run, text):
        self.assertEqual(run.returncode, 1, run.stdout)
        self.assertIn(text, run.stdout)
        self.assertEqual(self.calls(), [], "nothing was imported, tested or exported")
        self.assertFalse(os.path.exists(os.path.join(self.game, "build_keys.gd")))

    def test_the_real_secret_goes_on_to_the_export(self):
        self.record()
        run = self.build()
        self.assertEqual(run.returncode, 9, run.stdout)   # (the stand-in's export)
        self.assertTrue(any("--export-release Android " in c for c in self.calls()), self.calls())
        self.assertFalse(os.path.exists(os.path.join(self.game, "build_keys.gd")))

    def test_another_secret_a_cut_one_and_no_recorded_hash_stop_before_the_import(self):
        self.assertStopsEarly(self.build(), "tools/save_secret.sh record")
        self.record()
        self.bundle_machine()
        for wrong in (secrets.token_hex(24), self.secret[:40]):
            self.write(os.path.join(self.keys, "save_secret"), wrong)
            self.assertStopsEarly(self.build(), "is NOT the one")
            self.assertStopsEarly(self.build("Android-AAB", "build/x.aab"), "is NOT the one")

    def test_another_key_than_the_releases_stops_before_the_import(self):
        self.record()
        self.bundle_machine()
        ours, wanted = SIGNER.replace(":", "").lower(), "5" * 64
        for text, says in (("package com.lonewolf.arena\ncertificate %s\n" % wanted, wanted), ("package com.lonewolf.arena\n", "(none)")):
            self.write(self.identity, text)
            for args in ((), ("Android-AAB", "build/x.aab")):
                run = self.build(*args)
                self.assertStopsEarly(run, "is NOT the key of the game's releases")
                self.assertIn("%s, the releases' is\n%s (tools/release_identity.txt)" % (ours, says), run.stdout)

    def test_a_game_with_players_never_gets_a_new_key_or_a_new_secret(self):
        self.record()
        os.remove(os.path.join(self.keys, "save_secret"))
        self.assertStopsEarly(self.build(LW_NEW_SAVE_SECRET="1"), "has players")
        self.assertFalse(os.path.exists(os.path.join(self.keys, "save_secret")))
        none = dict(LW_KEYSTORE=None, LW_KEY_ALIAS=None, LW_KEY_PASS=None)
        self.assertStopsEarly(self.build(LW_NEW_KEY="1", **none), "has players")
        self.assertEqual(os.listdir(os.path.join(self.home, ".lonewolf")), [])
        self.assertEqual(self.calls("keytool"), ["keytool -list"])
        # a new game: the key and the secret are made, and their hash is recorded before a build goes on
        os.remove(self.recorded)
        self.assertStopsEarly(self.build(LW_NEW_KEY="1", **none), "tools/save_secret.sh record")
        self.assertEqual(sorted(os.listdir(os.path.join(self.home, ".lonewolf"))), ["release.keystore", "release.pass", "save_secret"])
        self.assertEqual(self.run_tool("tools/save_secret.sh", "record").returncode, 0)
        self.assertEqual(self.build(**none).returncode, 9)

    def test_a_version_code_that_was_given_out_is_never_built_again(self):
        self.record()
        self.assertEqual(self.build().returncode, 9)
        os.remove(self.log)
        out = "%d 0.9.2 2026-01-03\n"
        for listed, why in (
                (out % self.code, "version code %d was given out already (0.9.2, 2026-01-03)" % self.code),
                (out % (self.code + 3), "version code %d is below %d" % (self.code, self.code + 3)),
                ("%d %s 2026-01-02\n" % (self.code - 1, self.named), "version name %s was given out already (code %d" % (self.named, self.code - 1)),
                (out % (self.code - 3), "says nothing of the codes from %d to %d" % (self.code - 2, self.code - 1)),
                ("", "names no version code"),
                (out % (self.code - 1) + "31, 1.14.0\n", "is no line of it: 31, 1.14.0")):
            self.write(self.codes, "# given out\n" + listed)
            for args in ((), ("Android-AAB", "build/x.aab")):
                self.assertStopsEarly(self.build(*args), why)
        os.remove(self.codes)
        self.assertStopsEarly(self.build(), "no tools/version_codes.txt")

    def test_what_the_machine_lacks_is_said_at_once_and_before_everything_else(self):
        self.record()
        shutil.rmtree(self.tools_at("36.0.0"))
        os.remove(os.path.join(self.templates, "android_release.apk"))
        run = self.build()
        self.assertStopsEarly(run, "Android SDK build-tools")
        self.assertIn("android_release.apk", run.stdout)
        # build-tools that cannot align for 16 KB pages are no build-tools for a release
        self.build_tools("34.0.0", ZIPALIGN.replace("[-P <pagesize_kb>] ", ""))
        run = self.build()
        self.assertStopsEarly(run, "build-tools 35 or newer")
        self.assertIn("34.0.0", run.stdout)
        run = self.run_tool("tools/apk_config_changes.sh", "no.apk", "no.keystore", "a", self.tools_at("34.0.0"), LW_KEY_PASS="b")
        self.assertEqual(run.returncode, 1)
        self.assertIn("build-tools 35 or newer", run.stdout)
        self.write(self.settings, "[resource]\n")
        self.assertStopsEarly(self.build(), "android_sdk_path")
        os.remove(self.settings)
        self.assertStopsEarly(self.build(), "android_sdk_path")


class Bundle(Folder):
    """An App Bundle from the engine's Gradle template to the last check (Gradle and bundletool stand-ins)."""

    def setUp(self):
        super().setUp()
        self.record()
        self.bundle_machine()

    def bundle(self, lib=GOOD_LIB, page="PAGE_ALIGNMENT_16K", wifi="false"):
        path = os.path.join(self.top, "made.aab")
        with open(os.path.join(self.game, "tools", "permissions.txt"), encoding="utf-8") as f:
            asked = re.findall(r"^(android[\w.]+)", f.read(), re.M)
        with zipfile.ZipFile(path, "w") as z:
            for name in ("base/assets/build_keys.gdc", "base/res/xml/wa_backup_rules.xml", "base/res/xml/wa_data_extraction_rules.xml"):
                z.writestr(name, "x")
            z.writestr("base/lib/arm64-v8a/libgodot_android.so", lib)
            z.writestr("base/lib/armeabi-v7a/libgodot_android.so", "not looked at")
            # (long: a check that stops reading early must not take it for a failure)
            z.writestr("standin/config", "alignment: %s\n" % page + "x: y\n" * 60000)
            z.writestr("standin/manifest", """<manifest xmlns:android="http://schemas.android.com/apk/res/android" package="com.lonewolf.arena" android:versionCode="%d" android:versionName="%s">
  <uses-sdk android:minSdkVersion="24" android:targetSdkVersion="36"/>
  %s
  <uses-feature android:name="android.hardware.microphone" android:required="false"/>
  <uses-feature android:name="android.hardware.wifi" android:required="%s"/>
  <application android:allowBackup="false" android:fullBackupContent="@xml/wa_backup_rules" android:dataExtractionRules="@xml/wa_data_extraction_rules">
    <activity android:name="com.godot.game.GodotApp" android:configChanges="fontScale|%s"/>
  </application>
</manifest>
""" % (self.code, self.named, "\n  ".join('<uses-permission android:name="%s"/>' % p for p in asked), wifi, self.CHANGES))
        return path

    def test_a_good_bundle_passes_and_names_the_line_to_record(self):
        run = self.build("Android-AAB", "build/x.aab", STANDIN_BUILD=self.bundle())
        self.assertEqual(run.returncode, 0, run.stdout)
        self.assertRegex(run.stdout, r"(?m)^ +%d %s 20\d\d-\d\d-\d\d$" % (self.code, re.escape(self.named)))
        self.assertIn("tools/version_codes.txt", run.stdout)
        self.assertFalse(os.path.exists(os.path.join(self.game, "android")))

    def test_a_bundle_that_is_not_right_for_16_kb_pages_or_hides_from_phones_fails(self):
        for made, why in (
                (dict(lib=library((LOAD, 0, 0x1000, 0x1000))), "libgodot_android.so"),
                (dict(page="PAGE_ALIGNMENT_4K"), "not aligned for 16 KB pages"),
                (dict(wifi="true"), "android.hardware.wifi")):
            run = self.build("Android-AAB", "build/x.aab", STANDIN_BUILD=self.bundle(**made))
            self.assertEqual(run.returncode, 1, run.stdout)
            self.assertIn(why, run.stdout)
            self.assertNotIn("add its line", run.stdout)

    def test_without_bundletool_or_what_gradle_needs_nothing_is_built(self):
        os.remove(self.jar)
        shutil.rmtree(os.path.join(self.sdk, "platforms"))
        run = self.build("Android-AAB", "build/x.aab", STANDIN_BUILD=self.bundle())
        self.assertEqual(run.returncode, 1, run.stdout)
        self.assertIn("bundletool", run.stdout)
        self.assertIn("platforms;android-36", run.stdout)
        self.assertEqual(self.calls(), [])
        os.remove(os.path.join(self.templates, "android_source.zip"))
        self.assertIn("android_source.zip", self.build("Android-AAB", "build/x.aab").stdout)
        self.assertEqual(self.calls(), [])


class Libraries(Folder):
    def check(self, libs, name="x.apk"):
        path = os.path.join(self.top, name)
        with zipfile.ZipFile(path, "w", zipfile.ZIP_DEFLATED) as z:
            for at, data in libs.items():
                z.writestr(at, data)
        run = subprocess.run([sys.executable, "-B", os.path.join(self.game, "tools", "qa", "check_libs.py"), path],
                             stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True)
        return run.returncode, run.stdout

    def test_the_four_examples_of_the_android_page(self):
        """developer.android.com/guide/practices/page-sizes, "Check the RELRO security flag"."""
        code = (LOAD, 0, 0xCFAF0, PAGE16)
        for good, segments in (
                (False, (code, (LOAD, 0xDFAF0, 0x4510, PAGE16), (RELRO, 0xDFAF0, 0x1510, 1))),
                (True, (code, (LOAD, 0xDFAF0, 0x3510, PAGE16), (RELRO, 0xDFAF0, 0x510, 1))),
                (True, ((LOAD, 0, 0x680, PAGE16), (LOAD, 0x4680, 0x1D8, PAGE16))),
                (True, ((LOAD, 0, 0x680, PAGE16), (LOAD, 0x4680, 0x980, PAGE16), (RELRO, 0x4680, 0x980, 1)))):
            status, out = self.check({"lib/arm64-v8a/libx.so": library(*segments)})
            self.assertEqual(status, 0 if good else 1, out)
            if not good:
                self.assertIn("lib/arm64-v8a/libx.so", out)

    def test_every_64_bit_library_counts_and_no_other_file(self):
        old = library((LOAD, 0, 0x680, PAGE16), (LOAD, 0x2680, 0x1D8, 0x1000))
        self.assertEqual(self.check({"lib/arm64-v8a/liba.so": GOOD_LIB, "lib/armeabi-v7a/libb.so": old, "assets/libc.so": old})[0], 0)
        for at in ("lib/arm64-v8a/libb.so", "lib/x86_64/libb.so", "base/lib/arm64-v8a/libb.so"):
            status, out = self.check({"lib/arm64-v8a/liba.so": GOOD_LIB, at: old})
            self.assertEqual(status, 1)
            self.assertIn(at, out)
            self.assertNotIn("liba.so", out)
        for broken in (b"", b"not a library", GOOD_LIB[:100], b"\x7fELF\x01" + GOOD_LIB[5:], library()):
            self.assertEqual(self.check({"lib/arm64-v8a/liba.so": broken})[0], 1, broken[:8])
        self.assertIn("no 64-bit library", self.check({"lib/armeabi-v7a/libb.so": old})[1])


class GivenOut(unittest.TestCase):
    """The three lists of the versions that went out (tools/qa/release_codes.py): the real ones say the same, and a release
    is written into copies of them as on the day it goes out."""
    LISTS = ("tools/version_codes.txt", "server/diag/src/diag.js", "Unity/Assets/WolfArena/Scripts/Core/BuildInfo.cs")

    def setUp(self):
        self.game = tempfile.mkdtemp(prefix="release_codes.")
        self.addCleanup(shutil.rmtree, self.game, True)
        for path in self.LISTS:
            os.makedirs(os.path.dirname(self.at(path)), exist_ok=True)
            shutil.copy(os.path.join(GAME, path), self.at(path))
        with open(os.path.join(GAME, "export_presets.cfg"), encoding="utf-8") as f:
            self.presets = int(re.search(r"^version/code=(\d+)$", f.read(), re.M).group(1))
        status, out = self.tool()
        self.assertEqual(status, 0, out)
        m = re.search(r"the next free code is (\d+); a version name above (\d+)\.(\d+)", out)
        self.next, self.name = int(m[1]), "%s.%d.0" % (m[2], int(m[3]) + 1)

    def at(self, path):
        return os.path.join(self.game, path)

    def read(self, path, game=None):
        with open(os.path.join(game or self.game, path), encoding="utf-8") as f:
            return f.read()

    def write(self, path, text):
        with open(self.at(path), "w", encoding="utf-8") as f:
            f.write(text)

    def tool(self, *args, game=None):
        run = subprocess.run([sys.executable, "-B", os.path.join(HERE, "release_codes.py"), "--game", game or self.game, *map(str, args)],
                             stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True)
        return run.returncode, run.stdout

    def add(self, code, name, date="2027-01-02"):
        status, out = self.tool("add", code, name, date)
        self.assertEqual(status, 0, out)
        return out

    def test_the_three_lists_are_the_same(self):
        status, out = self.tool(game=GAME)
        self.assertEqual(status, 0, out)
        # (the Godot game's presets hold the newest version of its own: no other build has its code)
        self.assertLess(self.presets, self.next)

    def test_a_release_is_written_into_all_three_and_the_next_build_goes_above_it(self):
        code, name = self.next, self.name
        out = self.add(code, name)
        for path in self.LISTS:
            self.assertIn(path, out)
        self.assertIn("deploy the crash server", out)
        self.assertEqual(self.tool()[0], 0)
        self.assertIn("\n%d %s 2027-01-02\n" % (code, name), self.read(self.LISTS[0]))
        self.assertIn("\nconst NEWEST = %d;\n" % code, self.read(self.LISTS[1]))
        self.assertIn('\n            new ShippedVersion("%s", %d),\n        };' % (name, code), self.read(self.LISTS[2]))
        # each code below it that nobody got has its line, so no build of the Godot game takes it either
        listed = {int(c): n for c, n in re.findall(r"(?m)^(\d+) ([^ ]+) ", self.read(self.LISTS[0]))}
        self.assertEqual(list(listed), list(range(code, min(listed) - 1, -1)))
        before = {int(c): n for c, n in re.findall(r"(?m)^(\d+) ([^ ]+) ", self.read(self.LISTS[0], GAME))}
        self.assertEqual(listed, {**before, **{c: "skipped" for c in range(max(before) + 1, code)}, code: name})
        # twice: nothing to do
        before = [self.read(path) for path in self.LISTS]
        self.assertIn("nothing to do", self.add(code, name))
        self.assertEqual([self.read(path) for path in self.LISTS], before)
        # what the release build asks (Unity/Tools/build_apk.sh): this code and this name never again (as "add" itself), the
        # next ones are free
        major = "%d.0" % (int(name.split(".")[0]) + 1)
        for number, called, wants in ((code, major, 1), (code + 1, name, 1), (code + 1, major, 0)):
            script = 'source "$1/Unity/Tools/build_apk.sh"; set +e; release_version_problem "$2" "$3" "$4"'
            run = subprocess.run(["bash", "-c", script, "-", GAME, str(number), called, self.at(self.LISTS[2])],
                                 stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True)
            self.assertEqual(run.returncode, wants, (number, called, run.stdout))
        self.assertEqual(self.tool("add", code + 1, name)[0], 2)
        # and the second release goes above the first (two codes later: the one between is skipped)
        self.assertIn("%d %s 2027-01-02; %d skipped 2027-01-02" % (code + 2, major, code + 1), self.add(code + 2, major))
        self.assertIn('", %d),\n            new ShippedVersion("%s", %d),\n        };' % (code, major, code + 2), self.read(self.LISTS[2]))
        self.assertIn("the next free code is %d; a version name above %s" % (code + 3, major), self.tool()[1])

    def test_it_says_which_list_is_behind_and_the_one_command_ends_it(self):
        code, name = self.next, self.name
        before = {path: self.read(path) for path in self.LISTS}
        self.add(code, name)
        full = {path: self.read(path) for path in self.LISTS}
        for path in self.LISTS:
            self.write(path, before[path])
            status, out = self.tool()
            self.assertEqual(status, 1, out)
            self.assertIn("%s is behind: " % path, out)
            for other in self.LISTS:
                if other != path:
                    self.assertNotIn("%s is behind" % other, out)
            self.assertIn("release_codes.py add %d %s\n" % (code, name), out)
            self.add(code, name)
            self.assertEqual({p: self.read(p) for p in self.LISTS}, full)
        # the crash server's number alone went up: both others are behind it
        for path in (self.LISTS[0], self.LISTS[2]):
            self.write(path, before[path])
        status, out = self.tool()
        self.assertEqual((status, out.count("is behind: ")), (1, 2), out)
        # a line for each code, once, the newest first; one name for a code
        self.add(code, name)
        listed = full[self.LISTS[0]]
        for wrong, why in (
                (listed.replace("\n%d %s " % (code, name), "\n%d 0.9 " % code), "do not say the same"),
                (re.sub(r"(?m)^%d .*\n" % (code - 2), "", listed), "says nothing of %d" % (code - 2)),
                (listed + "%d %s 2027-01-02\n" % (code, name), "each code once"),
                (listed + "7 1.2.3\n", "no line of it: 7 1.2.3")):
            self.assertNotEqual(wrong, listed)
            self.write(self.LISTS[0], wrong)
            status, out = self.tool()
            self.assertEqual(status, 1, out)
            self.assertIn(why, out)

    def test_what_cannot_be_a_release_is_written_nowhere(self):
        code, name = self.next, self.name
        self.add(code + 1, name)
        before = [self.read(path) for path in self.LISTS]
        lower, higher = "0.9.0", "%d.0.0" % (int(name.split(".")[0]) + 1)
        for args, why in (
                ((code + 1, higher), "two builds never share a code"),
                ((code, higher), "written down as skipped"),
                ((1, higher), "two builds never share a code"), ((2, higher), "below %d, the next free one" % (code + 2)),
                ((code + 2, name), "went out with the code %d" % (code + 1)),
                ((code + 2, lower), "is lower than %s" % name),
                ((1001, higher), "the test builds'"),
                ((code + 2, higher + "-unity.1"), "is not 2 to 4 numbers"), ((code + 2, "1.2000"), "is not 2 to 4 numbers"),
                (("0%d" % (code + 2), higher), "is not a plain number"),
                ((code + 2, higher, "2.1.2027"), "is not YYYY-MM-DD")):
            status, out = self.tool("add", *args)
            self.assertEqual(status, 2, (args, out))
            self.assertIn(why, out)
            self.assertIn("nothing written", out)
            self.assertEqual([self.read(path) for path in self.LISTS], before, args)
        for args in (("add",), ("add", code + 2), ("write", code + 2, higher), ("add", code + 2, higher, "2027-01-02", "x")):
            self.assertEqual(self.tool(*args)[0], 2, args)
        self.assertEqual([self.read(path) for path in self.LISTS], before)


class Identity(unittest.TestCase):
    """The release's package and certificate (tools/release_identity.txt, tools/qa/release_identity.py): the real tree says
    the same everywhere, and the one switch writes new ones into every place, in a copy, as on the day of a new name."""
    CERT = hashlib.sha256(b"a stand-in").hexdigest()
    BUILD = "Unity/Tools/build_apk.sh"

    def setUp(self):
        self.game = tempfile.mkdtemp(prefix="release_identity.")
        self.addCleanup(shutil.rmtree, self.game, True)
        self.files = [release_identity.IDENTITY, *(place[0] for place in release_identity.PLACES), *release_identity.TESTS]
        for path in (*self.files, self.BUILD):
            os.makedirs(os.path.dirname(self.at(path)), exist_ok=True)
            shutil.copy(os.path.join(GAME, path), self.at(path))
        self.now = release_identity.identity(self.game)
        self.new = self.now["package"] + "9"   # (another one, whatever the release's is)

    def at(self, path):
        return os.path.join(self.game, path)

    def read(self, path):
        with open(self.at(path), encoding="utf-8", newline="") as f:
            return f.read()

    def write(self, path, text):
        with open(self.at(path), "w", encoding="utf-8", newline="") as f:
            f.write(text)

    def everything(self):
        return {path: self.read(path) for path in self.files}

    def tool(self, *args, game=None):
        run = subprocess.run([sys.executable, "-B", os.path.join(HERE, "release_identity.py"), "--game", game or self.game, *args],
                             stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True)
        return run.returncode, run.stdout

    def test_every_place_says_the_same(self):
        status, out = self.tool(game=GAME)
        self.assertEqual(status, 0, out)

    def test_it_says_which_place_is_not_in_step_and_the_one_command_ends_it(self):
        before = self.everything()
        for path, kind, form in release_identity.PLACES:
            older = "com.example.older" if kind == "package" else "0" * 64
            m = re.search(form, before[path])
            self.write(path, before[path][:m.start(1)] + older + before[path][m.end(1):])
            status, out = self.tool()
            self.assertEqual(status, 1, out)
            self.assertIn("%s is not in step: its %s is %s, the release's is %s " % (path, kind, older, self.now[kind]), out)
            self.assertEqual(out.count("not in step"), 1, out)
            command = re.search(r"-> python3 LoneWolfArena/tools/qa/release_identity\.py (switch \S+ \S+)\n", out)[1]
            status, out = self.tool(*command.split())
            self.assertEqual(status, 0, out)
            self.assertEqual(self.everything(), before, path)
        for path, kind, _form in release_identity.PLACES:
            self.write(path, "nothing of it\n")
            status, out = self.tool()
            self.assertEqual(status, 1, out)
            self.assertIn("%s does not say the release's %s" % (path, kind), out)
            self.write(path, before[path])
        self.assertEqual(self.tool()[0], 0)

    def test_the_one_switch_writes_a_new_package_and_certificate_everywhere(self):
        before = self.everything()
        shown = ":".join(self.CERT[i:i + 2] for i in range(0, 64, 2)).upper()   # (as keytool shows one)
        status, out = self.tool("switch", self.new, shown)
        self.assertEqual(status, 0, out)
        for path in self.files:
            self.assertIn("wrote " + path, out)
        for left in ("the owner's key", "install_uwrun.sh", "deploy the download page", "still name " + self.now["package"]):
            self.assertIn(left, out)
        status, out = self.tool()
        self.assertEqual((status, out), (0, "release_identity: every place says the same: package %s, certificate %s\n" % (self.new, self.CERT)))
        for path, kind, form in release_identity.PLACES:
            self.assertEqual(set(re.findall(form, self.read(path))), {self.new if kind == "package" else self.CERT}, path)
        # the tests that hold the package's name say the new one, in their regular expressions too; the test apps keep theirs
        for path in release_identity.TESTS:
            text = self.read(path)
            self.assertIn(self.new, text)
            self.assertEqual(release_identity.renamed(text, self.now["package"], "x"), text, path)
            self.assertEqual(text.count("arena.unity"), before[path].count("arena.unity"), path)
        self.assertIn("not the game \\(%s\\)" % self.new.replace(".", "\\."), self.read("server/dl/test/pack.test.mjs"))
        # what the release build takes from now on
        script = 'source "$1"; release_identity certificate "$IDENTITY"; echo "$RELEASE_PACKAGE"'
        run = subprocess.run(["bash", "-c", script, "-", self.at(self.BUILD)], stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True)
        self.assertEqual(run.stdout, "%s\n%s\n" % (self.CERT, self.new))
        # twice: nothing to do; and back
        self.assertIn("nothing: every place says so already", self.tool("switch", self.new, self.CERT)[1])
        self.assertEqual(self.tool("switch", self.now["package"], self.now["certificate"])[0], 0)
        self.assertEqual(self.everything(), before)

    def test_what_cannot_be_the_releases_is_written_nowhere(self):
        before = self.everything()
        for args, why in (
                (("com.lonewolf.arena.unity", self.CERT), "cannot be the release's package"),
                (("com.lonewolf.arena.unity.goldens", self.CERT), "cannot be the release's package"),
                (("com.lonewolf.arena.world", self.CERT), "cannot be the release's package"),
                (("game", self.CERT), "cannot be the release's package"), (("Com.Example.Game", self.CERT), "cannot be the release's package"),
                (("com.example.2game", self.CERT), "cannot be the release's package"), (("com.example.game ", self.CERT), "cannot be the release's package"),
                ((self.new, self.CERT[:62]), "not the SHA-256 of a certificate"), ((self.new, "g" * 64), "not the SHA-256 of a certificate")):
            status, out = self.tool("switch", *args)
            self.assertEqual(status, 2, (args, out))
            self.assertIn(why, out)
            self.assertEqual(self.everything(), before, args)
        for args in (("switch",), ("switch", self.new), ("switch", self.new, self.CERT, "x"), ("to", self.new, self.CERT)):
            self.assertEqual(self.tool(*args)[0], 2, args)
        self.assertEqual(self.everything(), before)


if __name__ == "__main__":
    unittest.main()
