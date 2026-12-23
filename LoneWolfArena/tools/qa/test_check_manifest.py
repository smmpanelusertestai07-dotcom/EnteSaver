#!/usr/bin/env python3
"""Tests of tools/qa/check_manifest.py (on sample aapt2 dumps, as aapt2 4.x prints them) and of
tools/apk_backup_rules.py (its rule files; with the engine's Android export template and aapt2 at
hand, the whole patch of an APK, read back by aapt2). Run by tools/qa/run_checks.sh (step manifest).

  python3 tools/qa/test_check_manifest.py      LW_ANDROID_TEMPLATE=<android_release.apk> names the template
"""
import glob
import os
import re
import subprocess
import sys
import tempfile
import unittest
import xml.etree.ElementTree as ET
import zipfile

sys.dont_write_bytecode = True
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path[:0] = [HERE, os.path.join(HERE, "..")]
import apk_backup_rules as rules  # noqa: E402
import apk_config_changes  # noqa: E402
import check_manifest as cm  # noqa: E402

NS = "http://schemas.android.com/apk/res/android"
SIX = ["android.permission.ACCESS_NETWORK_STATE", "android.permission.ACCESS_WIFI_STATE",
       "android.permission.CHANGE_WIFI_MULTICAST_STATE", "android.permission.INTERNET",
       "android.permission.RECORD_AUDIO", "android.permission.VIBRATE"]

# The exported 1.14.1 APK's manifest after tools/apk_config_changes.sh, shortened (aapt2 dump xmltree).
MANIFEST = """N: android=http://schemas.android.com/apk/res/android (line=2)
  E: manifest (line=2)
    A: http://schemas.android.com/apk/res/android:versionCode(0x0101021b)=32
    A: http://schemas.android.com/apk/res/android:versionName(0x0101021c)="1.14.1" (Raw: "1.14.1")
    A: package="com.lonewolf.arena" (Raw: "com.lonewolf.arena")
    A: platformBuildVersionCode=36
      E: uses-sdk (line=8)
        A: http://schemas.android.com/apk/res/android:minSdkVersion(0x0101020c)=24
        A: http://schemas.android.com/apk/res/android:targetSdkVersion(0x01010270)=36
      E: application (line=22)
        A: http://schemas.android.com/apk/res/android:label(0x01010001)=@0x7f0b0008
        A: http://schemas.android.com/apk/res/android:icon(0x01010002)=@0x7f0a0000
        A: http://schemas.android.com/apk/res/android:allowBackup(0x01010280)=false
        A: http://schemas.android.com/apk/res/android:isGame(0x010103f4)=true
        A: http://schemas.android.com/apk/res/android:extractNativeLibs(0x010104ea)=true
        A: http://schemas.android.com/apk/res/android:fullBackupContent(0x010104eb)=@0x7f0e0001
        A: http://schemas.android.com/apk/res/android:appCategory(0x01010545)=0
        A: http://schemas.android.com/apk/res/android:hasFragileUserData(0x0101059a)=false
        A: http://schemas.android.com/apk/res/android:requestLegacyExternalStorage(0x01010603)=false
        A: http://schemas.android.com/apk/res/android:dataExtractionRules(0x0101063e)=@0x7f0e0002
          E: activity (line=36)
            A: http://schemas.android.com/apk/res/android:name(0x01010003)="com.godot.game.GodotApp" (Raw: "com.godot.game.GodotApp")
            A: http://schemas.android.com/apk/res/android:exported(0x01010010)=false
            A: http://schemas.android.com/apk/res/android:configChanges(0x0101001f)=0x5000ffff
          E: activity-alias (line=60)
            A: http://schemas.android.com/apk/res/android:name(0x01010003)="com.godot.game.GodotAppLauncher" (Raw: "com.godot.game.GodotAppLauncher")
            A: http://schemas.android.com/apk/res/android:exported(0x01010010)=true
              E: intent-filter (line=64)
                  E: action (line=65)
                    A: http://schemas.android.com/apk/res/android:name(0x01010003)="android.intent.action.MAIN" (Raw: "android.intent.action.MAIN")
                  E: category (line=66)
                    A: http://schemas.android.com/apk/res/android:name(0x01010003)="android.intent.category.LAUNCHER" (Raw: "android.intent.category.LAUNCHER")
          E: receiver (line=89)
            A: http://schemas.android.com/apk/res/android:name(0x01010003)="androidx.profileinstaller.ProfileInstallReceiver" (Raw: "androidx.profileinstaller.ProfileInstallReceiver")
            A: http://schemas.android.com/apk/res/android:permission(0x01010006)="android.permission.DUMP" (Raw: "android.permission.DUMP")
            A: http://schemas.android.com/apk/res/android:exported(0x01010010)=true
              E: intent-filter (line=95)
                  E: action (line=96)
                    A: http://schemas.android.com/apk/res/android:name(0x01010003)="androidx.profileinstaller.action.INSTALL_PROFILE" (Raw: "androidx.profileinstaller.action.INSTALL_PROFILE")
""" + "".join("""      E: uses-permission (line=0)
        A: http://schemas.android.com/apk/res/android:name(0x01010003)="%s" (Raw: "%s")
""" % (p, p) for p in SIX)

RESOURCES = """Binary APK
Package name=com.godot.game id=7f
  type mipmap id=0a entryCount=5
    resource 0x7f0a0000 mipmap/icon
      () (file) res/mipmap/icon.webp
      (mdpi) (file) res/mipmap-mdpi-v4/icon.webp
  type xml id=0e entryCount=3
    resource 0x7f0e0000 xml/godot_provider_paths
      () (file) res/xml/godot_provider_paths.xml type=XML
    resource 0x7f0e0001 xml/wa_backup_rules
      () (file) res/xml/wa_backup_rules.xml type=XML
    resource 0x7f0e0002 xml/wa_data_extraction_rules
      () (file) res/xml/wa_data_extraction_rules.xml type=XML
"""

# The App Bundle's merged manifest as bundletool prints it, shortened.
BUNDLE = """<manifest xmlns:android="http://schemas.android.com/apk/res/android" android:versionCode="32"
    android:versionName="1.14.1" package="com.lonewolf.arena">
  <uses-sdk android:minSdkVersion="24" android:targetSdkVersion="36"/>
  %s
  <permission android:name="com.lonewolf.arena.DYNAMIC_RECEIVER_NOT_EXPORTED_PERMISSION" android:protectionLevel="signature"/>
  <uses-permission android:name="com.lonewolf.arena.DYNAMIC_RECEIVER_NOT_EXPORTED_PERMISSION"/>
  <application android:label="@string/godot_project_name_string" android:allowBackup="false"
      android:fullBackupContent="@xml/wa_backup_rules" android:dataExtractionRules="@xml/wa_data_extraction_rules"/>
</manifest>
""" % "\n  ".join('<uses-permission android:name="%s"/>' % p for p in SIX)


def rule_dump(root, sections, domains=rules.DOMAINS, include=False):
    """A rule file as aapt2 dump xmltree prints it."""
    lines, line = ["E: %s (line=3)" % root], 4
    for section in sections:
        pad = "    "
        if section:
            lines.append("    E: %s (line=%d)" % (section, line))
            line += 1
            pad = "        "
        for domain in domains:
            lines += ['%sE: exclude (line=%d)' % (pad, line),
                      '%s  A: domain="%s" (Raw: "%s")' % (pad, domain, domain),
                      '%s  A: path="." (Raw: ".")' % pad]
            line += 1
        if include:
            lines += ['%sE: include (line=%d)' % (pad, line), '%s  A: domain="file" (Raw: "file")' % pad,
                      '%s  A: path="." (Raw: ".")' % pad]
    return "\n".join(lines) + "\n"


def problems(text):
    return cm.manifest_problems(cm.parse_dump(text), SIX)


class ManifestCheck(unittest.TestCase):
    def test_release_manifest_passes(self):
        self.assertEqual(problems(MANIFEST), [])
        app = cm.application(cm.parse_dump(MANIFEST))
        self.assertEqual(app["android:fullBackupContent"], "@0x7f0e0001")
        self.assertEqual(app["android:allowBackup"], "false")

    def test_an_added_permission_fails(self):
        for extra in ("android.permission.ACCESS_FINE_LOCATION", "android.permission.CAMERA",
                      "com.other.app.DYNAMIC_RECEIVER_NOT_EXPORTED_PERMISSION"):
            bad = MANIFEST + ('      E: uses-permission (line=0)\n        A: %s:name(0x01010003)="%s" (Raw: "%s")\n'
                              % (NS, extra, extra))
            found = problems(bad)
            self.assertEqual(len(found), 1, found)
            self.assertIn(extra, found[0])
        bad = MANIFEST.replace("android.permission.VIBRATE", "android.permission.READ_CONTACTS")
        self.assertEqual(len(problems(bad)), 1)

    def test_sdk23_permissions_count_too(self):
        bad = MANIFEST + ('      E: uses-permission-sdk-23 (line=0)\n        A: %s:name(0x01010003)="%s" (Raw: "%s")\n'
                          % (NS, "android.permission.BLUETOOTH_SCAN", "android.permission.BLUETOOTH_SCAN"))
        self.assertEqual(len(problems(bad)), 1)

    def test_a_component_permission_is_not_asked_for(self):
        # The receiver's android:permission="android.permission.DUMP" guards it; the app does not ask for DUMP.
        self.assertNotIn("DUMP", " ".join(problems(MANIFEST)))

    def test_debuggable_fails(self):
        bad = MANIFEST.replace("allowBackup(0x01010280)=false\n",
                               "allowBackup(0x01010280)=false\n        A: %s:debuggable(0x0101000f)=true\n" % NS)
        self.assertEqual(len(problems(bad)), 1)
        self.assertIn("debuggable", problems(bad)[0])

    def test_backup_allowed_or_unset_fails(self):
        self.assertEqual(len(problems(MANIFEST.replace("allowBackup(0x01010280)=false", "allowBackup(0x01010280)=true"))), 1)
        unset = "\n".join(line for line in MANIFEST.splitlines() if "allowBackup" not in line) + "\n"
        self.assertEqual(len(problems(unset)), 1)
        self.assertIn("missing", problems(unset)[0])

    def test_missing_rules_fail(self):
        for attr in ("fullBackupContent", "dataExtractionRules"):
            bad = "\n".join(line for line in MANIFEST.splitlines() if attr not in line) + "\n"
            found = problems(bad)
            self.assertEqual(len(found), 1, found)
            self.assertIn(attr, found[0])

    def test_rule_files(self):
        self.assertEqual(cm.resource_files(RESOURCES)["@0x7f0e0002"], "res/xml/wa_data_extraction_rules.xml")
        self.assertNotIn("@0x7f0a0000", cm.resource_files(RESOURCES))
        for _attr, root, sections in cm.RULE_FILES:
            self.assertEqual(cm.rules_problems(cm.parse_dump(rule_dump(root, sections)), root, sections, "f"), [])
            for bad in (rule_dump(root, sections, rules.DOMAINS[:-1]), rule_dump(root, sections, include=True),
                        rule_dump(root, sections[:-1] or ("",), rules.DOMAINS)):
                if bad == rule_dump(root, sections):
                    continue
                self.assertTrue(cm.rules_problems(cm.parse_dump(bad), root, sections, "f"), bad)
        # The extraction rules need the device transfer too: allowBackup="false" alone leaves it open.
        cloud_only = rule_dump("data-extraction-rules", ("cloud-backup",))
        found = cm.rules_problems(cm.parse_dump(cloud_only), "data-extraction-rules",
                                  ("cloud-backup", "device-transfer"), "f")
        self.assertEqual(len(found), 1)
        self.assertIn("device-transfer", found[0])
        wrong_root = rule_dump("full-backup-content", ("",))
        self.assertTrue(cm.rules_problems(cm.parse_dump(wrong_root), "data-extraction-rules",
                                          ("cloud-backup", "device-transfer"), "f"))

    def test_the_transfer_to_another_kind_of_phone_lets_nothing_out_and_is_not_opted_in_to(self):
        """Android 16 QPR2: <cross-platform-transfer>; its <platform-specific-params> is what opts an app in."""
        root, sections = "data-extraction-rules", ("cloud-backup", "device-transfer", "cross-platform-transfer")
        self.assertIn((root, sections), [(r, s) for _a, r, s in cm.RULE_FILES])
        good = rule_dump(root, sections)
        self.assertEqual(cm.rules_problems(cm.parse_dump(good), root, sections, "f"), [])
        found = cm.rules_problems(cm.parse_dump(rule_dump(root, sections[:2])), root, sections, "f")
        self.assertEqual(len(found), 1)
        self.assertIn("cross-platform-transfer", found[0])
        opted = good + '        E: platform-specific-params (line=90)\n          A: bundleId="x" (Raw: "x")\n'
        found = cm.rules_problems(cm.parse_dump(opted), root, sections, "f")
        self.assertEqual(len(found), 1)
        self.assertIn("platform-specific-params", found[0])

    def test_no_clear_text(self):
        self.assertEqual(problems(MANIFEST.replace("isGame(0x010103f4)=true", "usesCleartextTraffic(0x010104ec)=false")), [])
        found = problems(MANIFEST.replace("isGame(0x010103f4)=true", "usesCleartextTraffic(0x010104ec)=true"))
        self.assertEqual(len(found), 1, found)
        self.assertIn("clear text", found[0])

        def config(base='cleartextTrafficPermitted="false"', trusts="system", more=""):
            return cm.network_problems(cm.parse_text(
                '<network-security-config><base-config %s><trust-anchors><certificates src="%s"/></trust-anchors>'
                '</base-config>%s</network-security-config>' % (base, trusts, more)), "f")
        self.assertEqual(config(), [])
        self.assertEqual(config(base=""), [], "not said: no clear text, from target SDK 28 on")
        self.assertEqual(config(more='<debug-overrides><trust-anchors><certificates src="user"/></trust-anchors></debug-overrides>'), [],
                         "for a debuggable app alone, which no release is")
        self.assertIn("clear text", config(base='cleartextTrafficPermitted="true"')[0])
        self.assertIn("user", config(trusts="user")[0])
        self.assertEqual(len(config(trusts="@raw/proxy")), 1)
        inner = '<domain-config><domain>a.example</domain><domain-config cleartextTrafficPermitted="true"><domain>b.a.example</domain></domain-config></domain-config>'
        self.assertIn("clear text", config(more=inner)[0])
        self.assertTrue(cm.network_problems(cm.parse_text("<other/>"), "f"))

    def test_only_the_launcher_or_what_a_permission_guards_is_open_to_other_apps(self):
        def with_component(tag, *lines, filters=""):
            return MANIFEST.replace("          E: receiver (line=89)\n", "          E: %s (line=80)\n" % tag + "".join(
                "            A: %s:%s\n" % (NS, line) for line in ('name(0x01010003)="com.example.Open" (Raw: "com.example.Open")',) + lines)
                + filters + "          E: receiver (line=89)\n")
        view = ('              E: intent-filter (line=81)\n                  E: action (line=82)\n'
                '                    A: %s:name(0x01010003)="android.intent.action.VIEW" (Raw: "android.intent.action.VIEW")\n' % NS)
        exported, guard = "exported(0x01010010)=true", 'permission(0x01010006)="android.permission.DUMP" (Raw: "android.permission.DUMP")'
        for tag in ("activity", "activity-alias", "service", "receiver", "provider"):
            self.assertEqual(problems(with_component(tag)), [], tag)
            self.assertEqual(problems(with_component(tag, exported, guard)), [], tag)
            for text in (with_component(tag, exported), with_component(tag, exported, filters=view), with_component(tag, filters=view)):
                found = problems(text)
                self.assertEqual(len(found), 1, (tag, found))
                self.assertIn("com.example.Open", found[0])
        self.assertEqual(len(problems(MANIFEST.replace("android.intent.category.LAUNCHER", "android.intent.category.DEFAULT"))), 1)

    def test_an_older_target_fails(self):
        for older in ("35", "0x00000021"):
            found = problems(MANIFEST.replace("targetSdkVersion(0x01010270)=36", "targetSdkVersion(0x01010270)=" + older))
            self.assertEqual(len(found), 1, found)
            self.assertIn("targets SDK", found[0])

    def test_bundle_manifest(self):
        self.assertEqual(cm.manifest_problems(cm.parse_text(BUNDLE), SIX), [])
        undeclared = BUNDLE.replace('android:protectionLevel="signature"', 'android:protectionLevel="normal"')
        self.assertEqual(len(cm.manifest_problems(cm.parse_text(undeclared), SIX)), 1)
        located = BUNDLE.replace("</application>", "").replace(
            "<application", '<uses-permission android:name="android.permission.ACCESS_COARSE_LOCATION"/>\n  <application')
        self.assertEqual(len(cm.manifest_problems(cm.parse_text(located), SIX)), 1)
        no_rules = BUNDLE.replace('android:dataExtractionRules="@xml/wa_data_extraction_rules"', "")
        self.assertEqual(len(cm.manifest_problems(cm.parse_text(no_rules), SIX)), 1)

    def test_target_37_needs_the_local_network_permission(self):
        # Android 17 (SDK 37): PLAY WITHOUT INTERNET finds and reaches the other phone only with
        # ACCESS_LOCAL_NETWORK. Today's target (36) passes without it.
        self.assertEqual(cm.target_sdk(cm.parse_dump(MANIFEST)), 36)
        self.assertEqual(problems(MANIFEST), [])
        target = "targetSdkVersion(0x01010270)="
        for value in ("37", "0x00000025", "38", '"CinnamonBun" (Raw: "CinnamonBun")'):
            bad = MANIFEST.replace(target + "36", target + value)
            found = problems(bad)
            self.assertEqual(len(found), 1, (value, found))
            self.assertIn(cm.LOCAL_NETWORK, found[0])
            self.assertIn("targets SDK", found[0])
        self.assertEqual(cm.target_sdk(cm.parse_dump(MANIFEST.replace(target + "36", target + "0x00000025"))), 37)
        asked = MANIFEST.replace(target + "36", target + "37") + (
            '      E: uses-permission (line=0)\n        A: %s:name(0x01010003)="%s" (Raw: "%s")\n'
            % (NS, cm.LOCAL_NETWORK, cm.LOCAL_NETWORK))
        self.assertEqual(cm.manifest_problems(cm.parse_dump(asked), SIX + [cm.LOCAL_NETWORK]), [])
        found = problems(asked)                     # asked for, but not in tools/permissions.txt (the owner's yes)
        self.assertEqual(len(found), 1, found)
        self.assertIn("tools/permissions.txt", found[0])
        self.assertNotIn("targets SDK", found[0])
        bundle = BUNDLE.replace('android:targetSdkVersion="36"', 'android:targetSdkVersion="37"')
        self.assertNotEqual(bundle, BUNDLE)
        found = cm.manifest_problems(cm.parse_text(bundle), SIX)
        self.assertEqual(len(found), 1, found)
        self.assertIn(cm.LOCAL_NETWORK, found[0])
        no_sdk = BUNDLE.replace('<uses-sdk android:minSdkVersion="24" android:targetSdkVersion="36"/>', "")
        self.assertIsNone(cm.target_sdk(cm.parse_text(no_sdk)))         # a Gradle source manifest: the build sets it
        self.assertEqual(cm.manifest_problems(cm.parse_text(no_sdk), SIX), [])

    def test_presets_target_37_needs_the_local_network_permission(self):
        with open(os.path.join(HERE, "..", "..", "export_presets.cfg"), encoding="utf-8") as f:
            text = f.read()
        allowed = cm.allowed_permissions()
        self.assertEqual(cm.presets_problems(text, allowed), [])          # the App Bundle's target_sdk="36"
        bumped = text.replace('gradle_build/target_sdk="36"', 'gradle_build/target_sdk="37"')
        self.assertNotEqual(bumped, text)
        found = cm.presets_problems(bumped, allowed)
        self.assertEqual(len(found), 1, found)
        self.assertIn(cm.LOCAL_NETWORK, found[0])
        self.assertIn("Android-AAB", found[0])
        asked = bumped.replace("permissions/custom_permissions=PackedStringArray()",
                               'permissions/custom_permissions=PackedStringArray("%s")' % cm.LOCAL_NETWORK)
        self.assertEqual(cm.presets_problems(asked, allowed + [cm.LOCAL_NETWORK]), [])

    def test_permissions_file(self):
        allowed = cm.allowed_permissions()
        self.assertEqual(len(allowed), len(set(allowed)))
        self.assertTrue(all(p.startswith("android.permission.") for p in allowed), allowed)
        self.assertEqual(sorted(allowed), SIX)

    def test_presets(self):
        with open(os.path.join(HERE, "..", "..", "export_presets.cfg"), encoding="utf-8") as f:
            text = f.read()
        allowed = cm.allowed_permissions()
        self.assertEqual(cm.presets_problems(text, allowed), [])
        presets = len(re.findall(r'^platform="Android"$', text, re.M))
        self.assertGreaterEqual(presets, 2)
        camera = text.replace("permissions/vibrate=true", "permissions/vibrate=true\npermissions/camera=true")
        self.assertEqual(len(cm.presets_problems(camera, allowed)), presets)
        custom = text.replace('permissions/custom_permissions=PackedStringArray()',
                              'permissions/custom_permissions=PackedStringArray("android.permission.READ_SMS")', 1)
        self.assertEqual(len(cm.presets_problems(custom, allowed)), 1)
        backup = text.replace("user_data_backup/allow=false", "user_data_backup/allow=true", 1)
        self.assertEqual(len(cm.presets_problems(backup, allowed)), 1)


class BackupRules(unittest.TestCase):
    def test_same_domains_everywhere(self):
        self.assertEqual(rules.DOMAINS, cm.DOMAINS)
        self.assertEqual([(a, n) for _rid, a, n in rules.ATTRS],
                         [("fullBackupContent", "wa_backup_rules"), ("dataExtractionRules", "wa_data_extraction_rules")])

    def test_text_rules(self):
        for _rid, _attr, name in rules.ATTRS:
            root = ET.fromstring(rules.rules_text(name).encode("utf-8"))
            tree = cm.parse_text(rules.rules_text(name))
            expected, sections = {"wa_backup_rules": cm.RULE_FILES[0][1:], "wa_data_extraction_rules": cm.RULE_FILES[1][1:]}[name]
            self.assertEqual(root.tag, expected)
            self.assertEqual(cm.rules_problems(tree, expected, sections, name), [])

    def test_compiled_rules_read_back(self):
        for _rid, _attr, name in rules.ATTRS:
            self.assertEqual(rules.rules_problems(rules.xml_tree(rules.rules_axml(name)), name), [])
        sections = rules.xml_tree(rules.rules_axml("wa_data_extraction_rules"))[2]
        self.assertEqual([(tag, {k: v[1] for k, v in attrs.items()}) for tag, attrs, _kids in sections],
                         [("cloud-backup", {}), ("device-transfer", {}), ("cross-platform-transfer", {"platform": "ios"})])
        self.assertNotEqual(rules.rules_problems(rules.xml_tree(rules.rules_axml("wa_backup_rules")),
                                                 "wa_data_extraction_rules"), [])

    def test_gradle_manifest(self):
        with tempfile.TemporaryDirectory() as tmp:
            os.makedirs(os.path.join(tmp, "src", "main"))
            path = os.path.join(tmp, "src", "main", "AndroidManifest.xml")
            with open(path, "w", encoding="utf-8") as f:
                f.write('<?xml version="1.0" encoding="utf-8"?>\n<manifest xmlns:android="%s"\n'
                        '    xmlns:tools="http://schemas.android.com/tools">\n    <application\n'
                        '        android:allowBackup="false"\n        tools:ignore="GoogleAppIndexingWarning" >\n'
                        '        <activity android:name=".GodotApp" />\n    </application>\n</manifest>\n' % NS)
            rules.patch_gradle(tmp)
            root = cm.parse_text(open(path, encoding="utf-8").read())
            app = cm.application(root)
            self.assertEqual(app["android:fullBackupContent"], "@xml/wa_backup_rules")
            self.assertEqual(app["android:dataExtractionRules"], "@xml/wa_data_extraction_rules")
            self.assertEqual(cm.manifest_problems(root, SIX), [])
            for _rid, _attr, name in rules.ATTRS:
                with open(os.path.join(tmp, "res", "xml", name + ".xml"), encoding="utf-8") as f:
                    self.assertEqual(f.read(), rules.rules_text(name))
            with self.assertRaises(ValueError):
                rules.patch_gradle(tmp)       # twice would hide a template that sets them itself


def _template():
    named = os.environ.get("LW_ANDROID_TEMPLATE")
    if named:
        return named
    found = []
    for base in (os.environ.get("XDG_DATA_HOME"), os.path.expanduser("~/.local/share")):
        if base:
            found += glob.glob(os.path.join(base, "godot", "export_templates", "*", "android_release.apk"))
    return max(found, key=lambda p: tuple(int(x) for x in re.findall(r"\d+", p.split(os.sep)[-2]))) if found else None


class PatchedTemplate(unittest.TestCase):
    """The engine's APK template patched as an export is, then read back by aapt2."""

    @classmethod
    def setUpClass(cls):
        cls.template = _template()
        try:
            cls.aapt2 = cm.find_aapt2()
        except RuntimeError:
            cls.aapt2 = None
        if not cls.template or not cls.aapt2:
            raise unittest.SkipTest("no Android export template or no aapt2 (CI has both)")
        cls.tmp = tempfile.TemporaryDirectory()
        cls.config = os.path.join(cls.tmp.name, "config.apk")
        cls.out = os.path.join(cls.tmp.name, "rules.apk")
        apk_config_changes.rewrite_apk(cls.template, cls.config)
        rules.patch_apk(cls.config, cls.out)

    @classmethod
    def tearDownClass(cls):
        cls.tmp.cleanup()

    def dump(self, apk, *args):
        run = subprocess.run([self.aapt2, "dump"] + list(args) + [apk], capture_output=True, text=True)
        self.assertEqual(run.returncode, 0, run.stderr)
        return run.stdout.splitlines()

    def test_manifest_gains_only_the_two_attributes(self):
        before = self.dump(self.config, "xmltree", "--file", "AndroidManifest.xml")
        after = self.dump(self.out, "xmltree", "--file", "AndroidManifest.xml")
        added = [line for line in after if line not in before]
        self.assertEqual([re.sub(r"^\s*A: \S+?:(\w+)\(.*", r"\1", line) for line in added],
                         ["fullBackupContent", "dataExtractionRules"])
        self.assertEqual([line for line in after if line not in added], before)
        # Android reads an element's attributes in resource id order (a binary search would miss one).
        start = next(i for i, line in enumerate(after) if line.strip().startswith("E: application"))
        end = next(i for i in range(start + 1, len(after)) if "E: " in after[i])
        ids = [int(m, 16) for line in after[start + 1:end] for m in re.findall(r"\((0x[0-9a-f]{8})\)=", line)]
        self.assertEqual(len(ids), end - start - 1)
        self.assertEqual(ids, sorted(ids))

    def test_resources_gain_only_the_two_files(self):
        before = self.dump(self.config, "resources")
        after = self.dump(self.out, "resources")
        added = [line.strip() for line in after if line not in before]
        self.assertEqual(len(added), 5, added)              # the xml type's new count and two entries
        self.assertTrue(added[0].startswith("type xml"), added)
        self.assertIn("() (file) res/xml/wa_data_extraction_rules.xml type=XML", added)

    def test_check_manifest_passes_and_entries_keep_their_packing(self):
        self.assertEqual(cm.check_apk(self.out, self.aapt2, SIX), [])
        self.assertEqual(rules.check_apk(self.out), [])
        with zipfile.ZipFile(self.out) as z:
            self.assertEqual(z.getinfo("resources.arsc").compress_type, zipfile.ZIP_STORED)
        self.assertEqual(len(cm.check_apk(self.config, self.aapt2, SIX)), 2)    # before: no rules

    def test_twice_is_refused(self):
        with self.assertRaises(ValueError):
            rules.patch_apk(self.out, os.path.join(self.tmp.name, "again.apk"))

    def test_a_rule_that_lets_files_out_fails(self):
        saved = rules.RULES[rules.BACKUP_RULES]
        rules.RULES[rules.BACKUP_RULES] = ("full-backup-content", [], rules._excludes()[1:])
        try:
            leaky = rules.rules_axml(rules.BACKUP_RULES)
        finally:
            rules.RULES[rules.BACKUP_RULES] = saved
        bad = os.path.join(self.tmp.name, "leaky.apk")
        apk_config_changes.rewrite_apk(self.out, bad, {"res/xml/wa_backup_rules.xml": lambda _old: leaky})
        found = cm.check_apk(bad, self.aapt2, SIX)
        self.assertEqual(len(found), 1, found)
        self.assertIn("root", found[0])
        self.assertTrue(rules.check_apk(bad))


if __name__ == "__main__":
    unittest.main(verbosity=2)
