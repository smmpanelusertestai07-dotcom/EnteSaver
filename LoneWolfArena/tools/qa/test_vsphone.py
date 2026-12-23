#!/usr/bin/env python3
"""tools/qa/cloudphone/vsphone.py without a phone, a key or the network: what `sh` refuses and what it lets through, and
that `install` ends well only when the phone has the new APK.

    python3 tools/qa/test_vsphone.py
"""
import contextlib
import hashlib
import importlib.util
import io
import os
import re
import sys
import tempfile
import types
import unittest

QA = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(QA))
TEST_APP = "com.lonewolf.arena.unity"


def no_network(*args, **kwargs):
    raise AssertionError("a test asked the network")


def load():
    """The tool with a `requests` that sends nothing (it need not be installed)."""
    stand_in = types.ModuleType("requests")
    stand_in.post = stand_in.get = no_network
    stand_in.RequestException = type("RequestException", (Exception,), {})
    was = sys.modules.get("requests")
    sys.modules["requests"] = stand_in
    try:
        spec = importlib.util.spec_from_file_location("vsphone", os.path.join(QA, "cloudphone", "vsphone.py"))
        tool = importlib.util.module_from_spec(spec)
        spec.loader.exec_module(tool)
    finally:
        if was is None:
            del sys.modules["requests"]
        else:
            sys.modules["requests"] = was
    return tool


class Clock:
    """time, as fast as it is asked for."""

    def __init__(self):
        self.now = 1000.0

    def time(self):
        return self.now

    def sleep(self, seconds):
        self.now += seconds


class Phone:
    """The API's answers of a phone: what it has of each app, and what it runs. An APK sent to it is there `after` seconds later
    (None: never), as `apk` when that is not the file that was sent."""

    def __init__(self, clock, apps=None, after=None, apk=None, silent=0):
        self.clock, self.apps, self.after, self.apk, self.silent = clock, apps or {}, after, apk, silent
        self.calls, self.lines, self.coming = [], [], None

    def call(self, endpoint, payload, strict=True):
        self.calls.append(endpoint)
        if endpoint == "asyncCmd":
            self.lines.append(payload["scriptContent"])
            return [{"taskId": len(self.lines)}]
        if endpoint == "executeScriptInfo":
            if self.silent:
                self.silent -= 1
                return [{"taskStatus": -1, "errorMsg": "the phone is busy"}]
            return [{"taskStatus": 3, "taskResult": self.run(self.lines[payload["taskIds"][0] - 1])}]
        if endpoint == "uploadFileV3":
            self.coming = (self.clock.now, payload)
            return [{"taskId": 77}]
        raise AssertionError("not asked for here: " + endpoint)

    def run(self, line):
        if self.coming and self.after is not None and self.clock.now >= self.coming[0] + self.after:
            self.apps[self.coming[1]["packageName"]] = dict(self.apk)
        name = re.match(r"dumpsys package (\S+)", line)
        if not name:
            return "done"
        app = self.apps.get(name.group(1))
        if not app:
            return "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855  -\nend\n"
        return ("    codePath=/data/app/~~%(folder)s==/%(name)s-x==\n    versionCode=%(code)d minSdk=26 targetSdk=35\n"
                "    versionName=1.14.1-unity.2\n    lastUpdateTime=2026-12-2%(day)d 10:11:12\n"
                "%(sha)s  /data/app/~~%(folder)s==/base.apk\nend\n" % dict(app, name=name.group(1)))


def app(folder, day, sha, code=1002):
    return {"folder": folder, "day": day, "sha": sha, "code": code}


class RentedPhone(unittest.TestCase):
    def setUp(self):
        self.tool = load()
        self.clock = Clock()
        self.tool.time = self.clock
        self.home = tempfile.TemporaryDirectory()
        self.addCleanup(self.home.cleanup)
        for name, value in (("VSP_AK", "a"), ("VSP_SK", "b"), ("VSP_PAD", "PAD1"), ("VSP_LOCK", os.path.join(self.home.name, "lock")),
                            ("VSP_KEYS", os.path.join(self.home.name, "none"))):
            was = os.environ.get(name)
            os.environ[name] = value
            self.addCleanup(lambda n=name, w=was: os.environ.pop(n, None) if w is None else os.environ.__setitem__(n, w))

    def run_tool(self, *argv):
        """(exit code, stdout, stderr) of the tool's command line."""
        out, err = io.StringIO(), io.StringIO()
        with contextlib.redirect_stdout(out), contextlib.redirect_stderr(err):
            try:
                code = self.tool.main(list(argv))
            except SystemExit as e:
                code = e.code
        return code, out.getvalue(), err.getvalue()

    # What must never run on a rented phone: [why, the lines].
    NEVER = [
        ("DATA", [
            "pm clear com.example.app", "pm clear " + TEST_APP, "cmd package clear --user 0 " + TEST_APP,
            "pm trim-caches 999G", "su -c 'pm clear com.example.app'", "su 0 pm clear com.example.app",
            "/system/bin/pm clear x", "p\\m clear x", "am force-stop %s && pm clear %s" % (TEST_APP, TEST_APP),
            "echo $(pm clear x)", "timeout 5 pm clear x", "if true; then pm clear x; fi", "sh -c \"pm clear x\"",
            "A=1 pm 'clear' x", "su 0 sh -c 'pm clear x'", "eval \"pm clear x\"", "echo \"$(pm clear x)\"",
            "A=\"$(su -c \"pm clear x\")\"", "echo `pm clear x`", "cat <(pm clear x)", "f() { pm clear x; }; f",
            "pm list packages | while read p; do pm clear $p; done", "case $x in a) pm clear x ;; esac", "date\npm clear x\n",
            "find /sdcard -name x -exec pm clear {} \\;", "rm -rf /data/data/%s/files" % TEST_APP,
            "rm /data/user/0/%s/files/save.json" % TEST_APP, "run-as %s rm -rf files" % TEST_APP,
            "run-as %s --user 0 rm files/a" % TEST_APP
        ]),
        ("APPS", [
            "pm uninstall com.example.app", "pm uninstall", "pm uninstall -k --user 0 com.example.app",
            "cmd package uninstall com.example.app", "pm uninstall com.lonewolf.arena.unity2",
            "for p in a b; do pm uninstall $p; done", "pm list packages | xargs pm uninstall", "pm uninstall --user 0 $P",
            "pm list packages -3 | xargs -I % pm uninstall %", "timeout -s 9 5 pm uninstall com.example.app",
            "pm uninstall-system-updates", "pm disable-user --user 0 com.example.app", "pm hide com.example.app",
            "pm suspend com.example.app", "am start -a android.intent.action.DELETE -d package:com.example.app",
            "am force-stop com.example.app", "am kill-all", "pkill -f example", "killall example", "monkey 500",
            "monkey -p com.example.app 500", "monkey -p %s -p com.example.app 500" % TEST_APP
        ]),
        ("POWER", [
            "reboot", "reboot recovery", "su -c reboot", "svc power reboot", "svc power shutdown",
            "setprop sys.powerctl reboot", "setprop ctl.restart zygote", "stop", "start", "am restart",
            "am broadcast -a android.intent.action.REBOOT", "kill -9 1", "sleep 5; /system/bin/reboot &", "toybox reboot",
            "nohup sh -c 'sleep 1; reboot' > /dev/null 2>&1 &"
        ]),
        ("NETWORK", [
            "svc wifi disable", "svc data disable", "cmd wifi set-wifi-enabled disabled",
            "cmd connectivity airplane-mode enable", "cmd phone data disable", "ifconfig wlan0 down",
            "ip link set wlan0 down", "ip route flush table all", "iptables -P OUTPUT DROP",
            "tc qdisc add dev wlan0 root netem delay 200ms", "ndc network destroy 1",
            "am broadcast -a android.intent.action.AIRPLANE_MODE --ez state true"
        ]),
        ("RESET", [
            "am broadcast -a android.intent.action.MASTER_CLEAR",
            "am broadcast -a android.intent.action.FACTORY_RESET -p android", "cmd testharness enable",
            "recovery --wipe_data", "wipe data", "sm format disk:7,1", "mkfs.ext4 /dev/block/sda1",
            "dd if=/dev/zero of=/dev/block/sda", "cmd lock_settings set-pin 1234", "dpm remove-active-admin a/b"
        ]),
        ("LOG", [
            "logcat -c", "logcat -c; am start -n %s/x" % TEST_APP, "logcat -b all -c", "logcat --clear", "logcat -dc",
            "logcat -b crash -c", "su 0 logcat -c", "logcat -v color -c", "dmesg -C"
        ]),
        ("PROCESSES", [
            "ps", "ps -A", "ps -ef | grep lonewolf", "ps -A | grep " + TEST_APP, "top -n 1", "top -b -n 1 | head", "ls /proc",
            "cat /proc/*/cmdline", "for p in /proc/[0-9]*; do cat $p/comm; done", "pgrep -l .", "dumpsys", "dumpsys meminfo",
            "dumpsys cpuinfo", "dumpsys activity processes", "dumpsys activity", "lsof", "toybox ps -A",
            "su -c 'ps -A'"
        ]),
        ("SETTINGS", [
            "settings put global airplane_mode_on 1", "settings put system user_rotation 1",
            "settings --user 0 put secure a b", "settings delete global a", "settings reset global untrusted_defaults",
            "cmd settings put system a 1", "content insert --uri content://settings/system --bind name:s:a --bind value:i:1",
            "device_config put a b c", "setprop persist.sys.locale en-IN", "pm reset-permissions",
            "echo 1 > /proc/sys/vm/drop_caches", "echo mem >/sys/power/state",
            "echo 0 | tee /sys/class/leds/lcd-backlight/brightness", "svc power stayon true",
            # (what stays so for every app until somebody puts it back)
            "wm size 720x1280", "wm density 320", "wm density -d 0 320", "wm user-rotation lock 1", "cmd window size 720x1280",
            "dumpsys battery unplug", "dumpsys battery set level 5", "cmd battery unplug", "dumpsys deviceidle force-idle",
            "cmd deviceidle disable", "cmd uimode night yes", "cmd power set-mode 1", "cmd thermalservice override-status 3",
            "date 010100002030", "date -s 2030-01-01", "su 0 date @1900000000"
        ]),
        ("FILES", [
            "rm -rf /sdcard", "rm -rf /sdcard/DCIM", "rm -r /data/local/tmp", "rm /sdcard/Pictures/*",
            "rm -rf /data/local/tmp/*", "rm -rf /data/local/tmp/.", "rm -rf /sdcard/Android/data/%s/../.." % TEST_APP,
            "find /sdcard -name '*.png' -delete", "find /sdcard -exec rm {} \\;", "ls /sdcard | xargs rm -rf",
            "D=/sdcard; rm -rf $D"
        ]),
        ("UNREAD", [
            "sh /sdcard/lab.sh", "/data/local/tmp/lab.sh", "echo cmVib290 | base64 -d | sh", "su", "x=reboot; $x",
            "$(echo reboot)", "`echo reboot`", "\"$(echo reboot)\"", ". /sdcard/lab.sh", "service call phone 25",
            "echo it's; date", "./lab"
        ]),
    ]

    # What a test run needs.
    FINE = [
        "am start -S -a android.intent.action.MAIN -c android.intent.category.LAUNCHER --ez wa_overlay false " + TEST_APP,
        "am start -S -a android.intent.action.MAIN -c android.intent.category.LAUNCHER com.lonewolf.arena.unity.goldens",
        "logcat -d -s Unity", "logcat -d | grep -E 'start|stop|reboot'", "timeout 20 logcat -s Unity",
        "timeout 5 grep stop /sdcard/wa_log.txt", "su -c \"logcat -d | grep -E 'start|stop'\"",
        "am start -a android.intent.action.VIEW -d 'https://example.com/a?b=1&stop=2;reboot'",
        "monkey -p com.example.app -c android.intent.category.LAUNCHER 1", "logcat -d -v color -b crash -t 200",
        "logcat -d -bcrash", "logcat -T 1 -s Unity -f /sdcard/wa_log.txt & sleep 20; kill $!", "pidof " + TEST_APP,
        "ps -o PID,RSS,NAME -p 1234", "ps -p $(pidof %s)" % TEST_APP, "top -H -b -n 1 -p 1234", "pgrep -f " + TEST_APP,
        "kill -9 1234", "cat /proc/meminfo", "cat /proc/1234/status", "dumpsys meminfo " + TEST_APP,
        "dumpsys gfxinfo %s framestats" % TEST_APP, "dumpsys activity activities | grep -m1 ResumedActivity",
        "dumpsys activity processes " + TEST_APP, "dumpsys activity exit-info " + TEST_APP, "dumpsys battery", "dumpsys -l",
        "dumpsys -t 30 SurfaceFlinger", "dumpsys package %s | grep versionName" % TEST_APP, "pm list packages com.lonewolf",
        "pm path " + TEST_APP, "pm uninstall " + TEST_APP, "pm uninstall --user 0 com.lonewolf.arena.world",
        "cmd package uninstall -k com.lonewolf.arena", "pm grant %s android.permission.RECORD_AUDIO" % TEST_APP,
        "cmd package list packages -3", "am force-stop %s; sleep 1" % TEST_APP, "am kill com.lonewolf.arena",
        "monkey -p %s -v 500" % TEST_APP, "settings get global airplane_mode_on", "settings list system",
        "getprop ro.product.model", "setprop debug.hwui.profile true", "setprop log.tag.Unity VERBOSE", "cmd wifi status",
        "ip addr", "ip route get 8.8.8.8", "ifconfig wlan0", "wm size", "wm size -d 0", "wm size reset", "wm density reset",
        "wm dismiss-keyguard", "dumpsys battery reset", "dumpsys deviceidle unforce", "dumpsys deviceidle get deep",
        "dumpsys power | grep mWakefulness", "dumpsys thermalservice", "cmd thermalservice reset", "cmd uimode night",
        "date +%s", "date -u +%FT%TZ", "date -d @1900000000 +%F", "input tap 100 200", "input text hello",
        "input keyevent 4", "screencap -p /sdcard/wa_1.png", "rm /sdcard/wa_1.png", "rm -f /sdcard/wa_1.png 2>/dev/null",
        "rm -rf /data/local/tmp/wa_lab 2>/dev/null", "rm -rf /sdcard/Android/data/%s/files/shots" % TEST_APP,
        "uiautomator dump /sdcard/wa.xml && cat /sdcard/wa.xml", "df -h /data",
        "find /sdcard/Android/data/%s/files -name '*.png' -delete" % TEST_APP,
        "for i in 1 2 3; do echo start $i; input tap 9 9; sleep 1; done",
        "while ! pidof %s > /dev/null; do sleep 1; done" % TEST_APP, "cat > /sdcard/wa.txt <<EOF\nhello\nEOF",
        "echo $((1 + 2))", "run-as %s cat files/save.json" % TEST_APP, "ls -la /sdcard/Android/data/" + TEST_APP,
        "echo reboot", "date; uptime", "su -c 'dmesg | tail -n 20'", "sh -c 'date'",
    ]

    def test_what_must_never_run_is_refused_and_says_why(self):
        for why, lines in self.NEVER:
            for line in lines:
                with self.subTest(line=line):
                    said = self.tool.refused(line)
                    self.assertTrue(said.endswith(getattr(self.tool, why)), "%r says %r" % (line, said))

    def test_what_a_test_run_needs_goes_through(self):
        for line in self.FINE:
            with self.subTest(line=line):
                self.assertEqual(self.tool.refused(line), "")

    def test_a_refused_line_reaches_no_phone_and_needs_no_key(self):
        self.tool.call = no_network
        self.tool.settings = no_network
        self.tool.phone_lock = no_network
        code, out, err = self.run_tool("sh", "am force-stop %s; pm clear %s" % (TEST_APP, TEST_APP))
        self.assertEqual((code, out), (3, ""))
        self.assertIn("pm clear %s: it clears an app's data" % TEST_APP, err)
        with self.assertRaises(SystemExit) as stopped, contextlib.redirect_stderr(io.StringIO()):
            self.tool.shell("reboot")                    # (nor from a script that uses the tool's own function)
        self.assertEqual(stopped.exception.code, 3)

    def test_a_line_that_may_run_runs(self):
        phone = Phone(self.clock)
        self.tool.call = phone.call
        self.assertEqual(self.run_tool("sh", "getprop ro.product.model")[:2], (0, "done\n"))
        self.assertEqual(phone.lines, ["getprop ro.product.model"])

    def test_the_tools_own_commands_are_let_through_for_each_of_our_apps(self):
        phone = Phone(self.clock)
        self.tool.call = phone.call
        for package in sorted(self.tool.OURS):
            for command in (["start"], ["stop"], ["tap", "10", "20"], ["swipe", "1", "2", "3", "4"]):
                self.assertEqual(self.run_tool("--package", package, *command)[0], 0, (package, command))
        self.assertEqual(self.run_tool("stop")[0], 0)
        self.assertEqual(phone.lines[-1], "am force-stop %s && echo stopped" % self.tool.PACKAGE)
        asked = len(phone.calls)
        self.assertEqual(self.run_tool("--package", "com.example.app", "stop")[0], 3, "another app is not stopped")
        self.assertEqual(self.run_tool("--package", "a; reboot", "start")[0], 2, "a package name and nothing else")
        self.assertEqual(len(phone.calls), asked, "neither reached the phone")

    def test_our_apps_are_the_projects(self):
        def said(path, pattern):
            with open(os.path.join(ROOT, path), encoding="utf-8") as f:
                return re.search(pattern, f.read()).group(1)
        names = {
            said("Unity/ProjectSettings/ProjectSettings.asset", r"applicationIdentifier:\n    Android: (\S+)"),
            said("Unity/Assets/WolfArena/Scripts/Editor/GoldenBuild.cs", r'const string Package = "([^"]+)"'),
            said("Unity/Tools/build_apk.sh", r'\nWORLD_PACKAGE="([^"]+)"'),
            said("tools/release_identity.txt", r"(?m)^package\s+(\S+)"),
        }
        self.assertEqual(names - self.tool.OURS, set(), "an app of the project vsphone.py's OURS does not name")

    # ---------------------------------------------------------------- install

    URL = "https://example.com/t/key/WolfArena.apk"

    def apk(self, data=b"the new build"):
        path = os.path.join(self.home.name, "new.apk")
        with open(path, "wb") as f:
            f.write(data)
        return path, hashlib.sha256(data).hexdigest()

    def install(self, phone, *more):
        self.tool.call = phone.call
        return self.run_tool("--package", TEST_APP, "install", self.URL, *more)

    def test_install_ends_when_the_phone_has_the_new_one(self):
        path, sha = self.apk()
        phone = Phone(self.clock, {TEST_APP: app("old", 1, "a" * 64)}, after=70, apk=app("new", 3, sha))     # (the same version code)
        code, out, err = self.install(phone, path)
        self.assertEqual(code, 0, err)
        self.assertIn("installed: %s 1.14.1-unity.2 (code 1002, installed 2026-12-23 10:11:12, SHA-256 %s), the APK given" % (TEST_APP, sha), out)
        self.assertGreaterEqual(self.clock.now, 1000 + 70, "it waited for the phone")
        self.assertEqual(phone.coming[1], {"padCodes": ["PAD1"], "url": self.URL, "autoInstall": 1, "packageName": TEST_APP, "fileName": "WolfArena.apk"})

    def test_install_of_an_app_the_phone_did_not_have(self):
        phone = Phone(self.clock, {}, after=20, apk=app("new", 3, "b" * 64), silent=1)
        self.assertEqual(self.install(phone)[0], 1, "a phone that does not say what it has: nothing is sent")
        self.assertIsNone(phone.coming)
        code, out, _ = self.install(phone)
        self.assertEqual(code, 0)
        self.assertIn("%s now: not installed" % TEST_APP, out)
        self.assertIn("SHA-256 " + "b" * 64, out)

    def test_install_that_never_comes_is_no_success(self):
        phone = Phone(self.clock, {TEST_APP: app("old", 1, "a" * 64)}, after=None)
        code, out, err = self.install(phone)
        self.assertEqual(code, 1)
        self.assertNotIn("installed:", out)
        self.assertIn("NOT INSTALLED: %d s later the phone still has %s: 1.14.1-unity.2 (code 1002" % (self.tool.INSTALL_S, TEST_APP), err)

    def test_install_of_another_file_is_no_success(self):
        path, sha = self.apk()
        phone = Phone(self.clock, {TEST_APP: app("old", 1, "a" * 64)}, after=5, apk=app("new", 3, "c" * 64))
        code, _, err = self.install(phone, path)
        self.assertEqual(code, 1)
        self.assertIn("ANOTHER FILE", err)
        self.assertIn(sha, err)


if __name__ == "__main__":
    unittest.main(verbosity=1)
