#!/usr/bin/env python3
"""Checks what an Android build of the game asks for and lets out.

Fails (one ERROR line each, exit 1) on: a permission that is not in tools/permissions.txt, a
debuggable app, a manifest without android:allowBackup="false", and a missing
android:fullBackupContent or android:dataExtractionRules, or rules that let any file out in a
cloud backup or a device-to-device transfer (tools/apk_backup_rules.py writes them); and a target
SDK of 37 or more (a manifest's, a preset's gradle_build/target_sdk) without
android.permission.ACCESS_LOCAL_NETWORK, which PLAY WITHOUT INTERNET needs from then on.

  check_manifest.py apk <app.apk> [aapt2]       an APK, read with aapt2 (dump xmltree and resources;
                                                the newest in $ANDROID_HOME/build-tools by default)
  check_manifest.py manifest <manifest.xml>     a manifest as text, e.g. the App Bundle's
                                                (bundletool dump manifest): the attributes only
  check_manifest.py presets <export_presets.cfg>   the permissions the Android presets turn on, and
                                                their user_data_backup/allow
"""
import glob
import os
import re
import subprocess
import sys
import xml.etree.ElementTree as ET

HERE = os.path.dirname(os.path.abspath(__file__))
PERMISSIONS = os.path.join(HERE, "..", "permissions.txt")
ANDROID_NS = "http://schemas.android.com/apk/res/android"
# Every place an app can keep files that Android's backup rules know; each rule section must exclude
# all of them (tools/apk_backup_rules.py and the Unity build write the same list).
DOMAINS = ("root", "file", "database", "sharedpref", "external",
           "device_root", "device_file", "device_database", "device_sharedpref")
RULE_FILES = (("fullBackupContent", "full-backup-content", ("",)),
              ("dataExtractionRules", "data-extraction-rules", ("cloud-backup", "device-transfer")))
USES_PERMISSION = ("uses-permission", "uses-permission-sdk-23", "uses-permission-sdk-m")
OWN_RECEIVER_PERMISSION = ".DYNAMIC_RECEIVER_NOT_EXPORTED_PERMISSION"
# Android 17 (SDK 37): an app that targets it finds and reaches other devices on the local network
# only with this runtime permission (developer.android.com, "Local network permission"). A preview
# SDK's codename as the target counts as the newest (Android's CUR_DEVELOPMENT).
LOCAL_NETWORK = "android.permission.ACCESS_LOCAL_NETWORK"
LOCAL_NETWORK_SDK = 37
PREVIEW_SDK = 10000
LOCAL_NETWORK_WHY = (": from Android 17 (SDK 37) PLAY WITHOUT INTERNET finds and reaches no other phone"
                     " without it (it needs the owner's yes in tools/permissions.txt, and an ask on the"
                     " HOST / JOIN tap)")
SIGNATURE = ("signature", "0x2", "0x00000002", "2")

_ELEMENT = re.compile(r"^(\s*)E: (\S+) \(line=\d+\)\s*$")
_ATTR = re.compile(r"^(\s*)A: (?:([^=]*):)?([A-Za-z_][\w.\-]*)(?:\(0x[0-9a-fA-F]+\))?=(.*)$")
_STRING = re.compile(r'^"(.*?)"(?: \(Raw: ".*"\))?$')


def allowed_permissions(path=PERMISSIONS):
    """The permission names in tools/permissions.txt (one per line, # starts a comment)."""
    names = []
    with open(path, encoding="utf-8") as f:
        for line in f:
            line = line.split("#", 1)[0].strip()
            if line:
                if not re.fullmatch(r"[A-Za-z][\w.]*", line):
                    raise ValueError("not a permission name in %s: %r" % (path, line))
                names.append(line)
    if not names:
        raise ValueError("no permission in " + path)
    return names


def _key(ns, name):
    if not ns:
        return name
    return "android:" + name if ns == ANDROID_NS else "{%s}%s" % (ns, name)


def parse_dump(text):
    """aapt2 dump xmltree's text as nested (tag, {attribute: value}, [children]).

    Android attributes are keyed "android:<name>"; a string value loses its quotes, anything else
    stays as aapt2 prints it (true, false, @0x7f0e0001, 0x00000002, 36)."""
    top = ("", {}, [])
    stack = [(-1, top)]
    for line in text.splitlines():
        m = _ELEMENT.match(line)
        if m:
            indent = len(m.group(1))
            while stack[-1][0] >= indent:
                stack.pop()
            element = (m.group(2), {}, [])
            stack[-1][1][2].append(element)
            stack.append((indent, element))
            continue
        m = _ATTR.match(line)
        if m:
            indent = len(m.group(1))
            while stack[-1][0] >= indent:
                stack.pop()
            value = m.group(4).strip()
            s = _STRING.match(value)
            stack[-1][1][1][_key(m.group(2), m.group(3))] = s.group(1) if s else value
    if len(top[2]) != 1:
        raise ValueError("no single root element in the dump")
    return top[2][0]


def parse_text(text):
    """A text manifest in the same shape as parse_dump's."""
    def convert(element):
        attrs = {}
        for key, value in element.attrib.items():
            if key.startswith("{"):
                ns, name = key[1:].split("}", 1)
                key = _key(ns, name)
            attrs[key] = value
        return (element.tag, attrs, [convert(child) for child in element])
    return convert(ET.fromstring(text))


def application(root):
    apps = [kid for kid in root[2] if kid[0] == "application"]
    return apps[0][1] if len(apps) == 1 else None


def target_sdk(root):
    """The manifest's android:targetSdkVersion as a number (a codename: PREVIEW_SDK), None without one
    (a Gradle source manifest: the build sets it)."""
    for kid in root[2]:
        if kid[0] == "uses-sdk" and "android:targetSdkVersion" in kid[1]:
            value = re.sub(r"^\(type 0x[0-9a-fA-F]+\)", "", kid[1]["android:targetSdkVersion"].strip())
            if re.fullmatch(r"\d+", value):
                return int(value)
            if re.fullmatch(r"0x[0-9a-fA-F]+", value):
                return int(value, 16)
            return PREVIEW_SDK
    return None


def manifest_problems(root, allowed):
    """What is wrong with one manifest (an empty list when nothing is)."""
    tag, attrs, kids = root
    if tag != "manifest":
        return ["no <manifest> at the top (found <%s>)" % tag]
    problems = []
    own = attrs.get("package", "") + OWN_RECEIVER_PERMISSION
    declared = {kid[1].get("android:name"): kid[1].get("android:protectionLevel")
                for kid in kids if kid[0] == "permission"}
    asked = set()
    for kid in kids:
        if kid[0] in USES_PERMISSION:
            name = kid[1].get("android:name", "")
            asked.add(name)
            if name in allowed or (name == own and declared.get(name) in SIGNATURE):
                continue
            problems.append("the manifest asks for %s, which is not in tools/permissions.txt" % (name or "?"))
    target = target_sdk(root)
    if target is not None and target >= LOCAL_NETWORK_SDK and LOCAL_NETWORK not in asked:
        problems.append("the manifest targets SDK %d but does not ask for %s%s"
                        % (target, LOCAL_NETWORK, LOCAL_NETWORK_WHY))
    app = application(root)
    if app is None:
        return problems + ["no single <application> in the manifest"]
    if app.get("android:debuggable", "false") != "false":
        problems.append("the app is debuggable (android:debuggable=%s)" % app["android:debuggable"])
    if app.get("android:allowBackup") != "false":
        problems.append("android:allowBackup is %s, not false" % app.get("android:allowBackup", "missing (true)"))
    for attr, _root, _sections in RULE_FILES:
        value = app.get("android:" + attr, "")
        if not value.startswith("@"):
            problems.append("android:%s is missing (%s): game files could leave the phone"
                            % (attr, value or "no attribute"))
    return problems


def rules_problems(root, expected, sections, label):
    """What lets a file out in one rule file: each section must exclude every domain, include none."""
    tag, _attrs, kids = root
    if tag != expected:
        return ["%s is <%s>, not <%s>" % (label, tag, expected)]
    problems = []
    for section in sections:
        found = [root] if not section else [kid for kid in kids if kid[0] == section]
        if len(found) != 1:
            problems.append("%s has %d <%s> sections, not 1" % (label, len(found), section))
            continue
        where = "%s <%s>" % (label, section or expected)
        rules = found[0][2]
        if any(rule[0] == "include" for rule in rules):
            problems.append(where + " includes files")
        out = {rule[1].get("domain") for rule in rules if rule[0] == "exclude" and rule[1].get("path") == "."}
        missing = [d for d in DOMAINS if d not in out]
        if missing:
            problems.append(where + " does not exclude: " + ", ".join(missing))
    return problems


def resource_files(text):
    """{"@0x7f0e0001": "res/xml/....xml"} from aapt2 dump resources: every file resource's default."""
    return {"@" + rid: path for rid, path in re.findall(
        r"resource (0x[0-9a-f]{8}) \S+\n\s+\(\) \(file\) (\S+) type=XML", text)}


def find_aapt2():
    for sdk in (os.environ.get("ANDROID_HOME"), os.environ.get("ANDROID_SDK_ROOT"),
                os.path.expanduser("~/Android/Sdk")):
        if sdk:
            found = glob.glob(os.path.join(sdk, "build-tools", "*", "aapt2"))
            if found:
                return max(found, key=lambda p: tuple(int(x) for x in re.findall(r"\d+", p.split(os.sep)[-2])))
    raise RuntimeError("no aapt2: set ANDROID_HOME or name it")


def check_apk(apk, aapt2, allowed):
    def dump(*args):
        run = subprocess.run([aapt2, "dump"] + list(args) + [apk], capture_output=True, text=True)
        if run.returncode != 0:
            raise RuntimeError("aapt2 dump %s failed: %s" % (" ".join(args), run.stderr.strip()[-400:]))
        return run.stdout
    root = parse_dump(dump("xmltree", "--file", "AndroidManifest.xml"))
    problems = manifest_problems(root, allowed)
    app = application(root) or {}
    files = resource_files(dump("resources"))
    for attr, expected, sections in RULE_FILES:
        ref = app.get("android:" + attr, "")
        if not ref.startswith("@"):
            continue
        path = files.get(ref)
        if path is None:
            problems.append("android:%s points at %s, which is no xml file of the APK" % (attr, ref))
            continue
        problems += rules_problems(parse_dump(dump("xmltree", "--file", path)), expected, sections, path)
        print("android:%s -> %s" % (attr, path))
    perms = [kid[1].get("android:name") for kid in root[2] if kid[0] in USES_PERMISSION]
    print("permissions: " + ", ".join(sorted(p or "?" for p in perms)))
    return problems


def _sections(text):
    out, name = {}, None
    for line in text.splitlines():
        m = re.match(r"^\[(.+)\]\s*$", line)
        if m:
            name = m.group(1)
            out[name] = {}
        elif name and "=" in line:
            key, value = line.split("=", 1)
            out[name][key.strip()] = value.strip()
    return out


def presets_problems(text, allowed):
    """What an Android preset of export_presets.cfg turns on that it must not."""
    sections = _sections(text)
    problems, seen = [], 0
    for name, values in sections.items():
        if not re.fullmatch(r"preset\.\d+", name) or values.get("platform") != '"Android"':
            continue
        seen += 1
        label = values.get("name", name).strip('"')
        options = sections.get(name + ".options", {})
        asked = ["android.permission." + key.split("/", 1)[1].upper() for key, value in options.items()
                 if key.startswith("permissions/") and key != "permissions/custom_permissions" and value == "true"]
        asked += re.findall(r'"([^"]+)"', options.get("permissions/custom_permissions", ""))
        problems += ["preset %s turns on %s, which is not in tools/permissions.txt" % (label, p)
                     for p in asked if p not in allowed]
        target = options.get("gradle_build/target_sdk", "").strip('"')
        if target.isdigit() and int(target) >= LOCAL_NETWORK_SDK and LOCAL_NETWORK not in asked:
            problems.append("preset %s targets SDK %s but does not turn on %s%s"
                            % (label, target, LOCAL_NETWORK, LOCAL_NETWORK_WHY))
        if options.get("user_data_backup/allow") != "false":
            problems.append("preset %s allows backups (user_data_backup/allow=%s)"
                            % (label, options.get("user_data_backup/allow", "missing")))
    if not seen:
        problems.append("no Android preset found")
    return problems


def main(argv):
    allowed = allowed_permissions()
    if len(argv) in (3, 4) and argv[1] == "apk":
        problems = check_apk(argv[2], argv[3] if len(argv) == 4 else find_aapt2(), allowed)
    elif len(argv) == 3 and argv[1] == "manifest":
        with open(argv[2], encoding="utf-8") as f:
            problems = manifest_problems(parse_text(f.read()), allowed)
    elif len(argv) == 3 and argv[1] == "presets":
        with open(argv[2], encoding="utf-8") as f:
            problems = presets_problems(f.read(), allowed)
    else:
        print(__doc__)
        return 2
    for problem in problems:
        print("ERROR: " + problem)
    if not problems:
        print("manifest check: ok (%s)" % argv[1])
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
