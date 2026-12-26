#!/usr/bin/env python3
"""Tests of .github/workflows/lonewolf-arena.yml, read as text (no YAML module, no network): what it
downloads is checked before it is used, its actions are pinned, nothing but the public npm packages goes
into a cache, no job but "house" reads a secret, and the job "changes" starts each job for the changes that need it (its
real script, with a stand-in for gh). Run by tools/qa/run_checks.sh (step workflow).

  python3 tools/qa/test_workflow.py
"""
import hashlib
import os
import re
import subprocess
import sys
import tempfile
import unittest

sys.dont_write_bytecode = True
HERE = os.path.dirname(os.path.abspath(__file__))
WORKFLOW = os.path.normpath(os.path.join(HERE, "..", "..", "..", ".github", "workflows", "lonewolf-arena.yml"))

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
        seen = 0
        for name, step in self.steps:
            got = len(re.findall(r"\b(?:curl|wget)\s", step))
            seen += got
            self.assertLessEqual(got, len(re.findall(r"\| sha(?:256|512)sum -c --quiet -", step)), "%s: %s" % (name, step[:90]))
        self.assertGreaterEqual(seen, 1, "Godot and its templates, one line for both")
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
        uses = re.findall(r"\buses: (.*)", read())
        self.assertGreater(len(uses), 8)
        for u in uses:
            self.assertRegex(u, r"^[\w.-]+/[\w./-]+@[0-9a-f]{40} # v\d+\.\d+\.\d+$")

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
            ("an order for the test machine, and nothing else", "push", [game + "server/house/order.txt"], "false", "false"),
            ("an order beside other files", "push", [game + "server/house/order.txt", game + "scripts/net.gd"], "true", "true"),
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

    def test_no_job_but_the_test_machines_reads_a_secret(self):
        # (GitHub's own token of the run is no secret of ours: "changes" asks with it which files changed.
        # The job "house" knows two, neither of them a key, and it runs on main alone: server/house/test/job.test.mjs)
        for name, job in self.jobs.items():
            if name != "house":
                self.assertNotRegex(job, r"\bsecrets\s*[.\[]", name)
                self.assertNotIn("id-token", job, name)
        self.assertEqual(sorted(re.findall(r"\bsecrets\s*[.\[]\s*(\w+)", self.jobs["house"])), ["HOUSE_ACCOUNT", "HOUSE_API"])
        self.assertIn("github.ref == 'refs/heads/main'", self.jobs["house"])
        self.assertNotRegex(read().split("\njobs:\n", 1)[0], r"\bsecrets\s*[.\[]|id-token")

    def test_the_rehearsal_of_a_match_host_runs_by_hand_and_alone(self):
        self.assertRegex(self.jobs["match_host"], r"^    if: github\.event_name == 'workflow_dispatch' && inputs\.rehearsal != ''\n")
        self.assertIn('run: house/rehearsal.sh "$GITHUB_SHA" "$LOAD"', self.jobs["match_host"])
        self.assertNotIn("permissions:", self.jobs["match_host"])
        self.assertIn("if: github.event_name != 'schedule' && (github.event_name != 'workflow_dispatch' || inputs.rehearsal == '' && inputs.house == '')\n", self.jobs["changes"])
        for name in ("android", "world", "server", "unity_free"):
            self.assertIn("needs: changes", self.jobs[name], "it is left out with the job it waits for: " + name)
            self.assertNotIn("always()", self.jobs[name].split("    steps:", 1)[0], name)
        self.assertIn("inputs.rehearsal != '' && 'rehearsal' || 'ci'", read(), "a push does not end a rehearsal")


if __name__ == "__main__":
    unittest.main()
