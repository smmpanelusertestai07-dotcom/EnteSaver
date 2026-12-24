#!/usr/bin/env python3
"""Tests of lab.py and job.py, without a lab, a phone or the network: a stand-in for gh plays GitHub, and packs the results as
the job does (tools/qa/test_workflow.py runs the job's own steps, and this file too). Every phone, number and address here is
made up; app/src/test/resources/sample is what the driver leaves behind, to the letter (the driver's own test holds it to that).

  python3 tools/ci/speedlab/test_lab.py
"""
import base64
import contextlib
import io
import json
import os
import re
import shutil
import subprocess
import sys
import tempfile
import unittest
import zipfile
from unittest import mock

sys.dont_write_bytecode = True
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import job  # noqa: E402
import lab  # noqa: E402

SAMPLE = os.path.join(HERE, "app", "src", "test", "resources", "sample")
BUILD_INFO = '''
        public const string ReleasePackage = "org.example.game";
        public const string TestWorldPackage = "org.example.game.world";
'''
BADGING = """package: name='%s' versionCode='1004' versionName='1.2.3-test.4' platformBuildVersionName='16' platformBuildVersionCode='36'
install-location:'auto'
minSdkVersion:'26'
targetSdkVersion:'36'
uses-permission: name='android.permission.INTERNET'
application-label:'SAMPLE'
native-code: %s
"""


def phone(name, form="PHYSICAL", versions=("33", "34"), abis=("arm64-v8a", "armeabi-v7a", "armeabi"), none=(), **more):
    """A phone as the lab's list has it."""
    return dict({
        "brand": "Maker", "codename": name, "form": form, "formFactor": "PHONE", "id": name, "manufacturer": "Maker", "name": "Sample " + name,
        "perVersionInfo": [{"deviceCapacity": "DEVICE_CAPACITY_" + ("NONE" if v in none else "HIGH"), "versionId": v} for v in versions],
        "screenDensity": 300, "screenX": 720, "screenY": 1600, "supportedAbis": list(abis), "supportedVersionIds": list(versions)}, **more)


class TheJob(unittest.TestCase):
    def test_only_a_test_build_of_our_own_game_is_taken(self):
        for name in ("org.example.game.unity", "org.example.game.world"):
            self.assertEqual(job.our_app(BADGING % (name, "'arm64-v8a'"), BUILD_INFO), name)
        for name, why in (("org.example.game", "no speed test"), ("org.example.game.unity.goldens", "not our own game"), ("com.example.other", "not our own game"),
                          ("org.example.gamex.unity", "not our own game"), ("org-example", "no Android app")):
            with self.subTest(name), self.assertRaises(job.No) as no:
                job.our_app(BADGING % (name, "'arm64-v8a'"), BUILD_INFO)
            self.assertIn(why, str(no.exception))
            self.assertNotIn(name, str(no.exception), "the log does not say what it was")
        with self.assertRaises(job.No):
            job.our_app("", BUILD_INFO)
        with self.assertRaises(job.No):
            job.our_app(BADGING % ("org.example.game.unity", ""), "no packages here")

    def test_the_games_own_packages_are_read_where_the_game_has_them(self):
        path = os.path.join(HERE, "..", "..", "..", "Unity", "Assets", "WolfArena", "Scripts", "Core", "BuildInfo.cs")
        if not os.path.exists(path):
            self.skipTest("a copy without the app's own sources")
        release, tests = job.packages(job.text(path))
        self.assertRegex(release, r"^[a-z]\w*(\.\w+)+$")
        self.assertEqual(tests, [release + ".unity", release + ".world"])

    def test_what_an_app_needs(self):
        self.assertEqual(job.needs(BADGING % ("a.b", "'arm64-v8a' 'armeabi-v7a'")), (26, ["arm64-v8a", "armeabi-v7a"]))
        self.assertEqual(job.needs("package: name='a.b'\nsdkVersion:'29'\n"), (29, []))

    def test_only_real_phones_that_the_lab_has_are_used_with_their_newest_android(self):
        catalog = [phone("p1"), phone("p2", versions=("30", "34", "35"), none=("35",)), phone("v1", form="VIRTUAL"), phone("e1", form="EMULATOR"),
                   phone("p3", versions=("29",)), phone("p4", abis=("armeabi-v7a", "armeabi")), phone("p5", none=("33", "34")),
                   phone("p6", accessDeniedReasons=["EULA_NOT_ACCEPTED"]), phone("p7", versions=("9", "10", "35-ext15")),
                   phone("p8", abis=("33:arm64-v8a", "34:armeabi-v7a"))]
        found = job.pick(catalog, ["p1", "p2", "v1", "e1", "p3", "p4", "p5", "p6", "p7", "p8", "p9", "p1"], 26, ["arm64-v8a"])
        self.assertEqual([(name, version) for name, version, why in found if version], [("p1", "34"), ("p2", "34"), ("p3", "29")])
        self.assertEqual({name: why for name, version, why in found if why}, {
            "v1": "it is no real phone", "e1": "it is no real phone", "p4": "the app has nothing for its kind of processor",
            "p5": "the lab has none of it at the moment", "p6": "the lab does not give it without an agreement", "p7": "its Android is too old for the app",
            "p8": "the app has nothing for its kind of processor", "p9": "the lab has no such phone"})
        self.assertEqual(job.pick([phone("p4", abis=("armeabi-v7a",))], ["p4"], 26, [])[0][1], "34", "an app without native code runs on all of them")

    def run_job(self, *args):
        out, err = io.StringIO(), io.StringIO()
        with contextlib.redirect_stdout(out), contextlib.redirect_stderr(err):
            try:
                code = job.main(list(args))
            except job.No as no:
                code = str(no)
        return code, out.getvalue()

    def test_the_phones_that_can_be_used_go_into_the_file_for_the_lab(self):
        with tempfile.TemporaryDirectory() as d:
            for name, content in (("models", json.dumps([phone("p1"), phone("v1", form="VIRTUAL")])), ("game", BADGING % ("a.b", "'arm64-v8a'"))):
                with open(os.path.join(d, name), "w", encoding="utf-8") as f:
                    f.write(content)
            files = [os.path.join(d, n) for n in ("models", "game", "devices")]
            code, said = self.run_job("phones", files[0], "p1,v1,p2", files[1], files[2])
            self.assertEqual(code, 0)
            self.assertEqual(said, "p1: Android API 34\nv1: left out: it is no real phone\np2: left out: the lab has no such phone\n")
            self.assertEqual(job.text(files[2]), "model=p1,version=34,orientation=landscape\n")
            os.remove(files[2])
            self.assertEqual(self.run_job("phones", files[0], "v1", files[1], files[2])[0], "none of the phones can be used")
            self.assertFalse(os.path.exists(files[2]))

    def test_the_end_says_which_phones_finished(self):
        with tempfile.TemporaryDirectory() as d:
            where = os.path.join("artifacts", "sdcard", "Android", "data", "org.example.driver", "files")
            for name, result in (("p1-34-en-landscape", None), ("p2-33-en-landscape", "not finished: round 1: the game died after 72 s\n"),
                                 ("p3-34-en-landscape", "<b>something else</b> https://example.com/x")):
                shutil.copytree(SAMPLE, os.path.join(d, name, where))
                if result:
                    with open(os.path.join(d, name, where, "result.txt"), "w", encoding="utf-8") as f:
                        f.write(result)
            os.makedirs(os.path.join(d, "p4-34-en-landscape"))
            devices = os.path.join(d, "devices")
            with open(devices, "w", encoding="utf-8") as f:
                f.writelines("model=p%d,version=34,orientation=landscape\n" % n for n in (1, 2, 3, 4))
            code, said = self.run_job("done", d, devices)
            self.assertEqual(code, "not every phone finished")
            said = said.splitlines()
            self.assertRegex(said[0], r"^p1: finished \(\d+ files, 0\.\d MB\)$")
            self.assertRegex(said[1], r"^p2: not finished: round 1: the game died after 72 s \(\d+ files, 0\.\d MB\)$")
            self.assertRegex(said[2], r"^p3: not finished \(\d+ files, 0\.\d MB\)$", "only the driver's own words are printed")
            self.assertEqual(said[3], "p4: no results")
            with open(devices, "w", encoding="utf-8") as f:
                f.write("model=p1,version=34,orientation=landscape\n")
            self.assertEqual(self.run_job("done", d, devices)[0], 0)


class TheNumbers(unittest.TestCase):
    def setUp(self):
        self.dir = tempfile.mkdtemp()
        self.addCleanup(shutil.rmtree, self.dir)

    def folder(self, *parts):
        """The sample as a phone's folder below self.dir."""
        path = os.path.join(self.dir, *parts)
        shutil.copytree(SAMPLE, path)
        return path

    def plain(self, name, marks=("S", "S"), only=None):
        """The files of a phone of our own: its script cuts the log's lines down to "S ...", in the first round's numbers."""
        path = os.path.join(self.dir, name)
        os.makedirs(path)
        for file, tag, mark in (("speedtest.txt", "SPEEDTEST", marks[0]), ("slowframe.txt", "SLOWFRAME", marks[1])):
            with open(os.path.join(SAMPLE, "round1_" + file), encoding="utf-8") as f, open(os.path.join(path, file), "w", encoding="utf-8") as to:
                to.writelines(mark + line.split(tag, 1)[1] for line in list(f)[:only])
        return path

    def test_a_phones_table_has_its_facts_every_step_and_the_words_of_both_rounds(self):
        said = lab.report(self.folder("p1-34-en-landscape", "artifacts", "files"))
        text = "\n".join(said)
        self.assertEqual(re.split(r"  +", said[2]), ["files, round 1", "Maker Sample One", "3906 MB", "50.0 (40)", "40.0 (55)", "25.0 (80)", "20.0 (120)", "MEDIUM",
                                                    "GRAPHICS CHIP"], "a phone's own folder has the folder's name")
        self.assertIn("chip: Maker X100, 8 cores; graphics: Sample GPU 5, Vulkan", text)
        self.assertIn("memory: 3906 MB, free 1100 MB", text)
        steps = [line for line in said if line[:20].rstrip() in ("LOW", "MEDIUM", "HIGH", "EXTREME", "HUD OFF", "SUN SHADOW OFF", "GLOW OFF", "EDGE SMOOTHING OFF",
                                                                 "EXTRA LAMPS OFF", "3D SIZE HALF", "FIGHTERS HIDDEN")]
        self.assertEqual(len(steps), 11)
        self.assertEqual(steps[2].split(), "HIGH 25.0 80 12.0 6.0 36.0 22.5 89 13.3 6.7 40.0".split())
        self.assertRegex(text, r"\nBEST LEVEL +round 1: MEDIUM\nBEST LEVEL +round 2, warm: LOW\nSLOW PART +round 1: GRAPHICS CHIP\n")
        self.assertRegex(text, r"\nHELPS MOST +round 1: 3D SIZE HALF -17\.8 ms, SUN SHADOW OFF -7\.7 ms, HUD OFF -4\.3 ms\n")
        self.assertRegex(text, r"\nmemory +round 1: 3906 MB, free 1100 MB; this app 400 MB, engine 190 MB, driver -\n")
        self.assertRegex(text, r"\nAndroid's count +round 1: 400 MB, of it graphics 60 MB\n")
        self.assertRegex(text, r"\nlongest pictures +round 1: 3 over 50 ms, the longest:\n"
                               r"  134 ms, FIGHT 45\.2 s Hall \(cpu 120\.1 wait 3\.0 draw 12\.0 gpu -, garbage 1\), beside it: heat, screen rate\n")
        self.assertRegex(text, r"\nthe end +round 1: ended after 105 s\n")

    def test_the_labs_phones_and_our_own_stand_in_one_table(self):
        self.folder("lab", "phones", "p1-34-en-landscape", "artifacts", "files")
        self.folder("lab", "phones", "p2-33-en-landscape", "artifacts", "files")
        self.plain("ours")
        said = lab.report(self.dir)
        self.assertEqual([line.split("  ")[0] for line in said[2:7]], ["p1, round 1", "p1, round 2, warm", "p2, round 1", "p2, round 2, warm", "ours"])
        self.assertEqual(said[2].split()[3:], said[6].split()[1:], "the same numbers in either shape")

    def test_plain_files_of_a_phone_of_our_own(self):
        text = "\n".join(lab.report(self.plain("ours")))
        self.assertRegex(text, r"\nHIGH +25\.0 +80 +12\.0 +6\.0 +36\.0\n")
        self.assertRegex(text, r"\nBEST LEVEL +MEDIUM\nSLOW PART +GRAPHICS CHIP\nHELPS MOST +3D SIZE HALF -17\.8 ms")
        self.assertIn("134 ms, FIGHT 45.2 s Hall", text)

    def test_what_a_long_picture_says_of_itself(self):
        # (the newer builds also tell how long the phone had no core free for the game, and the memory at a match's end)
        path = self.plain("ours")
        with open(os.path.join(path, "slowframe.txt"), "w", encoding="utf-8") as f:
            f.write("S 150 ms: cpu 120.1 wait 3.0 draw 12.0 gpu -, no core 45, garbage 2, FIGHT 45.2 s, Hall, with heat, screen rate\n"
                    "S 90 ms: cpu 80.0 wait 1.0 draw 9.0 gpu 40.0, no core 12, garbage 0, Login, with -\n"
                    "S 70 ms: cpu 60.0 wai\n"
                    "S sum Hall: 3000 pictures, 3 over 50 ms\n"
                    "S memory Hall: app 410, engine 190, driver -, free 900 of 3906 MB\n")
        text = "\n".join(lab.report(path))
        self.assertIn("\n  150 ms, FIGHT 45.2 s Hall (cpu 120.1 wait 3.0 draw 12.0 gpu -, no core 45, garbage 2), beside it: heat, screen rate\n"
                      "  90 ms, Login (cpu 80.0 wait 1.0 draw 9.0 gpu 40.0, no core 12), beside it: -\n"
                      "  70 ms, - (cpu 60.0 wai), beside it: -\n"
                      "  sum Hall: 3000 pictures, 3 over 50 ms\n"
                      "  memory Hall: app 410, engine 190, driver -, free 900 of 3906 MB\n", text)

    def test_a_cut_file_is_filled_from_the_others_beside_it(self):
        path = self.plain("ours", only=12)                      # (two steps, then the phone's answer was cut)
        with open(os.path.join(path, "speedtest.txt"), "a", encoding="utf-8") as f:
            f.write("S 3/11 HIGH: fps 2... [truncated, total 2.7 KB]\n")
        with open(os.path.join(SAMPLE, "round1_speedtest.txt"), encoding="utf-8") as f, open(os.path.join(path, "part2.txt"), "w", encoding="utf-8") as to:
            to.writelines("S" + line.split("SPEEDTEST", 1)[1] for line in list(f)[12:])
        text = "\n".join(lab.report(path))
        self.assertRegex(text, r"\nLOW +50\.0 +40 ")
        self.assertRegex(text, r"\nHIGH +25\.0 +80 +12\.0 +6\.0 +36\.0\n")
        self.assertRegex(text, r"\nFIGHTERS HIDDEN +27\.5 ")

    def test_the_labs_own_log_is_read_where_the_drivers_files_did_not_come_back(self):
        log = "01-02 03:04:05.000  1000  1001 I Other   : a line\n"
        for name in ("round1_speedtest.txt", "round1_slowframe.txt"):
            with open(os.path.join(SAMPLE, name), encoding="utf-8") as f:
                log += f.read()
        self.folder("phones", "p1-34-en-landscape", "artifacts", "files")
        for name, content in (("p1-34-en-landscape", log), ("p2-34-en-landscape", log), ("p3-34-en-landscape", log[:50])):
            path = os.path.join(self.dir, "phones", name)
            os.makedirs(path, exist_ok=True)
            with open(os.path.join(path, "logcat"), "w", encoding="utf-8") as f:
                f.write(content)
        self.assertEqual([name for name, _ in lab.phones(self.dir)], ["p1", "p2"], "once each, and none whose log has nothing of the test")
        said = lab.report(self.dir)
        self.assertEqual(said[4].split()[1:], said[2].split()[3:], "the same numbers, in round 1 of p1 and in the log of p2")
        self.assertRegex("\n".join(said[2:5]), r"(?s)^p1, round 1 .*\np1, round 2, warm .*\np2 ")

    def test_only_the_last_of_several_tests_in_one_log_counts(self):
        path = self.plain("ours")
        with open(os.path.join(path, "speedtest.txt"), encoding="utf-8") as f:
            old = f.read().replace("fps 25.0", "fps 11.1").replace("MEDIUM", "LOW")
        with open(os.path.join(path, "speedtest.txt"), encoding="utf-8") as f:
            new = f.read()
        with open(os.path.join(path, "speedtest.txt"), "w", encoding="utf-8") as f:
            f.write(old + new)
        text = "\n".join(lab.report(path))
        self.assertNotIn("11.1", text)
        self.assertRegex(text, r"\nBEST LEVEL +MEDIUM\n")

    def test_before_and_after_stand_side_by_side(self):
        before = self.folder("before", "p1-34-en-landscape", "files")
        after = self.folder("after", "p1-35-en-landscape", "files")
        self.folder("after", "p2-35-en-landscape", "files")
        for n in (1, 2):
            name = os.path.join(after, "round%d_speedtest.txt" % n)
            with open(name, encoding="utf-8") as f:
                new = f.read().replace("fps 25.0", "fps 33.3").replace("fps 22.5", "fps 31.0")
            with open(name, "w", encoding="utf-8") as f:
                f.write(new)
        self.assertTrue(before)
        said = lab.report(os.path.join(self.dir, "before"), os.path.join(self.dir, "after"))
        rows = [line.split() for line in said if line.startswith("HIGH ")]
        self.assertEqual([(r[1], r[6]) for r in rows], [("25.0", "33.3"), ("22.5", "31.0")], "a table for each round, before on the left")
        self.assertRegex("\n".join(said), r"\n +before, round 1 +after, round 1\n")
        self.assertIn("only in one of the two folders: p2", said)
        # one phone in each: they are compared whatever their folders are called
        said = lab.report(self.plain("monday"), self.plain("friday"))
        self.assertEqual(len([line for line in said if line.startswith("HIGH ")]), 1)
        with self.assertRaises(lab.No):
            self.folder("others", "p7-34-en-landscape", "files")
            self.folder("others", "p8-34-en-landscape", "files")
            lab.report(os.path.join(self.dir, "after"), os.path.join(self.dir, "others"))

    def test_a_phone_without_numbers_says_so(self):
        path = self.folder("p1-34-en-landscape", "files")
        for name in os.listdir(path):
            if name.startswith("round2") or name == "round1_slowframe.txt":
                os.remove(os.path.join(path, name))
        with open(os.path.join(path, "round1_speedtest.txt"), "w", encoding="utf-8") as f:
            f.write("01-02 03:04:05.678 5000 5009 I Unity   : SPEEDTEST begins: 11 steps, about a minute\n"
                    "01-02 03:04:05.678 5000 5009 I Unity   : SPEEDTEST stopped: the hall did not open\n")
        with open(os.path.join(path, "result.txt"), "w", encoding="utf-8") as f:
            f.write("not finished: round 1: the speed test ended without numbers (stopped: the hall did not open)\n")
        with open(os.path.join(path, "round1_state.txt"), "a", encoding="utf-8") as f:
            f.write("alive at the end: no\n")
        text = "\n".join(lab.report(self.dir))
        self.assertIn("no numbers", text)
        self.assertIn("NOT FINISHED: ROUND 1: THE SPEED TEST ENDED WITHOUT NUMBERS", text)
        self.assertRegex(text, r"\nNO NUMBERS +stopped: the hall did not open\n")
        self.assertIn("THE GAME WAS GONE AT THE END", text)
        self.assertIn("none over 50 ms", text)
        with self.assertRaises(lab.No):
            os.makedirs(os.path.join(self.dir, "empty"))
            lab.report(os.path.join(self.dir, "empty"))


GH = r"""#!/usr/bin/env python3
# A stand-in for gh: one repository in $STANDIN. The run that is started ends after three looks, with the sample packed with the
# key of its inputs; what was asked is kept in the file "asked".
import json, os, shutil, subprocess, sys, zipfile
S = os.environ["STANDIN"]
args = sys.argv[1:]
body = sys.stdin.read() if "--input" in args else ""
path = next(a for a in args[1:] if a.startswith("repos/"))
def there(name): return os.path.join(S, name)
def text(name, default=""): return open(there(name)).read() if os.path.exists(there(name)) else default
with open(there("asked"), "a") as f: f.write(" ".join(args) + "\n")
def no(why, code=1):
    sys.stderr.write("gh: %s\n" % why); sys.exit(code)
if args[0] != "api": no("only gh api")
if os.path.exists(there("away")): no("error connecting to api.github.com")
looks = int(text("looks", "0"))
RUN = 4711
def jobs():
    steps = [{"name": "The driver, tested and built", "status": "completed" if looks > 1 else "in_progress", "conclusion": "success"},
             {"name": "The phones", "status": "completed" if looks > 2 else "in_progress" if looks > 1 else "queued",
              "conclusion": text("ends", "success") if looks > 2 else None}]
    return {"jobs": [{"id": 1, "name": "changes", "conclusion": "skipped", "steps": []}, {"id": 99, "name": "speedlab", "conclusion": None, "steps": steps}]}
if path.endswith("/dispatches"):
    if os.path.exists(there("refuses")): no("Unexpected inputs provided: [\"speedlab\"] (HTTP 422)")
    open(there("started"), "w").write(body)
    if os.path.exists(there("lost")): no("error connecting to api.github.com")
    if not os.path.exists(there("silent")): print(json.dumps({"workflow_run_id": RUN, "run_url": "x", "html_url": "y"}))
elif "/workflows/" in path:
    runs = [{"id": 1000, "head_branch": "main"}]
    if os.path.exists(there("started")) and not os.path.exists(there("unlisted")):
        runs = [{"id": 4710, "head_branch": "main"}, {"id": RUN, "head_branch": json.loads(text("started"))["ref"]}] + runs
    print(json.dumps({"workflow_runs": runs}))
elif path.endswith("/runs/4710/jobs?per_page=50"):
    print(json.dumps({"jobs": [{"id": 7, "name": "speedlab", "conclusion": "skipped"}]}))
elif path.endswith("/runs/4711/jobs?per_page=50"):
    print(json.dumps(jobs()))
elif path.endswith("/runs/4711"):
    looks += 1
    open(there("looks"), "w").write(str(looks))
    if text("breaks") and looks in (1, 2): no("error connecting to api.github.com")
    print(json.dumps({"id": RUN, "status": "completed" if looks > 2 else "in_progress", "conclusion": text("ends", "success") if looks > 2 else None}))
elif path.endswith("/artifacts"):
    # (the older one is of the run's first try, before it was run again)
    print(json.dumps({"artifacts": [] if os.path.exists(there("nothing")) else [{"id": i, "name": "speedlab-results", "expired": False} for i in (4, 5)]}))
elif path.endswith("/check-runs/99/annotations"):
    print(json.dumps([{"annotation_level": "failure", "message": "the app could not be fetched"}]))
elif path.endswith("/artifacts/5/zip"):
    start = json.loads(text("started"))["inputs"]
    script = '''
      set -euo pipefail; cd "$STANDIN"; rm -rf speedlab; mkdir -p speedlab/phones/p1-34-en-landscape/artifacts
      [ -e no_phone ] || cp -r "$SAMPLE" speedlab/phones/p1-34-en-landscape/artifacts/files; cat words > speedlab/lab.txt
      printf '%s' "$KEY" | base64 -d > results_key; openssl rand -hex 32 > word
      tar -cz speedlab | openssl enc -aes-256-cbc -pbkdf2 -salt -pass file:word -out speedlab.data
      openssl pkeyutl -encrypt -pubin -inkey results_key -pkeyopt rsa_padding_mode:oaep -in word -out speedlab.key'''
    subprocess.run(["bash", "-c", script], check=True, env=dict(os.environ, KEY=start["results_key"]), stdout=subprocess.DEVNULL)
    with zipfile.ZipFile(there("a.zip"), "w") as z:
        for name in ("speedlab.data", "speedlab.key"): z.write(there(name), name)
    sys.stdout.buffer.write(open(there("a.zip"), "rb").read())
else:
    no("Not Found (HTTP 404)")
"""
LINK = "https://files.example.com/private/abcdef0123456789/game?token=made-up-token"


class TheRun(unittest.TestCase):
    def setUp(self):
        self.dir = tempfile.mkdtemp()
        self.addCleanup(shutil.rmtree, self.dir)
        self.github = os.path.join(self.dir, "github")
        os.makedirs(self.github)
        self.github_is(words="the lab's own words\n")
        self.path = os.path.join(self.dir, "bin")
        os.makedirs(self.path)
        with open(os.path.join(self.path, "gh"), "w", encoding="utf-8") as f:
            f.write(GH)
        os.chmod(os.path.join(self.path, "gh"), 0o755)
        self.apk = os.path.join(self.dir, "game.apk")
        with zipfile.ZipFile(self.apk, "w") as z:
            z.writestr("AndroidManifest.xml", "x")
        self.out = os.path.join(self.dir, "private", "run1")

    def github_is(self, *facts, **files):
        for name in facts:
            files[name] = "yes"
        for name, content in files.items():
            with open(os.path.join(self.github, name), "w", encoding="utf-8") as f:
                f.write(content)

    def lab(self, *args, link=LINK, find=1):
        """(exit code, what it printed) of one call; its waits take no time."""
        out = io.StringIO()
        env = {"PATH": self.path + os.pathsep + os.environ["PATH"], "STANDIN": self.github, "SAMPLE": SAMPLE, "SPEEDLAB_LINK": link}
        with mock.patch.dict(os.environ, env), mock.patch.object(lab, "EVERY_S", 0), mock.patch.object(lab, "FIND_S", find), contextlib.redirect_stdout(out):
            try:
                code = lab.main(list(args))
            except lab.No as no:
                code = "NO: %s" % no
        return code, out.getvalue()

    def start(self, *more, **how):
        return self.lab("start", "--apk", self.apk, "--link-env", "SPEEDLAB_LINK", "--phones", "p1", "--out", self.out, *more, **how)

    def asked(self):
        with open(os.path.join(self.github, "asked"), encoding="utf-8") as f:
            return f.read()

    def test_one_command_brings_the_numbers(self):
        code, said = self.start("--ref", "some/branch", "--rounds", "2")
        self.assertEqual(code, 0, said)
        with open(os.path.join(self.github, "started"), encoding="utf-8") as f:
            sent = json.load(f)
        self.assertEqual(sent["ref"], "some/branch")
        self.assertEqual(sorted(sent["inputs"]), ["app_link", "app_sha256", "results_key", "rounds", "speedlab"])
        self.assertEqual([sent["inputs"][k] for k in ("app_link", "rounds", "speedlab")], [LINK, "2", "p1"])
        self.assertRegex(sent["inputs"]["app_sha256"], r"^[0-9a-f]{64}$")
        self.assertIn(b"PUBLIC KEY", base64.b64decode(sent["inputs"]["results_key"]))
        self.assertIn("in_progress: The phones", said)
        self.assertRegex(said, r"\n\d\d:\d\d +0 min  success\n")
        self.assertRegex(said, r"\nHIGH +25\.0 +80 +12\.0 +6\.0 +36\.0 +22\.5 ")
        with open(os.path.join(self.out, "results", "speedlab", "lab.txt"), encoding="utf-8") as f:
            self.assertEqual(f.read(), "the lab's own words\n")

    def test_nothing_private_is_said_or_stands_in_a_command(self):
        code, said = self.start()
        self.assertEqual(code, 0, said)
        for secret in (LINK, "files.example.com", "made-up-token"):
            self.assertNotIn(secret, said)
            self.assertNotIn(secret, self.asked(), "a list of processes would show it")
        self.assertEqual(os.stat(os.path.join(self.out, "key")).st_mode & 0o777, 0o600)
        self.assertEqual(os.stat(self.out).st_mode & 0o777, 0o700)
        self.assertNotIn("key", " ".join(os.listdir(os.path.join(self.out, "results"))))

    def test_the_run_is_found_when_github_does_not_name_it(self):
        self.github_is("silent")
        code, said = self.start("--ref", "some/branch")
        self.assertEqual(code, 0, said)
        self.assertIn("started: run 4711 on some/branch", said, "not the other run that began at the same time")
        shutil.rmtree(self.out)
        for name in ("started", "looks"):
            os.remove(os.path.join(self.github, name))
        self.assertEqual(self.start("--ref", "main", find=-1)[0], 0, "a run on the same branch without our job is not taken")

    def test_a_start_that_did_not_happen_leaves_its_folder_free(self):
        for wrong in ("away", "refuses"):       # (no line to GitHub; a branch that does not have the job yet)
            with self.subTest(wrong):
                self.github_is(wrong)
                self.assertIn("GitHub said no", str(self.start()[0]))
                self.assertEqual(os.listdir(self.out), [], "nothing was begun: no key, and no run to wait for")
                os.remove(os.path.join(self.github, wrong))
        code, said = self.start()
        self.assertEqual(code, 0, "the same command once more: %s" % said)

    def test_a_run_whose_start_had_no_answer_is_not_lost(self):
        self.github_is("lost", "unlisted")
        code, _ = self.start()
        self.assertIn("lab.py wait --out %s" % self.out, str(code), "it may have begun: it is looked for, not started again")
        with open(os.path.join(self.out, "key"), "rb") as f:
            key = f.read()
        self.assertIn("holds something already", str(self.start()[0]))
        self.assertIn("lab.py wait --out %s" % self.out, str(self.lab("wait", "--out", self.out, find=-1)[0]), "GitHub does not list it yet")
        os.remove(os.path.join(self.github, "unlisted"))
        code, said = self.lab("wait", "--out", self.out)
        self.assertEqual(code, 0, said)
        self.assertIn("BEST LEVEL", said)
        self.assertEqual(self.asked().count("/dispatches"), 1, "nothing is started a second time")
        with open(os.path.join(self.out, "key"), "rb") as f:
            self.assertEqual(f.read(), key)

    def test_a_phone_that_brought_nothing_is_named_with_the_reason(self):
        self.github_is(words="ERROR: a word of the lab\np1: Android API 34\np2: left out: the lab has no such phone\np3: Android API 34\n"
                             "p1: finished (12 files, 0.1 MB)\np3: no results\n")
        code, said = self.lab("start", "--apk", self.apk, "--link-env", "SPEEDLAB_LINK", "--phones", "p1,p2,p3", "--out", self.out)
        self.assertEqual(code, "NO: p2: left out: the lab has no such phone; p3: no results")
        self.assertRegex(said, r"\nHIGH +25\.0 ", "the others' numbers are there")
        self.assertIn("  ERROR: a word of the lab\n", said)

    def test_a_visit_that_brought_no_phone_says_why(self):
        self.github_is("no_phone", ends="failure", words="Uploading\nERROR: Not enough test quota to run the executions in this matrix..\np1: no results\n")
        code, said = self.start()
        self.assertEqual(code, "NO: p1: no results")
        self.assertIn("the job stopped at: The phones", said)
        self.assertIn("ERROR: Not enough test quota", said)

    def test_a_phone_that_did_not_finish_is_named_in_the_last_line(self):
        sample = os.path.join(self.dir, "sample")
        shutil.copytree(SAMPLE, sample)
        for result, words in (("not finished: round 1: the game died after 72 s\n", "not finished: round 1: the game died after 72 s"),
                              (None, "not finished: it was cut off")):
            with self.subTest(words):
                os.remove(os.path.join(sample, "result.txt"))
                if result:
                    with open(os.path.join(sample, "result.txt"), "w", encoding="utf-8") as f:
                        f.write(result)
                self.out += "x"
                with mock.patch.object(sys.modules[__name__], "SAMPLE", sample):
                    code, said = self.start()
                self.assertEqual(code, "NO: p1: " + words)
                self.assertRegex(said, r"\nHIGH +25\.0 ")

    def test_a_broken_line_while_it_waits_is_no_end(self):
        self.github_is("breaks")
        code, said = self.start()
        self.assertEqual(code, 0, said)
        self.assertIn("GitHub does not answer", said)

    def test_a_run_without_results_says_where_it_stopped(self):
        self.github_is("nothing", ends="failure")
        code, said = self.start()
        self.assertEqual(code, "NO: the run has no results")
        self.assertIn("the job stopped at: The phones", said)
        self.assertIn("the app could not be fetched", said)

    def test_a_stopped_program_goes_on_with_its_run(self):
        self.assertEqual(self.start()[0], 0)
        shutil.copytree(SAMPLE, os.path.join(self.out, "results", "speedlab", "phones", "p7-34-en-landscape"))
        code, said = self.lab("wait", "--out", self.out)
        self.assertEqual(code, 0, said)
        self.assertIn("BEST LEVEL", said)
        self.assertNotIn("p7", said, "what an earlier fetch had brought does not stand among the new results")
        self.assertEqual(self.asked().count("/dispatches"), 1, "nothing is started a second time")
        self.assertIn("no run was begun", self.lab("wait", "--out", self.dir)[0])

    def test_what_is_refused_before_anything_is_started(self):
        with open(os.path.join(self.dir, "no.apk"), "w", encoding="utf-8") as f:
            f.write("x")
        inside = os.path.join(self.dir, "repo")
        subprocess.run(["git", "init", "-q", inside], check=True)
        full = os.path.join(self.dir, "full")
        os.makedirs(os.path.join(full, "x"))
        base = {"--apk": self.apk, "--link-env": "SPEEDLAB_LINK", "--phones": "p1", "--out": self.out}
        for change, why in (({"--apk": os.path.join(self.dir, "no.apk")}, "no Android app"), ({"--link-env": "NO_SUCH_VARIABLE"}, "no https address"),
                            ({"--phones": "p1,p2,p3,p4,p5,p6"}, "one to five"), ({"--phones": "p1 p2"}, "one to five"),
                            ({"--out": os.path.join(inside, "new", "folder")}, "outside of every repository"), ({"--out": full}, "holds something already")):
            with self.subTest(why):
                code, _ = self.lab("start", *[x for pair in dict(base, **change).items() for x in pair])
                self.assertIn(why, str(code))
        for link in ("http://files.example.com/x", 'https://files.example.com/"x', "", "https://a b"):
            self.assertIn("no https address", str(self.start(link=link)[0]))
        self.assertFalse(os.path.exists(os.path.join(self.github, "started")))
        self.github_is("refuses")
        code, said = self.start()
        self.assertIn("Unexpected inputs", str(code), "GitHub's own word, when a branch does not have the job yet")
        self.assertNotIn("example.com", str(code) + said)


if __name__ == "__main__":
    unittest.main()
