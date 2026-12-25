#!/usr/bin/env python3
# uwarm: the tests you are working on, in a Unity Editor that STAYS OPEN (Unity's start and import happen once, not at every run).
#   uwarm test <worktree> editmode|playmode <filter>   the tests of the filter (as uwrun test's; never the whole suite)
#   uwarm compile <worktree>                           import and compile only: the errors as file(line,col), new .meta files back
#   uwarm status | uwarm stop [idle <seconds>]         (idle: only an Editor without a run for so long; uwrun asks for its memory)
# Exit: 0 passed (or compiled), 1 failed tests or compile errors, 2 usage, 3 it cannot run here, 4 timed out, 5 no turn in time.
#
# WHAT IT IS FOR: the loop of a lane (change, test one class, change). uwrun starts an Editor for every run (a minute or more
# before the first test, and the wait for a slot); uwarm's Editor is up: import, compile, one domain reload, the tests.
# WHAT IT IS NOT: the gate. A suite, a commit's proof and an APK are uwrun's, in an Editor nobody used before.
#
# HOW. One project folder of its own ($UW_WARM_DIR/1, beside uwrun's slots and never one of them) with a warm Library, one
# Editor on it, one run at a time (flock; a run waits for the one before). A run copies the worktree's Assets, Packages,
# ProjectSettings and Goldens in by content (a file that is the same is not touched, so Unity imports only what differs), writes
# Assets/WarmRunner (Tools/warm/WarmRunner.cs and this run's id as a constant, WarmStamp.cs) and leaves a request in
# Library/Warm. The runner in the Editor compiles and starts the tests only in a domain that holds this run's id: never old code,
# never the statics of the run before. The Editor is started again when Packages or ProjectSettings differ, when it is gone, when
# it grew over UW_WARM_MAX_MB, when the runner changed, or when the run before lost its caller and does not end by itself (its
# tests may leave anything behind); it quits by itself after UW_WARM_IDLE_S (1200) without work.
# It starts by uwrun's rules (THE MACHINE'S MEMORY in uwrun.sh): one of UW_EDITORS_MAX Editors, UW_MIN_FREE_MB of memory unless
# it is the machine's only one, looked at under uwrun's start lock, which it holds only then. A run needs UW_WARM_RUN_MB (2000)
# MB free (its compile takes one to two GB more); one that waited a minute for them closes the open Editor and starts it again
# when there is room for it.
#
# WHAT THE TESTS SEE. As under uwrun: the caller's LW_* and WA_* variables for this run alone; LW_SERVER_URL and LW_MQTT_URL
# only of this machine (the dead ones when unset); LW_SERVER_CODE the worktree's server. No signing key, no live opt-in, and
# none of the machine's tokens reach this Editor (it outlives the shell that started it).
import calendar
import fcntl
import hashlib
import json
import os
import re
import shutil
import signal
import subprocess
import sys
import time
import xml.etree.ElementTree as ET

HERE = os.path.dirname(os.path.realpath(__file__))
USAGE = ("usage: uwarm test <worktree> editmode|playmode <filter>\n       uwarm compile <worktree>\n"
         "       uwarm status\n       uwarm stop [idle <seconds>]")
DEAD_SERVER, DEAD_RELAY = "http://127.0.0.1:9", "ws://127.0.0.1:9"
PARTS = ("Assets", "Packages", "ProjectSettings", "Goldens")
RUNNER = "WarmRunner"                     # (Assets/WarmRunner: only in uwarm's own folder)
SEAL = "PackageManager.policy"            # (Unity's, per machine and per folder)
URP = "URPProjectSettings.asset"          # (URP reads it as the Editor starts and never again)
# never the tests', whoever set them: signing keys, a release's settings; and what a run may not ask for here
KEYS = re.compile(r"^(WA_KEY\w*|LW_KEY\w*|LW_EXTRA_SIGNERS|LW_SAVE_SECRET|WA_RELEASE_\w+|WA_LIVE_TEST_ACCOUNTS|WA_TEST_WORLD_FILE|WA_TEST_WORLD_WITH_MONEY|WA_FAST|WA_GRADLE_HEAP_MB)$")
LIVE = ("LW_LIVE_STATUS", "LW_NEW_KEY", "LW_NEW_SAVE_SECRET")
SECRET = re.compile(r"KEY|TOKEN|SECRET|PASS|CREDENTIAL|AUTH|COOKIE|SESSION", re.I)
SECRET_OF = ("VSP_", "CF_", "CLOUDFLARE", "GH_", "GITHUB_", "ANTHROPIC", "CLAUDE", "AWS_", "LW_", "WA_", "UW_RUN_", "UW_RELEASE", "UW_LIVE", "UW_TEST_WORLD")
# what an Editor starts for every Editor of the machine (uwrun spares them too: env_pids)
SHARED = (b"Unity.Licensing.Client", b"VBCSCompiler")
RELEASE_MARK = "uwrun-release.wipe"       # (in a slot: a killed release build's keys are still there)


class Stop(Exception):
    def __init__(self, code, text):
        super().__init__(text)
        self.code = code


def say(text):
    print("uwarm: " + text, flush=True)


def number(name, otherwise, least=1):
    text = os.environ.get(name, "")
    return int(text) if text.isdigit() and int(text) >= least else otherwise


class Machine:
    """The machine's settings (env.sh, by the launcher) and uwarm's own folder."""

    def __init__(self):
        self.unity = os.environ.get("UNITY_EDITOR", "")
        self.slots = os.environ.get("UW_SLOT_DIR", "")
        home = os.environ.get("UW_HOME", "")
        if not self.unity or not self.slots or not home:
            raise Stop(3, "UNITY_EDITOR, UW_HOME and UW_SLOT_DIR come from this machine's env.sh: start uwarm by its launcher "
                          "(Tools/install_uwarm.sh)")
        self.root = os.environ.get("UW_WARM_DIR") or os.path.join(home, "warm")
        self.dir = os.path.join(self.root, "1")
        self.info = os.path.join(self.root, "1.json")
        self.log = os.path.join(self.dir, "Logs", "warm.log")
        self.box = os.path.join(self.dir, "Library", "Warm")
        self.editors_max = number("UW_EDITORS_MAX", 3)
        self.min_free_mb = number("UW_MIN_FREE_MB", 5000, 0)       # (0: no check, as uwrun's)
        self.min_free_gb = number("UW_MIN_FREE_GB", 5, 0)
        self.editor_mb = number("UW_EDITOR_MB", 3000, 0)
        self.editor_start_s = number("UW_EDITOR_START_S", 120, 0)
        self.max_mb = number("UW_WARM_MAX_MB", 4500)
        self.run_mb = number("UW_WARM_RUN_MB", 2000)
        self.room_s = number("UW_WARM_ROOM_S", 60)
        self.lost_s = number("UW_WARM_LOST_S", 30)
        self.wait_s = number("UW_WAIT_S", 3600)
        self.timeout = number("UW_TIMEOUT", 1800)
        self.start_s = number("UW_WARM_START_S", 1500)
        nice = os.environ.get("UW_CPU_NICE", "")
        self.nice = int(nice) if re.fullmatch(r"-?[0-9]{1,2}", nice) else -5


# ---- small things ------------------------------------------------------------------------------------------------------


def read(path, otherwise=""):
    try:
        with open(path, encoding="utf-8", errors="replace") as f:
            return f.read()
    except OSError:
        return otherwise


def write(path, text):
    """The file whole or not at all; untouched when it already says so (its time stays, Unity imports nothing)."""
    if read(path, None) == text:
        return
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path + ".new", "w", encoding="utf-8") as f:
        f.write(text)
    os.replace(path + ".new", path)


def load(path):
    try:
        return json.loads(read(path) or "{}")
    except ValueError:
        return {}


def start_of(pid):
    """A process's start time (with its pid it names the process), or None. A zombie runs no more."""
    stat = read("/proc/%s/stat" % pid)
    if not stat:
        return None
    fields = stat[stat.rfind(")") + 2:].split()
    return None if fields[0] in "ZX" else fields[19]


def memory_of(pid):
    """What a process holds, in MB."""
    found = re.search(r"(?m)^VmRSS:\s+([0-9]+)", read("/proc/%s/status" % pid))
    return int(found.group(1)) // 1024 if found else 0


def memory_mb():
    """The memory a run can still take, in MB: the machine's (MemAvailable), or what is left of this process's memory group when
    that is less (a container gives its commands less than the machine has; over it the kernel kills the biggest: an Editor)."""
    found = re.search(r"(?m)^MemAvailable:\s+([0-9]+)", read("/proc/meminfo"))
    free = int(found.group(1)) // 1024 if found else 0
    group = os.environ.get("UW_MEMGROUP") or ""        # (the self-test's stand-in)
    if not group:
        for line in read("/proc/self/cgroup").splitlines():
            tree, kinds, path = line.split(":", 2)
            if "memory" in kinds.split(","):
                group = "/sys/fs/cgroup/memory" + path
                break
            if tree == "0" and not kinds:
                group = "/sys/fs/cgroup" + path
    for limit, used in (("memory.limit_in_bytes", "memory.usage_in_bytes"), ("memory.max", "memory.current")):
        limit, used = read(os.path.join(group, limit)).strip(), read(os.path.join(group, used)).strip()
        if limit.isdigit() and used.isdigit() and int(limit) < 1 << 50:
            stat = dict(l.split(None, 1) for l in read(os.path.join(group, "memory.stat")).splitlines() if " " in l)
            cache = sum(int(stat.get("total_" + k, stat.get(k, "0"))) for k in ("inactive_file", "active_file"))
            return max(0, min(free, (int(limit) - int(used) + cache) // 2 ** 20))
    return free


def editors():
    """The Unity Editors of the machine, as uwrun counts them (asset import workers are none)."""
    n = 0
    for pid in filter(str.isdigit, os.listdir("/proc")):
        if read("/proc/%s/comm" % pid).strip() == "Unity" and "AssetImportWorker" not in read("/proc/%s/cmdline" % pid) \
                and start_of(pid) is not None:
            n += 1
    return n


def runs_starting(m):
    """uwrun's runs that took their slot less than UW_EDITOR_START_S seconds ago: their Editors still take their memory."""
    n = 0
    for name in os.listdir(m.slots) if os.path.isdir(m.slots) else []:
        words = read(os.path.join(m.slots, name)).split() if re.fullmatch(r"[0-9]+\.owner", name) else []
        if len(words) < 3 or start_of(words[0]) != words[1].partition(".")[2]:
            continue            # (no run, or a killed one's)
        try:
            n += time.time() - calendar.timegm(time.strptime(words[2], "%Y-%m-%dT%H:%M:%SZ")) < m.editor_start_s
        except ValueError:
            n += 1
    return n


def no_room(m):
    """Why no Editor may start now (uwrun's rules for the licence and the memory), or ''."""
    running, free = editors(), memory_mb()
    if running >= m.editors_max:
        return "%d Editors run (at most %d: Unity Personal's limit)" % (running, m.editors_max)
    need = m.min_free_mb + m.editor_mb * runs_starting(m)
    if m.min_free_mb and running and free < need:        # (the machine's only Editor starts with what there is)
        return "%d MB of memory free (another Editor starts with %d)" % (free, need)
    return ""


def lock(path, wait_s, waiting):
    """The lock at path (its file object), or None when wait_s went by. waiting: what to say once it has to wait."""
    os.makedirs(os.path.dirname(path), exist_ok=True)
    f = open(path, "a", encoding="utf-8")
    end, said = time.monotonic() + wait_s, False
    while True:
        try:
            fcntl.flock(f, fcntl.LOCK_EX | fcntl.LOCK_NB)
            return f
        except OSError:
            if not said:
                said = True
                if waiting:
                    say(waiting)
            if time.monotonic() >= end:
                f.close()
                return None
            time.sleep(0.5)


def find_project(path):
    top = os.path.realpath(path)
    for c in (top, os.path.join(top, "Unity"), os.path.join(top, "LoneWolfArena", "Unity")):
        if os.path.isfile(os.path.join(c, "ProjectSettings", "ProjectVersion.txt")) and os.path.isdir(os.path.join(c, "Assets", "WolfArena")):
            return c
    raise Stop(3, "no Unity project in '%s' (want a worktree with LoneWolfArena/Unity, or the project)" % path)


def digest(paths):
    h = hashlib.sha256()
    for path in paths:
        h.update(path.encode() + b"\0")
        try:
            with open(path, "rb") as f:
                h.update(hashlib.sha256(f.read()).digest())
        except OSError:
            h.update(b"none")
    return h.hexdigest()


def settings_of(project):
    """What an open Editor does not take from a refresh: the packages and the project's settings."""
    h = hashlib.sha256()
    for part in ("Packages", "ProjectSettings"):
        for folder, dirs, files in os.walk(os.path.join(project, part)):
            dirs.sort()
            for name in sorted(files):
                if name in (SEAL, URP):
                    continue
                h.update(os.path.relpath(os.path.join(folder, name), project).encode() + b"\0")
                with open(os.path.join(folder, name), "rb") as f:
                    h.update(hashlib.sha256(f.read()).digest())
    return h.hexdigest()


# ---- the environment ---------------------------------------------------------------------------------------------------


def this_machine(schemes, url):
    """uwrun's rule: a server of this machine, a port and a path or none, nothing else."""
    return re.fullmatch(r"(%s)://(127\.0\.0\.1|localhost|\[::1\])(:[0-9]{1,5})?(/[!-~]*)?" % schemes, url) is not None


def run_environment(project):
    """NAME=value of every variable the tests of this run see besides the Editor's own."""
    env = {k: v for k, v in os.environ.items() if k.startswith(("LW_", "WA_")) and (k in LIVE or not KEYS.match(k) and not SECRET.search(k))}
    for name in LIVE:
        if env.pop(name, ""):
            raise Stop(2, "%s is never uwarm's: that run is a person's own, with uwrun; nothing started" % name)
    env["LW_SERVER_URL"] = env.get("LW_SERVER_URL") or DEAD_SERVER
    env["LW_MQTT_URL"] = env.get("LW_MQTT_URL") or DEAD_RELAY
    # (the value is not printed: a URL can hold a password)
    for name, schemes in (("LW_SERVER_URL", "https?"), ("LW_MQTT_URL", "wss?")):
        if not this_machine(schemes, env[name]):
            raise Stop(2, "%s is not on this machine: tests talk only to 127.0.0.1, localhost or [::1] (the owner's rule: local "
                          "runs never touch the live servers); nothing started" % name)
    if not env.get("LW_SERVER_CODE"):
        server = os.path.realpath(os.path.join(project, "..", "server"))
        env["LW_SERVER_CODE"] = server if os.path.isfile(os.path.join(server, "src", "index.js")) else ""
    return sorted("%s=%s" % kv for kv in env.items() if kv[1])


def editor_environment(token):
    env = {k: v for k, v in os.environ.items() if not k.startswith(SECRET_OF) and not SECRET.search(k)}
    env.update(LW_SERVER_URL=DEAD_SERVER, LW_MQTT_URL=DEAD_RELAY, UW_WARM_TOKEN=token)
    env["UW_WARM_IDLE_S"] = str(number("UW_WARM_IDLE_S", 1200))
    return env


# ---- the Editor --------------------------------------------------------------------------------------------------------


def alive(m):
    info = load(m.info)
    pid = info.get("pid")
    return info if pid and start_of(pid) == info.get("start") else None


def last_use(m):
    """When its last run ended (or it started)."""
    times = [os.path.getmtime(p) for p in (m.info, os.path.join(m.box, "status.json")) if os.path.exists(p)]
    return max(times, default=0)


def stop(m, why):
    """Stops the Editor uwarm started and whatever it left running (by the token in their environment: nothing else), but not
    what serves the machine's other Editors too."""
    info = load(m.info)
    token = info.get("token", "")
    if token:
        if why:
            say(why)
        mark = ("UW_WARM_TOKEN=%s" % token).encode()
        for sig, tries in ((signal.SIGTERM, 40), (signal.SIGKILL, 20)):
            for _ in range(tries):
                pids = []
                for pid in filter(str.isdigit, os.listdir("/proc")):
                    try:
                        with open("/proc/%s/environ" % pid, "rb") as f:
                            ours = mark in f.read().split(b"\0")
                        if ours and start_of(pid) is not None:
                            with open("/proc/%s/cmdline" % pid, "rb") as f:
                                line = f.read()
                            if not any(name in line for name in SHARED):
                                pids.append(int(pid))
                    except OSError:
                        pass
                if not pids:
                    break
                for pid in pids:
                    try:
                        os.kill(pid, sig)
                    except OSError:
                        pass
                time.sleep(0.5)
            if not pids:
                break
    if os.path.exists(m.info):
        os.remove(m.info)


def sync(m, project, stamp):
    """The worktree's files into uwarm's folder, by content, and the runner with this run's id."""
    os.makedirs(os.path.join(m.dir, "Logs"), exist_ok=True)
    for part in PARTS:
        source, target = os.path.join(project, part), os.path.join(m.dir, part)
        if not os.path.isdir(source):
            shutil.rmtree(target, ignore_errors=True)
            continue
        done = subprocess.run(["rsync", "-rl", "--checksum", "--delete", "--exclude=/" + SEAL, "--exclude=/" + RUNNER, "--exclude=/%s.meta" % RUNNER,
                               source + "/", target + "/"], stdin=subprocess.DEVNULL, capture_output=True, text=True)
        if done.returncode != 0:
            raise Stop(3, "could not copy %s: %s" % (part, done.stderr.strip()[-300:]))
    runner = os.path.join(m.dir, "Assets", RUNNER)
    for name in ("WarmRunner.cs", "WolfArena.Warm.asmdef"):
        write(os.path.join(runner, name), read(os.path.join(HERE, "warm", name)))
    write(os.path.join(runner, "WarmStamp.cs"),
          'namespace WolfArena.Warm { static class WarmStamp { public const string Id = "%s"; } }\n' % stamp)


def new_metas(m, project):
    """The .meta Unity made for a new file of the worktree goes back beside it (to be committed with it)."""
    for folder, dirs, files in os.walk(os.path.join(m.dir, "Assets")):
        if folder == os.path.join(m.dir, "Assets"):
            dirs[:] = [d for d in dirs if d != RUNNER]
        for name in files:
            if not name.endswith(".meta"):
                continue
            rel = os.path.relpath(os.path.join(folder, name), m.dir)
            if not os.path.exists(os.path.join(project, rel)) and os.path.exists(os.path.join(project, rel[:-5])):
                shutil.copyfile(os.path.join(folder, name), os.path.join(project, rel))
                say("new %s (commit it with its file)" % rel)


def first_library(m):
    """uwarm's first Library: a slot's (while no run holds it), without what an APK build made there."""
    if os.path.isdir(os.path.join(m.dir, "Library")):
        return
    for name in sorted(filter(str.isdigit, os.listdir(m.slots) if os.path.isdir(m.slots) else []), key=int):
        slot = os.path.join(m.slots, name)
        if not os.path.isdir(os.path.join(slot, "Library", "ArtifactDB")) and not os.path.exists(os.path.join(slot, "Library", "ArtifactDB")):
            continue
        held = lock(slot + ".lock", 120, "waiting for slot %s, to copy its Library once" % name)
        if held is None:
            continue
        with held:
            if os.path.exists(os.path.join(slot, RELEASE_MARK)):
                continue        # (compiled keys: uwrun wipes them at the slot's next run)
            say("the first time here: copying slot %s's Library (a few minutes; only once)" % name)
            target = os.path.join(m.dir, "Library.new")
            shutil.rmtree(target, ignore_errors=True)
            os.makedirs(target)
            done = subprocess.run(["rsync", "-a", "--exclude=/Bee/Android", "--exclude=/Bee/artifacts/Android", "--exclude=/Bee/artifacts/objcopy*",
                                   "--exclude=/Bee/artifacts/il2cpp*", "--exclude=/Bee/Player*", "--exclude=/PlayerDataCache", "--exclude=/BurstCache",
                                   "--exclude=/Warm", os.path.join(slot, "Library") + "/", target + "/"], stdin=subprocess.DEVNULL, capture_output=True, text=True)
            if done.returncode != 0:
                shutil.rmtree(target, ignore_errors=True)
                raise Stop(3, "could not copy slot %s's Library: %s" % (name, done.stderr.strip()[-300:]))
            os.rename(target, os.path.join(m.dir, "Library"))
            return
    say("no slot has a Library yet: Unity imports everything itself now (many minutes; only once)")


def compile_errors(log):
    seen = []
    for line in log.splitlines():
        if re.match(r"^\S.*\.cs\(\d+,\d+\): error [A-Z]+\d+: ", line) and line not in seen:
            seen.append(line)
    return seen


def share_cpu(m, pid):
    """Its share of the processor, as uwrun's Editors get it (THE PROCESSOR in uwrun.sh): the kernel shares by session."""
    if m.nice:
        try:
            with open("/proc/%d/autogroup" % pid, "w") as f:
                f.write(str(m.nice))
        except OSError:
            pass        # (not root, or a kernel without autogroups)


def start(m, project, runner, stamp):
    """A new Editor on uwarm's folder, up and waiting for requests, with the code of the run that needs it."""
    began = time.monotonic()
    os.makedirs(m.dir, exist_ok=True)
    free_gb = shutil.disk_usage(m.root).free / 2 ** 30
    if free_gb < m.min_free_gb:
        raise Stop(3, "%.1f GB free on the disk of %s: an Editor needs %d (UW_MIN_FREE_GB)" % (free_gb, m.root, m.min_free_gb))
    first_library(m)
    sync(m, project, stamp)
    # (an open Editor would index the whole project for its search window: nobody searches here)
    search = os.path.join(m.dir, "UserSettings", "Search.settings")
    text = read(search)
    write(search, re.sub(r"(?m)^indexOnEditorStartup = true", "indexOnEditorStartup = false", text) if "indexOnEditorStartup" in text
          else text + "indexOnEditorStartup = false\n")
    shutil.rmtree(m.box, ignore_errors=True)
    for path in (os.path.join(m.dir, "Temp", "UnityLockfile"), m.log):
        if os.path.exists(path):
            os.remove(path)
    end, said = time.monotonic() + m.wait_s, False
    while True:
        turn = lock(os.path.join(m.slots, "start.lock"), max(0, end - time.monotonic()), "waiting for another Editor to start")
        if turn is None:
            raise Stop(5, "no turn to start the Editor within %d s" % m.wait_s)
        why = no_room(m)
        if not why:
            break
        turn.close()            # (uwrun's runs may start meanwhile)
        if not said:
            said = True
            say("waiting to start the Editor: " + why)
        if time.monotonic() > end:
            raise Stop(5, "no room for the Editor within %d s: %s" % (m.wait_s, why))
        time.sleep(3)
    with turn:
        sync(m, project, stamp)         # (again: the worktree may have changed while this waited)
        settings = settings_of(m.dir)   # (what the Editor opens)
        token = ".".join(str(n) for n in (os.getpid(), start_of(os.getpid()), time.time_ns()))
        with open(os.path.join(m.dir, "Logs", "warm.out"), "w", encoding="utf-8") as out:
            p = subprocess.Popen([m.unity, "-batchmode", "-nographics", "-silent-crashes", "-job-worker-count", str(number("UW_JOB_WORKERS", 2)),
                                  "-projectPath", m.dir, "-buildTarget", "Android", "-logFile", m.log],
                                 stdin=subprocess.DEVNULL, stdout=out, stderr=subprocess.STDOUT, cwd="/", env=editor_environment(token),
                                 start_new_session=True)
        share_cpu(m, p.pid)
        write(m.info, json.dumps({"pid": p.pid, "start": start_of(p.pid), "token": token, "settings": settings, "runner": runner,
                                  "unity": m.unity, "since": time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime())}))
        time.sleep(1)
    status = os.path.join(m.box, "status.json")
    while True:
        if load(status).get("state") == "ready":
            say("the Editor is up (%d s); the next runs find it open" % (time.monotonic() - began))
            return
        if p.poll() is not None or start_of(p.pid) is None:
            errors = compile_errors(read(m.log))
            for line in errors[:60]:
                print(line)
            stop(m, "")
            raise Stop(1 if errors else 3, "compile FAILED: %d errors" % len(errors) if errors else
                       "the Editor ended as it started; its log: %s" % m.log)
        if time.monotonic() - began > m.start_s:
            stop(m, "")
            raise Stop(4, "the Editor was not up within %d s: stopped; its log: %s" % (m.start_s, m.log))
        time.sleep(0.5)


def runner_digest():
    return digest([os.path.join(HERE, "warm", n) for n in ("WarmRunner.cs", "WolfArena.Warm.asmdef")])


def settled(m):
    """Whether the run before had its answer. When its caller was killed it gets UW_WARM_LOST_S to end by itself; after that nobody
    knows what its tests left behind, or which files its compile took."""
    mark = os.path.join(m.box, "asked")
    asked = read(mark)
    if not asked:
        return True
    end, said = time.monotonic() + m.lost_s, False
    while alive(m):
        answer = load(os.path.join(m.box, "status.json"))
        if answer.get("id") == asked and answer.get("state") in FINAL:
            os.remove(mark)
            return answer["state"] in SOUND
        if time.monotonic() > end:
            break
        if not said:
            said = True
            say("waiting %d s at most for the run before to end (its caller is gone)" % m.lost_s)
        time.sleep(0.2)
    return False


def memory_for_a_run(m):
    end, said = time.monotonic() + m.room_s, False
    while memory_mb() < m.run_mb:
        if not said:
            said = True
            say("waiting for memory: %d MB free, a run needs %d (UW_WARM_RUN_MB)" % (memory_mb(), m.run_mb))
        if time.monotonic() > end:
            return False
        time.sleep(1)
    return True


def ready(m, project, stamp):
    """An Editor that can take this worktree's run: the open one, or a new one."""
    info, runner = alive(m), runner_digest()
    why = None
    if info:
        if info.get("unity") != m.unity or info.get("runner") != runner:
            why = "the Editor starts again: the runner or Unity changed"
        elif info.get("settings") != settings_of(project):
            why = "the Editor starts again: this worktree's Packages or ProjectSettings differ from the ones it has open"
        elif not settled(m):
            why = "the Editor starts again: the run before lost its caller in the middle"
        elif memory_of(info["pid"]) > m.max_mb:
            why = "the Editor starts again: it grew to %d MB" % memory_of(info["pid"])
        elif not memory_for_a_run(m):
            why = "the Editor closes and starts again when there is room: %d MB of memory free" % memory_mb()
    if not info or why:
        stop(m, why)
        start(m, project, runner, stamp)


# ---- a run -------------------------------------------------------------------------------------------------------------

FINAL = ("done", "compile", "run", "broken")
SOUND = ("done", "compile")             # (after the others the Editor is not used again)


def ask(m, project, request):
    """The request's answer (the status the runner wrote), or None when the Editor died under it."""
    sync(m, project, request["id"])
    os.makedirs(m.box, exist_ok=True)
    write(os.path.join(m.box, "asked"), request["id"])          # (there until the answer: settled)
    write(os.path.join(m.box, "request.json"), json.dumps(request))
    began = shown = time.monotonic()
    while True:
        answer = load(os.path.join(m.box, "status.json"))
        if answer.get("id") == request["id"] and answer.get("state") in FINAL:
            os.remove(os.path.join(m.box, "asked"))
            return answer
        if alive(m) is None:
            return None
        now = time.monotonic()
        if now - began > m.timeout:
            stop(m, "timed out after %d s: stopping the Editor (the next run starts a new one)" % m.timeout)
            raise Stop(4, "%s TIMED OUT (%d s); log: %s" % (request["action"], now - began, m.log))
        if now - shown > 120:
            shown = now
            say("... %d s (%s)" % (now - began, answer.get("state") if answer.get("id") == request["id"] else "waiting for the Editor"))
        time.sleep(0.2)


def keep(m, project, source, name, offset=0):
    """A run's file in the worktree's Logs/ (git-ignored), with uwarm's paths turned into the worktree's."""
    try:
        with open(source, "rb") as f:
            f.seek(offset)
            data = f.read()
        os.makedirs(os.path.join(project, "Logs"), exist_ok=True)
        target = os.path.join(project, "Logs", name)
        with open(target, "wb") as f:
            f.write(data.replace(m.dir.encode() + b"/", project.encode() + b"/"))
        return target
    except OSError:
        return source


def summary(path, platform, secs):
    """uwrun's lines: each failure with its message and our lines of the trace, then the counts. True when it passed."""
    a = ET.parse(path).getroot()
    for case in a.iter("test-case"):
        if case.get("result") != "Failed":
            continue
        print("FAILED " + case.get("fullname", "?"))
        for tag, ours in (("failure/message", False), ("failure/stack-trace", True)):
            text = (case.findtext(tag) or "").strip().splitlines()
            for line in ([l.strip() for l in text if "/WolfArena/" in l or "Assets/" in l][:4] if ours else text):
                print("  " + line)
    n = {k: int(a.get(k, "0")) for k in ("total", "passed", "failed", "skipped", "inconclusive")}
    ok = n["failed"] == 0 and n["total"] > 0
    say("test %s %s: %d tests, %d passed, %d failed, %d skipped, %d inconclusive (%d s)"
        % (platform, "OK" if ok else "FAILED", n["total"], n["passed"], n["failed"], n["skipped"], n["inconclusive"], secs))
    return ok


def run(m, project, action, mode="", filters=()):
    env = run_environment(project)
    held = lock(os.path.join(m.root, "1.lock"), m.wait_s, "waiting for the run before to end (one Editor, one run at a time)")
    if held is None:
        raise Stop(5, "no turn within %d s" % m.wait_s)
    with held:
        began = time.monotonic()
        request = {"action": action, "mode": mode, "filters": list(filters), "env": env, "xml": os.path.join(m.dir, "Logs", "warm-results.xml")}
        answer = None
        for attempt in (1, 2):
            request["id"] = "%d-%d" % (time.time_ns(), attempt)
            ready(m, project, request["id"])
            if os.path.exists(request["xml"]):
                os.remove(request["xml"])
            offset = os.path.getsize(m.log) if os.path.exists(m.log) else 0
            answer = ask(m, project, request)
            if answer is not None:
                break
            say("the Editor ended under this run (its log: %s)%s" % (m.log, "; once more with a new one" if attempt == 1 else ""))
        secs = round(time.monotonic() - began)
        if answer is None:
            raise Stop(3, "%s FAILED: the Editor ended twice (%d s)" % (action, secs))
        new_metas(m, project)
        log = keep(m, project, m.log, "uwarm.log", offset)
        if answer["state"] not in SOUND:
            stop(m, "")         # (whatever is wrong with it, the next run starts a new one)
        if answer["state"] == "compile":
            for line in answer.get("messages") or compile_errors(read(log)):
                print(line)
            raise Stop(1, "%s FAILED: the scripts do not compile: %d errors (%d s); log: %s" % (action, len(answer.get("messages") or []), secs, log))
        if answer["state"] == "broken":
            raise Stop(3, "%s FAILED: %s; log: %s" % (action, answer.get("error"), log))
        if action == "compile":
            say("compile OK: 0 errors (%d s; the Editor's assemblies: fastcheck also checks the phone's); log: %s" % (secs, log))
            return 0
        if answer["state"] == "run" or not os.path.exists(request["xml"]):
            raise Stop(1, "test FAILED: %s (%d s); log: %s" % (answer.get("error") or "no results", secs, log))
        results = keep(m, project, request["xml"], "uwarm-test-results.xml")
        ok = summary(results, "PlayMode" if mode == "playmode" else "EditMode", secs)
        say("results: %s; log: %s" % (results, log))
        return 0 if ok else 1


def main(argv):
    if argv == ["status"]:
        m = Machine()
        info = alive(m)
        say("no Editor open" if not info else "Editor open since %s: pid %s, %d MB, now: %s"
            % (info["since"], info["pid"], memory_of(info["pid"]), load(os.path.join(m.box, "status.json")).get("state", "starting")))
        return 0
    if argv == ["stop"] or len(argv) == 3 and argv[:2] == ["stop", "idle"] and argv[2].isdigit():
        m, idle = Machine(), int(argv[2]) if len(argv) == 3 else None
        held = lock(os.path.join(m.root, "1.lock"), m.wait_s if idle is None else 0, "waiting for the run before to end" if idle is None else "")
        if held is None:
            if idle is not None:
                return 0        # (a run has it)
            raise Stop(5, "no turn within %d s" % m.wait_s)
        with held:
            if idle is None or time.time() - last_use(m) >= idle:
                stop(m, "stopping the Editor" if alive(m) else "")
        return 0
    if len(argv) == 2 and argv[0] == "compile":
        return run(Machine(), find_project(argv[1]), "compile")
    if len(argv) == 4 and argv[0] == "test" and argv[2].lower() in ("editmode", "playmode"):
        filters = [f for f in argv[3].split(";") if f.strip()]
        if not filters:
            raise Stop(2, "name the tests (a class, a name or a regular expression): the whole suite is uwrun's")
        return run(Machine(), find_project(argv[1]), "test", argv[2].lower(), filters)
    raise Stop(2, USAGE)


if __name__ == "__main__":
    try:
        sys.exit(main(sys.argv[1:]))
    except Stop as e:
        if str(e):
            say(str(e)) if e.code != 2 or not str(e).startswith("usage") else print(e)
        sys.exit(e.code)
    except KeyboardInterrupt:
        sys.exit(130)
