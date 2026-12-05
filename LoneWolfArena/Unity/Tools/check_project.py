#!/usr/bin/env python3
"""The Unity project's house rules, checked in about a second (Tools/dotnet_test.sh runs this first).

    python3 Tools/check_project.py

- LoneWolfArena/Unity/.gdignore exists (the Godot editor and CI never import the Unity folder).
- No .md file and no key file (.jks .keystore .p12 .pfx .pem) anywhere in the project.
- No machine path (an absolute path that starts with /home, /tmp or /root) in any text file: those live only in env.sh.
- Every file and folder under Assets has its .meta and every .meta its file (run `uwrun compile` after adding
  files: it copies the .meta files Unity makes back into the worktree).
- Assembly definitions: WolfArena.<Area> is Scripts/<Area>/WolfArena.<Area>.asmdef and its tests
  Tests/<Area>/WolfArena.<Area>.Tests.asmdef (UNITY_INCLUDE_TESTS only); every runtime assembly has its
  tests. The runtime layers: Core < Server, Net.Protocol, Save < Net < Game < UI < App; an assembly
  references only lower layers, or its own area (WolfArena.Game.Bots and WolfArena.Game). The engine-free
  areas (Core, Server, Net.Protocol, Save, and their sub-assemblies such as WolfArena.Core.Maths) have
  noEngineReferences, reference only engine-free assemblies, and Dotnet/ builds each one with the same
  references and its NUnit tests.
- ProjectSettings: companyName "Wolf Arena", no Unity Cloud project or organization id, every Unity
  service and data opt-in off; Packages/manifest.json has no Unity service, analytics or AI package.
Exit code 0: all good; 1: problems (each printed as one line).
"""
import json
import os
import re
import sys
import xml.etree.ElementTree as ET

ROOT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
SKIP_DIRS = {"Library", "Temp", "Obj", "obj", "bin", "Build", "Builds", "Logs", "UserSettings", "TestResults",
             ".vs", ".idea", ".vscode", ".gradle", "MemoryCaptures", "Recordings"}
TEXT_EXT = {".cs", ".asmdef", ".asmref", ".json", ".txt", ".sh", ".py", ".asset", ".unity", ".prefab", ".mat",
            ".meta", ".csproj", ".props", ".targets", ".sln", ".xml", ".uss", ".uxml", ".shader", ".hlsl",
            ".cginc", ".inputactions", ".controller", ".anim", ".overrideController", ".mask", ".preset", ""}
MACHINE_PATH = re.compile(r"(?<![\w.])/(home|tmp|root)/|[A-Za-z]:\\Users\\")
ENGINE_FREE = ["WolfArena.Core", "WolfArena.Server", "WolfArena.Net.Protocol", "WolfArena.Save"]
LAYERS = [("WolfArena.Core", 0), ("WolfArena.Server", 1), ("WolfArena.Net.Protocol", 1), ("WolfArena.Save", 1),
          ("WolfArena.Net", 2), ("WolfArena.Game", 3), ("WolfArena.UI", 4), ("WolfArena.App", 5)]
PREFIX = "WolfArena."
FORBIDDEN_PACKAGE = re.compile(
    r'"(com\.unity\.(collab-proxy|analytics|ads|ads\.[^"]*|purchasing|services\.[^"]*|ai|ai\.[^"]*|'
    r'multiplayer\.center|modules\.unityanalytics|remote-config|cloud\.(?!gltfast")[^"]*|vcs[^"]*|'
    r'learn\.[^"]*|connect[^"]*|adaptiveperformance[^"]*))"\s*:')

problems = []


def problem(text):
    problems.append(text)


def rel(path):
    return os.path.relpath(path, ROOT)


def walk(top):
    for base, dirs, files in os.walk(top):
        dirs[:] = [d for d in dirs if d not in SKIP_DIRS]
        yield base, dirs, files


def area(name):
    """(the area's assembly, its layer) for WolfArena.Game and WolfArena.Game.Bots alike; None outside the layers."""
    best = None
    for prefix, level in LAYERS:
        if (name == prefix or name.startswith(prefix + ".")) and (best is None or len(prefix) > len(best[0])):
            best = (prefix, level)
    return best


def engine_free(name):
    found = area(name)
    return found is not None and found[0] in ENGINE_FREE


def main():
    if not os.path.isfile(os.path.join(ROOT, ".gdignore")):
        problem(".gdignore is missing (the Godot editor and CI would import the Unity folder)")

    for base, dirs, files in walk(ROOT):
        for name in files:
            path = os.path.join(base, name)
            low = name.lower()
            if low.endswith(".md"):
                problem(rel(path) + ": no .md files in the repository (rename it to .txt or leave it out)")
            if low.endswith((".jks", ".keystore", ".p12", ".pfx", ".pem")):
                problem(rel(path) + ": a key file must never be in the repository")
            ext = os.path.splitext(name)[1]
            if ext in TEXT_EXT and os.path.getsize(path) < 4_000_000:
                try:
                    with open(path, encoding="utf-8", errors="replace") as f:
                        for number, line in enumerate(f, 1):
                            if MACHINE_PATH.search(line):
                                problem("%s:%d: a machine path (keep those in env.sh): %s" % (rel(path), number, line.strip()[:120]))
                                break
                except OSError as error:
                    problem(rel(path) + ": cannot read: " + str(error))

    assets = os.path.join(ROOT, "Assets")
    for base, dirs, files in walk(assets):
        names = set(files) | set(dirs)
        for name in list(dirs) + files:
            if name.startswith(".") or name.endswith(".meta") or name.endswith("~"):
                continue
            if name + ".meta" not in names:
                problem(rel(os.path.join(base, name)) + ": no .meta (run `uwrun compile` on this worktree: it copies Unity's back; commit it)")
        for name in files:
            if name.endswith(".meta") and not name.startswith(".") and name[:-5] not in names:
                problem(rel(os.path.join(base, name)) + ": a .meta without its file or folder (delete it)")

    asmdefs = {}
    for base, dirs, files in walk(assets):
        for name in files:
            if name.endswith(".asmdef"):
                path = os.path.join(base, name)
                try:
                    with open(path, encoding="utf-8") as f:
                        data = json.load(f)
                except (OSError, ValueError) as error:
                    problem(rel(path) + ": not valid JSON: " + str(error))
                    continue
                if data.get("name") != name[:-7]:
                    problem(rel(path) + ": the asmdef's name must be its file name (%s)" % name[:-7])
                asmdefs[data.get("name")] = (path, data)
    for name, (path, data) in sorted(asmdefs.items()):
        refs = [r for r in data.get("references", []) if isinstance(r, str)]
        is_test = name.endswith(".Tests")
        if name.startswith(PREFIX):
            short = name[len(PREFIX):-len(".Tests")] if is_test else name[len(PREFIX):]
            where = os.path.join(assets, "WolfArena", "Tests" if is_test else "Scripts", short, name + ".asmdef")
            if os.path.normpath(path) != os.path.normpath(where):
                problem(rel(path) + ": %s belongs in %s (one assembly per folder, named after it)" % (name, rel(where)))
        if is_test:
            if "UNITY_INCLUDE_TESTS" not in data.get("defineConstraints", []):
                problem(rel(path) + ": a test assembly needs the define constraint UNITY_INCLUDE_TESTS")
            continue
        editor_only = "Editor" in data.get("includePlatforms", [])
        if name.startswith(PREFIX) and not editor_only and name + ".Tests" not in asmdefs:
            problem(rel(path) + ": %s has no test assembly (Tests/%s/%s.Tests.asmdef)" % (name, name[len(PREFIX):], name))
        if engine_free(name):
            if data.get("noEngineReferences") is not True:
                problem(rel(path) + ": an engine-free assembly needs \"noEngineReferences\": true")
            for r in refs:
                if not engine_free(r):
                    problem(rel(path) + ": the engine-free %s may only reference engine-free assemblies, not %s" % (name, r))
            check_dotnet(name, refs)
        own = area(name)
        if own is not None and not editor_only:
            for r in refs:
                other = area(r)
                if other is not None and other[1] >= own[1] and other[0] != own[0]:
                    problem(rel(path) + ": %s may only use lower layers (Core < Server, Net.Protocol, Save < Net < Game < UI < App) or its own area, not %s" % (name, r))
    for name in ENGINE_FREE:
        if name not in asmdefs:
            problem("Assets: no %s.asmdef" % name)

    settings = os.path.join(ROOT, "ProjectSettings", "ProjectSettings.asset")
    if os.path.isfile(settings):
        text = open(settings, encoding="utf-8", errors="replace").read()
        if not re.search(r"^\s*companyName: Wolf Arena\s*$", text, re.M):
            problem("ProjectSettings: companyName must be \"Wolf Arena\"")
        for key in ("cloudProjectId", "organizationId"):
            if re.search(r"^\s*%s:[ \t]*\S" % key, text, re.M):
                problem("ProjectSettings: %s must stay empty (never link the project to Unity Cloud)" % key)
        if re.search(r"^\s*cloudEnabled:[ \t]*1", text, re.M):
            problem("ProjectSettings: cloudEnabled must stay 0")
    connect = os.path.join(ROOT, "ProjectSettings", "UnityConnectSettings.asset")
    if os.path.isfile(connect) and re.search(r"m_(Enabled|EngineDiagnosticsEnabled|EnableCloudDiagnosticsReporting):[ \t]*1",
                                             open(connect, encoding="utf-8", errors="replace").read()):
        problem("ProjectSettings/UnityConnectSettings.asset: a Unity service or data opt-in is on (all must be off)")
    manifest = os.path.join(ROOT, "Packages", "manifest.json")
    if os.path.isfile(manifest):
        for match in FORBIDDEN_PACKAGE.finditer(open(manifest, encoding="utf-8").read()):
            problem("Packages/manifest.json: %s is not allowed (Unity services, analytics or AI)" % match.group(1))

    for line in problems:
        print("check_project: " + line)
    print("check_project: %s" % ("OK" if not problems else "%d problem(s)" % len(problems)))
    return 1 if problems else 0


def check_dotnet(name, refs):
    project = os.path.join(ROOT, "Dotnet", name, name + ".csproj")
    if not os.path.isfile(project):
        problem("Dotnet/%s/%s.csproj is missing (each engine-free assembly builds under dotnet too)" % (name, name))
        return
    root = ET.parse(project).getroot()
    found = sorted(os.path.splitext(os.path.basename(e.get("Include", "").replace("\\", "/")))[0]
                   for e in root.iter("ProjectReference"))
    if found != sorted(refs):
        problem("Dotnet/%s/%s.csproj: ProjectReferences %s differ from the asmdef's references %s" % (name, name, found, sorted(refs)))
    area = name[len("WolfArena."):]
    includes = [e.get("Include", "") for e in root.iter("Compile")]
    if not any(("Scripts/%s/" % area) in i for i in includes):
        problem("Dotnet/%s/%s.csproj: does not compile Assets/WolfArena/Scripts/%s" % (name, name, area))
    tests = os.path.join(ROOT, "Dotnet", name + ".Tests", name + ".Tests.csproj")
    if not os.path.isfile(tests):
        problem("Dotnet/%s.Tests/%s.Tests.csproj is missing (the NUnit tests of %s under dotnet)" % (name, name, name))


if __name__ == "__main__":
    sys.exit(main())
