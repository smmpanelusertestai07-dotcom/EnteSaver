#!/usr/bin/env python3
"""Tests of .github/workflows/lonewolf-arena.yml, read as text (no YAML module, no network): what it
downloads is checked before it is used, its actions are pinned, nothing but the public npm packages goes
into a cache, and the job "changes" starts each job for the changes that need it (its real script, with a
stand-in for gh). ONE job reads ONE secret, the key of a phone lab, in one step, and only in a run that was
started by hand: "speedlab". Its real scripts run here from the inputs to the encrypted results, with
stand-ins for the lab's programs, and each rule that keeps the key, the app's address and the results to
ourselves is shown to go red when the line that holds it is taken out. The tests of that job's own programs
(tools/ci/speedlab/test_lab.py) are run too. Run by tools/qa/run_checks.sh (step workflow).

  python3 tools/qa/test_workflow.py
"""
import base64
import glob
import hashlib
import json
import os
import re
import shutil
import signal
import subprocess
import sys
import tempfile
import time
import unittest

sys.dont_write_bytecode = True
HERE = os.path.dirname(os.path.abspath(__file__))
WORKFLOW = os.path.normpath(os.path.join(HERE, "..", "..", "..", ".github", "workflows", "lonewolf-arena.yml"))
SPEEDLAB = os.path.normpath(os.path.join(HERE, "..", "ci", "speedlab"))
sys.path.insert(0, SPEEDLAB)
import lab  # noqa: E402  (our side of the job "speedlab": it opens what the job has packed)

GH = """#!/usr/bin/env bash
# A stand-in for gh api: says what it was asked, then the files of the change (or that it cannot say).
echo "$*" >> "$STANDIN_LOG"
[ -z "${STANDIN_FAILS:-}" ] || { echo "HTTP 404" >&2; exit 1; }
cat "$STANDIN_FILES"
"""
CURL = """#!/usr/bin/env bash
# A stand-in for curl -o <file> <address>: the file holds its own name.
while [ "$1" != -o ]; do shift; done
printf '%s' "$2" > "$2"
"""
SAYS = """#!/usr/bin/env bash
echo "${0##*/} $*" >> "$STANDIN_LOG"
"""


def read():
    with open(WORKFLOW, encoding="utf-8") as f:
        return f.read()


def jobs(text):
    """The workflow's jobs: {name: its lines}, comment lines left out."""
    out, name = {}, None
    for line in text.split("\njobs:\n", 1)[1].splitlines():
        m = re.match(r"^  (\w+):$", line)
        if m:
            name = m.group(1)
            out[name] = []
        elif name and not line.lstrip().startswith("#"):
            out[name].append(line)
    return {k: "\n".join(v) for k, v in out.items()}


def steps(job):
    """A job's steps, each as text."""
    return ["      - " + s for s in re.split(r"^      - ", job, flags=re.M)[1:]]


def unchecked_downloads(workflow):
    """The steps that fetch more than they check."""
    return [step for job in jobs(workflow).values() for step in steps(job)
            if len(re.findall(r"\b(?:curl|wget)\s", step)) > len(re.findall(r"\| sha(?:256|512)sum -c --quiet -", step))]


def unpinned_actions(workflow):
    return [u for u in re.findall(r"\buses: (.*)", workflow) if not re.fullmatch(r"[\w.-]+/[\w./-]+@[0-9a-f]{40} # v\d+\.\d+\.\d+", u)]


def script(step):
    """The shell script of a step's "run: |"."""
    lines = step.split("run: |\n", 1)[1].splitlines()
    return "\n".join(line[10:] for line in lines) + "\n"


@unittest.skipUnless(os.path.exists(WORKFLOW), "a copy of the game without the repository's workflow")
class Workflow(unittest.TestCase):
    def setUp(self):
        self.jobs = jobs(read())
        self.steps = [(name, s) for name, job in self.jobs.items() for s in steps(job)]
        self.assertGreater(len(self.steps), 20, "the steps are read")

    def test_every_download_is_checked_before_it_is_used(self):
        self.assertEqual(unchecked_downloads(read()), [])
        self.assertGreaterEqual(sum(len(re.findall(r"\bcurl\s", s)) for _, s in self.steps), 3, "Godot, our app for the phone lab, Gradle")
        # (Godot's own two sums, for the version the job names, whole)
        for key in ("GODOT_SHA512", "GODOT_TEMPLATES_SHA512"):
            self.assertRegex(self.jobs["android"], r'\n      %s: "[0-9a-f]{128}"' % key)
        self.assertNotRegex(read(), r"pip install", "a package without a checksum")

    def test_godot_is_unpacked_only_when_it_is_the_published_file(self):
        step = next(s for s in steps(self.jobs["android"]) if "- name: Install Godot" in s)
        names = ["Godot_v9.8.7-stable_linux.x86_64.zip", "Godot_v9.8.7-stable_export_templates.tpz"]
        sums = [hashlib.sha512(n.encode()).hexdigest() for n in names]
        for what, engine, templates, unpacked in (("both right", sums[0], sums[1], 2), ("another engine", "0" * 128, sums[1], 0),
                                                  ("other templates", sums[0], sums[0], 1), ("no checksum", "", "", 0)):
            with self.subTest(what), tempfile.TemporaryDirectory() as d:
                for name, text in (("curl", CURL), ("unzip", SAYS), ("sudo", SAYS), ("godot", SAYS), ("step.sh", script(step)), ("log", "")):
                    with open(os.path.join(d, name), "w", encoding="utf-8") as f:
                        f.write(text)
                    os.chmod(os.path.join(d, name), 0o755)
                env = {"PATH": d + os.pathsep + os.environ["PATH"], "HOME": d, "STANDIN_LOG": os.path.join(d, "log"),
                       "GODOT_VERSION": "9.8.7", "GODOT_SHA512": engine, "GODOT_TEMPLATES_SHA512": templates}
                run = subprocess.run(["bash", "--noprofile", "--norc", "-eo", "pipefail", "step.sh"], cwd=d, env=env, capture_output=True, text=True, timeout=60)
                with open(os.path.join(d, "log"), encoding="utf-8") as f:
                    log = f.read()
                self.assertEqual(log.count("unzip "), unpacked, log + run.stderr)
                self.assertEqual(run.returncode == 0, unpacked == 2, run.stderr)
                self.assertEqual("godot --version" in log, unpacked == 2)

    def test_every_action_is_pinned(self):
        self.assertGreater(len(re.findall(r"\buses: (.*)", read())), 10)
        self.assertEqual(unpinned_actions(read()), [])

    def test_no_job_keeps_anything_in_a_cache_but_the_public_npm_packages(self):
        # (anybody who can open a pull request can read a cache of this repository)
        self.assertNotIn("actions/cache", "\n".join(self.jobs.values()))
        for name, step in self.steps:
            for value in re.findall(r"^\s+cache: (.*)$", step, flags=re.M):
                self.assertEqual(value, "npm", name)

    def look(self, event, files, fails=False):
        """What the job "changes" says for a change of these files: ({godot, world}, what gh was asked)."""
        step = next(s for s in steps(self.jobs["changes"]) if "id: look" in s)
        with tempfile.TemporaryDirectory() as d:
            for name, text in (("gh", GH), ("files", "".join(f + "\n" for f in files)), ("step.sh", script(step)), ("log", "")):
                with open(os.path.join(d, name), "w", encoding="utf-8") as f:
                    f.write(text)
            os.chmod(os.path.join(d, "gh"), 0o755)
            env = {
                "PATH": d + os.pathsep + os.environ["PATH"], "GITHUB_OUTPUT": os.path.join(d, "out"), "GITHUB_REPOSITORY": "o/r",
                "GITHUB_SHA": "b" * 40, "EVENT": event, "PR": "7", "BEFORE": "a" * 40, "GH_TOKEN": "none",
                "STANDIN_LOG": os.path.join(d, "log"), "STANDIN_FILES": os.path.join(d, "files"), "STANDIN_FAILS": "1" if fails else "",
            }
            # (as GitHub runs `shell: bash`)
            run = subprocess.run(["bash", "--noprofile", "--norc", "-eo", "pipefail", os.path.join(d, "step.sh")],
                                 env=env, capture_output=True, text=True, timeout=60)
            if run.returncode:
                return None, run.stderr
            with open(os.path.join(d, "out"), encoding="utf-8") as f:
                out = dict(line.split("=", 1) for line in f.read().splitlines())
            with open(os.path.join(d, "log"), encoding="utf-8") as f:
                return out, f.read()

    def test_each_job_runs_for_the_changes_that_need_it(self):
        game = "LoneWolfArena/"
        cases = [
            ("only the Unity project", "pull_request", [game + "Unity/Assets/A.cs", game + "Unity/Tools/b.sh"], "false", "false"),
            ("the Godot game", "pull_request", [game + "scripts/net.gd"], "true", "false"),
            ("the world", "pull_request", [game + "server/world/world.mjs"], "true", "true"),
            ("the match server, and the Unity project", "pull_request", [game + "Unity/A.cs", game + "server/match/src/room.js"], "true", "true"),
            ("wa-api", "pull_request", [game + "server/src/settle.js"], "true", "true"),
            ("the job itself", "pull_request", [".github/workflows/lonewolf-arena.yml"], "true", "true"),
            ("other parts of the server", "pull_request", [game + "server/admin/src/home.js", game + "server/dl/src/page.js", game + "server/worlds.txt"], "true", "false"),
            ("a list as long as GitHub's longest", "pull_request", [game + "Unity/%d.cs" % i for i in range(3000)], "true", "true"),
            ("a list with nothing in it", "pull_request", [], "true", "true"),
            ("a push of the Unity project", "push", [game + "Unity/A.cs"], "true", "false"),
            ("a push of the world", "push", [game + "server/world/test/kit.test.mjs"], "true", "true"),
            ("a match host's kit", "push", [game + "server/house/machine/setup.sh"], "true", "true"),
            ("a push as long as GitHub's longest list", "push", [game + "Unity/%d.cs" % i for i in range(300)], "true", "true"),
            ("a run by hand", "workflow_dispatch", [], "true", "true"),
        ]
        for what, event, files, godot, world in cases:
            with self.subTest(what):
                out, asked = self.look(event, files)
                self.assertEqual(out, {"godot": godot, "world": world}, asked)
                want = {"pull_request": "repos/o/r/pulls/7/files", "push": "repos/o/r/compare/%s...%s" % ("a" * 40, "b" * 40)}.get(event)
                self.assertEqual(asked.count("\n"), 1 if want else 0)
                self.assertIn(want or "", asked)

    def test_a_push_github_cannot_compare_runs_everything(self):
        out, _ = self.look("push", [], fails=True)   # (a new branch, a forced push)
        self.assertEqual(out, {"godot": "true", "world": "true"})

    def test_the_worlds_job(self):
        job = self.jobs["world"]
        self.assertRegex(job, r"\n?    needs: changes\n    if: needs\.changes\.outputs\.world == 'true'\n")
        self.assertRegex(self.jobs["changes"], r"\n      world: \$\{\{ steps\.look\.outputs\.world \}\}\n")
        self.assertIn("node --disable-warning=ExperimentalWarning --test world/test/*.test.mjs house/test/*.test.mjs\n", job)
        self.assertRegex(job, r'node-version: "22"')
        self.assertNotIn("secrets.", job)
        self.assertNotIn("permissions:", job, "the workflow's own: to read the repository, no more")
        self.assertIn("persist-credentials: false", job)

    def test_the_runs_by_hand_have_their_job_for_themselves(self):
        self.assertRegex(self.jobs["match_host"],
                         r"^    if: github\.event_name == 'workflow_dispatch' && inputs\.rehearsal != '' && inputs\.speedlab == ''\n")
        self.assertIn('run: house/rehearsal.sh "$GITHUB_SHA" "$LOAD"', self.jobs["match_host"])
        self.assertNotIn("permissions:", self.jobs["match_host"])
        for name in ("changes", "server", "unity_free"):
            self.assertIn("\n    if: github.event_name != 'workflow_dispatch' || (inputs.rehearsal == '' && inputs.speedlab == '')\n",
                          "\n" + self.jobs[name], name)
        for name in ("android", "world"):
            self.assertIn("needs: changes", self.jobs[name], "it is left out with the job it waits for: " + name)
        self.assertEqual(sorted(self.jobs), ["android", "changes", "match_host", "server", "speedlab", "unity_free", "world"], "each is named here")
        head = read().split("\njobs:\n", 1)[0]
        self.assertIn("inputs.speedlab != '' && 'speedlab' || inputs.rehearsal != '' && 'rehearsal' || 'ci'", head, "a push does not end one of them")
        self.assertIn("\n  cancel-in-progress: ${{ inputs.speedlab == '' }}\n", head, "the next visit to the lab does not end the last")
        for event in ("push", "pull_request"):
            self.assertIn("\n  %s:\n" % event, head)
        self.assertNotRegex(head, r"\n  (?:workflow_run|pull_request_target|issue_comment|repository_dispatch|schedule|workflow_call):")


# ====================================================================== the job "speedlab"

# A stand-in for every program of the job that is not on this machine or would reach the lab. Each answers these very words as
# the real one does, in its shape, and notes what it was asked in $STANDIN/log. What is in the folder $STANDIN is this run's
# case. (All names, numbers and addresses are made up.)
PROGRAM = r"""#!/usr/bin/env python3
import base64, json, os, re, shutil, signal, stat, subprocess, sys, time
S, me, args = os.environ["STANDIN"], os.path.basename(sys.argv[0]), sys.argv[1:]
def path(name): return os.path.join(S, name)
def there(name): return os.path.exists(path(name))
def text(name):
    with open(path(name), encoding="utf-8") as f: return f.read()
def err(*words): print(*words, file=sys.stderr, flush=True)
def write(name, content):
    os.makedirs(os.path.dirname(name), exist_ok=True)
    with open(name, "w", encoding="utf-8") as f: f.write(content)
def value(flag): return args[args.index(flag) + 1]
with open(path("log"), "a", encoding="utf-8") as f: f.write(" ".join([me] + args) + "\n")
key = json.loads(text("key.json")) if there("key.json") else {}

if me == "curl" and "--config" in args:
    asked = re.fullmatch(r'url = "(.*)"\n', sys.stdin.read()).group(1)
    host = asked.split("/")[2]
    if there("no_app"):
        err("curl: (22) The requested URL returned error: 403 at https://%s" % host); sys.exit(22)
    if asked != text("link"): err("curl: (6) Could not resolve host: " + host); sys.exit(6)
    shutil.copy(path("game.apk"), value("-o"))
elif me == "curl":
    write(value("-o"), "stand-in for " + args[-1])
elif me == "unzip":
    gradle = os.path.join(value("-d"), "gradle-8.14.3", "bin", "gradle")
    os.makedirs(os.path.dirname(gradle)); shutil.copy(sys.argv[0], gradle)
elif me == "sleep":
    pass
elif me == "timeout":
    # (the time is up as soon as the program waits for a phone that does not come)
    if args[:3] != ["--signal=INT", "--kill-after=60", "40m"]: err("another clock: %s" % args[:3]); sys.exit(125)
    p = subprocess.Popen(args[3:])
    while p.poll() is None and not there("waits"): time.sleep(0.05)
    if p.poll() is None: p.send_signal(signal.SIGINT); p.wait(); sys.exit(124)
    sys.exit(p.returncode)
elif me == "gradle":
    if there("no_build"):
        if text("no_build") == "once": os.remove(path("no_build"))
        err("1 test failed"); sys.exit(1)
    write("app/build/outputs/apk/debug/app-debug.apk", "driver")
    write("app/build/outputs/apk/androidTest/debug/app-debug-androidTest.apk", "test")
elif me == "aapt2":
    if there("badging"): sys.stdout.write(text("badging"))
    else: err("error: failed to open APK"); sys.exit(1)
elif me == "gcloud" and args[:2] == ["auth", "activate-service-account"]:
    given = value("--key-file")
    modes = [oct(stat.S_IMODE(os.stat(p).st_mode)) for p in (os.path.dirname(given), given)]
    with open(path("log"), "a", encoding="utf-8") as f: f.write("key file: %s, whole: %s\n" % (" ".join(modes), open(given).read() == text("key.json")))
    if there("key_refused"):
        err("ERROR: (gcloud.auth.activate-service-account) There was a problem refreshing auth tokens for account " + key["client_email"]); sys.exit(1)
    write(os.path.join(os.environ["CLOUDSDK_CONFIG"], "legacy_credentials", key["client_email"], "adc.json"), text("key.json"))
    err("Activated service account credentials for: [%s]" % key["client_email"])
elif me == "gcloud" and args[:3] == ["config", "set", "project"]:
    err("Updated property [core/project]." if args[3] == key["project_id"] else "WARNING: You do not appear to have access to project [%s]" % args[3])
elif me == "gcloud" and args[:2] == ["services", "enable"]:
    if there("no_services"):
        err("ERROR: (gcloud.services.enable) PERMISSION_DENIED: Not found or permission denied for service(s) on " + key["project_id"]); sys.exit(1)
    err('Operation "operations/acat.p2-1234-5678" finished successfully.')
elif me == "gcloud" and args[:5] == ["firebase", "test", "android", "models", "list"]:
    print(text("models.json"))
elif me == "gcloud" and args[:4] == ["firebase", "test", "android", "run"]:
    devices = [dict(p.split("=") for p in args[i + 1].split(",")) for i, a in enumerate(args) if a == "--device"]
    where, bucket, project = value("--results-dir"), text("bucket_name"), key["project_id"]
    err("Have questions, feedback, or issues? Get support by visiting:\n  https://firebase.google.com/support/\n")
    for flag in ("--app", "--test", "--additional-apks"):
        if not os.path.isfile(value(flag)): err("ERROR: (gcloud.firebase.test.android.run) [%s] not found" % value(flag)); sys.exit(1)
        err("Uploading [%s] to Firebase Test Lab..." % value(flag))
        write(path("bucket/%s/%s" % (where, os.path.basename(value(flag)))), "an app")
    err("Raw results will be stored in your GCS bucket at [https://console.developers.google.com/storage/browser/%s/%s/]\n" % (bucket, where))
    if there("no_quota"):
        err("ERROR: (gcloud.firebase.test.android.run) Matrix [matrix-1x2y3z] failed during validation: "
            "Not enough test quota to run the executions in this matrix.."); sys.exit(1)
    page = "https://console.firebase.google.com/project/%s/testlab/histories/bh.12ab/matrices/123456" % project
    err("Test [matrix-1x2y3z] has been created in the Google Cloud.\nFirebase Test Lab will execute your instrumentation test on %d device(s)." % len(devices))
    err("Creating individual test executions...\n......done.\n\nTest results will be streamed to [ %s ]." % page)
    err("12:00:07 Test matrix status: Pending:%d" % len(devices))
    late = text("late").split(",") if there("late") else []
    rows, bad = [], 0
    for d in devices:
        if d["model"] in late: continue
        axis = "%s-%s-en-%s" % (d["model"], d["version"], d["orientation"])
        case = path("phone_" + d["model"])
        to = path("bucket/%s/%s" % (where, axis))
        write(to + "/logcat", "01-02 03:04:05.678  5000  5009 I Unity   : a line\n")
        write(to + "/instrumentation.results", "INSTRUMENTATION_CODE: -1\n")
        if os.path.isdir(case):
            shutil.copytree(case, to + "/artifacts/sdcard" + value("--directories-to-pull")[len("/sdcard"):])
        fine = os.path.isdir(case) and open(case + "/result.txt").read() == "finished\n"
        bad += not fine
        rows.append("| %s | %s | %s |" % ("Passed" if fine else "Failed", axis, "1 test cases passed" if fine else "1 test cases failed"))
    if late:
        write(path("waits"), str(os.getpid()))
        try: time.sleep(60)
        except KeyboardInterrupt: err("\n\nCancelling test [matrix-1x2y3z]...\n\n\nTest matrix has been cancelled."); sys.exit(19)
    err("12:07:31 Test matrix status: Finished:%d\n\nInstrumentation testing complete.\n\nMore details are available at [ %s ]." % (len(devices), page))
    print("\n".join(["| OUTCOME | TEST_AXIS_VALUE | TEST_DETAILS |"] + rows))
    sys.exit(10 if bad else 0)
elif me == "gsutil":
    # (it takes the key that gcloud has put there for it, and keeps a copy of its own, in base64, in the home folder)
    with open(os.path.join(os.environ["CLOUDSDK_CONFIG"], "legacy_credentials", key["client_email"], "adc.json"), "rb") as f:
        write(os.path.join(os.environ["HOME"], ".gsutil", "credstore2"), json.dumps({"credentials": {"v1": base64.b64encode(f.read()).decode()}}))
    source, to = path("bucket/" + args[-2][len("gs://%s/" % text("bucket_name")):]), args[-1]
    if not os.path.isdir(source): err("CommandException: arg (%s) does not name a directory, bucket, or bucket subdir." % args[-2]); sys.exit(1)
    for d, _, names in os.walk(source):
        for name in names:
            rel = os.path.relpath(os.path.join(d, name), source)
            if not re.match(value("-x"), rel):
                os.makedirs(os.path.dirname(os.path.join(to, rel)), exist_ok=True); shutil.copy(os.path.join(d, name), os.path.join(to, rel))
else:
    err("the stand-in does not know: %s %s" % (me, " ".join(args))); sys.exit(99)
"""

HOST = "files.example.com"
LINK = "https://%s/private/0123456789abcdef/game%%2Ftest%%25.apk?token=made-up-token" % HOST
OUR_GAME = "org.example.game"                       # (stands in the made-up BuildInfo.cs)
BUILD_INFO = 'public const string ReleasePackage = "%s";\npublic const string TestWorldPackage = "%s.world";\n' % (OUR_GAME, OUR_GAME)
BADGING = "package: name='%s' versionCode='1004' versionName='1.2.3-test.4'\nminSdkVersion:'26'\nnative-code: 'arm64-v8a'\n"
PROJECT, MAIL, BUCKET = "made-up-project-7", "visitor@example.com", "made-up-bucket-1a2b3c"
KEY_TEXT = "made up, and no key at all: 0123456789"
LAB_KEY = json.dumps({"type": "service_account", "project_id": PROJECT, "private" + "_key": KEY_TEXT, "client_email": MAIL}, indent=2)
GRADLE_SHA256 = "bd71102213493060956ec229d946beee57158dbd89d0e62b91bca0fa2c5f3531"
ABOVE = "above "                                    # (what GitHub prints above a step: its script and its environment)
FOLDER = "LoneWolfArena/tools/ci/speedlab"
PACKAGES = "LoneWolfArena/Unity/Assets/WolfArena/Scripts/Core"


def a_phone(name, form="PHYSICAL"):
    return {"id": name, "name": "Sample " + name, "manufacturer": "Maker", "form": form, "supportedVersionIds": ["33", "34"],
            "supportedAbis": ["arm64-v8a", "armeabi-v7a"], "perVersionInfo": [{"versionId": v, "deviceCapacity": "DEVICE_CAPACITY_HIGH"} for v in ("33", "34")]}


class Visit:
    """One run of the job "speedlab" on this machine: the steps of `workflow` in their order, as GitHub runs them."""

    def __init__(self, workflow, case, tmp, public):
        self.tmp, self.case, self.steps = tmp, case, steps(jobs(workflow)["speedlab"])
        self.standin, self.temp, self.work = (os.path.join(tmp, n) for n in ("standin", "temp", "work"))
        self.sdk = os.path.join(tmp, "sdk")
        for d in (self.standin, self.temp, self.work, os.path.join(tmp, "home"), os.path.join(tmp, "bin"), os.path.join(self.sdk, "platforms", "android-35"),
                  os.path.join(self.sdk, "build-tools", "36.0.0")):
            os.makedirs(d)
        for program in ["bin/" + n for n in ["curl", "unzip", "gcloud", "gsutil", "sleep"] + case.get("programs", [])] + ["sdk/build-tools/36.0.0/aapt2"]:
            write(os.path.join(tmp, program), PROGRAM)
            os.chmod(os.path.join(tmp, program), 0o755)
        app = b"the app itself"
        files = {"link": LINK, "log": "", "bucket_name": BUCKET, "badging": BADGING % (OUR_GAME + ".unity"), "key.json": LAB_KEY,
                 "models.json": json.dumps([a_phone("p1"), a_phone("p2"), a_phone("v1", form="VIRTUAL")]), "game.apk": app.decode()}
        files.update(case.get("files", {}))
        for name, content in files.items():
            if content is not None:
                write(os.path.join(self.standin, name), content)
        for name, result in case.get("phones", {"p1": "finished\n", "p2": "finished\n"}).items():
            if result is not None:
                shutil.copytree(os.path.join(SPEEDLAB, "app", "src", "test", "resources", "sample"), os.path.join(self.standin, "phone_" + name))
                write(os.path.join(self.standin, "phone_" + name, "result.txt"), result)
        inputs = {"rehearsal": "", "speedlab": "p1,p2", "app_link": LINK, "app_sha256": hashlib.sha256(app).hexdigest(), "results_key": public, "rounds": "2"}
        self.inputs = dict(inputs, **case.get("inputs", {}))
        write(os.path.join(tmp, "event.json"), json.dumps({"inputs": self.inputs, "ref": "refs/heads/main"}))
        write(os.path.join(tmp, "github_env"), "")
        self.log, self.codes, self.uploads, self.env = [], {}, {}, {}

    def run(self, until=None):
        failed = False
        for step in self.steps:
            name = re.match(r"      - name: (.*)", step).group(1)
            if until and until in name:
                break
            if failed and "\n        if: always()\n" not in step:
                continue
            if "\n        uses: " in step:
                self.action(step)
                continue
            self.codes[name] = self.shell(name, step)
            failed = failed or self.codes[name] != 0
        return self

    def action(self, step):
        """The two actions: the checkout brings the folders it names, the upload takes the files it names."""
        if "uses: actions/checkout@" in step:
            for folder in re.findall(r"^            (LoneWolfArena\S+)$", step, flags=re.M):
                if folder == FOLDER:
                    shutil.copytree(SPEEDLAB, os.path.join(self.work, folder), ignore=shutil.ignore_patterns("build", ".gradle"))
                elif folder == PACKAGES:
                    write(os.path.join(self.work, folder, "BuildInfo.cs"), BUILD_INFO)
        elif "uses: actions/upload-artifact@" in step:
            for name in re.findall(r"^            (\S.*)$", step, flags=re.M):
                name = name.replace("${{ runner.temp }}", self.temp)
                for f in [name] if os.path.isfile(name) else glob.glob(os.path.join(name, "**", "*"), recursive=True):
                    if os.path.isfile(f):
                        with open(f, "rb") as content:
                            self.uploads[os.path.relpath(f, self.temp)] = content.read()

    def ready(self, step):
        """(the environment, the folder, the file) of a step's script."""
        env = {"PATH": os.path.join(self.tmp, "bin") + os.pathsep + os.environ["PATH"], "HOME": os.path.join(self.tmp, "home"), "LANG": "C.UTF-8",
               "RUNNER_TEMP": self.temp, "GITHUB_EVENT_PATH": os.path.join(self.tmp, "event.json"), "GITHUB_ENV": os.path.join(self.tmp, "github_env"),
               "GITHUB_RUN_ID": "4711", "GITHUB_RUN_ATTEMPT": "1", "GITHUB_WORKSPACE": self.work, "ANDROID_HOME": self.sdk, "JAVA_HOME_17_X64": "/no/java",
               "STANDIN": self.standin, "PYTHONDONTWRITEBYTECODE": "1"}
        with open(env["GITHUB_ENV"], encoding="utf-8") as f:
            self.env = dict(line.split("=", 1) for line in f.read().splitlines())
        own = re.search(r"\n        env:\n((?:          \w+: .*\n)+)", step)
        for key, value in re.findall(r"^          (\w+): (.*)$", own.group(1), flags=re.M) if own else []:
            env[key] = self.case.get("secret", LAB_KEY) if value == "${{ secrets.GCP_TESTLAB_KEY }}" else value
        env.update(self.env)
        where = re.search(r"^        working-directory: (\S+)$", step, flags=re.M)
        file = os.path.join(self.tmp, "step.sh")
        # (the stand-in for Gradle's file has a checksum of its own)
        standin = b"stand-in for https://services.gradle.org/distributions/gradle-8.14.3-bin.zip"
        write(file, script(step).replace(self.case.get("gradle", GRADLE_SHA256), hashlib.sha256(standin).hexdigest()))
        return env, os.path.join(self.work, where.group(1)) if where else self.work, file

    def shell(self, name, step):
        env, folder, file = self.ready(step)
        # (GitHub prints a step's script and its environment above what it says)
        self.log.append((ABOVE + name, script(step) + "".join("  %s: %s\n" % kv for kv in self.env.items())))
        run = subprocess.run(["bash", "--noprofile", "--norc", "-eo", "pipefail", file], cwd=folder, env=env, capture_output=True, text=True, timeout=120,
                             stdin=subprocess.DEVNULL)
        self.log.append((name, run.stdout + run.stderr))
        return run.returncode

    def log_of(self, parts):
        return "".join(line for part in parts for line in part.splitlines(True) if not line.startswith("::add-mask::"))

    def said(self):
        """What the steps themselves printed (GitHub does not show the lines of the masks)."""
        return self.log_of(part for name, part in self.log if not name.startswith(ABOVE))

    def public(self):
        """The whole public log: what GitHub prints above each step, too."""
        return self.log_of(part for _, part in self.log)

    def masks(self):
        return [line[len("::add-mask::"):].replace("%0A", "\n").replace("%0D", "\r").replace("%25", "%")
                for _, part in self.log for line in part.splitlines() if line.startswith("::add-mask::")]

    def asked(self):
        with open(os.path.join(self.standin, "log"), encoding="utf-8") as f:
            return f.read()

    def files_with(self, words):
        """The files of the machine that hold one of these words, also in base64; the stand-ins' and the event's own left out."""
        out = []
        for root in (self.temp, self.work, os.path.join(self.tmp, "home")):
            for d, _, names in os.walk(root):
                for n in names:
                    with open(os.path.join(d, n), "rb") as f:
                        content = f.read()
                    content += b" ".join(base64.b64decode(x[:len(x) // 4 * 4]) for x in re.findall(rb"[A-Za-z0-9+/]{32,}", content))
                    out += [os.path.relpath(os.path.join(d, n), self.tmp) for w in words if w.encode() in content]
        return sorted(set(out))


def write(path, content):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w", encoding="utf-8") as f:
        f.write(content)


@unittest.skipUnless(os.path.exists(WORKFLOW), "a copy of the game without the repository's workflow")
class SpeedLab(unittest.TestCase):
    """The job "speedlab": what must hold, and that each rule sees it when its line is gone."""

    @classmethod
    def setUpClass(cls):
        cls.dir = tempfile.mkdtemp()
        cls.addClassCleanup(shutil.rmtree, cls.dir)
        cls.private = os.path.join(cls.dir, "key")
        with open(cls.private, "wb") as f:
            f.write(lab.openssl("genpkey", "-quiet", "-algorithm", "RSA", "-pkeyopt", "rsa_keygen_bits:3072"))
        cls.public = base64.b64encode(lab.openssl("pkey", "-in", cls.private, "-pubout")).decode()
        cls.whole = {}

    def visit(self, workflow=None, until=None, **case):
        """A run of the job as the workflow has it, or as this text has it."""
        return Visit(workflow or read(), case, tempfile.mkdtemp(dir=self.dir), self.public).run(until)

    def good(self, workflow=None):
        """The run in which all goes well: two phones, two rounds (made once for each text)."""
        workflow = workflow or read()
        if workflow not in self.whole:
            self.whole[workflow] = self.visit(workflow)
        return self.whole[workflow]

    # ------------------------------------------------------------ the rules, each for a text of the workflow

    def private_words(self, visit):
        """What no line of the public log may hold: the inputs, the lab's names for us, its programs' own words."""
        return [LINK, HOST, "0123456789abcdef", "made-up-token", self.public[:40], self.public[-40:], visit.inputs["app_sha256"], PROJECT, MAIL, BUCKET, KEY_TEXT,
                "matrix-1x2y3z", "Uploading", "ERROR: ("]

    def what_it_fetches_is_checked_and_pinned(self, workflow):
        self.assertEqual(unchecked_downloads(workflow), [], "it is used unchecked")
        self.assertEqual(unpinned_actions(workflow), [], "it can change under its name")

    def one_secret_in_one_step_by_hand(self, workflow):
        for part in (workflow, "\n".join(jobs(workflow).values())):
            found = re.findall(r"\bsecrets\b[^\n]*", re.sub(r"(?m)^\s*#.*$", "", part))
            self.assertEqual(found, ["secrets.GCP_TESTLAB_KEY }}"], "one secret, read in one place")
        job = jobs(workflow)["speedlab"]
        self.assertRegex(job, r"^    if: github\.event_name == 'workflow_dispatch' && inputs\.speedlab != ''\n", "only by hand")
        having = [s for s in steps(job) if "secrets." in s]
        self.assertEqual(len(having), 1, "one step")
        self.assertIn("\n        env:\n          LAB_KEY: ${{ secrets.GCP_TESTLAB_KEY }}\n        run: |\n", having[0], "that step alone, and no other job")
        self.assertNotIn("permissions:", job, "the workflow's own: to read the repository, no more")

    def masks_come_first(self, workflow):
        visit = self.good(workflow)
        name, said = visit.log[1]
        self.assertIn("masked", name)
        self.assertEqual(visit.steps[0].count("uses:"), 0, "before the checkout")
        lines = said.splitlines()
        first = [line.startswith("::add-mask::") for line in lines]
        self.assertTrue(first and all(first), "the first step says nothing but its masks: %d lines" % len(lines))
        for word in (LINK, LINK.split("//")[1], HOST, self.public):
            self.assertIn(word, visit.masks(), "a mask is missing")
        # (and before any word about what is wrong with the inputs)
        said = self.visit(workflow, until="Checkout", inputs={"speedlab": "p1 p2;x"}).log[1][1].splitlines()
        self.assertGreater(len(said), 4)
        self.assertEqual([line.startswith("::add-mask::") for line in said], [True] * (len(said) - 1) + [False])

    def nothing_private_is_said(self, workflow):
        cases = [self.good(workflow)] + [self.visit(workflow, **case) for case in (
            {"files": {"no_app": "yes"}}, {"files": {"key_refused": "yes"}}, {"files": {"no_quota": "yes"}}, {"inputs": {"app_sha256": "0" * 64}})]
        for visit in cases:
            for word in self.private_words(visit):
                self.assertNotIn(word, visit.public(), "the log says something private")
        self.assertEqual(sorted(cases[0].env), ["PHONES", "ROUNDS"], "(what is in the environment is printed above every step)")
        self.assertNotRegex("\n".join(cases[0].steps), r"\$\{\{[^}]*(?:inputs|event)", "GitHub prints what an expression gives")

    def another_file_is_refused(self, workflow):
        visit = self.visit(workflow, inputs={"app_sha256": "0" * 64})
        self.assertIn("its SHA-256 is not app_sha256", visit.said())
        self.assertNotIn("aapt2", visit.asked(), "it is not even looked at")

    def a_foreign_app_is_refused(self, workflow):
        for name in ("com.example.other", OUR_GAME, OUR_GAME + ".unity.more"):
            visit = self.visit(workflow, files={"badging": BADGING % name})
            self.assertNotIn("gcloud", visit.asked(), "nothing of it reaches the lab")
            self.assertNotIn(name, visit.public(), "the log does not say what it was")
            self.assertRegex(visit.said(), "refused|no speed test")
            self.assertEqual(visit.uploads, {})

    def the_key_is_for_this_step_alone(self, workflow):
        for visit in (self.good(workflow), self.visit(workflow, files={"key_refused": "yes"})):
            self.assertIn("key file: 0o700 0o600, whole: True", visit.asked(), "for this user alone")
            self.assertEqual(visit.files_with([KEY_TEXT]), [], "the key stays on the machine")
        self.assertEqual(len(re.findall(r'\$LAB_KEY" *>|\$\{?LAB_KEY\b', "\n".join(visit.steps))), 2, "it is looked at once and written once")

    def the_results_leave_sealed(self, workflow):
        visit = self.good(workflow)
        self.assertEqual(sorted(visit.uploads), ["speedlab.data", "speedlab.key"], "nothing else is uploaded")
        for content in visit.uploads.values():
            for word in (b"SPEEDTEST", BUCKET.encode(), b"ustar"):
                self.assertNotIn(word, content, "it can be read by everybody")
        self.assertFalse(os.path.exists(os.path.join(visit.temp, "speedlab")), "the open files are gone before the upload")
        names = [re.match(r"      - name: (.*)", s).group(1) for s in visit.steps]
        self.assertEqual(names[-2:], ["The results, encrypted", "The encrypted results, for one day"])
        self.assertIn("\n          retention-days: 1\n", visit.steps[-1] + "\n")
        out = tempfile.mkdtemp(dir=self.dir)
        lab.unpack(visit.uploads["speedlab.data"], visit.uploads["speedlab.key"], self.private, out)
        return out

    def test_the_rules_hold(self):
        for rule in (self.what_it_fetches_is_checked_and_pinned, self.one_secret_in_one_step_by_hand, self.masks_come_first,
                     self.nothing_private_is_said, self.another_file_is_refused, self.a_foreign_app_is_refused,
                     self.the_key_is_for_this_step_alone, self.the_results_leave_sealed):
            with self.subTest(rule.__name__):
                rule(read())

    def test_each_rule_goes_red_without_its_line(self):
        checked, one, masks, said, another, foreign, key, sealed = (
            self.what_it_fetches_is_checked_and_pinned, self.one_secret_in_one_step_by_hand, self.masks_come_first, self.nothing_private_is_said,
            self.another_file_is_refused, self.a_foreign_app_is_refused, self.the_key_is_for_this_step_alone, self.the_results_leave_sealed)
        upload = "upload-artifact@%s\n        with:\n          name: speedlab-results"
        first_line = 'run: |\n          no() { echo "::error::$1"; exit 1; }\n          [ -n "$LAB_KEY" ]'
        # (the rule, the line that holds it, what stands there instead, what the rule says then)
        for rule, line, instead, why in (
                (checked, 'echo "%s  $RUNNER_TEMP/gradle.zip" | sha256sum -c --quiet -\n' % GRADLE_SHA256, ":\n", "it is used unchecked"),
                (checked, upload % "b7c566a772e6b6bfb58ed0dc250532a479d7789f # v6.0.0", upload % "v6", "it can change under its name"),
                (one, "    if: github.event_name == 'workflow_dispatch' && inputs.speedlab != ''\n", "", "only by hand"),
                (one, first_line, "  OTHER: ${{ secrets.ANOTHER }}\n        " + first_line, "one secret"),
                (masks, """[ "${#hidden}" -lt 6 ] || echo "::add-mask::${hidden//'%'/%25}"\n""", ":\n", "nothing but its masks|a mask is missing"),
                (masks, 'LINK="$(ask app_link)"\n', 'LINK="$(ask app_link)"\n          echo "fetching"\n', "nothing but its masks"),
                (said, '-o "$RUNNER_TEMP/game.apk" > /dev/null 2>&1 \\\n', '-o "$RUNNER_TEMP/game.apk" \\\n', "something private"),
                (said, 'echo "ROUNDS=$ROUNDS"; }', 'echo "ROUNDS=$ROUNDS"; echo "LINK=$LINK"; }', "something private"),
                (said, '--quiet >> "$L" 2>&1 || no "the lab does not take its key"', '--quiet || no "the lab does not take its key"', "something private"),
                (another, """echo "$(jq -r '.inputs.app_sha256' "$GITHUB_EVENT_PATH")  $RUNNER_TEMP/game.apk" | sha256sum -c --quiet - > /dev/null 2>&1 \\\n""",
                 "true \\\n", "is not app_sha256"),
                (foreign, "python3 LoneWolfArena/tools/ci/speedlab/job.py app", "true", "reaches the lab"),
                (key, """trap 'rm -rf "$CLOUDSDK_CONFIG"' EXIT\n""", ":\n", "stays on the machine"),
                (key, 'export CLOUDSDK_CONFIG HOME="$CLOUDSDK_CONFIG"\n', "export CLOUDSDK_CONFIG\n", "stays on the machine"),
                (key, 'umask 077\n          CLOUDSDK_CONFIG=', "CLOUDSDK_CONFIG=", "for this user alone"),
                (sealed, "rm -rf word speedlab\n", ":\n", "the open files are gone"),
                (sealed, "openssl enc -aes-256-cbc -pbkdf2 -salt -pass file:word -out speedlab.data", "cat > speedlab.data", "read by everybody|do not open"),
                (sealed, "/speedlab.key\n", "/speedlab.key\n            ${{ runner.temp }}/devices.txt\n", "nothing else is uploaded")):
            with self.subTest(rule.__name__, line=line[:90]):
                self.assertEqual(read().count(line), 1, "the line is there, once")
                with self.assertRaisesRegex((AssertionError, lab.No), why):
                    rule(read().replace(line, instead))

    # ------------------------------------------------------------ a run from its inputs to our table

    def test_a_visit_from_the_inputs_to_the_table_at_home(self):
        visit = self.good()
        self.assertEqual(set(visit.codes.values()), {0}, visit.said())
        self.assertRegex(visit.said(), r"(?s)^a test build of our own game, \S+\n.*\np1: Android API 34\np2: Android API 34\nthe lab is done\n(.*\n)?"
                               r"p1: finished \(\d+ files, 0\.\d MB\)\np2: finished \(\d+ files, 0\.\d MB\)\nencrypted: \S+\n$")
        asked = [line for line in visit.asked().splitlines() if line.startswith("gcloud firebase test android run ")]
        self.assertEqual(len(asked), 1, "one run for all phones")
        with open(os.path.join(SPEEDLAB, "app", "build.gradle"), encoding="utf-8") as f:
            driver = re.search(r'applicationId "([\w.]+)"', f.read()).group(1)
        for words in ("--device model=p1,version=34,orientation=landscape --device model=p2,version=34,orientation=landscape ",
                      " --environment-variables game=%s.unity,rounds=2,wait=300 " % OUR_GAME, " --timeout 14m ", " --results-dir speedlab-4711-1 ",
                      " --directories-to-pull /sdcard/Android/data/%s/files " % driver, "/game.apk ",
                      " --no-record-video --no-performance-metrics --no-auto-google-login "):
            self.assertIn(words, asked[0])
        folder = self.the_results_leave_sealed(read())
        self.assertEqual([name for name, _ in lab.phones(folder)], ["p1", "p2"])
        self.assertFalse(glob.glob(os.path.join(folder, "**", "*.apk"), recursive=True), "the apps do not come back")
        table = "\n".join(lab.report(folder))
        self.assertRegex(table, r"\np1, round 2, warm +Maker Sample One +3906 MB +45\.0 \(44\) ")
        self.assertRegex(table, r"\nHIGH +25\.0 +80 +12\.0 +6\.0 +36\.0 +22\.5 ")
        with open(os.path.join(folder, "speedlab", "lab.txt"), encoding="utf-8") as f:
            words = f.read()
        self.assertIn("Instrumentation testing complete.", words, "the lab's own words come home with them")
        self.assertRegex(words, r"(?s)\np1: Android API 34\np2: Android API 34\n.*\np1: finished \(.*\)\np2: finished \(.*\)\n$",
                         "and the job's own lines about each phone, which lab.py looks for when one has brought nothing")

    def test_what_a_run_says_when_something_is_wrong(self):
        inputs, app, driver, phones = "The inputs", "The app", "The driver", "The phones"
        died = "not finished: round 1: the game died after 72 s"
        # (what is wrong, what the public log says of it, the step that stops)
        for case, words, where in (
                ({"inputs": {"results_key": base64.b64encode(b"no key").decode()}}, "::error::results_key: not the base64 of an RSA public key", inputs),
                ({"inputs": {"app_link": "http://%s/x" % HOST}}, "::error::app_link: no https address", inputs),
                ({"inputs": {"app_link": ""}}, "::error::app_link: no https address", inputs),
                ({"inputs": {"app_sha256": "made-up-sum"}}, "::error::app_sha256: 64 digits", inputs),
                ({"inputs": {"rounds": "3"}}, "::error::rounds: 1 or 2", inputs),
                ({"inputs": {"speedlab": "p1,p2,p3,p4,p5,p6"}}, "::error::speedlab: one to five names", inputs),
                ({"files": {"no_app": "yes"}}, "::error::the app could not be fetched", app),
                ({"files": {"badging": None}}, "::error::the file is no Android app", app),
                ({"files": {"no_build": "yes"}}, "1 test failed", driver),
                ({"gradle": "none"}, "computed checksum did NOT match", driver),
                ({"secret": ""}, "::error::this repository has no key for the phone lab", phones),
                ({"secret": "{"}, "::error::the lab's key is not the file it should be", phones),
                ({"files": {"key_refused": "yes"}}, "::error::the lab does not take its key", phones),
                ({"inputs": {"speedlab": "v1,p9"}},
                 "v1: left out: it is no real phone\np9: left out: the lab has no such phone\n::error::none of the phones can be used", phones),
                ({"files": {"no_quota": "yes"}},
                 "the lab ended with code 1 (its own words are in the results)\n::warning::the lab's free runs of today", phones),
                ({"phones": {"p1": "finished\n", "p2": died + "\n"}}, "p2: %s (" % died, phones),
                ({"phones": {"p1": "finished\n", "p2": None}}, "p2: no results\n::error::not every phone finished", phones)):
            with self.subTest(words[:60]):
                visit = self.visit(**case)
                self.assertIn(words, visit.said())
                self.assertEqual([name[:len(where)] for name, code in visit.codes.items() if code], [where], visit.said())
                for word in self.private_words(visit):
                    self.assertNotIn(word, visit.public())
                self.assertEqual("speedlab.data" in visit.uploads, where == phones and "secret" not in case, "what there is comes home")
                self.assertEqual(visit.files_with([KEY_TEXT]), [])

    def test_a_phone_that_does_not_come_does_not_cost_the_others_results(self):
        visit = self.visit(files={"late": "p2"}, programs=["timeout"])
        self.assertIn("the lab had not finished after 40 minutes: called off\np1: finished (", visit.said())
        self.assertIn("p2: no results\n", visit.said())
        self.assertEqual(sorted(visit.uploads), ["speedlab.data", "speedlab.key"])

    def test_what_does_not_stop_a_run(self):
        # (the lab's services are on already, and the visitor may not turn them on; a library's server is busy for a moment)
        visit = self.visit(files={"no_services": "yes", "no_build": "once"})
        self.assertEqual(set(visit.codes.values()), {0}, visit.said())
        self.assertEqual(visit.asked().count("\ngradle "), 2)
        self.assertEqual(self.visit(until="The phones", files={"no_build": "yes"}).asked().count("\ngradle "), 3, "three tries, no more")

    def test_a_step_that_is_stopped_leaves_no_key_behind(self):
        # (GitHub ends a step by SIGINT, and SIGTERM soon after it)
        visit = self.visit(until="The phones", files={"late": "p1,p2"})
        env, folder, file = visit.ready(next(s for s in visit.steps if "secrets." in s))
        run = subprocess.Popen(["bash", "--noprofile", "--norc", "-eo", "pipefail", file], cwd=folder, env=env, stdout=subprocess.PIPE, stderr=subprocess.STDOUT,
                               stdin=subprocess.DEVNULL, start_new_session=True)
        waits = os.path.join(visit.standin, "waits")
        for _ in range(600):
            if os.path.exists(waits) or run.poll() is not None:
                break
            time.sleep(0.1)
        self.assertNotEqual(visit.files_with([KEY_TEXT]), [], "the lab's program has the key while it works")
        run.send_signal(signal.SIGINT)
        time.sleep(0.5)
        run.send_signal(signal.SIGTERM)
        run.communicate(timeout=30)
        self.assertEqual(visit.files_with([KEY_TEXT]), [])
        with open(waits, encoding="utf-8") as f:            # (the stand-in that still sleeps, by its own number)
            try:
                os.kill(int(f.read()), signal.SIGKILL)
            except ProcessLookupError:
                pass

    def test_the_packages_are_read_where_the_game_has_them(self):
        app = next(s for s in steps(jobs(read())["speedlab"]) if "job.py app" in s)
        self.assertIn(" %s/BuildInfo.cs " % PACKAGES, app)
        checkout = next(s for s in steps(jobs(read())["speedlab"]) if "actions/checkout@" in s)
        self.assertIn("persist-credentials: false", checkout)
        self.assertEqual(re.findall(r"^            (\S+)$", checkout, flags=re.M), [FOLDER, PACKAGES], "all that the job needs, and no more")
        root = os.path.normpath(os.path.join(os.path.dirname(WORKFLOW), "..", ".."))
        if os.path.isdir(os.path.join(root, "LoneWolfArena", "Unity", "Assets")):       # (a work tree of one part has none)
            self.assertTrue(os.path.isfile(os.path.join(root, PACKAGES, "BuildInfo.cs")))

    def test_the_jobs_own_programs(self):
        run = subprocess.run([sys.executable, os.path.join(SPEEDLAB, "test_lab.py")], capture_output=True, text=True, timeout=900)
        self.assertEqual(run.returncode, 0, run.stderr[-3000:])


if __name__ == "__main__":
    unittest.main()
