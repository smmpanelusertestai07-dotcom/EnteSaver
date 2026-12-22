#!/usr/bin/env python3
"""Tests of what must stop a release build (tools/build_apk.sh) and of tools/save_secret.sh, without
Godot, an Android SDK or a key: the real scripts run in a copy of their folder, with stand-ins for
godot and keytool that write down how they were called. Run by tools/qa/run_checks.sh (step release).

  python3 tools/qa/test_release_tools.py
"""
import hashlib
import os
import secrets
import shutil
import subprocess
import sys
import tempfile
import unittest
import zipfile

sys.dont_write_bytecode = True
HERE = os.path.dirname(os.path.abspath(__file__))
GAME = os.path.normpath(os.path.join(HERE, "..", ".."))
SIGNER = ":".join(["AB"] * 32)

GODOT = """#!/usr/bin/env bash
# A stand-in for godot: says how it was called; the export makes the file it was asked for.
echo "godot $*" >> "$STANDIN_LOG"
while [ $# -gt 0 ]; do
  if [ "$1" = --export-release ]; then exit "${STANDIN_EXPORT:-9}"; fi
  shift
done
"""
KEYTOOL = """#!/usr/bin/env bash
echo "keytool $1" >> "$STANDIN_LOG"
[ "$1" != -genkeypair ] || { while [ "$1" != -keystore ]; do shift; done; echo key > "$2"; }
echo "         SHA256: %s"
""" % SIGNER


def digest(secret):
    return hashlib.sha256(secret.encode("ascii")).hexdigest()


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
        self.home = os.path.join(self.top, "home")
        self.sdk = os.path.join(self.top, "sdk")
        self.write(os.path.join(self.home, ".config", "godot", "editor_settings-4.7.tres"),
                   '[resource]\nexport/android/android_sdk_path = "%s"\n' % self.sdk)

    def write(self, path, text):
        os.makedirs(os.path.dirname(path), exist_ok=True)
        with open(path, "w", encoding="utf-8") as f:
            f.write(text)

    def program(self, name, text):
        path = os.path.join(self.bin, name)
        self.write(path, text)
        os.chmod(path, 0o755)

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
        for wrong in (secrets.token_hex(24), self.secret[:40]):
            self.write(os.path.join(self.keys, "save_secret"), wrong)
            self.assertStopsEarly(self.build(), "is NOT the one")
            self.assertStopsEarly(self.build("Android-AAB", "build/x.aab"), "is NOT the one")

    def test_a_game_with_players_never_gets_a_new_key_or_a_new_secret(self):
        self.record()
        os.remove(os.path.join(self.keys, "save_secret"))
        self.assertStopsEarly(self.build(LW_NEW_SAVE_SECRET="1"), "has players")
        self.assertFalse(os.path.exists(os.path.join(self.keys, "save_secret")))
        none = dict(LW_KEYSTORE=None, LW_KEY_ALIAS=None, LW_KEY_PASS=None)
        self.assertStopsEarly(self.build(LW_NEW_KEY="1", **none), "has players")
        self.assertEqual(os.listdir(os.path.join(self.home, ".lonewolf")), [])
        self.assertEqual(self.calls("keytool"), ["keytool -list"])
        # a brand-new game: the key and the secret are made, and their hash is recorded before a build goes on
        os.remove(self.recorded)
        self.assertStopsEarly(self.build(LW_NEW_KEY="1", **none), "tools/save_secret.sh record")
        self.assertEqual(sorted(os.listdir(os.path.join(self.home, ".lonewolf"))), ["release.keystore", "release.pass", "save_secret"])
        self.assertEqual(self.run_tool("tools/save_secret.sh", "record").returncode, 0)
        self.assertEqual(self.build(**none).returncode, 9)


if __name__ == "__main__":
    unittest.main()
