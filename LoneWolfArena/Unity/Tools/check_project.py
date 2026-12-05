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
  tests. The runtime layers: Core 0 < Save 1 < Server 2, Net.Protocol 2 < Net 3 < Game 4 < UI 5 < App 6;
  an assembly references only lower layers, or its own area (WolfArena.UI.Hud and WolfArena.UI;
  WolfArena.Core.Crypto and WolfArena.Core): Server and Net.Protocol never reference each other. The
  engine-free areas (Core, Save, Server, Net.Protocol, and their sub-assemblies such as
  WolfArena.Core.Crypto and WolfArena.Core.Rules) have noEngineReferences, reference only engine-free
  assemblies, and Dotnet/ builds each one with the same references and its NUnit tests.
- No Assets/WolfArena/Scripts/App/BuildKeys.Release.cs (or its .meta): the release build's generated keys
  file exists only inside a build slot, never in a worktree or in git (PLAN 2.11; .gitignore names it).
- Core/BuildInfo.cs's Version, VersionCode and ReleasePackage are the Godot game's in the same worktree
  (project.godot config/version; every export preset's version/name, version/code and package/unique_name
  in export_presets.cfg; scripts/server_api.gd VERSION_CODE), as tests/server_unit.gd checks the Godot side:
  a pin that moves them fails here until BuildInfo.cs follows (Tools/ported_from/core.txt). A Unity folder
  without the Godot game around it (no ../project.godot) skips this.
- ProjectSettings: companyName "Wolf Arena", no Unity Cloud project or organization id, every Unity
  service and data opt-in off; the Android saves in internal storage (AndroidPreferredDataLocation 2,
  ForceInternal, as the Godot game's user://; ForceSDCardPermission 0, write access internal); no
  keystore or alias in Unity, and no C# under Assets that gives Unity one (Tools/build_apk.sh signs a
  release APK with apksigner: Unity would write the password into the build slot in plain text).
- Packages: only from Unity (built in, or the registry https://packages.unity.com): no scopedRegistries,
  every manifest dependency a plain version (no git URL, file: path or tarball), every packages-lock.json
  entry built in or from that registry; no Unity service, analytics, cloud or AI package at any depth
  (FORBIDDEN_PREFIXES, as ProjectSetup's lists); every package but the engine's own modules named in
  Assets/WolfArena/Licences.txt.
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
LAYERS = [("WolfArena.Core", 0), ("WolfArena.Save", 1), ("WolfArena.Server", 2), ("WolfArena.Net.Protocol", 2),
          ("WolfArena.Net", 3), ("WolfArena.Game", 4), ("WolfArena.UI", 5), ("WolfArena.App", 6)]
LAYER_TEXT = "Core < Save < Server, Net.Protocol < Net < Game < UI < App"
# The release build's generated keys (SAVE_SECRET, the signers): written only into a build slot (PLAN 2.11).
RELEASE_KEYS_DIR = os.path.join("Assets", "WolfArena", "Scripts", "App")
RELEASE_KEYS = "BuildKeys.Release.cs"
PREFIX = "WolfArena."
# Packages that report to Unity, link the project to Unity's cloud or bring Unity AI: a name that starts with
# one of these is refused, unless it is in ALLOWED_PACKAGES (the same lists as ProjectSetup.cs).
FORBIDDEN_PREFIXES = ("com.unity.services", "com.unity.ugs", "com.unity.analytics", "com.unity.modules.unityanalytics",
                      "com.unity.ads", "com.unity.purchasing", "com.unity.remote-config", "com.unity.collab-proxy",
                      "com.unity.vcs", "com.unity.plastic", "com.unity.cloud", "com.unity.connect", "com.unity.learn",
                      "com.unity.multiplayer.center", "com.unity.adaptiveperformance", "com.unity.ai", "com.unity.muse")
# com.unity.ai.navigation is the NavMesh (not Unity AI); com.unity.cloud.gltfast imports the GLB models.
ALLOWED_PACKAGES = ("com.unity.ai.navigation", "com.unity.cloud.gltfast")
UNITY_REGISTRY = "https://packages.unity.com"
PLAIN_VERSION = re.compile(r"^[0-9]+\.[0-9]+\.[0-9]+(-[0-9A-Za-z.-]+)?$")
# C# that would hand Unity a signing key (the setters of PlayerSettings.Android's keystore fields).
KEYSTORE_SETTER = re.compile(r"\b(keystoreName|keystorePass|keyaliasName|keyaliasPass)\s*=(?!=)(?!\s*(\"\"|string\.Empty)\s*;)"
                             r"|\buseCustomKeystore\s*=(?!=)(?!\s*false\s*;)")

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


def layer_problem(name, ref):
    """Why the runtime assembly `name` may not reference `ref` (None when it may): only a lower layer, or its own area."""
    own, other = area(name), area(ref)
    if own is None or other is None or other[0] == own[0] or other[1] < own[1]:
        return None
    return "%s may only use lower layers (%s) or its own area, not %s" % (name, LAYER_TEXT, ref)


def release_keys_problems(root):
    """The release build's keys file (or its .meta) in the project: never outside a build slot."""
    folder = os.path.join(root, RELEASE_KEYS_DIR)
    found = sorted(n for n in os.listdir(folder) if n.startswith(RELEASE_KEYS)) if os.path.isdir(folder) else []
    return ["%s: the release build's keys file never sits in a worktree or in git (Tools/build_apk.sh --release "
            "writes it only into its build slot): delete it" % os.path.join(RELEASE_KEYS_DIR, n) for n in found]


BUILD_INFO = os.path.join("Assets", "WolfArena", "Scripts", "Core", "BuildInfo.cs")


def godot_version_problems(root):
    """BuildInfo.cs's version, version code and release package against the Godot game around the Unity
    folder `root` (../project.godot, ../export_presets.cfg, ../scripts/server_api.gd): one line per value
    that differs; none without ../project.godot (a Unity folder on its own)."""
    godot = os.path.normpath(os.path.join(root, ".."))
    if not os.path.isfile(os.path.join(godot, "project.godot")):
        return []
    out = []

    def read(path, shown):
        try:
            with open(path, encoding="utf-8", errors="replace") as f:
                return f.read()
        except OSError as error:
            out.append("%s: cannot read it (%s): this check compares it with %s" % (shown, error.strerror, BUILD_INFO))
            return None

    info = read(os.path.join(root, BUILD_INFO), BUILD_INFO)
    project = read(os.path.join(godot, "project.godot"), "../project.godot")
    presets = read(os.path.join(godot, "export_presets.cfg"), "../export_presets.cfg")
    api = read(os.path.join(godot, "scripts", "server_api.gd"), "../scripts/server_api.gd")
    if None in (info, project, presets, api):
        return out
    unity = {}
    for const, pattern in (("Version", r'\bconst\s+string\s+Version\s*=\s*"([^"]*)"'),
                           ("VersionCode", r"\bconst\s+int\s+VersionCode\s*=\s*(\d+)\s*;"),
                           ("ReleasePackage", r'\bconst\s+string\s+ReleasePackage\s*=\s*"([^"]*)"')):
        m = re.search(pattern, info)
        if m is None:
            out.append("%s: no const %s (this check reads it)" % (BUILD_INFO, const))
        else:
            unity[const] = m.group(1)
    if out:
        return out
    godot_values = []   # (where in the Godot game, its value or None, BuildInfo's constant)
    m = re.search(r'^config/version="([^"]*)"\s*$', project, re.M)
    godot_values.append(("project.godot config/version", m.group(1) if m else None, "Version"))
    keys = (("version/name", "Version"), ("version/code", "VersionCode"), ("package/unique_name", "ReleasePackage"))
    found = {key: [] for key, _ in keys}
    section = ""
    for line in presets.splitlines():
        header = re.match(r"^\[([^\]]*)\]\s*$", line)
        if header:
            section = header.group(1)
            continue
        for key, _ in keys:
            m = re.match(r'^%s=("?)([^"]*)\1\s*$' % re.escape(key), line)
            if m:
                found[key].append((section, m.group(2)))
    for key, const in keys:
        if not found[key]:
            godot_values.append(("export_presets.cfg " + key, None, const))
        for section, value in found[key]:
            godot_values.append(("export_presets.cfg [%s] %s" % (section, key), value, const))
    m = re.search(r"^const\s+VERSION_CODE\s*:?=\s*(\d+)\s*(#.*)?$", api, re.M)
    godot_values.append(("scripts/server_api.gd VERSION_CODE", m.group(1) if m else None, "VersionCode"))
    for where, value, const in godot_values:
        if value is None:
            out.append("the Godot game's %s is not there (this check compares it with BuildInfo.%s)" % (where, const))
        elif value != unity[const]:
            out.append("%s: %s is %s, but the Godot game's %s is %s: port the pin's version (BuildInfo's Version, "
                       "VersionCode and ReleasePackage; Tools/ported_from/core.txt)"
                       % (BUILD_INFO, const, unity[const], where, value))
    return out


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
        if not editor_only:
            for r in refs:
                why = layer_problem(name, r)
                if why:
                    problem(rel(path) + ": " + why)
    for name in ENGINE_FREE:
        if name not in asmdefs:
            problem("Assets: no %s.asmdef" % name)
    for line in release_keys_problems(ROOT):
        problem(line)
    for line in godot_version_problems(ROOT):
        problem(line)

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
    if os.path.isfile(settings):
        text = open(settings, encoding="utf-8", errors="replace").read()
        if not re.search(r"^\s*AndroidPreferredDataLocation: 2\s*$", text, re.M):
            problem("ProjectSettings: AndroidPreferredDataLocation must be 2 (ForceInternal: the saves in internal "
                    "storage, as the Godot game's user://; ProjectSetup.ApplyPlayer and `uwrun setup`)")
        if not re.search(r"^\s*ForceSDCardPermission: 0\s*$", text, re.M):
            problem("ProjectSettings: ForceSDCardPermission must be 0 (write access internal: no external storage "
                    "permission; ProjectSetup.ApplyPlayer and `uwrun setup`)")
        for key in ("AndroidKeystoreName", "AndroidKeyaliasName"):
            # (empty, or Unity's marker for an empty path in the project: '{inproject}: ')
            if re.search(r"^\s*%s:[ \t]*(?!'\{inproject\}: '[ \t]*$)\S" % key, text, re.M):
                problem("ProjectSettings: %s must stay empty (the release key never goes to Unity)" % key)
        if re.search(r"^\s*androidUseCustomKeystore:[ \t]*1", text, re.M):
            problem("ProjectSettings: androidUseCustomKeystore must stay 0 (Unity's debug key; build_apk.sh signs a release)")
    for base, dirs, files in walk(assets):
        for name in files:
            if name.endswith(".cs"):
                path = os.path.join(base, name)
                for number, line in enumerate(open(path, encoding="utf-8", errors="replace"), 1):
                    if KEYSTORE_SETTER.search(line):
                        problem("%s:%d: gives Unity a signing key (Unity writes it into the build slot in plain text; "
                                "Tools/build_apk.sh --release signs the APK with apksigner)" % (rel(path), number))
    manifest = os.path.join(ROOT, "Packages", "manifest.json")
    if os.path.isfile(manifest):
        for line in manifest_problems(open(manifest, encoding="utf-8").read()):
            problem(line)
    lock = os.path.join(ROOT, "Packages", "packages-lock.json")
    licences = os.path.join(ROOT, "Assets", "WolfArena", "Licences.txt")
    if os.path.isfile(lock):
        licence_text = open(licences, encoding="utf-8").read() if os.path.isfile(licences) else ""
        for line in lock_problems(open(lock, encoding="utf-8").read(), licence_text):
            problem(line)

    for line in problems:
        print("check_project: " + line)
    print("check_project: %s" % ("OK" if not problems else "%d problem(s)" % len(problems)))
    return 1 if problems else 0


def forbidden_package(name):
    return name not in ALLOWED_PACKAGES and name.startswith(FORBIDDEN_PREFIXES)


def manifest_problems(text):
    """Packages/manifest.json: no scoped registry, plain versions only, no forbidden package."""
    out = []
    try:
        data = json.loads(text)
    except ValueError as error:
        return ["Packages/manifest.json: not valid JSON: %s" % error]
    if "scopedRegistries" in data:
        out.append("Packages/manifest.json: no scopedRegistries (packages come only from the Unity registry)")
    for name, value in sorted(data.get("dependencies", {}).items()):
        if not isinstance(value, str) or not PLAIN_VERSION.match(value):
            out.append("Packages/manifest.json: %s is %r, not a version of the Unity registry (no git URL, file: path "
                       "or tarball)" % (name, value))
        if forbidden_package(name):
            out.append("Packages/manifest.json: %s is not allowed (Unity services, analytics, cloud or AI)" % name)
    return out


def lock_problems(text, licences):
    """Packages/packages-lock.json, every package at any depth: from Unity, not forbidden, in Licences.txt."""
    out = []
    try:
        data = json.loads(text)
    except ValueError as error:
        return ["Packages/packages-lock.json: not valid JSON: %s" % error]
    for name, entry in sorted(data.get("dependencies", {}).items()):
        source = entry.get("source") if isinstance(entry, dict) else None
        url = (entry.get("url") or "").rstrip("/") if isinstance(entry, dict) else ""
        if not (source == "builtin" or (source == "registry" and url == UNITY_REGISTRY)):
            out.append("Packages/packages-lock.json: %s comes from %s %s: packages come only from the Unity registry"
                       % (name, source, url))
        if forbidden_package(name):
            out.append("Packages/packages-lock.json: %s is not allowed (Unity services, analytics, cloud or AI), "
                       "even as a dependency" % name)
        if not name.startswith("com.unity.modules.") and not re.search(r"(?<![\w.-])%s(?![\w-]|\.\w)" % re.escape(name), licences):
            out.append("Packages/packages-lock.json: %s is not in Assets/WolfArena/Licences.txt (add its line: version, "
                       "licence, what it is for)" % name)
    return out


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
