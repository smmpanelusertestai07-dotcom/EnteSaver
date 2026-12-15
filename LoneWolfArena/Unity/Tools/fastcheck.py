#!/usr/bin/env python3
"""fastcheck - the Unity compile check in seconds: Unity's own C# compiler and options, without the Editor.

    fastcheck <worktree-or-Unity-project> [--player] [--editor-only] [--json] [--quiet] [--refresh]

      --player       (the default) both of uwrun compile's passes: the Editor's, then the runtime
                     assemblies again with the Android player's defines (no UNITY_EDITOR, no tests)
      --editor-only  the Editor's pass alone (a pass of uwrun compile left out: no gate)
      --json         one JSON object on stdout (the messages, the counts, the notes) instead of the lines
      --quiet        only the compiler's messages and the summary line
      --refresh      read the slots' Libraries into fastcheck's cache again before the check

It compiles every assembly of the project (each Assets/**/*.asmdef with the folders its .asmref files add) as
the Unity Editor does, then the player's assemblies as uwrun compile's second pass does, and prints what the
compiler says as `uwrun compile` does: errors from anywhere, warnings from Assets only, each line once
(Assets/...cs(12,5): error CS0103: ...), then the summary line
    fastcheck: N errors, M warnings, K assemblies, T s
An assembly definition error (Unity's own words: a JSON error, no name, a name twice, two in a folder, a cycle)
counts as an error, and then nothing is compiled: Unity compiles no script while there is one.
EXIT CODES: 0 no error and no warning | 1 errors or warnings | 2 usage | 3 cannot check (a setup problem, or a
project fastcheck does not model: the message says what to do, mostly `uwrun compile <worktree>` once).
No Unity Editor starts, no slot is taken, no licence is used: about 10 s for the whole project on 4 cores
(25 s the first time on a machine: the slots read into the cache, the compiler worker built).
The real Unity compile still runs at the integration pass (uwrun compile, the tests, the APK).

THE COMPILER is the Editor install's own Roslyn (Data/DotNetSdkRoslyn/csc.dll) on the Editor's own .NET
(Data/NetCoreRuntime/dotnet), with the options Unity writes into its response files (Library/Bee/artifacts/
<id>.dag/<assembly>.rsp). One small worker process (built once with that compiler into the cache) runs the
compiler for every assembly as Roslyn's compiler server does, in dependency order and the independent ones at
once (FASTCHECK_THREADS, default the cores, at most 4). No compiler server (VBCSCompiler) is used: under load
two servers of one pipe name were seen, each keeping about 900 MB.

EVERY RUN reads the project as it is: the .asmdef and .asmref files (references by name or GUID,
includePlatforms / excludePlatforms, defineConstraints with ! and ||, versionDefines against
Packages/packages-lock.json and the Unity version, noEngineReferences, overrideReferences with
precompiledReferences, allowUnsafeCode, the old "optionalUnityReferences": ["TestAssemblies"]), each assembly's
scripts (new and removed files and folders count at once), the references Unity adds by itself (UnityEngine.UI
and, in the Editor, UnityEditor.UI to every assembly with engine references; the Test Runner to the Editor-only
ones) and the test assemblies (UNITY_INCLUDE_TESTS: the Editor's pass has it, the player's has not). The
project's assemblies compile
against each other's fresh outputs in a temporary folder, never against a slot's DLLs. autoReferenced
matters only to Unity's predefined assemblies (Assembly-CSharp*, scripts outside every .asmdef), which
fastcheck does not build (below).

THE CACHE (FASTCHECK_CACHE, default $UW_HOME/fastcheck) holds what only Unity can make, copied from the
compile data Unity wrote into the slots' Libraries (Library/Bee/<id>E-inputdata.json for the Editor,
<id>P-inputdata.json for the Android player): for each kind of assembly (Editor-only or not, engine
references or not, overrideReferences with which precompiledReferences) its references and options (a
template), the defines, the packages' compiled reference assemblies and their plugin DLLs. Its key is what
that data depends on: the Unity version, Packages/manifest.json and packages-lock.json, and the settings in
ProjectSettings.asset that change compiling (SETTINGS_KEYS). fastcheck reads a slot only by copying (no lock,
no write; a file that changes while it is read is read again) and keeps only data it can check: each template
comes from an assembly whose response file, as fastcheck writes it, is the very file Unity wrote. A worktree
whose packages, settings or Unity version differ from every slot's and cached state, or with a kind of
assembly no slot has compiled, is not guessed: fastcheck says so and asks for `uwrun compile <worktree>` once
(Unity then compiles it in a slot, and the next fastcheck reads that slot).

NOT MODELLED (fastcheck stops with exit 3 and says so): scripts outside every .asmdef (Assembly-CSharp*), DLLs
in Assets (plugins, analyzers), csc.rsp, *.ruleset or *.globalconfig in Assets, packages embedded in Packages/,
an .asmref into a package's assembly, *.CodeGen assemblies. Not run at all: Unity's IL post-processors (Burst
and the like: no project assembly here needs them) and its script updater.

Machine paths live only in env.sh (UW_ENV, which the launcher sets): UNITY_EDITOR (the Editor install),
UW_SLOT_DIR and UW_SLOTS (the slots), UW_HOME. FASTCHECK_CACHE, FASTCHECK_JOBS (fastcheck runs compiling at
once on the machine, default 2: up to about 1.3 GB each) and FASTCHECK_THREADS come from env.sh or the
environment. A run writes nothing into the worktree it checks: its response files, outputs and the compiler's
temporary files are in a folder of the cache's runs/, removed when it ends (FASTCHECK_KEEP=1 keeps it and
prints where it is; an hour later the next run removes it).
"""
import base64
import collections
import fcntl
import hashlib
import json
import os
import posixpath
import re
import shutil
import signal
import subprocess
import sys
import tempfile
import threading
import time

OK, FAILED, USAGE, SETUP = 0, 1, 2, 3
FORMAT = 1  # the cache's layout: a snapshot of another format is never read
SC = "ScriptCompilationBuildProgram.Data.ScriptCompilationData"
CF = "BeeBuildProgramCommon.Data.ConfigurationData"
INPUTDATA = re.compile(r"^([0-9A-Za-z]+)-inputdata\.json$")
EDITOR_OUT = "Library/ScriptAssemblies"            # the Editor's script compile writes its DLLs there
PLAYER_CHECK_OUT = "Temp/WolfArenaPlayerScripts"   # uwrun compile's player pass (BuildTools.CompileCheck)
TEST_RUNNERS = ("UnityEngine.TestRunner", "UnityEditor.TestRunner")
# What the Editor's runtime defines have and the Android player's (IL2CPP, not a development build) have not,
# and the other way round (Unity 6000.3). A player compile data whose difference to the same slot's Editor data
# is another one comes from another state of the project (another lane's settings): it is not used.
EDITOR_NOT_PLAYER = {"DEBUG", "TRACE", "UNITY_ASSERTIONS", "UNITY_EDITOR", "UNITY_EDITOR_64", "UNITY_EDITOR_LINUX",
                     "UNITY_EDITOR_WIN", "UNITY_EDITOR_OSX", "UNITY_INCLUDE_TESTS", "UNITY_TEAM_LICENSE",
                     "UNITY_PRO_LICENSE", "ENABLE_MONO", "ENABLE_PROFILER", "ENABLE_PROFILER_ASSISTANT_INTEGRATION",
                     "ENABLE_UNITY_COLLECTIONS_CHECKS", "ENABLE_BURST_AOT"}
EDITOR_NOT_PLAYER_ALWAYS = {"UNITY_EDITOR", "ENABLE_MONO"}
PLAYER_NOT_EDITOR = {"ENABLE_IL2CPP"}
# ProjectSettings.asset's settings that change what the compiler gets (defines, options, the .NET profile).
SETTINGS_KEYS = ("scriptingDefineSymbols", "additionalCompilerArguments", "scriptingBackend", "il2cppCodeGeneration",
                 "suppressCommonWarnings", "allowUnsafeCode", "useDeterministicCompilation", "scriptingRuntimeVersion",
                 "apiCompatibilityLevelPerPlatform", "editorAssembliesCompatibilityLevel", "apiCompatibilityLevel",
                 "activeInputHandler", "virtualTexturingSupportEnabled")
FP_FILES = (("version", "ProjectSettings/ProjectVersion.txt"), ("manifest", "Packages/manifest.json"),
            ("lock", "Packages/packages-lock.json"), ("settings", "ProjectSettings/ProjectSettings.asset"))
FP_LABELS = {"unity": "Unity version (ProjectSettings/ProjectVersion.txt)", "manifest": "Packages/manifest.json",
             "lock": "Packages/packages-lock.json",
             "settings": "compile settings (ProjectSettings/ProjectSettings.asset)"}
PASS_NAMES = {"E": "editor", "P": "player"}
LOCATED = re.compile(r"^(?P<file>\S.*?)\((?P<line>\d+),(?P<col>\d+)(?:,\d+,\d+)?\): "
                     r"(?P<sev>error|warning) (?P<code>[A-Za-z]+\d+): (?P<msg>.*)$")
UNLOCATED = re.compile(r"(?:^|\s)(?P<sev>error|warning) (?P<code>[A-Za-z]+\d+): (?P<msg>.*)$")
RUN_AGAIN = "run `uwrun compile <worktree>` once (Unity compiles it in a slot; the next fastcheck reads that slot)"


class Setup(Exception):
    """fastcheck cannot check this worktree (exit 3); the text says why and what to do."""


class Retry(Exception):
    """A slot's file changed or is incomplete while it was read: read the slot again."""


class Skip(Exception):
    """A slot's Library cannot be used now; the text says why."""


# ---------------------------------------------------------------------------------------------- small helpers

def sha(data):
    return hashlib.sha256(data).hexdigest()


def iso(seconds):
    return time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime(seconds))


def loads(data):
    return json.loads(data.decode("utf-8-sig"))


def strlist(value):
    return [x for x in value if isinstance(x, str)] if isinstance(value, list) else []


def ignored(name, folder=False):
    """Unity skips these files and folders in Assets (and in packages: Samples~, Tests~): a name that starts with
    "." or ends with "~", "cvs" in any case; and files (not folders) whose name ends in ".tmp"."""
    low = name.lower()
    return name.startswith(".") or name.endswith("~") or low == "cvs" or (not folder and low.endswith(".tmp"))


# rapidjson's words (Unity reads .asmdef and .asmref files with it: "JSON parse error: <words>")
JSON_ERRORS = {"empty": "The document is empty.", "singular": "The document root must not follow by other values.",
               "value": "Invalid value.", "name": "Missing a name for object member.",
               "colon": "Missing a colon after a name of object member.",
               "object": "Missing a comma or '}' after an object member.",
               "array": "Missing a comma or ']' after an array element.",
               "hex": "Incorrect hex digit after \\u escape in string.",
               "surrogate": "The surrogate pair in string is invalid.",
               "escape": "Invalid escape character in string.",
               "quote": "Missing a closing quotation mark in string.", "encoding": "Invalid encoding in string.",
               "fraction": "Miss fraction part in number.", "exponent": "Miss exponent in number."}


class JsonError(Exception):
    pass


def check_json(text):
    """None when Unity's JSON reader (rapidjson, its default flags: no comments, no trailing commas, no NaN) takes
    the text, else its error words."""
    n = len(text)

    def ws(i):
        while i < n and text[i] in " \t\r\n":
            i += 1
        return i

    def string(i):   # text[i] is '"'
        i += 1
        while True:
            if i >= n:
                raise JsonError("quote")
            c = text[i]
            if c == '"':
                return i + 1
            if c == "\\":
                e = text[i + 1] if i + 1 < n else ""
                if e in '"\\/bfnrt' and e:
                    i += 2
                elif e == "u":
                    def hex4(j):
                        h = text[j:j + 4]
                        if len(h) < 4 or any(x not in "0123456789abcdefABCDEF" for x in h):
                            raise JsonError("hex")
                        return int(h, 16)
                    u = hex4(i + 2)
                    i += 6
                    if 0xD800 <= u <= 0xDBFF:
                        if text[i:i + 2] != "\\u":
                            raise JsonError("surrogate")
                        if not 0xDC00 <= hex4(i + 2) <= 0xDFFF:
                            raise JsonError("surrogate")
                        i += 6
                else:
                    raise JsonError("escape")
            elif ord(c) < 0x20:
                raise JsonError("quote" if c == "\0" else "encoding")
            else:
                i += 1

    def number(i):
        j = i + 1 if text[i:i + 1] == "-" else i
        if j < n and text[j] == "0":
            j += 1
        elif j < n and text[j] in "123456789":
            while j < n and text[j] in "0123456789":
                j += 1
        else:
            raise JsonError("value")
        if j < n and text[j] == ".":
            j += 1
            if not (j < n and text[j] in "0123456789"):
                raise JsonError("fraction")
            while j < n and text[j] in "0123456789":
                j += 1
        if j < n and text[j] in "eE":
            j += 1
            if j < n and text[j] in "+-":
                j += 1
            if not (j < n and text[j] in "0123456789"):
                raise JsonError("exponent")
            while j < n and text[j] in "0123456789":
                j += 1
        return j

    def value(i, depth):
        if depth > 500:
            raise JsonError("value")
        c = text[i] if i < n else ""
        for word in ("null", "true", "false"):
            if c == word[0]:
                if text[i:i + len(word)] != word:
                    raise JsonError("value")
                return i + len(word)
        if c == '"':
            return string(i)
        if c == "{":
            i = ws(i + 1)
            if text[i:i + 1] == "}":
                return i + 1
            while True:
                if text[i:i + 1] != '"':
                    raise JsonError("name")
                i = ws(string(i))
                if text[i:i + 1] != ":":
                    raise JsonError("colon")
                i = ws(value(ws(i + 1), depth + 1))
                if text[i:i + 1] == ",":
                    i = ws(i + 1)
                elif text[i:i + 1] == "}":
                    return i + 1
                else:
                    raise JsonError("object")
        if c == "[":
            i = ws(i + 1)
            if text[i:i + 1] == "]":
                return i + 1
            while True:
                i = ws(value(i, depth + 1))
                if text[i:i + 1] == ",":
                    i = ws(i + 1)
                elif text[i:i + 1] == "]":
                    return i + 1
                else:
                    raise JsonError("array")
        return number(i)
    try:
        i = ws(0)
        if i >= n:
            raise JsonError("empty")
        if ws(value(i, 0)) < n:
            raise JsonError("singular")
    except JsonError as e:
        return JSON_ERRORS[e.args[0]]
    return None


def read_definition(raw):
    """An .asmdef's or .asmref's JSON object as Unity reads it, or (None, Unity's error words)."""
    text = raw.decode("utf-8", "replace")
    if text.startswith("﻿"):
        text = text[1:]
    words = check_json(text)
    if words:
        return None, "JSON parse error: " + words
    try:
        data = json.loads(text)
    except ValueError as e:   # (what rapidjson takes and Python's reader does not: none known)
        return None, "JSON parse error: %s" % e
    if not isinstance(data, dict):
        return None, "JSON must represent an object type."
    return data, None


def signature(st):
    return (st.st_ino, st.st_size, st.st_mtime_ns)


def stable_read(path, settle=0.0):
    """A file's bytes, read while it did not change (size, time and inode the same before and after; with settle,
    not written in the last settle seconds). Raises Retry when it keeps changing, FileNotFoundError when gone."""
    for attempt in range(4):
        st1 = os.stat(path)
        if settle and time.time() - st1.st_mtime < settle:
            time.sleep(settle)
            continue
        with open(path, "rb") as f:
            data = f.read()
        st2 = os.stat(path)
        if signature(st1) == signature(st2) and len(data) == st2.st_size:
            return data, st2
        time.sleep(0.2 + 0.3 * attempt)
    raise Retry(path + " kept changing while it was read")


def pe_complete(data):
    """True for a whole PE file (a DLL): its headers are there and every section's bytes are in the file."""
    if len(data) < 0x40 or data[:2] != b"MZ":
        return False
    head = int.from_bytes(data[0x3C:0x40], "little")
    if head + 24 > len(data) or data[head:head + 4] != b"PE\0\0":
        return False
    sections = int.from_bytes(data[head + 6:head + 8], "little")
    table = head + 24 + int.from_bytes(data[head + 20:head + 22], "little")
    end = table + 40 * sections
    if end > len(data):
        return False
    for i in range(sections):
        s = table + 40 * i
        size = int.from_bytes(data[s + 16:s + 20], "little")
        start = int.from_bytes(data[s + 20:s + 24], "little")
        end = max(end, start + size)
    return end <= len(data)


def write_file(path, data):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "wb") as f:
        f.write(data)


def lock_file(path, exclusive=True, wait=True):
    """An open, flock-ed file (None when wait is False and another process holds it)."""
    os.makedirs(os.path.dirname(path), exist_ok=True)
    f = open(path, "a+b")
    mode = (fcntl.LOCK_EX if exclusive else fcntl.LOCK_SH) | (0 if wait else fcntl.LOCK_NB)
    try:
        fcntl.flock(f, mode)
    except OSError:
        f.close()
        return None
    return f


# ---------------------------------------------------------------------------------- the machine and the project

def load_env():
    """env.sh's variables (as uwrun reads them: sourced, so it may use the environment), and the environment's
    FASTCHECK_* over them."""
    path = os.environ.get("UW_ENV", "")
    if not path or not os.path.isfile(path):
        raise Setup("UW_ENV is not set to this machine's env.sh: run fastcheck through its launcher, or as "
                    "UW_ENV=<env.sh> python3 Tools/fastcheck.py ... (Tools/AGENTS.txt)")
    p = subprocess.run(["bash", "-c", 'set -a; . "$UW_ENV" > /dev/null 2>&1 < /dev/null; env -0'],
                       stdout=subprocess.PIPE, stderr=subprocess.DEVNULL, env=os.environ)
    if p.returncode != 0:
        raise Setup("cannot read " + path)
    env = {}
    for item in p.stdout.split(b"\0"):
        if b"=" in item:
            k, v = item.split(b"=", 1)
            env[k.decode("utf-8", "replace")] = v.decode("utf-8", "replace")
    for k, v in os.environ.items():
        if k.startswith("FASTCHECK_"):
            env[k] = v
    return env


class Config:
    def __init__(self, env):
        editor = env.get("UNITY_EDITOR", "")
        if not editor:
            raise Setup("UNITY_EDITOR is not set in env.sh")
        self.data = os.path.realpath(os.path.join(os.path.dirname(editor), "Data"))
        self.dotnet = os.path.join(self.data, "NetCoreRuntime", "dotnet")
        self.roslyn = os.path.join(self.data, "DotNetSdkRoslyn")
        for need in (self.dotnet, os.path.join(self.roslyn, "csc.dll")):
            if not os.path.isfile(need):
                raise Setup("no %s: the Unity Editor install that env.sh names (UNITY_EDITOR) is incomplete" % need)
        slot_dir = env.get("UW_SLOT_DIR", "")
        try:
            count = int(env.get("UW_SLOTS") or 2)
            self.jobs = max(1, int(env.get("FASTCHECK_JOBS") or 2))
            self.threads = max(1, int(env.get("FASTCHECK_THREADS") or min(4, os.cpu_count() or 2)))
        except ValueError:
            raise Setup("UW_SLOTS, FASTCHECK_JOBS and FASTCHECK_THREADS are numbers")
        self.slots = [os.path.join(slot_dir, str(i)) for i in range(1, count + 1)] if slot_dir else []
        cache = env.get("FASTCHECK_CACHE", "")
        if not cache:
            home = env.get("UW_HOME", "")
            cache = os.path.join(home, "fastcheck") if home else os.path.join(
                os.path.expanduser("~"), ".cache", "wolfarena-fastcheck")
        self.cache = os.path.abspath(cache)
        self.keep = env.get("FASTCHECK_KEEP", "") == "1"
        self.hook = env.get("FASTCHECK_TEST_HOOK", "")   # (the self-test's: runs while a slot is read)


def find_project(arg):
    """The Unity project in a worktree (or the project itself), as uwrun finds it."""
    p = os.path.realpath(arg)
    if os.path.isfile(os.path.join(p, "ProjectSettings", "ProjectVersion.txt")) and os.path.isdir(
            os.path.join(p, "Assets")):
        return p
    q = os.path.join(p, "LoneWolfArena", "Unity")
    if os.path.isfile(os.path.join(q, "ProjectSettings", "ProjectVersion.txt")):
        return q
    return None


def settings_digest(text):
    """The SETTINGS_KEYS entries of ProjectSettings.asset (with their nested lines), one string each."""
    lines = text.splitlines()
    picked = []
    i = 0
    while i < len(lines):
        m = re.match(r"^( *)([A-Za-z0-9_]+):(.*)$", lines[i])
        if not m or m.group(2) not in SETTINGS_KEYS:
            i += 1
            continue
        indent = len(m.group(1))
        block = [lines[i].strip()]
        i += 1
        while i < len(lines):
            line = lines[i]
            lead = len(line) - len(line.lstrip(" "))
            if line.strip() and (lead > indent or (lead == indent and line.lstrip().startswith("- "))):
                block.append(line.strip())
                i += 1
            else:
                break
        picked.append(" ".join(block))
    return picked


def canonical_json(data):
    try:
        return json.dumps(loads(data), sort_keys=True).encode()
    except ValueError:
        return data


def fingerprint(files):
    """What the cache's compile data depends on, from a project's (or slot's) FP_FILES."""
    m = re.search(rb"^m_EditorVersion:\s*(\S+)", files["version"], re.M)
    return {"unity": m.group(1).decode() if m else "?",
            "manifest": sha(canonical_json(files["manifest"]))[:16],
            "lock": sha(canonical_json(files["lock"]))[:16],
            "settings": sha("\n".join(settings_digest(files["settings"].decode("utf-8", "replace"))).encode())[:16]}


def fingerprint_id(fp):
    return sha(json.dumps(fp, sort_keys=True).encode())[:16]


def lock_versions(data):
    try:
        deps = loads(data).get("dependencies", {})
    except (ValueError, AttributeError):
        return {}
    return {k: v.get("version") for k, v in deps.items() if isinstance(v, dict)}


# ------------------------------------------------------------------------------------------ versions and defines

def semver(text):
    m = re.match(r"^(\d+)(?:\.(\d+))?(?:\.(\d+))?(?:-([0-9A-Za-z.-]+))?(?:\+[0-9A-Za-z.-]+)?$", text.strip())
    if not m:
        return None
    pre = m.group(4)
    tail = (1,) if pre is None else (0, tuple((0, int(x), "") if x.isdigit() else (1, 0, x) for x in pre.split(".")))
    return (int(m.group(1)), int(m.group(2) or 0), int(m.group(3) or 0), tail)


UNITY_RELEASE = {"x": 0, "a": 1, "b": 2, "f": 3, "c": 3, "p": 4}


def unity_version(text):
    m = re.match(r"^(\d+)(?:\.(\d+))?(?:\.(\d+))?(?:([abcfpx])(\d+))?$", text.strip())
    if not m:
        return None
    return (int(m.group(1)), int(m.group(2) or 0), int(m.group(3) or 0), UNITY_RELEASE[m.group(4) or "f"],
            int(m.group(5) or 0))


def in_range(expression, version, parse):
    """Unity's version define expressions: "" (any version), "1.2" (at least), "[1.2]" (exactly), and ranges
    "[a,b]" "(a,b)" "[a,b)" "(a,b]" with either end open ("(,b]", "[a,)"). ValueError when malformed."""
    e = expression.strip()
    if not e:
        return True

    def v(text):
        parsed = parse(text)
        if parsed is None:
            raise ValueError(text)
        return parsed
    if e[0] not in "[(":
        return version >= v(e)
    if len(e) < 2 or e[-1] not in "])":
        raise ValueError(e)
    inner = e[1:-1]
    if "," not in inner:
        if e[0] != "[" or e[-1] != "]":
            raise ValueError(e)
        return version == v(inner)
    low, high = (x.strip() for x in inner.split(",", 1))
    if not low and not high:
        raise ValueError(e)
    if low and not (version >= v(low) if e[0] == "[" else version > v(low)):
        return False
    if high and not (version <= v(high) if e[-1] == "]" else version < v(high)):
        return False
    return True


def version_defines(entries, packages, unity):
    """The defines an assembly's versionDefines give (in their order; Unity keeps repeats), or an error text."""
    out = []
    for entry in entries or []:
        if not isinstance(entry, dict):
            continue
        name, expr, define = entry.get("name", ""), entry.get("expression", ""), entry.get("define", "")
        if not isinstance(name, str) or not isinstance(expr, str) or not isinstance(define, str) or not define:
            continue
        if name == "Unity":
            have, parse = unity_version(unity), unity_version
        elif name in packages:
            have, parse = semver(packages[name] or ""), semver
        else:
            continue   # (no such package: never defined)
        if have is None:
            return None, "cannot read the version of %s" % name
        try:
            if in_range(expr, have, parse):
                out.append(define)
        except ValueError:
            return None, "versionDefines: '%s' for %s is no version expression Unity reads" % (expr, name)
    return out, None


def with_version_defines(base, extra):
    """The base defines with an assembly's version defines, where Unity puts them (before CSHARP_7_OR_LATER)."""
    if not extra:
        return list(base)
    i = base.index("CSHARP_7_OR_LATER") if "CSHARP_7_OR_LATER" in base else len(base)
    return base[:i] + list(extra) + base[i:]


def without_version_defines(defines, extra):
    if not extra:
        return list(defines)
    if "CSHARP_7_OR_LATER" not in defines:
        return None
    i = defines.index("CSHARP_7_OR_LATER")
    if i < len(extra) or defines[i - len(extra):i] != list(extra):
        return None
    return defines[:i - len(extra)] + defines[i:]


def constraints_met(constraints, defines):
    """defineConstraints: every entry holds; an entry is symbols joined by ||, each may be negated with !."""
    have = set(defines)
    for c in constraints:
        alternatives = [x.strip() for x in c.split("||") if x.strip()]
        if alternatives and not any((a[1:].strip() not in have) if a.startswith("!") else (a in have)
                                    for a in alternatives):
            return False
    return True


def template_key(pass_, editor_only, no_engine, override, precompiled, codegen):
    return "%s|%d|%d|%d|%s|%d" % (pass_, editor_only, no_engine, override, ",".join(precompiled), codegen)


def describe_key(key):
    p, ed, ne, ovr, pre, cg = key.split("|")
    words = ["Editor-only" if ed == "1" else "runtime", "without engine references" if ne == "1" else
             "with engine references"]
    if ovr == "1":
        words.append("overrideReferences [%s]" % pre)
    if cg == "1":
        words.append("CodeGen")
    return "%s pass: %s" % (PASS_NAMES[p], ", ".join(words))


# ----------------------------------------------------------------------------------- the response file (csc's)

def emit_rsp(name, out, defines, prebuilt, assembly_refs, analyzers, sources, lang, unsafe, deterministic, options,
             localization, suppress_warnings):
    """csc's response file as Unity 6000.3's Bee writes it (Library/Bee/artifacts/<id>.dag/<name>.rsp)."""
    lines = ["-target:library", '-out:"%s/%s.dll"' % (out, name), '-refout:"%s/%s.ref.dll"' % (out, name)]
    lines += ["-define:" + d for d in defines]
    lines += ['-r:"%s"' % p for p in sorted(prebuilt)]
    lines += sorted('-r:"%s"' % p for p in assembly_refs)
    lines += ['-analyzer:"%s"' % p for p in sorted(set(analyzers))]
    lines += ['"%s"' % s for s in sources]
    lines.append("-langversion:" + lang)
    if unsafe:
        lines.append("/unsafe+")
    if deterministic:
        lines.append("/deterministic")
    lines += ["/optimize+", "/debug:portable", "/nologo", "/RuntimeMetadataVersion:v4.0.30319"]
    lines += list(options)
    lines += ["/utf8output", "/preferreduilang:" + localization]
    if suppress_warnings:
        lines.append("-warn:0")
    lines.append('/additionalfile:"%s/%s.UnityAdditionalFile.txt"' % (out, name))
    return lines


# ------------------------------------------------------------------------------------------ reading the worktree

def references_kind(data):
    """(overrideReferences, its precompiledReferences, a test assembly of the old kind) as Unity reads an .asmdef:
    "optionalUnityReferences": ["TestAssemblies"] makes it a test assembly as the Test Framework's asmdefs are
    (overrideReferences with nunit.framework.dll, the Test Runner's two assemblies, UNITY_INCLUDE_TESTS)."""
    override = data.get("overrideReferences") is True
    precompiled = set(strlist(data.get("precompiledReferences"))) if override else set()
    legacy_tests = "TestAssemblies" in strlist(data.get("optionalUnityReferences"))
    if legacy_tests:
        override = True
        precompiled.add("nunit.framework.dll")
    return override, sorted(precompiled), legacy_tests


class Asm:
    """One assembly definition of the project."""

    def __init__(self, name, path, data, guid):
        self.name, self.path, self.guid = name, path, guid
        self.dir = posixpath.dirname(path)
        self.refs = strlist(data.get("references"))
        self.include = strlist(data.get("includePlatforms"))
        self.exclude = strlist(data.get("excludePlatforms"))
        self.unsafe = data.get("allowUnsafeCode") is True
        self.override, self.precompiled, legacy_tests = references_kind(data)
        self.auto_referenced = data.get("autoReferenced", True) is not False
        self.constraints = strlist(data.get("defineConstraints"))
        if legacy_tests:
            self.refs += [r for r in TEST_RUNNERS if r not in self.refs]
            self.constraints.append("UNITY_INCLUDE_TESTS")
        self.version_defines = [v for v in data.get("versionDefines") or [] if isinstance(v, dict)]
        self.no_engine = data.get("noEngineReferences") is True
        self.editor_only = set(self.include) == {"Editor"}
        self.codegen = name.endswith(".CodeGen")
        self.sources = []

    def builds_for(self, target):
        if self.include:
            return target in self.include
        return target not in self.exclude


def read_guid(meta_path):
    try:
        with open(meta_path, "rb") as f:
            m = re.search(rb"^guid:\s*([0-9a-fA-F]{32})\s*$", f.read(), re.M)
        return m.group(1).decode().lower() if m else None
    except OSError:
        return None


class Worktree:
    """A project's assemblies, scripts and fingerprint, as they are now."""

    def __init__(self, project):
        self.project = project
        files = {}
        for key, rel in FP_FILES:
            try:
                with open(os.path.join(project, rel), "rb") as f:
                    files[key] = f.read()
            except OSError:
                raise Setup("%s has no %s" % (project, rel))
        self.fp = fingerprint(files)
        self.fp_id = fingerprint_id(self.fp)
        self.unity = self.fp["unity"]
        self.packages = lock_versions(files["lock"])
        self.asms = {}
        self.by_guid = {}
        self.owner = {}        # folder -> ("asmdef", name) | ("pending", i) | ("broken",)
        self.pending = []      # [folder, path, reference, its scripts]: .asmref files naming no project assembly
        self.problems = []     # (line, file): Unity's assembly definition errors; each counts, nothing compiles
        self.messages = []     # Unity's other messages about them (they do not count)
        self.refusals = []     # what fastcheck does not model (exit 3)
        self.scan()

    def problem(self, words, path):
        self.problems.append(("%s (%s)" % (words, path), path))

    def owning(self, d, owner=None):
        """The entry of the folder whose definition a script in folder d belongs to (None: Assembly-CSharp*)."""
        owner = self.owner if owner is None else owner
        while d not in owner and "/" in d:
            d = posixpath.dirname(d)
        return owner.get(d)

    def scan(self):
        project = self.project
        assets = os.path.join(project, "Assets")
        defs, scripts, dlls, configs = {}, [], [], []
        for root, dirs, files in os.walk(assets):
            dirs[:] = sorted(d for d in dirs if not ignored(d, folder=True) and not (
                root == assets and d == "StreamingAssets"))
            rel_root = os.path.relpath(root, project).replace(os.sep, "/")
            for f in sorted(files):
                if ignored(f):
                    continue
                low, rel = f.lower(), rel_root + "/" + f
                if low.endswith(".asmdef") or low.endswith(".asmref"):
                    defs.setdefault(rel_root, []).append(rel)
                elif low.endswith(".cs"):
                    scripts.append(rel)
                elif low.endswith(".dll"):
                    dlls.append(rel)
                elif low in ("csc.rsp", "mcs.rsp") or low.endswith((".ruleset", ".globalconfig")):
                    configs.append(rel)
        owner = self.owner
        named = collections.OrderedDict()   # name -> [(path, data, folder)]
        refs = []                           # (folder, path, reference)
        for folder in sorted(defs):
            paths = defs[folder]
            if len(paths) > 1:
                for path in paths:
                    self.problem("Folder '%s/' contains multiple assembly definition files" % folder, path)
                owner[folder] = ("broken",)
                continue
            path = paths[0]
            try:
                with open(os.path.join(project, path), "rb") as f:
                    raw = f.read()
            except OSError as e:
                raise Setup("cannot read %s: %s" % (path, e.strerror))
            data, error = read_definition(raw)
            if error:
                self.problem(error, path)
                owner[folder] = ("broken",)
                continue
            if path.lower().endswith(".asmref"):
                ref = data.get("reference")
                if not isinstance(ref, str) or not ref:
                    self.messages.append("The Assembly Definition Reference file '%s' will not be used. It does not "
                                         "contain a reference to an Assembly Definition File." % path)
                else:   # (its folder's scripts belong to the folder above: as when there is no file)
                    refs.append((folder, path, ref))
                continue
            name = data.get("name")
            if not isinstance(name, str) or not name:
                self.problem("Required property 'name' not set", path)
                owner[folder] = ("broken",)
            elif strlist(data.get("includePlatforms")) and strlist(data.get("excludePlatforms")):
                self.problem("Both 'excludePlatforms' and 'includePlatforms' are set.", path)
                owner[folder] = ("broken",)
            else:
                named.setdefault(name, []).append((path, data, folder))
        for name, entries in named.items():
            if len(entries) > 1:
                for path, _, folder in entries:
                    self.problem("Assembly with name '%s' already exists" % name, path)
                    owner[folder] = ("broken",)
                continue
            path, data, folder = entries[0]
            a = Asm(name, path, data, read_guid(os.path.join(project, path + ".meta")))
            self.asms[name] = a
            owner[folder] = ("asmdef", name)
            if a.guid:
                self.by_guid[a.guid] = name
        for folder, path, ref in refs:
            target = self.by_guid.get(ref[5:].strip().lower()) if ref.startswith("GUID:") else (
                ref if ref in self.asms else None)
            if target is not None:
                owner[folder] = ("asmdef", target)
            else:   # (a package's assembly, or none: sources() decides once the packages are known)
                owner[folder] = ("pending", len(self.pending))
                self.pending.append([folder, path, ref, []])
        loose = []
        for s in scripts:
            o = self.owning(posixpath.dirname(s))
            if o is None:
                loose.append(s)
            elif o[0] == "asmdef":
                self.asms[o[1]].sources.append(s)
            elif o[0] == "pending":
                self.pending[o[1]][3].append(s)
        for a in self.asms.values():
            a.sources.sort()
        if loose:
            self.refusals.append(self.loose_words(loose))
        if dlls:
            self.refusals.append("DLLs in Assets (plugins or analyzers: %s) are not modelled: check with uwrun compile"
                                 % ", ".join(dlls[:3]))
        if configs:
            self.refusals.append("compiler settings files in Assets (%s) are not modelled: check with uwrun compile"
                                 % ", ".join(configs[:3]))
        packages_dir = os.path.join(project, "Packages")
        embedded = sorted(d for d in os.listdir(packages_dir) if os.path.isdir(os.path.join(packages_dir, d))) \
            if os.path.isdir(packages_dir) else []
        if embedded:
            self.refusals.append("packages embedded in Packages/ (%s) are not modelled: check with uwrun compile"
                                 % ", ".join(embedded[:3]))
        for a in self.asms.values():
            if a.codegen:
                self.refusals.append("%s: a .CodeGen assembly (an IL post-processor) is not modelled: check with uwrun "
                                     "compile" % a.path)

    @staticmethod
    def loose_words(loose):
        return ("%d script(s) belong to no assembly definition (Unity's predefined Assembly-CSharp*, which fastcheck "
                "does not build): %s%s. Give each folder an .asmdef (Tools/AGENTS.txt: ADD AN ASSEMBLY) or check with "
                "uwrun compile" % (len(loose), ", ".join(loose[:3]), " ..." if len(loose) > 3 else ""))

    def sources(self, package_asmdefs, messages, refusals):
        """Each assembly's scripts, those of its .asmref folders with them. An .asmref that names a package's
        assembly is not modelled; one that names no assembly at all is not used (Unity says so), and its folder's
        scripts belong to the folder above. (Changes nothing: a run may ask again, with another cache.)"""
        out = {name: list(a.sources) for name, a in self.asms.items()}
        package_guids = {g: n for n, g in package_asmdefs.items() if g}
        dropped = []
        for folder, path, ref, scripts in self.pending:
            target = package_guids.get(ref[5:].strip().lower()) if ref.startswith("GUID:") else (
                ref if ref in package_asmdefs else None)
            if target is not None:
                refusals.append("%s adds scripts to a package's assembly (%s): not modelled, check with uwrun compile"
                                % (path, target))
            else:
                messages.append("The Assembly Definition Reference file '%s' will not be used. The reference to the "
                                "Assembly Definition File with the name '%s' could not be found." % (path, ref))
                dropped.append((folder, scripts))
        owner = dict(self.owner)
        for folder, _ in dropped:
            owner.pop(folder, None)
        loose = []
        for folder, scripts in dropped:
            for s in scripts:
                o = self.owning(posixpath.dirname(s), owner)
                if o is None:
                    loose.append(s)
                elif o[0] == "asmdef":
                    out[o[1]].append(s)
        if loose:
            refusals.append(self.loose_words(sorted(loose)))
        return {name: sorted(scripts) for name, scripts in out.items()}


# ------------------------------------------------------------------------------ reading a slot's compile data

def pass_from_inputdata(slot, ident, data, get, packages, versions, unity, editor_data, notes):
    """One pass's templates, defines and package files from a slot's inputdata, checked against the response
    files Unity wrote for it. Raises Retry when the slot changes underneath."""
    sc = data[SC]
    p = ident[-1]
    assemblies = sc["Assemblies"]
    names = [a.get("Name", "") for a in assemblies]
    dag = "Library/Bee/artifacts/%s.dag" % ident
    if sc.get("Debug"):
        raise Skip("its %s compile data is a Debug (code optimization) compile: not modelled" % PASS_NAMES[p])

    def resolved(path):
        if path.startswith("Packages/"):
            parts = path.split("/", 2)
            if parts[1] in packages and len(parts) == 3:
                return packages[parts[1]] + "/" + parts[2]
        return path

    def asmdef_path(a):   # (Unity's predefined assemblies, Assembly-CSharp*, have none)
        path = a.get("Asmdef")
        return path if isinstance(path, str) else ""

    exemplars, mismatched = [], []
    for a in assemblies:
        try:
            rsp = get(dag + "/" + a["Name"] + ".rsp", need=False)
            if rsp is None:
                continue
            rsp2 = get(dag + "/" + a["Name"] + ".rsp2", need=False) or b""
            mine = emit_rsp(a["Name"], dag, a["Defines"], [resolved(x) for x in a["PrebuiltReferences"]],
                            ["%s/%s.ref.dll" % (dag, names[i]) for i in a["References"]],
                            [resolved(x) for x in a["Analyzers"]], [resolved(x) for x in a["SourceFiles"]],
                            a["LanguageVersion"], a["AllowUnsafeCode"], a["UseDeterministicCompilation"],
                            a["CustomCompilerOptions"], sc.get("Localization", "en-US"),
                            a["SuppressCompilerWarnings"])
        except (KeyError, TypeError, IndexError):
            mismatched.append(a.get("Name", "?"))
            continue
        theirs = rsp.decode("utf-8-sig").splitlines()
        while theirs and not theirs[-1].strip():
            theirs.pop()
        project_asm = asmdef_path(a).startswith("Assets/")
        if mine != theirs or (project_asm and rsp2.strip()):
            mismatched.append(a["Name"])
            continue
        exemplars.append(a)
    if not exemplars:
        raise Skip("none of its %s response files is what fastcheck's model gives (%d differ): fastcheck needs an "
                   "update for this Unity" % (PASS_NAMES[p], len(mismatched)))
    notes.append("%s %s: %d of %d assemblies' response files are as fastcheck writes them%s" % (
        slot, ident, len(exemplars), len(assemblies), "; not used (older than the compile data, or not modelled): " +
        ", ".join(mismatched[:4]) + (" ..." if len(mismatched) > 4 else "") if mismatched else ""))

    def asmdef_of(a):
        path = asmdef_path(a)
        if path.startswith("Packages/"):
            path = resolved(path)
        if not path or path.startswith("/"):
            return None
        raw = get(path, need=False)
        if raw is None:
            return None
        try:
            j = loads(raw)
        except ValueError:
            return None
        return j if isinstance(j, dict) else None

    def plugins(a):
        return sorted(posixpath.basename(x) for x in strlist(a.get("PrebuiltReferences")) if not x.startswith("/"))

    known_plugins = set(x for a in assemblies for x in plugins(a))
    keys, bases, auto = {}, {}, {}
    for kind in ("package", "project"):
        for a in exemplars:
            if asmdef_path(a).startswith("Packages/") != (kind == "package"):
                continue
            j = asmdef_of(a)
            if j is None:
                continue
            include = strlist(j.get("includePlatforms"))
            ed_def = set(include) == {"Editor"}
            ne_def = j.get("noEngineReferences") is True
            ovr, pre, _ = references_kind(j)
            ed_data = "UNITY_EDITOR_ONLY_COMPILATION" in a["Defines"]
            ne_data = not any(x.endswith("/UnityEngine.CoreModule.dll") for x in a["PrebuiltReferences"])
            if ed_def != ed_data or ne_def != ne_data:
                continue   # (a project asmdef of another state of the slot)
            mine = set(plugins(a))
            if kind == "package" and not ovr:
                auto.setdefault(ed_data, collections.Counter())[frozenset(mine)] += 1
            if kind == "project":
                if ovr and not (mine - {"nunit.framework.dll"} <= set(pre) and set(pre) & known_plugins <= mine):
                    continue
                if not ovr and ed_data in auto and frozenset(mine) != auto[ed_data].most_common(1)[0][0]:
                    continue
            if any(not (x.startswith(editor_data + "/") or x.startswith("Packages/"))
                   for x in a["PrebuiltReferences"] + a["Analyzers"]):
                continue   # (a plugin or analyzer outside the Editor install and the packages: not modelled)
            key = template_key(p, ed_data, ne_def, ovr, pre, a["Name"].endswith(".CodeGen"))
            content = {"prebuilt": sorted(a["PrebuiltReferences"]), "analyzers": sorted(set(a["Analyzers"])),
                       "lang": a["LanguageVersion"], "options": list(a["CustomCompilerOptions"]),
                       "deterministic": bool(a["UseDeterministicCompilation"])}
            keys.setdefault(key, collections.Counter())[json.dumps(content, sort_keys=True)] += 1
            if kind == "package":
                extra, error = version_defines(j.get("versionDefines"), versions, unity)
                base = without_version_defines(a["Defines"], extra) if error is None else None
                if base is None:
                    notes.append("%s %s: %s's versionDefines do not give its defines (%s): not used" % (
                        slot, ident, a["Name"], error or "fastcheck's reading of them differs from Unity's"))
                    continue
                bases.setdefault("ed" if ed_data else "rt", collections.Counter())[tuple(base)] += 1
    templates = {}
    for key, counts in keys.items():
        (best, n), = counts.most_common(1)
        if len(counts) > 1 and sorted(counts.values())[-2] == n:
            notes.append("%s %s: the assemblies of one kind (%s) disagree: not used" % (slot, ident, describe_key(key)))
            continue
        templates[key] = json.loads(best)
    base = {}
    for kind, counts in bases.items():
        base[kind] = list(counts.most_common(1)[0][0])
        if len(counts) > 1:
            notes.append("%s %s: %d of the %s assemblies' defines differ from the rest" % (
                slot, ident, sum(counts.values()) - counts.most_common(1)[0][1], kind))
    if "rt" not in base:
        raise Skip("its %s compile data has no package assembly to take the defines from" % PASS_NAMES[p])
    files = {}
    package_names = []
    for a in assemblies:
        if not asmdef_path(a).startswith("Packages/"):
            continue
        raw = get(dag + "/" + a["Name"] + ".ref.dll")
        if not pe_complete(raw):
            raise Retry("%s/%s.ref.dll is incomplete" % (dag, a["Name"]))
        files["%s/%s.ref.dll" % (p, a["Name"])] = raw
        package_names.append(a["Name"])
    for t in templates.values():
        for x in t["prebuilt"] + t["analyzers"]:
            if x.startswith("Packages/") and "pkg/" + x[len("Packages/"):] not in files:
                raw = get(resolved(x))
                if not pe_complete(raw):
                    raise Retry(x + " is incomplete")
                files["pkg/" + x[len("Packages/"):]] = raw
    return {"base": base, "packages": sorted(package_names), "localization": sc.get("Localization", "en-US"),
            "templates": templates, "files": files, "exemplars": exemplars}


def read_slot(cfg, slot, attempt):
    """One slot's compile data as a snapshot part. Raises Retry (read it again) or Skip (not usable now)."""
    name = "slot " + os.path.basename(slot)
    reads = {}
    notes = []

    def get(rel, need=True, settle=0.0):
        path = os.path.join(slot, rel)
        try:
            data, st = stable_read(path, settle)
        except FileNotFoundError:
            if need:
                raise Retry("%s has no %s (yet)" % (name, rel))
            return None
        reads[path] = signature(st)
        get.stats[rel] = st
        return data
    get.stats = {}
    bee = os.path.join(slot, "Library", "Bee")
    try:
        listing = sorted(os.listdir(bee))
    except OSError:
        raise Skip("it has no Library/Bee (no compile there yet)")
    editors, players = [], []
    for n in listing:
        m = INPUTDATA.match(n)
        if not m or m.group(1)[-1] not in "EP":
            continue
        raw = get("Library/Bee/" + n, need=False, settle=1.0)
        if raw is None:
            continue
        try:
            d = loads(raw)
            sc = d[SC]
            if not isinstance(d[CF], dict) or not isinstance(sc.get("Assemblies"), list):
                continue
        except (ValueError, KeyError, TypeError, AttributeError):
            raise Retry("%s's Library/Bee/%s is being written" % (name, n))
        mtime = get.stats["Library/Bee/" + n].st_mtime_ns
        if m.group(1).endswith("E") and sc.get("OutputDirectory") == EDITOR_OUT:
            editors.append((mtime, m.group(1), d))
        elif m.group(1).endswith("P") and sc.get("BuildTarget") == "Android":
            players.append((mtime, m.group(1), d))
    if cfg.hook:
        subprocess.run(["bash", "-c", cfg.hook, "hook", slot, str(attempt)], check=False)
    if not editors:
        raise Skip("its Library has no Editor compile data yet")
    e_mtime, e_id, e = max(editors, key=lambda x: x[0])
    ecf = e[CF]
    if os.path.realpath(ecf.get("EditorContentsPath", "")) != cfg.data:
        raise Skip("its Library was made by another Unity install (%s)" % ecf.get("EditorContentsPath"))
    files, newest = {}, 0
    for key, rel in FP_FILES:
        files[key] = get(rel)
        newest = max(newest, get.stats[rel].st_ctime_ns)
    if newest > e_mtime:
        raise Retry("%s is being mirrored for its next run" % name)
    fp = fingerprint(files)
    unity = ecf.get("UnityVersion", "")
    if unity != fp["unity"]:
        raise Retry("%s's ProjectVersion.txt and compile data disagree" % name)
    versions = lock_versions(files["lock"])
    packages = {}
    for entry in ecf.get("Packages", []):
        pname, path = entry.get("Name", ""), entry.get("ResolvedPath", "")
        if not path.startswith("Library/PackageCache/"):
            raise Skip("its package %s is not in Library/PackageCache (%s): not modelled" % (pname, path))
        try:
            version = loads(get(path + "/package.json")).get("version")
        except (ValueError, AttributeError):
            raise Retry("%s's %s/package.json is being written" % (name, path))
        if versions.get(pname) != version:
            raise Retry("%s's Library/PackageCache has %s %s, its packages-lock.json %s" % (
                name, pname, version, versions.get(pname)))
        packages[pname] = path
    package_asmdefs = {}
    for pname, path in sorted(packages.items()):
        for root, dirs, fs in os.walk(os.path.join(slot, path)):
            dirs[:] = sorted(d for d in dirs if not ignored(d, folder=True))
            for f in sorted(fs):
                if f.endswith(".asmdef") and not ignored(f):
                    try:
                        with open(os.path.join(root, f), "rb") as h:
                            aname = loads(h.read()).get("name")
                    except (OSError, ValueError, AttributeError):
                        continue
                    if isinstance(aname, str):
                        package_asmdefs[aname] = read_guid(os.path.join(root, f + ".meta")) or ""
    part = {"slot": name, "fp": fp, "fp_id": fingerprint_id(fp), "unity_data": cfg.data,
            "package_asmdefs": package_asmdefs, "passes": {}, "templates": {}, "files": {}, "notes": notes}

    def read_pass(ident, d):
        return pass_from_inputdata(name, ident, d, get, packages, versions, unity, cfg.data, notes)

    def take(p, ident, got, mtime):
        part["passes"][p] = {"base": got["base"], "packages": got["packages"], "localization": got["localization"],
                             "made": iso(mtime / 1e9), "from": "%s (%s)" % (name, ident)}
        part["templates"].update(got["templates"])
        part["files"].update(got["files"])
    editor = read_pass(e_id, e)
    take("E", e_id, editor, e_mtime)
    # The player's compile data: uwrun compile's player pass first, then any other non-development Android one;
    # only when it belongs to the state the Editor's data and the fingerprint describe: written after the slot's
    # last mirror, or else the same Unity, packages, options and .NET profile, and the Editor / player define
    # difference Unity always has (so a define another lane's settings add shows).
    order = sorted(players, key=lambda x: (x[2][SC].get("OutputDirectory") == PLAYER_CHECK_OUT, x[0]), reverse=True)
    why_not = "its Library has no Android player compile data"
    for mtime, ident, d in order:
        if any("DEVELOPMENT_BUILD" in a.get("Defines", []) for a in d[SC]["Assemblies"]):
            why_not = "its player compile data (%s) is a development build's" % ident
            continue
        if mtime < newest and (d[CF].get("Packages") != ecf.get("Packages") or d[CF].get("UnityVersion") != unity):
            why_not = "its player compile data (%s) is from other packages than its Editor data" % ident
            continue
        try:
            got = read_pass(ident, d)
        except Skip as s:
            why_not = str(s)
            continue
        if mtime < newest:
            e_rt, p_rt = set(editor["base"]["rt"]), set(got["base"]["rt"])

            def profile(exemplars):
                return {(tuple(a["CustomCompilerOptions"]), tuple(strlist(a.get("BclDirectories"))),
                         a["LanguageVersion"]) for a in exemplars
                        if "UNITY_EDITOR_ONLY_COMPILATION" not in a["Defines"]}
            if not (EDITOR_NOT_PLAYER_ALWAYS <= e_rt - p_rt <= EDITOR_NOT_PLAYER and p_rt - e_rt == PLAYER_NOT_EDITOR
                    and profile(editor["exemplars"]) == profile(got["exemplars"])):
                odd = sorted(((e_rt - p_rt) - EDITOR_NOT_PLAYER) | ((p_rt - e_rt) - PLAYER_NOT_EDITOR))
                why_not = "its player compile data (%s) is from another state of the project (%s)" % (
                    ident, "defines " + ", ".join(odd[:4]) if odd else "options or defines differ")
                continue
        take("P", ident, got, mtime)
        break
    else:
        notes.append("%s: no player pass: %s" % (name, why_not))
    # Whatever was read must still be as it was: else a run started meanwhile, and the slot is read again.
    for path, sig in reads.items():
        try:
            if signature(os.stat(path)) != sig:
                raise Retry("%s changed while fastcheck read it" % path)
        except FileNotFoundError:
            raise Retry("%s went away while fastcheck read it" % path)
    return part


def harvest(cfg, slot):
    last = ""
    for attempt in range(5):
        try:
            return read_slot(cfg, slot, attempt)
        except Retry as e:
            last = str(e)
            time.sleep(1 + attempt)
    raise Skip("it kept changing while fastcheck read it (%s)" % last)


# --------------------------------------------------------------------------------------------------- the cache

class Snapshot:
    def __init__(self, path, meta, lock):
        self.dir, self.meta, self.lock = path, meta, lock


def open_snapshot(cfg, fid):
    """The cache's current snapshot for a fingerprint, held (shared lock) until the run ends; None if none."""
    link = os.path.join(cfg.cache, "current", fid)
    for _ in range(5):
        if not os.path.islink(link):
            return None
        target = os.path.realpath(link)
        try:
            lock = open(os.path.join(target, "lock"), "rb")
        except FileNotFoundError:
            continue
        fcntl.flock(lock, fcntl.LOCK_SH)
        try:
            with open(os.path.join(target, "meta.json"), "rb") as f:
                meta = loads(f.read())
        except (OSError, ValueError):
            lock.close()
            continue
        if meta.get("format") != FORMAT:
            lock.close()
            return None
        return Snapshot(target, meta, lock)
    return None


def publish(cfg, fid, parts):
    """A new snapshot for a fingerprint: the slots' parts (newest last) over the current one's, written aside and
    then made current with one rename."""
    old = open_snapshot(cfg, fid)
    try:
        meta = {"format": FORMAT, "fingerprint": parts[-1]["fp"], "id": fid, "made": iso(time.time()),
                "unity_data": cfg.data, "package_asmdefs": {}, "passes": {}, "templates": {}, "files": [],
                "notes": []}
        sources = {}   # snapshot path -> bytes, or the old snapshot's file
        if old:
            for k in ("package_asmdefs", "passes", "templates"):
                meta[k] = dict(old.meta.get(k, {}))
            for rel in old.meta.get("files", []):
                sources[rel] = os.path.join(old.dir, rel)
        for part in parts:
            meta["package_asmdefs"] = part["package_asmdefs"]
            meta["notes"] += part["notes"]
            for p, info in part["passes"].items():
                meta["passes"][p] = info
                for rel in [r for r in sources if r.startswith(p + "/")]:
                    del sources[rel]
            meta["templates"].update(part["templates"])
            sources.update(part["files"])
        meta["files"] = sorted(sources)
        os.makedirs(os.path.join(cfg.cache, "tmp"), exist_ok=True)
        stage = tempfile.mkdtemp(prefix="snapshot-", dir=os.path.join(cfg.cache, "tmp"))
        for rel, src in sources.items():
            if isinstance(src, bytes):
                write_file(os.path.join(stage, rel), src)
            else:
                os.makedirs(os.path.dirname(os.path.join(stage, rel)), exist_ok=True)
                shutil.copyfile(src, os.path.join(stage, rel))
        write_file(os.path.join(stage, "meta.json"), json.dumps(meta, indent=1, sort_keys=True).encode())
        write_file(os.path.join(stage, "lock"), b"")
        os.chmod(stage, 0o755)
        final = os.path.join(cfg.cache, "snapshots", "%s-%d-%d" % (fid, int(time.time()), os.getpid()))
        os.makedirs(os.path.dirname(final), exist_ok=True)
        os.rename(stage, final)
        os.makedirs(os.path.join(cfg.cache, "current"), exist_ok=True)
        link = os.path.join(cfg.cache, "current", fid)
        tmp_link = link + ".new-%d" % os.getpid()
        os.symlink(os.path.join("..", "snapshots", os.path.basename(final)), tmp_link)
        os.replace(tmp_link, link)
    finally:
        if old:
            old.lock.close()
    collect_garbage(cfg)


def collect_garbage(cfg):
    """Snapshots no fingerprint points to any more (after 10 minutes, and when no run uses them), stale stages."""
    current = set()
    cur_dir = os.path.join(cfg.cache, "current")
    for n in os.listdir(cur_dir) if os.path.isdir(cur_dir) else []:
        current.add(os.path.basename(os.path.realpath(os.path.join(cur_dir, n))))
    now = time.time()
    snap_dir = os.path.join(cfg.cache, "snapshots")
    for n in os.listdir(snap_dir) if os.path.isdir(snap_dir) else []:
        path = os.path.join(snap_dir, n)
        if n in current or now - os.stat(path).st_mtime < 600:
            continue
        lock = lock_file(os.path.join(path, "lock"), wait=False)
        if lock is None:
            continue
        try:
            trash = tempfile.mkdtemp(prefix="trash-", dir=os.path.join(cfg.cache, "tmp"))
            os.rename(path, os.path.join(trash, n))
            shutil.rmtree(trash, ignore_errors=True)
        finally:
            lock.close()
    tmp = os.path.join(cfg.cache, "tmp")
    for n in os.listdir(tmp) if os.path.isdir(tmp) else []:
        path = os.path.join(tmp, n)
        if now - os.stat(path).st_mtime > 3600:
            shutil.rmtree(path, ignore_errors=True)


def refresh(cfg, note):
    """Reads every slot (all at once: a slot a run is using, read again until it is quiet, holds up no other) and
    publishes a snapshot per fingerprint found. Returns {slot name: fingerprint or why not}."""
    seen = {}
    lock = lock_file(os.path.join(cfg.cache, "refresh.lock"))
    try:
        slots = [s for s in cfg.slots if os.path.isdir(s)]
        got = {}

        def read(slot):
            try:
                got[slot] = harvest(cfg, slot)
            except Skip as e:
                got[slot] = str(e)
            except Exception as e:   # (a slot fastcheck cannot read never stops the run: the other slots serve)
                got[slot] = "its compile data is not what fastcheck reads (%s: %s)" % (type(e).__name__, e)
        readers = [threading.Thread(target=read, args=(slot,), daemon=True) for slot in slots]
        for t in readers:
            t.start()
        for t in readers:
            t.join()
        groups = collections.OrderedDict()
        for slot in slots:
            name = "slot " + os.path.basename(slot)
            part = got.get(slot, "not read")
            if not isinstance(part, dict):
                seen[name] = part
                note("%s not read: %s" % (name, part))
                continue
            seen[name] = part["fp"]
            groups.setdefault(part["fp_id"], []).append(part)
            mine = [n[len(name) + 1:].strip() for n in part["notes"] if n.startswith(name)]
            note("%s read: %s" % (name, "; ".join(mine)))
        for fid, parts in groups.items():
            parts.sort(key=lambda x: max(info["made"] for info in x["passes"].values()))
            publish(cfg, fid, parts)
    finally:
        lock.close()
    return seen


# ------------------------------------------------------------------------------------------------ the compiler

WORKER_CS = r'''
// fastcheck's compiler worker (Tools/fastcheck.py builds it into its cache with the Unity Editor's own C#
// compiler and runs it on the Editor's own .NET): runs that compiler (Roslyn's csc) in this one process for every
// job of a jobs file, as Roslyn's compiler server does, in dependency order, at most <threads> at once.
//   worker <roslyn folder> <jobs file> <threads> <temp folder>
// A job is a line: name TAB working folder TAB the jobs it needs (comma separated) TAB csc's arguments (separated
// by \x1f). Out, one line each: RESULT TAB name TAB exit code TAB ms TAB ms since the start TAB the compiler's
// output (base64 of UTF-8) | SKIP TAB name TAB the failed jobs it needed | FATAL TAB why (base64) | DONE TAB ms.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using System.Text;
using System.Threading;

static class FastcheckWorker
{
    const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    static readonly object Gate = new object();

    static void Say(string line)
    {
        lock (Gate) { Console.Out.WriteLine(line); Console.Out.Flush(); }
    }

    static string B64(string text) { return Convert.ToBase64String(Encoding.UTF8.GetBytes(text)); }

    static int Main(string[] argv)
    {
        if (argv.Length != 4) { Console.Error.WriteLine("usage: worker <roslyn> <jobs> <threads> <temp>"); return 2; }
        string roslyn = argv[0], jobsFile = argv[1], tempDir = argv[3];
        int threads = Math.Max(1, int.Parse(argv[2]));
        ThreadPool.SetMinThreads(Math.Max(16, threads * 4), 16);
        Type cscType, pathsType; MethodInfo run; object loader; string sdkDir;
        try
        {
            AssemblyLoadContext.Default.Resolving += (ctx, name) =>
            {
                var p = Path.Combine(roslyn, name.Name + ".dll");
                return File.Exists(p) ? ctx.LoadFromAssemblyPath(p) : null;
            };
            var csc = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(roslyn, "csc.dll"));
            var ca = AssemblyLoadContext.Default.LoadFromAssemblyPath(
                Path.Combine(roslyn, "Microsoft.CodeAnalysis.dll"));
            cscType = csc.GetType("Microsoft.CodeAnalysis.CSharp.CommandLine.Csc", true);
            pathsType = ca.GetType("Microsoft.CodeAnalysis.BuildPaths", true);
            run = cscType.GetMethod("Run", All, null, new[] { typeof(TextWriter), typeof(CancellationToken) }, null);
            if (run == null) throw new MissingMethodException("Csc.Run(TextWriter, CancellationToken)");
            var client = csc.GetType("Microsoft.CodeAnalysis.CommandLine.BuildClient", true);
            sdkDir = (string)client.GetMethod("GetSystemSdkDirectory", All).Invoke(null, null);
            loader = Activator.CreateInstance(
                ca.GetType("Microsoft.CodeAnalysis.DefaultAnalyzerAssemblyLoader", true), true);
        }
        catch (Exception e)
        {
            Say("FATAL\t" + B64(e.ToString()));
            return 3;
        }
        var jobs = new List<string[]>();
        foreach (var l in File.ReadAllLines(jobsFile)) if (l.Length > 0) jobs.Add(l.Split('\t'));
        var known = new HashSet<string>(jobs.Select(j => j[0]));
        var state = new Dictionary<string, int>();
        var started = new HashSet<string>();
        var clock = Stopwatch.StartNew();
        int running = 0;
        lock (Gate)
        {
            while (true)
            {
                bool progress = false;
                foreach (var j in jobs)
                {
                    if (started.Contains(j[0])) continue;
                    var needs = j[2].Length == 0 ? new string[0] : j[2].Split(',');
                    if (needs.Any(d => known.Contains(d) && !state.ContainsKey(d))) continue;
                    var failed = needs.Where(d => state.ContainsKey(d) && state[d] != 0).ToArray();
                    if (failed.Length > 0)
                    {
                        started.Add(j[0]); state[j[0]] = -1; progress = true;
                        Console.Out.WriteLine("SKIP\t" + j[0] + "\t" + string.Join(",", failed));
                        continue;
                    }
                    if (running >= threads) break;
                    started.Add(j[0]); running++; progress = true;
                    var job = j;
                    var t = new Thread(() =>
                    {
                        var watch = Stopwatch.StartNew();
                        var output = new StringWriter();
                        int rc;
                        try
                        {
                            var paths = Activator.CreateInstance(pathsType, All, null,
                                new object[] { roslyn, job[1], sdkDir, tempDir }, null);
                            var args = new object[] { Path.Combine(roslyn, "csc.rsp"), paths,
                                                      job[3].Split('\x1f'), loader };
                            var compiler = Activator.CreateInstance(cscType, All, null, args, null);
                            rc = (int)run.Invoke(compiler, new object[] { output, CancellationToken.None });
                        }
                        catch (Exception e)
                        {
                            output.WriteLine("fastcheck worker: the compiler failed: " + (e.InnerException ?? e));
                            rc = 99;
                        }
                        lock (Gate)
                        {
                            Console.Out.WriteLine("RESULT\t" + job[0] + "\t" + rc + "\t" +
                                watch.ElapsedMilliseconds + "\t" + clock.ElapsedMilliseconds + "\t" +
                                B64(output.ToString()));
                            Console.Out.Flush();
                            state[job[0]] = rc;
                            running--;
                            Monitor.PulseAll(Gate);
                        }
                    }, 16 * 1024 * 1024);
                    t.Start();
                }
                if (started.Count == jobs.Count && running == 0) break;
                if (!progress) Monitor.Wait(Gate);
            }
            Console.Out.WriteLine("DONE\t" + clock.ElapsedMilliseconds);
            Console.Out.Flush();
        }
        return 0;
    }
}
'''
WORKER_REFS = ("System.Runtime", "System.Console", "System.Linq", "System.Runtime.Loader", "System.Collections",
               "System.Private.CoreLib", "System.IO", "System.Threading", "System.Threading.Thread",
               "System.Threading.ThreadPool")


def dotnet_env(temp):
    """The Editor's .NET's environment: its own runtime only, no diagnostics socket, temporary files in temp (a
    folder of fastcheck's cache: nothing goes to the machine's /tmp or to the worktree)."""
    env = dict(os.environ)
    for k in ("DOTNET_ROOT", "DOTNET_HOST_PATH", "MSBuildSDKsPath", "MSBUILD_EXE_PATH"):
        env.pop(k, None)
    env.update(DOTNET_MULTILEVEL_LOOKUP="0", DOTNET_SYSTEM_GLOBALIZATION_USENLS="1", DOTNET_CLI_TELEMETRY_OPTOUT="1",
               DOTNET_NOLOGO="1", DOTNET_SKIP_FIRST_TIME_EXPERIENCE="1", DOTNET_EnableDiagnostics="0", TMPDIR=temp)
    return env


def worker(cfg):
    """The worker (built once per Unity install and worker source): (its DLL, its runtimeconfig)."""
    shared = os.path.join(cfg.data, "NetCoreRuntime", "shared", "Microsoft.NETCore.App")
    try:
        versions = sorted((tuple(int(x) for x in v.split(".")[:3]), v) for v in os.listdir(shared)
                          if re.match(r"^\d+\.\d+\.\d+$", v))
    except OSError:
        versions = []
    if not versions:
        raise Setup("no .NET runtime in %s" % shared)
    (major, minor, _), version = versions[-1]
    framework = os.path.join(shared, version)
    st = os.stat(os.path.join(cfg.roslyn, "csc.dll"))
    key = sha((WORKER_CS + framework + "%d %d" % (st.st_size, st.st_mtime_ns)).encode())[:16]
    home = os.path.join(cfg.cache, "worker", key)
    dll, rc = os.path.join(home, "fastcheck-worker.dll"), os.path.join(home, "fastcheck-worker.runtimeconfig.json")
    if os.path.isfile(dll) and os.path.isfile(rc):
        return dll, rc
    lock = lock_file(os.path.join(cfg.cache, "worker.lock"))
    try:
        if os.path.isfile(dll) and os.path.isfile(rc):
            return dll, rc
        os.makedirs(os.path.dirname(home), exist_ok=True)
        stage = tempfile.mkdtemp(prefix="worker-", dir=os.path.dirname(home))
        write_file(os.path.join(stage, "worker.cs"), WORKER_CS.encode())
        write_file(os.path.join(stage, "fastcheck-worker.runtimeconfig.json"), json.dumps(
            {"runtimeOptions": {"tfm": "net%d.%d" % (major, minor), "framework": {
                "name": "Microsoft.NETCore.App", "version": "%d.%d.0" % (major, minor)}}}, indent=1).encode())
        cmd = [cfg.dotnet, "exec", os.path.join(cfg.roslyn, "csc.dll"), "-nologo", "-noconfig", "-nostdlib",
               "-target:exe", "-optimize+", "-out:" + os.path.join(stage, "fastcheck-worker.dll")]
        cmd += ["-r:" + os.path.join(framework, r + ".dll") for r in WORKER_REFS]
        cmd.append(os.path.join(stage, "worker.cs"))
        p = subprocess.run(cmd, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, env=dotnet_env(stage), cwd=stage)
        if p.returncode != 0 or not os.path.isfile(os.path.join(stage, "fastcheck-worker.dll")):
            shutil.rmtree(stage, ignore_errors=True)
            raise Setup("cannot build fastcheck's compiler worker with this Unity's C# compiler:\n" +
                        p.stdout.decode("utf-8", "replace")[-2000:])
        os.chmod(stage, 0o755)
        try:
            os.rename(stage, home)
        except OSError:
            shutil.rmtree(stage, ignore_errors=True)
    finally:
        lock.close()
    return dll, rc


def die_with_parent():
    try:
        import ctypes
        ctypes.CDLL(None).prctl(1, signal.SIGTERM)   # PR_SET_PDEATHSIG: the worker never outlives fastcheck
    except Exception:
        pass


def run_slot(cfg, note):
    """One of FASTCHECK_JOBS run slots of the machine (a lock in the cache), waited for."""
    told = False
    while True:
        for i in range(cfg.jobs):
            lock = lock_file(os.path.join(cfg.cache, "locks", "run.%d.lock" % i), wait=False)
            if lock is not None:
                return lock
        if not told:
            note("waiting: %d fastcheck run(s) already compile on this machine (FASTCHECK_JOBS)" % cfg.jobs)
            told = True
        time.sleep(0.5)


def run_folder(cfg):
    """A new folder for one run's response files and outputs, in fastcheck's cache (never in the worktree, never
    in the machine's /tmp). It goes when the run ends; one that a killed run left goes an hour later."""
    runs = os.path.join(cfg.cache, "runs")
    os.makedirs(runs, exist_ok=True)
    now = time.time()
    for n in os.listdir(runs):
        path = os.path.join(runs, n)
        try:
            if now - os.stat(path).st_mtime > 3600:
                shutil.rmtree(path, ignore_errors=True)
        except OSError:
            pass
    return tempfile.mkdtemp(prefix="run-", dir=runs)


def run_worker(cfg, jobs_path, project, temp):
    dll, rc = worker(cfg)
    cmd = [cfg.dotnet, "exec", "--runtimeconfig", rc, dll, cfg.roslyn, jobs_path, str(cfg.threads), temp]
    proc = subprocess.Popen(cmd, cwd=project, env=dotnet_env(temp), stdout=subprocess.PIPE, stderr=subprocess.PIPE,
                            start_new_session=True, preexec_fn=die_with_parent)
    try:
        out, err = proc.communicate()
    except BaseException:
        try:
            os.killpg(proc.pid, signal.SIGKILL)
        except OSError:
            pass
        proc.wait()
        raise
    results, skipped, fatal, done = {}, {}, None, None
    for line in out.decode("utf-8", "replace").splitlines():
        f = line.split("\t")
        if f[0] == "RESULT" and len(f) == 6:
            results[f[1]] = (int(f[2]), int(f[3]), int(f[4]),
                             base64.b64decode(f[5]).decode("utf-8", "replace"))
        elif f[0] == "SKIP" and len(f) == 3:
            skipped[f[1]] = [x for x in f[2].split(",") if x]
        elif f[0] == "FATAL" and len(f) == 2:
            fatal = base64.b64decode(f[1]).decode("utf-8", "replace")
        elif f[0] == "DONE":
            done = True
    if fatal:
        raise Setup("this Unity's C# compiler does not offer what fastcheck's worker calls (fastcheck needs an "
                    "update; check with uwrun compile meanwhile):\n" + fatal[-1500:])
    if proc.returncode != 0 or not done:
        raise Setup("fastcheck's compiler worker failed (exit %s):\n%s" % (
            proc.returncode, err.decode("utf-8", "replace")[-2000:]))
    return results, skipped


# ------------------------------------------------------------------------------------------------ the check

class Job:
    def __init__(self, pass_, asm, sources, defines, refs, template):
        self.pass_, self.asm, self.sources, self.defines, self.refs, self.template = (
            pass_, asm, sources, defines, refs, template)
        self.name = "%s/%s" % (pass_, asm.name)


class Plan:
    """What one run compiles: the jobs of the passes the cache has, and what stops or accompanies them. An assembly
    definition error (Unity's words; each counts as an error) leaves no job at all: Unity compiles no script then,
    and reports a cyclic dependency only when the files themselves are right."""

    def __init__(self, wt, snap, passes):
        self.problems = list(wt.problems)   # (line, file): Unity's assembly definition errors
        self.messages = list(wt.messages)   # Unity's other messages about them (they do not count)
        self.refusals = []                  # not modelled: exit 3
        self.missing = []                   # kinds of assembly the cache has no template for
        self.notes = []
        self.jobs = []
        self.passes = [p for p in passes if p in snap.meta["passes"]]
        package_asmdefs = snap.meta.get("package_asmdefs", {})
        for name in sorted(wt.asms):
            if name in package_asmdefs:
                self.problems.append(("Assembly with name '%s' already exists (%s)" % (name, wt.asms[name].path),
                                      wt.asms[name].path))
        self.sources = wt.sources(package_asmdefs, self.messages, self.refusals)
        if self.problems:
            return
        chosen = []
        for p in self.passes:   # (Unity's player pass runs only after an Editor pass without such an error)
            chosen.append((p, self.choose(p, wt, snap, package_asmdefs)))
            if self.problems:
                return
        for p, picked in chosen:
            self.make_jobs(p, picked, snap)

    def choose(self, p, wt, snap, package_asmdefs):
        """The pass's assemblies, each with its defines and the assemblies it needs; Unity's errors on the way."""
        info = snap.meta["passes"][p]
        target = "Editor" if p == "E" else "Android"
        packages = set(info["packages"])
        package_guids = {g: n for n, g in package_asmdefs.items() if g}
        chosen = collections.OrderedDict()
        for name, a in sorted(wt.asms.items()):
            if not self.sources[name] or not a.builds_for(target) or a.codegen:
                continue
            editor_only = a.editor_only and p == "E"
            extra, error = version_defines(a.version_defines, wt.packages, wt.unity)
            if error:
                line = ("%s (%s)" % (error, a.path), a.path)
                if line not in self.problems:
                    self.problems.append(line)
                continue
            base = info["base"].get("ed" if editor_only else "rt")
            if base is None:
                self.missing.append("%s (%s: the cache has no defines for it)" % (a.path, PASS_NAMES[p]))
                continue
            defines = with_version_defines(base, extra)
            if constraints_met(a.constraints, defines):
                chosen[name] = [a, editor_only, defines, []]
        itself = set()
        for name, entry in chosen.items():
            a, editor_only, defines, refs = entry
            for r in a.refs:
                if r.startswith("GUID:"):
                    g = r[5:].strip().lower()
                    t = wt.by_guid.get(g) or package_guids.get(g)
                else:
                    t = r if (r in wt.asms or r in package_asmdefs) else None
                if t is None:
                    line = "Assembly has reference to non-existent assembly '%s' (%s)" % (r, a.path)
                    if line not in self.messages:
                        self.messages.append(line)
                elif t == name:
                    itself.add(name)
                elif t in chosen or t in packages:
                    refs.append(t)
            # (what Unity adds by itself; an assembly it leaves out of this pass is no reference)
            if not a.no_engine and name != "UnityEngine.UI" and name not in TEST_RUNNERS:
                refs += [t for t in (("UnityEngine.UI", "UnityEditor.UI") if p == "E" else ("UnityEngine.UI",))
                         if t in packages]
            if editor_only and name not in TEST_RUNNERS:
                refs += [t for t in TEST_RUNNERS if t in packages]
            entry[3] = list(collections.OrderedDict.fromkeys(refs))
        # Cyclic dependencies: an assembly that needs itself, through others or at once, and every assembly that
        # needs one of those cannot be put in order. Unity names them all, and compiles no script.
        ordered, grew = set(), True
        while grew:
            grew = False
            for name, (a, _, _, refs) in chosen.items():
                if name not in ordered and name not in itself and all(t in ordered for t in refs if t in chosen):
                    ordered.add(name)
                    grew = True
        stuck = sorted(chosen[n][0].path for n in chosen if n not in ordered)
        if stuck:
            line = ("One or more cyclic dependencies detected between assemblies: " + ", ".join(stuck), None)
            if line not in self.problems:
                self.problems.append(line)
        return chosen

    def make_jobs(self, p, chosen, snap):
        for name, (a, editor_only, defines, refs) in chosen.items():
            key = template_key(p, editor_only, a.no_engine, a.override, a.precompiled, a.codegen)
            template = snap.meta["templates"].get(key)
            if template is None:
                self.missing.append("%s (%s)" % (a.path, describe_key(key)))
                continue
            self.jobs.append(Job(p, a, self.sources[name], defines, refs, template))


def write_jobs(jobs, run_dir, snap, project):
    """The response files, the additional files and the worker's jobs file (critical path first)."""
    names = {j.asm.name for j in jobs}
    cost, users = {}, collections.defaultdict(list)
    for j in jobs:
        cost[j.name] = sum(os.path.getsize(os.path.join(project, s)) for s in j.sources if
                           os.path.isfile(os.path.join(project, s)))
        for r in j.refs:
            if r in names:
                users["%s/%s" % (j.pass_, r)].append(j.name)
    memo = {}

    def critical(n):
        if n not in memo:
            memo[n] = cost[n] + max([critical(u) for u in users[n]] + [0])
        return memo[n]
    lines = []
    for j in sorted(jobs, key=lambda j: (-critical(j.name), j.name)):
        out = os.path.join(run_dir, j.pass_)
        os.makedirs(out, exist_ok=True)
        info = snap.meta["passes"][j.pass_]

        def local(x):
            if x.startswith("Packages/"):
                return os.path.join(snap.dir, "pkg", x[len("Packages/"):])
            return x
        prebuilt = [local(x) for x in j.template["prebuilt"]]
        analyzers = [local(x) for x in j.template["analyzers"]]
        for x in prebuilt + analyzers:
            if not os.path.isfile(x):
                raise Setup("%s is missing (the Unity install or fastcheck's cache changed): run fastcheck --refresh"
                            % x)
        refs = [os.path.join(out, r + ".ref.dll") if r in names else os.path.join(snap.dir, j.pass_, r + ".ref.dll")
                for r in j.refs]
        rsp = emit_rsp(j.asm.name, out, j.defines, prebuilt, refs, analyzers, j.sources, j.template["lang"],
                       j.asm.unsafe, j.template["deterministic"], j.template["options"], info["localization"], False)
        write_file(os.path.join(out, j.asm.name + ".rsp"), ("\n".join(rsp) + "\n").encode())
        write_file(os.path.join(out, j.asm.name + ".UnityAdditionalFile.txt"), project.encode())
        needs = ",".join("%s/%s" % (j.pass_, r) for r in j.refs if r in names)
        args = "\x1f".join(["/nostdlib", "/noconfig", "@" + os.path.join(out, j.asm.name + ".rsp")])
        lines.append("\t".join([j.name, project, needs, args]))
    path = os.path.join(run_dir, "jobs.txt")
    write_file(path, ("\n".join(lines) + "\n").encode())
    return path


def diagnostics(text, job):
    """The compiler's errors and warnings in a job's output: [(line, record)], uwrun's rules (warnings from
    Library/ and Packages/ dropped)."""
    out = []
    for raw in text.splitlines():
        line = raw.rstrip()
        m = LOCATED.match(line)
        if m:
            rec = {"file": m.group("file"), "line": int(m.group("line")), "column": int(m.group("col")),
                   "severity": m.group("sev"), "code": m.group("code"), "message": m.group("msg")}
        else:
            m = UNLOCATED.search(line)
            if not m:
                continue
            rec = {"file": None, "line": None, "column": None, "severity": m.group("sev"), "code": m.group("code"),
                   "message": m.group("msg")}
        if rec["severity"] == "warning" and re.match(r"^(Library|Packages)/", line):
            continue
        rec.update(assembly=job.asm.name, **{"pass": PASS_NAMES[job.pass_]})
        out.append((line, rec))
    return out


def usage(stream):
    doc = __doc__.splitlines()
    stream.write("\n".join(doc[2:10]) + "\n")


def no_data(wt, seen):
    """Why neither the cache nor a slot has compile data for this worktree, and what to do."""
    diffs = []
    for name, fp in sorted((seen or {}).items()):
        if isinstance(fp, dict):
            parts = [FP_LABELS[k] for k in ("unity", "manifest", "lock", "settings") if fp[k] != wt.fp[k]]
            diffs.append("%s: %s" % (name, "not the same " + " and ".join(parts) if parts else "the same"))
        else:
            diffs.append("%s: %s" % (name, fp))
    return ("no compile data for this worktree's Unity version, packages and compile settings: neither fastcheck's "
            "cache nor a slot's Library was made from them (%s). fastcheck never guesses a package or settings "
            "change: %s" % ("; ".join(diffs) or "no slot was read", RUN_AGAIN))


def main(argv):
    flags = {"--player": False, "--editor-only": False, "--json": False, "--quiet": False, "--refresh": False}
    where = None
    for a in argv:
        if a in flags:
            flags[a] = True
        elif a in ("-h", "--help"):
            usage(sys.stdout)
            return USAGE
        elif a.startswith("-") or where is not None:
            usage(sys.stderr)
            return USAGE
        else:
            where = a
    if where is None or (flags["--player"] and flags["--editor-only"]):
        usage(sys.stderr)
        return USAGE
    as_json, quiet = flags["--json"], flags["--quiet"]
    passes = ["E"] if flags["--editor-only"] else ["E", "P"]   # (--player: the default)
    started = time.monotonic()
    notes, setup = [], []
    report = {"project": None, "errors": 0, "warnings": 0, "assemblies": 0, "seconds": 0.0, "messages": [],
              "diagnostics": [], "notes": notes, "setup": setup, "passes": {}, "cache": None}

    def note(text):
        notes.append(text)
        if not quiet and not as_json:
            print("fastcheck: " + text, flush=True)

    def tell_setup():
        if not as_json:
            for line in setup[told[0]:]:
                print("fastcheck: " + line, file=sys.stderr, flush=True)
        told[0] = len(setup)
    told = [0]

    def finish(code):
        report["seconds"] = round(time.monotonic() - started, 1)
        report["exit"] = code
        tell_setup()
        if as_json:
            print(json.dumps(report, indent=1))
        return code

    def show(lines, errors, warnings, assemblies):
        report.update(errors=errors, warnings=warnings, assemblies=assemblies, messages=lines)
        if not as_json:
            tell_setup()   # (what this run could not check, before its messages and the summary line)
            for line in lines:
                print(line)
            print("fastcheck: %d errors, %d warnings, %d assemblies, %.1f s" % (
                errors, warnings, assemblies, time.monotonic() - started), flush=True)

    def definition_errors(problems, messages):
        """Unity's assembly definition errors: each counts, and Unity compiles no script while there is one."""
        lines = []
        for line, path in sorted(problems, key=lambda x: (x[1] or "~", x[0])):
            lines.append(line)
            report["diagnostics"].append({
                "file": path, "line": None, "column": None, "severity": "error", "code": "asmdef",
                "message": line[:-len(" (%s)" % path)] if path and line.endswith(" (%s)" % path) else line,
                "assembly": None, "pass": None})
        note("Unity compiles no script while an assembly definition has an error (the %d below): nothing was "
             "compiled; fix them, then run fastcheck again" % len(problems))
        show(lines + [m for m in messages if m not in lines], len(problems), 0, 0)
        return finish(FAILED)

    snap, run_dir = None, None
    try:
        cfg = Config(load_env())
        project = find_project(where)
        if project is None:
            raise Setup("no Unity project in '%s' (want a worktree with LoneWolfArena/Unity, or the project)" % where)
        report["project"] = project
        wt = Worktree(project)
        if wt.problems:
            return definition_errors(wt.problems, wt.messages)
        if wt.refusals:
            setup.extend(wt.refusals)
            return finish(SETUP)
        seen = None
        if flags["--refresh"]:
            note("reading the slots' Libraries (--refresh)")
            seen = refresh(cfg, note)
        snap = open_snapshot(cfg, wt.fp_id)
        if snap is None and seen is None:
            note("reading the slots' Libraries: the cache has nothing for this worktree's packages and settings yet")
            seen = refresh(cfg, note)
            snap = open_snapshot(cfg, wt.fp_id)
        if snap is None:
            raise Setup(no_data(wt, seen))
        plan = Plan(wt, snap, passes)
        if not plan.problems and (plan.missing or len(plan.passes) < len(passes)) and seen is None:
            note("reading the slots' Libraries: the cache lacks %s" % (
                "a template for " + plan.missing[0] if plan.missing else "the player pass"))
            snap.lock.close()
            snap = None
            seen = refresh(cfg, note)
            snap = open_snapshot(cfg, wt.fp_id)
            if snap is None:
                raise Setup(no_data(wt, seen))
            plan = Plan(wt, snap, passes)
        report["cache"] = {"snapshot": os.path.basename(snap.dir), "made": snap.meta.get("made"),
                           "passes": {PASS_NAMES[p]: info.get("from") for p, info in snap.meta["passes"].items()}}
        if plan.problems:
            return definition_errors(plan.problems, plan.messages)
        if plan.refusals:
            setup.extend(plan.refusals)
            return finish(SETUP)
        if plan.missing:
            setup.append("no template for %s. fastcheck takes each kind of assembly's references and options from an "
                         "assembly of that kind Unity compiled in a slot, and never guesses them: %s" % (
                             "; ".join(plan.missing), RUN_AGAIN))
            return finish(SETUP)
        if len(plan.passes) < len(passes):
            why = [n.split(": no player pass: ", 1)[1] for n in snap.meta.get("notes", []) if ": no player pass: " in n]
            setup.append("no player pass: no slot's Library has Android player compile data fastcheck can use for this "
                         "worktree's packages and settings (%s); uwrun compile's player pass writes it (--editor-only "
                         "checks the Editor's pass alone)" % ("; ".join(why[:2]) or "none was found"))
        jobs = plan.jobs
        note("%s: %s; cache %s" % (project, ", ".join("%s pass %d assemblies" % (
            PASS_NAMES[p], sum(1 for j in jobs if j.pass_ == p)) for p in plan.passes), report["cache"]["snapshot"]))
        if flags["--editor-only"]:
            note("the Editor's pass alone (--editor-only): uwrun compile's player pass is not checked")
        for text in plan.notes:
            note(text)
        results, skipped = {}, {}
        if jobs:
            run_lock = run_slot(cfg, note)
            try:
                run_dir = run_folder(cfg)
                jobs_path = write_jobs(jobs, run_dir, snap, project)
                os.makedirs(os.path.join(run_dir, "tmp"))
                results, skipped = run_worker(cfg, jobs_path, project, os.path.join(run_dir, "tmp"))
            finally:
                run_lock.close()
        lines, seen_lines = [], set()

        def add(line, rec):
            if line not in seen_lines:
                seen_lines.add(line)
                lines.append(line)
                report["diagnostics"].append(rec)
        by_name = {j.name: j for j in jobs}
        for name in sorted(results, key=lambda n: (by_name[n].pass_ != "E", by_name[n].asm.name)):
            rc, ms, at, text = results[name]
            job = by_name[name]
            found = sorted(diagnostics(text, job), key=lambda x: (  # (stable: by file, line and column)
                x[1]["file"] or "", x[1]["line"] or 0, x[1]["column"] or 0))
            if rc != 0 and not any(r["severity"] == "error" for _, r in found):
                found.append(("%s: error: the compiler failed (exit %d): %s" % (
                    job.asm.path, rc, " ".join(text.split())[:400]), {
                    "file": job.asm.path, "line": None, "column": None, "severity": "error", "code": "fastcheck",
                    "message": "the compiler failed (exit %d)" % rc, "assembly": job.asm.name,
                    "pass": PASS_NAMES[job.pass_]}))
            for line, rec in found:
                add(line, rec)
            report["passes"].setdefault(PASS_NAMES[job.pass_], []).append(
                {"assembly": job.asm.name, "exit": rc, "ms": ms})
        for p in plan.passes:
            left = sorted(by_name[n].asm.name for n in skipped if by_name[n].pass_ == p)
            failed = sorted(by_name[n].asm.name for n, r in results.items() if by_name[n].pass_ == p and r[0] != 0)
            for name in left:
                report["passes"].setdefault(PASS_NAMES[p], []).append({"assembly": name, "skipped": True})
            if left:
                note("%s pass: %d assemblies not compiled, as in Unity: they need %s, which failed (%s)" % (
                    PASS_NAMES[p], len(left), " or ".join(failed), ", ".join(left)))
        lines += [m for m in plan.messages if m not in seen_lines]
        errors = sum(1 for r in report["diagnostics"] if r["severity"] == "error")
        warnings = len(report["diagnostics"]) - errors
        player_only = sum(1 for r in report["diagnostics"] if r["severity"] == "error" and r["pass"] == "player")
        if player_only and player_only < errors:
            note("%d of the errors below come from the player pass alone: uwrun compile runs that pass only after an "
                 "Editor pass without errors, so it shows them on a later run" % player_only)
        if cfg.keep and run_dir:
            note("the run's folder (kept): " + run_dir)
            run_dir = None
        show(lines, errors, warnings, len(results))
        return finish(FAILED if errors or warnings else (SETUP if setup else OK))
    except Setup as e:
        setup.append(str(e))
        return finish(SETUP)
    except KeyboardInterrupt:
        return finish(130)
    finally:
        if snap is not None:
            snap.lock.close()
        if run_dir:
            shutil.rmtree(run_dir, ignore_errors=True)


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
