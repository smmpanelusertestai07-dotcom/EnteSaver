#!/usr/bin/env python3
# uwarm's self-test: python3 Tools/test_uwarm.py. No Unity, no slot, no network: a small program plays the Editor (it speaks
# Library/Warm's files as WarmRunner.cs does) on a machine folder of the test's own. One to two minutes.
import fcntl
import importlib.util
import json
import os
import shutil
import signal
import subprocess
import sys
import tempfile
import textwrap
import time
import unittest

HERE = os.path.dirname(os.path.realpath(__file__))
UWARM = os.path.join(HERE, "uwarm.py")

# The stand-in Editor: it loads the stamp only when the project "compiles" (no file holds BROKEN), as Unity does.
EDITOR = textwrap.dedent(r'''
    #!/usr/bin/env python3
    import json, os, re, subprocess, sys, time
    a = sys.argv
    top, log = a[a.index("-projectPath") + 1], a[a.index("-logFile") + 1]
    os.chdir(top)
    def note(text):
        with open(log, "a") as f: f.write(text + "\n")
    def broken():
        out = []
        for folder, _, files in os.walk("Assets"):
            for n in sorted(files):
                p = os.path.join(folder, n)
                if n.endswith(".cs") and "BROKEN" in open(p).read(): out.append(p + "(1,1): error CS1525: Invalid expression term")
        return out
    def say(rid, state, error="", messages=()):
        os.makedirs("Library/Warm", exist_ok=True)
        with open("Library/Warm/s", "w") as f: json.dump(dict(id=rid, state=state, error=error, messages=list(messages), pid=os.getpid()), f)
        os.replace("Library/Warm/s", "Library/Warm/status.json")
    note("EDITOR STARTS " + " ".join(a[1:]) + " with " + open("Packages/manifest.json").read())
    # (what a real one starts for all Editors of the machine: a licensing client and a compiler server, in their own sessions)
    if os.environ.get("FAKE_SHARED"):
        with open("shared", "w") as f:
            for n in ("Unity.Licensing.Client", "VBCSCompiler.dll"):
                f.write("%d " % subprocess.Popen(["bash", "-c", "exec -a %s sleep 60" % n], start_new_session=True).pid)
        with open("own", "w") as f: f.write("%d" % subprocess.Popen(["sleep", "60"], start_new_session=True).pid)
    with open("editor.env", "w") as f: json.dump(dict(os.environ), f)
    with open("starts", "a") as f: f.write("x")
    if broken():
        note("\n".join(broken())); sys.exit(1)
    say("", "ready")
    while True:
        time.sleep(0.02)
        if not os.path.exists("Library/Warm/request.json"): continue
        r = json.load(open("Library/Warm/request.json")); os.remove("Library/Warm/request.json")
        note("REQUEST " + json.dumps(r) + " in " + top + "/Assets/WolfArena/A.cs")
        say(r["id"], "compiling")
        what = r["filters"][0] if r["filters"] else ""
        if what == "Dies" and not os.path.exists("died"): open("died", "w").close(); os._exit(7)
        if what == "DiesAlways": os._exit(7)
        if what == "Hangs": time.sleep(600)
        for folder, _, files in os.walk("Assets/WolfArena"):
            for n in files:
                if n.endswith(".cs") and not os.path.exists(os.path.join(folder, n + ".meta")): open(os.path.join(folder, n + ".meta"), "w").write("guid: 1")
        if broken(): say(r["id"], "compile", "the scripts do not compile", broken()); continue
        stamp = re.search('Id = "([^"]*)"', open("Assets/WarmRunner/WarmStamp.cs").read()).group(1)
        if stamp != r["id"]: say(r["id"], "broken", "old code"); continue
        if r["action"] == "compile": say(r["id"], "done"); continue
        if what == "NoResult": say(r["id"], "run", "the test run ended without a result"); continue
        failed = 1 if what == "Fails" else 0
        total = 0 if what == "Nothing" else 2
        case = '<test-case fullname="N.C.Fails" result="Failed"><failure><message>Expected: 1</message><stack-trace>at N.C.Fails () in %s/Assets/WolfArena/T.cs:3</stack-trace></failure></test-case>' % top if failed else ""
        time.sleep(float(what[5:]) if what.startswith("Sleep") else 0)
        with open(r["xml"], "w") as f:
            f.write('<test-run total="%d" passed="%d" failed="%d" skipped="0" inconclusive="0">%s</test-run>' % (total, total - failed, failed, case))
        say(r["id"], "done")
''').lstrip()


class UwarmTest(unittest.TestCase):
    def setUp(self):
        self.top = tempfile.mkdtemp(prefix="uwarm-test-")
        self.addCleanup(self.clean)
        self.home = os.path.join(self.top, "home")
        self.slots = os.path.join(self.home, "slots")
        os.makedirs(os.path.join(self.slots, "1", "Library", "Bee", "Android"))
        self.put(os.path.join(self.slots, "1", "Library", "ArtifactDB"), "db")
        self.put(os.path.join(self.slots, "1", "Library", "Bee", "Android", "big"), "apk")
        self.unity = os.path.join(self.top, "bin", "Unity")
        self.put(self.unity, EDITOR)
        os.chmod(self.unity, 0o755)
        self.a, self.b = self.worktree("a"), self.worktree("b")
        self.warm = os.path.join(self.home, "warm", "1")

    def clean(self):
        self.uwarm("stop")
        shutil.rmtree(self.top, ignore_errors=True)

    def put(self, path, text):
        os.makedirs(os.path.dirname(path), exist_ok=True)
        with open(path, "w", encoding="utf-8") as f:
            f.write(text)

    def get(self, *path):
        with open(os.path.join(*path), encoding="utf-8") as f:
            return f.read()

    def worktree(self, name):
        p = os.path.join(self.top, name, "LoneWolfArena", "Unity")
        self.put(os.path.join(p, "ProjectSettings", "ProjectVersion.txt"), "m_EditorVersion: 6000.3.30f1")
        self.put(os.path.join(p, "Packages", "manifest.json"), "{}")
        self.put(os.path.join(p, "Assets", "WolfArena", "A.cs"), "class A { } // " + name)
        self.put(os.path.join(p, "Assets", "WolfArena", "A.cs.meta"), "guid: a")
        self.put(os.path.join(p, "Goldens", "g.txt"), name)
        self.put(os.path.join(p, "..", "server", "src", "index.js"), "")
        return p

    def environment(self, **more):
        env = {k: v for k, v in os.environ.items() if not k.startswith(("LW_", "WA_", "UW_"))}
        env.update(UNITY_EDITOR=self.unity, UW_HOME=self.home, UW_SLOT_DIR=self.slots, UW_EDITORS_MAX="99", UW_MIN_FREE_MB="1", UW_MIN_FREE_GB="1",
                   UW_WAIT_S="60", UW_TIMEOUT="60", UW_WARM_START_S="60")
        env.update(more)
        return env

    def uwarm(self, *args, **more):
        p = subprocess.run([sys.executable, "-I", UWARM, *args], env=self.environment(**more), capture_output=True, text=True, timeout=120)
        return p.returncode, p.stdout + p.stderr

    def starts(self):
        return len(self.get(self.warm, "starts"))

    def runs(self, pid):
        try:
            return self.get("/proc/%s/stat" % pid).rsplit(")", 1)[1].split()[0] != "Z"
        except OSError:
            return False

    def an_editor(self):
        """A process the machine counts as an Editor (its name is all that counts)."""
        name = os.path.join(self.top, "other", "Unity")
        os.makedirs(os.path.dirname(name), exist_ok=True)
        shutil.copyfile(shutil.which("sleep"), name)
        os.chmod(name, 0o755)
        p = subprocess.Popen([name, "60"])
        self.addCleanup(p.wait)
        self.addCleanup(p.kill)
        return p

    def module(self):
        spec = importlib.util.spec_from_file_location("uwarm_under_test", UWARM)
        module = importlib.util.module_from_spec(spec)
        was, sys.dont_write_bytecode = sys.dont_write_bytecode, True
        spec.loader.exec_module(module)
        sys.dont_write_bytecode = was
        return module

    def ok(self, answer, *has):
        self.assertEqual(answer[0], 0, answer[1])
        for text in has:
            self.assertIn(text, answer[1])

    # ---- the loop

    def test_one_editor_serves_run_after_run_and_worktree_after_worktree(self):
        self.ok(self.uwarm("test", self.a, "editmode", "N.C"), "test EditMode OK: 2 tests, 2 passed, 0 failed", "the Editor is up")
        self.assertIn("// a", self.get(self.warm, "Assets", "WolfArena", "A.cs"))
        r = self.uwarm("test", os.path.join(self.top, "b"), "PlayMode", "N.C;N.D")
        self.ok(r, "test PlayMode OK")
        self.assertNotIn("the Editor is up", r[1])
        self.assertIn("// b", self.get(self.warm, "Assets", "WolfArena", "A.cs"))
        self.assertEqual(self.get(self.warm, "Goldens", "g.txt"), "b")
        self.assertEqual(self.starts(), 1)
        log = self.get(self.b, "Logs", "uwarm.log")
        self.assertIn('"filters": ["N.C", "N.D"]', log)
        self.assertNotIn("EDITOR STARTS", log)                       # (this run's part of the log alone)
        self.assertIn(self.b + "/Assets/WolfArena/A.cs", log)       # (the worktree's paths)
        self.assertTrue(os.path.exists(os.path.join(self.b, "Logs", "uwarm-test-results.xml")))
        self.assertFalse(os.path.exists(os.path.join(self.b, "Assets", "WarmRunner")))
        self.assertFalse(os.path.exists(os.path.join(self.warm, "Library", "Bee", "Android")))
        self.ok(self.uwarm("status"), "Editor open since")

    def test_a_file_that_is_the_same_is_not_touched(self):
        self.ok(self.uwarm("compile", self.a), "compile OK")
        f = os.path.join(self.warm, "Assets", "WolfArena", "A.cs.meta")
        was = os.stat(f)
        os.utime(os.path.join(self.a, "Assets", "WolfArena", "A.cs.meta"), (1, 1))
        self.ok(self.uwarm("compile", self.a), "compile OK")
        self.assertEqual((was.st_mtime_ns, was.st_ino), (os.stat(f).st_mtime_ns, os.stat(f).st_ino))

    def test_failures_and_compile_errors_are_said_and_do_not_end_the_editor(self):
        code, out = self.uwarm("test", self.a, "editmode", "Fails")
        self.assertEqual(code, 1, out)
        self.assertIn("FAILED N.C.Fails\n  Expected: 1\n  at N.C.Fails () in %s/Assets/WolfArena/T.cs:3" % self.a, out)
        self.assertIn("test EditMode FAILED: 2 tests, 1 passed, 1 failed", out)
        self.put(os.path.join(self.a, "Assets", "WolfArena", "New.cs"), "BROKEN")
        for action in (("test", self.a, "editmode", "N.C"), ("compile", self.a)):
            code, out = self.uwarm(*action)
            self.assertEqual(code, 1, out)
            self.assertIn("Assets/WolfArena/New.cs(1,1): error CS1525", out)
        self.put(os.path.join(self.a, "Assets", "WolfArena", "New.cs"), "class New { }")
        self.ok(self.uwarm("test", self.a, "editmode", "N.C"), "2 passed")
        self.assertEqual(self.starts(), 1)

    def test_no_tests_and_no_result_are_failures(self):
        self.assertEqual(self.uwarm("test", self.a, "editmode", "Nothing")[0], 1)
        code, out = self.uwarm("test", self.a, "editmode", "NoResult")
        self.assertEqual(code, 1, out)
        self.assertIn("ended without a result", out)
        self.assertEqual(self.starts(), 1)
        self.ok(self.uwarm("test", self.a, "editmode", "N.C"), "the Editor is up", "2 passed")     # (never on with that Editor)
        self.assertEqual(self.starts(), 2)

    def test_a_new_files_meta_comes_back(self):
        self.put(os.path.join(self.a, "Assets", "WolfArena", "New.cs"), "class New { }")
        self.ok(self.uwarm("compile", self.a), "new Assets/WolfArena/New.cs.meta (commit it with its file)")
        self.assertEqual(self.get(self.a, "Assets", "WolfArena", "New.cs.meta"), "guid: 1")

    # ---- the Editor's life

    def test_other_packages_or_settings_start_a_new_editor(self):
        self.ok(self.uwarm("compile", self.a))
        self.put(os.path.join(self.b, "Packages", "manifest.json"), '{"dependencies": {}}')
        self.ok(self.uwarm("compile", self.b), "starts again", "the Editor is up")
        self.assertEqual(self.starts(), 2)
        # (URP's file of the material version alone starts none: main has it, an older worktree not yet)
        self.put(os.path.join(self.b, "ProjectSettings", "URPProjectSettings.asset"), "m_LastMaterialVersion: 10")
        self.ok(self.uwarm("compile", self.b))
        self.assertEqual(self.starts(), 2)
        self.assertTrue(os.path.exists(os.path.join(self.warm, "ProjectSettings", "URPProjectSettings.asset")))

    def test_the_editor_opens_the_settings_there_are_when_it_starts(self):
        os.makedirs(self.slots, exist_ok=True)
        with open(os.path.join(self.slots, "start.lock"), "a", encoding="utf-8") as f:
            fcntl.flock(f, fcntl.LOCK_EX)
            p = subprocess.Popen([sys.executable, "-I", UWARM, "compile", self.a], env=self.environment(), stdout=subprocess.PIPE, text=True)
            for _ in range(100):
                if os.path.exists(os.path.join(self.warm, "Packages", "manifest.json")):
                    break
                time.sleep(0.1)
            time.sleep(1)
            self.put(os.path.join(self.a, "Packages", "manifest.json"), '{"new": 1}')
        out = p.communicate(timeout=60)[0]
        self.assertEqual(p.returncode, 0, out)
        self.assertIn("waiting for another Editor to start", out)
        self.assertIn('with {"new": 1}', self.get(self.warm, "Logs", "warm.log"))
        self.ok(self.uwarm("compile", self.a))
        self.assertEqual(self.starts(), 1)

    def test_while_it_waits_for_room_others_can_start(self):
        self.an_editor()
        p = subprocess.Popen([sys.executable, "-I", UWARM, "compile", self.a], env=self.environment(UW_MIN_FREE_MB="99999999", UW_WAIT_S="6"),
                             stdout=subprocess.PIPE, text=True)
        free = 0
        while p.poll() is None:
            free += subprocess.run(["flock", "-n", os.path.join(self.slots, "start.lock"), "true"], check=False).returncode == 0
            time.sleep(0.2)
        out = p.communicate()[0]
        self.assertEqual(p.returncode, 5, out)
        self.assertIn("another Editor starts with 99999999", out)
        self.assertGreater(free, 5, out)
        self.assertFalse(os.path.exists(os.path.join(self.warm, "starts")))

    def test_who_may_start_an_editor(self):
        u = self.module()
        os.environ.update({k: v for k, v in self.environment(UW_MIN_FREE_MB="5000", UW_EDITORS_MAX="3").items() if k.startswith(("UW_", "UNITY_"))})
        self.addCleanup(lambda: [os.environ.pop(k) for k in list(os.environ) if k.startswith("UW_") or k == "UNITY_EDITOR"])
        m = u.Machine()
        for running, free, starting, fits in ((0, 100, 0, True), (1, 4999, 0, False), (1, 5000, 0, True), (1, 7999, 1, False), (2, 8000, 1, True),
                                              (3, 90000, 0, False)):
            u.editors, u.memory_mb, u.runs_starting = (lambda n=running: n), (lambda n=free: n), (lambda _, n=starting: n)
            self.assertEqual(u.no_room(m) == "", fits, (running, free, starting))
        m.min_free_mb = 0               # (the check is off)
        u.editors, u.memory_mb = (lambda: 2), (lambda: 1)
        self.assertEqual(u.no_room(m), "")
        os.environ["UW_MIN_FREE_MB"] = "0"
        self.assertEqual(u.Machine().min_free_mb, 0)

    def test_which_of_uwruns_runs_still_take_their_memory(self):
        u = self.module()
        class M: slots, editor_start_s = self.slots, 120
        def owner(n, pid, token, ago):
            self.put(os.path.join(self.slots, "%d.owner" % n), "%s %s %s test /some/where\n"
                     % (pid, token, time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime(time.time() - ago))))
        me = os.getpid()
        self.assertEqual(u.runs_starting(M), 0)
        owner(1, me, "%d.%s" % (me, u.start_of(me)), 5)
        self.assertEqual(u.runs_starting(M), 1)
        owner(2, me, "%d.%s" % (me, u.start_of(me)), 500)       # (long up)
        owner(3, me, "%d.12345" % me, 5)                        # (a killed run's; its pid is another's now)
        self.assertEqual(u.runs_starting(M), 1)

    def test_the_memory_is_what_this_group_may_still_take(self):
        u = self.module()
        os.environ["UW_MEMGROUP"] = os.path.join(self.top, "group")
        self.addCleanup(os.environ.pop, "UW_MEMGROUP")
        machine = u.memory_mb()         # (no such folder: the machine's)
        self.assertGreater(machine, 0)
        mb = 2 ** 20
        stat = "cache 1\nrss 2\ninactive_file %d\nactive_file %d\n" % (3 * mb, 4 * mb)
        for limit, used in (("memory.limit_in_bytes", "memory.usage_in_bytes"), ("memory.max", "memory.current")):
            shutil.rmtree(os.environ["UW_MEMGROUP"], ignore_errors=True)
            self.put(os.path.join(self.top, "group", limit), "%d\n" % (100 * mb))
            self.put(os.path.join(self.top, "group", used), "%d\n" % (90 * mb))
            self.put(os.path.join(self.top, "group", "memory.stat"), stat)
            self.assertEqual(u.memory_mb(), 17)
            self.put(os.path.join(self.top, "group", "memory.stat"), stat + "total_inactive_file %d\ntotal_active_file %d\n" % (5 * mb, 6 * mb))
            self.assertEqual(u.memory_mb(), 21)     # (version 1 counts the groups inside it there)
            self.put(os.path.join(self.top, "group", used), "%d\n" % (120 * mb))
            self.assertEqual(u.memory_mb(), 0)
            self.put(os.path.join(self.top, "group", limit), "max\n" if limit == "memory.max" else "9223372036854771712\n")
            self.assertGreater(u.memory_mb(), 100)

    def test_its_session_gets_a_share_of_the_processor(self):
        def share():
            pid = json.loads(self.get(self.home, "warm", "1.json"))["pid"]
            return self.get("/proc/%d/autogroup" % pid).strip().rsplit(" ", 1)[1]
        if os.geteuid() != 0 or not os.path.exists("/proc/self/autogroup"):
            self.skipTest("no root, or a kernel that does not share by session")
        self.ok(self.uwarm("compile", self.a))
        self.assertEqual(share(), "-5")
        self.ok(self.uwarm("stop"))
        self.ok(self.uwarm("compile", self.a, UW_CPU_NICE="0"))
        self.assertEqual(share(), "0")

    def test_an_editor_that_dies_is_started_again_once(self):
        self.ok(self.uwarm("test", self.a, "editmode", "Dies"), "once more with a new one", "2 passed")
        code, out = self.uwarm("test", self.a, "editmode", "DiesAlways")
        self.assertEqual(code, 3, out)
        self.assertIn("ended twice", out)

    def test_code_that_does_not_compile_at_the_start_is_named(self):
        self.put(os.path.join(self.a, "Assets", "WolfArena", "New.cs"), "BROKEN")
        code, out = self.uwarm("test", self.a, "editmode", "N.C")
        self.assertEqual(code, 1, out)
        self.assertIn("New.cs(1,1): error CS1525", out)
        self.assertIn("compile FAILED: 1 errors", out)

    def test_a_run_over_its_time_stops_the_editor_and_the_next_run_starts_one(self):
        code, out = self.uwarm("test", self.a, "editmode", "Hangs", UW_TIMEOUT="2")
        self.assertEqual(code, 4, out)
        self.ok(self.uwarm("status"), "no Editor open")
        self.ok(self.uwarm("test", self.a, "editmode", "N.C"), "2 passed")

    def test_stop_ends_only_its_own_editor(self):
        other = subprocess.Popen(["sleep", "60"])
        self.addCleanup(other.wait)
        self.addCleanup(other.kill)
        self.ok(self.uwarm("compile", self.a, FAKE_SHARED="1"))
        pid = json.loads(self.get(self.home, "warm", "1.json"))["pid"]
        shared = self.get(self.warm, "shared").split()
        for p in shared:
            self.addCleanup(lambda p=int(p): self.runs(p) and os.kill(p, signal.SIGKILL))
        self.assertEqual([self.runs(p) for p in shared], [True, True])
        self.ok(self.uwarm("stop"))
        self.assertFalse(self.runs(pid))
        self.assertFalse(self.runs(self.get(self.warm, "own")))              # (what it started for itself goes with it)
        self.assertEqual([self.runs(p) for p in shared], [True, True])      # (what serves the machine's other Editors stays)
        self.assertIsNone(other.poll())

    def test_stop_idle_ends_only_an_editor_nobody_uses(self):
        self.ok(self.uwarm("stop", "idle", "0"))
        self.ok(self.uwarm("compile", self.a))
        self.ok(self.uwarm("stop", "idle", "60"))
        self.ok(self.uwarm("status"), "Editor open since")
        p = subprocess.Popen([sys.executable, "-I", UWARM, "test", self.a, "editmode", "Sleep3"], env=self.environment(), stdout=subprocess.PIPE, text=True)
        time.sleep(1)
        began = time.monotonic()
        code, out = self.uwarm("stop", "idle", "0")      # (a run has it: nothing stops, nobody waits)
        self.assertEqual((code, out), (0, ""))
        self.assertLess(time.monotonic() - began, 1.5)
        self.assertIn("2 passed", p.communicate(timeout=60)[0])
        self.ok(self.uwarm("stop", "idle", "0"), "stopping the Editor")
        self.ok(self.uwarm("status"), "no Editor open")
        self.assertEqual(self.uwarm("stop", "idle")[0], 2)
        self.assertEqual(self.uwarm("stop", "idle", "soon")[0], 2)

    def test_a_run_that_waited_for_memory_closes_the_editor_and_starts_it_when_there_is_room(self):
        self.ok(self.uwarm("compile", self.a))
        self.ok(self.uwarm("compile", self.a, UW_WARM_RUN_MB="999999999", UW_WARM_ROOM_S="2"),
                "waiting for memory", "the Editor closes and starts again when there is room", "compile OK")
        self.assertEqual(self.starts(), 2)
        self.an_editor()
        code, out = self.uwarm("compile", self.a, UW_WARM_RUN_MB="999999999", UW_WARM_ROOM_S="1", UW_MIN_FREE_MB="99999999", UW_WAIT_S="2")
        self.assertEqual(code, 5, out)
        self.ok(self.uwarm("status"), "no Editor open")

    def test_two_runs_wait_for_each_other(self):
        self.ok(self.uwarm("compile", self.a))
        env = self.environment()
        both = [subprocess.Popen([sys.executable, "-I", UWARM, "test", w, "editmode", "Sleep1"], env=env, stdout=subprocess.PIPE, text=True)
                for w in (self.a, self.b)]
        for p in both:
            out = p.communicate(timeout=60)[0]
            self.assertEqual(p.returncode, 0, out)
        self.assertEqual(self.starts(), 1)

    def test_a_run_whose_caller_was_killed_does_not_block_the_next(self):
        self.ok(self.uwarm("compile", self.a))
        p = subprocess.Popen([sys.executable, "-I", UWARM, "test", self.a, "editmode", "Sleep2"], env=self.environment(), stdout=subprocess.PIPE, text=True)
        time.sleep(1)
        p.send_signal(signal.SIGKILL)
        p.communicate()
        self.ok(self.uwarm("test", self.b, "editmode", "N.C"), "for the run before to end", "2 passed")     # (it ended by itself: sound)
        self.assertEqual(self.starts(), 1)
        p = subprocess.Popen([sys.executable, "-I", UWARM, "test", self.a, "editmode", "Hangs"], env=self.environment(), stdout=subprocess.PIPE, text=True)
        time.sleep(1)
        p.send_signal(signal.SIGKILL)
        p.communicate()
        self.ok(self.uwarm("test", self.b, "editmode", "N.C", UW_WARM_LOST_S="1"), "the run before lost its caller", "the Editor is up", "2 passed")
        self.assertEqual(self.starts(), 2)

    def test_a_slot_with_a_release_builds_keys_is_not_copied(self):
        self.put(os.path.join(self.slots, "1", "uwrun-release.wipe"), "")
        self.put(os.path.join(self.slots, "1", "Library", "ScriptAssemblies", "WolfArena.App.dll"), "a key")
        self.put(os.path.join(self.slots, "2", "Library", "ArtifactDB"), "the other slot's")
        self.ok(self.uwarm("compile", self.a), "copying slot 2's Library")
        self.assertEqual(self.get(self.warm, "Library", "ArtifactDB"), "the other slot's")
        self.assertFalse(os.path.exists(os.path.join(self.warm, "Library", "ScriptAssemblies")))

    # ---- what the tests may see

    def test_the_environment_is_the_runs_and_never_holds_a_key(self):
        self.ok(self.uwarm("test", self.a, "editmode", "N.C", LW_LOCAL_MONEY="47897", LW_SERVER_URL="http://127.0.0.1:8787", WA_KEY_PASS_FILE="/k", LW_SAVE_SECRET="s1",
                           VSP_AK="s2", CLOUDFLARE_API_TOKEN="s3", GH_TOKEN="s4", SOME_PASSWORD="s5", LW_ADMIN_TOKEN="s6", WA_DB_PASSWORD="s7",
                           UW_LIVE_TEST_ACCOUNTS="s8", WA_TEST_WORLD_FILE="/w1", UW_TEST_WORLD_FILE="/w2", WA_TEST_WORLD_WITH_MONEY="/w3"))
        asked = json.loads(self.get(self.a, "Logs", "uwarm.log").split("REQUEST ", 1)[1].split(" in /")[0])["env"]
        self.assertIn("LW_LOCAL_MONEY=47897", asked)
        self.assertIn("LW_SERVER_URL=http://127.0.0.1:8787", asked)
        self.assertIn("LW_MQTT_URL=ws://127.0.0.1:9", asked)
        self.assertIn("LW_SERVER_CODE=" + os.path.realpath(os.path.join(self.a, "..", "server")), asked)
        self.assertEqual([l.split("=")[0] for l in asked if l.split("=", 1)[1] in ("s1", "s6", "s7", "/k", "/w1", "/w2", "/w3")], [])
        editor = json.loads(self.get(self.warm, "editor.env"))
        self.assertEqual((editor["LW_SERVER_URL"], editor["LW_MQTT_URL"]), ("http://127.0.0.1:9", "ws://127.0.0.1:9"))
        # (names only: a failure never prints a value)
        self.assertEqual([k for k, v in editor.items() if v in ("s1", "s2", "s3", "s4", "s5", "s6", "s7", "s8", "/k", "/w1", "/w2", "47897")], [])
        self.ok(self.uwarm("test", self.a, "editmode", "N.C"))
        asked = json.loads(self.get(self.a, "Logs", "uwarm.log").split("REQUEST ", 1)[1].split(" in /")[0])["env"]
        self.assertEqual([l for l in asked if l.startswith("LW_LOCAL_MONEY")], [])

    def test_live_servers_whole_suites_and_live_opt_ins_are_refused(self):
        for more in ({"LW_SERVER_URL": "https://wa.example.com"}, {"LW_SERVER_URL": "http://127.0.0.1.example.com"}, {"LW_SERVER_URL": "http://u@127.0.0.1:1/"},
                     {"LW_MQTT_URL": "wss://relay.example.com/mqtt"}, {"LW_LIVE_STATUS": "1"}, {"LW_NEW_KEY": "1"}, {"LW_NEW_SAVE_SECRET": "1"}):
            code, out = self.uwarm("test", self.a, "editmode", "N.C", **more)
            self.assertEqual(code, 2, (more, out))
            self.assertNotIn(list(more.values())[0] if list(more.values())[0] != "1" else "example.com", out)
        for args in ((), ("test", self.a, "editmode"), ("test", self.a, "editmode", " ; "), ("test", self.a, "phone", "N"), ("start",)):
            self.assertEqual(self.uwarm(*args)[0], 2, args)
        self.assertEqual(self.uwarm("test", self.top, "editmode", "N")[0], 3)
        self.assertFalse(os.path.exists(self.warm))


if __name__ == "__main__":
    unittest.main(verbosity=1)
