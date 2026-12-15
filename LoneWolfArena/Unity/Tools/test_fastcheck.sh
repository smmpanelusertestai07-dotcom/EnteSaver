#!/usr/bin/env bash
# The self-test of Tools/fastcheck.py, with stand-ins in a temporary folder: no Unity, no real slot, under a
# minute. The stand-ins:
#  - a Unity Editor install whose .NET (Data/NetCoreRuntime/dotnet) runs a stand-in C# compiler: it reads the
#    response files fastcheck writes and markers in the scripts, inside the #if/#else/#endif of the defines it
#    is given: `// fake-public: T` (the assembly has type T), `// fake-uses: T` (error CS0246 unless a
#    reference or the assembly has T), `// fake-error CS0103: text`, `// fake-warning CS0219: text` (as
#    /nowarn and -warn:0 let it). Its reference assemblies say which types they have;
#  - slots whose Libraries hold the compile data a stand-in for Unity 6000.3 writes (Bee inputdata, response
#    files, the packages' reference assemblies and plugins), written apart from fastcheck's model of it;
#  - a worktree: the test project, the slots' own at first, then changed check by check.
#
#   bash Tools/test_fastcheck.sh
#
# It checks:
#  - a clean project passes (exit 0) cold (the slots read into the cache, the compiler worker built once) and
#    warm (neither again), with both of uwrun compile's passes by default (--editor-only: the Editor's alone);
#  - errors and warnings print as uwrun compile prints them, each line once over both passes (exit 1), the
#    assemblies that need a failed one are not compiled, and errors of the player's pass alone are named;
#  - new and removed scripts and folders count at once (folders Unity ignores are ignored, a folder named
#    *.tmp is not); the project's assemblies compile against each other's fresh outputs, never the slot's;
#  - references by name and by GUID, .asmref folders (one that names no assembly is not used, as Unity says),
#    defineConstraints with ! and ||, versionDefines on Unity's and on a package's version (a package's own
#    version defines never reach the project), includePlatforms / excludePlatforms, noEngineReferences,
#    overrideReferences with precompiledReferences, the references Unity adds by itself (UnityEngine.UI,
#    UnityEditor.UI, the Test Runner), the test assemblies (UNITY_INCLUDE_TESTS in the Editor's pass, not in
#    the player's; the old "optionalUnityReferences": ["TestAssemblies"] too), the template's options
#    (/nowarn), the Editor's and the player's references and defines;
#  - Unity's assembly definition errors (JSON errors, no name, a name twice, two in a folder, both platform
#    lists, a cycle, an assembly that references itself) count as errors in Unity's words, and nothing is
#    compiled, as in Unity;
#  - what fastcheck does not model (a script outside every .asmdef, an embedded package), a kind of assembly no
#    slot compiled, and other packages or compile settings than every slot's stop it with exit 3 and the advice
#    to run uwrun compile; a slot of other packages serves the worktrees that have them;
#  - no player data, or player data of another state of the project, says why (exit 3); older player data of
#    the same state is used;
#  - a slot file that is incomplete or changes while it is read is read again, and the cache gets the whole
#    file; a response file that is not as fastcheck writes it is not used, and a slot with none is not read;
#    a slot whose compile data has a predefined assembly (Assembly-CSharp, no "Asmdef") is read; a slot whose
#    compile data fastcheck cannot read at all does not stop the run;
#  - --json (a path with parentheses keeps its file, line and column), --quiet, usage (exit 2), no UW_ENV, a
#    failing compiler worker (exit 3), the machine's run limit (FASTCHECK_JOBS) and the run folder's removal.
# Exit code 0: all passed; 1: a check failed (each printed); 3: no temporary folder.
set -uo pipefail
HERE="$(cd "$(dirname "$0")" && pwd -P)"
FASTCHECK="$HERE/fastcheck.py"
T="$(mktemp -d)" || { echo "test_fastcheck: no temporary folder (mktemp failed)"; exit 3; }
[ -n "$T" ] && [ -d "$T" ] || { echo "test_fastcheck: no temporary folder (mktemp failed)"; exit 3; }
T="$(cd "$T" && pwd -P)" || exit 3
FAILS=0
cleanup() {
  [ -n "${FIRST:-}" ] && kill -KILL "$FIRST" 2> /dev/null
  rm -rf -- "${T:?}"
}
trap cleanup EXIT
ok() { printf 'test_fastcheck: ok   %s\n' "$*"; }
bad() { printf 'test_fastcheck: FAIL %s\n' "$*"; FAILS=$((FAILS + 1)); }
check() { local what="$1"; shift; if "$@"; then ok "$what"; else bad "$what"; fi; }
# (the machine's own fastcheck settings never reach the test: its cache would be the machine's)
while IFS= read -r v; do unset "$v"; done < <(compgen -e | grep '^FASTCHECK_')
unset FAKE_DOTNET_SLEEP FAKE_DOTNET_FAIL
export TMPDIR="$T/tmp" FAKE_DOTNET_LOG="$T/dotnet.log"
mkdir -p "$TMPDIR"

# ------------------------------------------------------------------------------------------- the stand-ins
cat > "$T/gen.py" << 'EOF'
"""test_fastcheck's stand-in for what Unity makes, written apart from fastcheck.py's model of it:
  gen.py editor <Data>        the Editor install's DLLs
  gen.py project <project>    the test project (Assets, Packages, ProjectSettings)
  gen.py slot <slot> <Data> [--extra-package] [--no-player] [--old-player] [--player-define D] [--odd-rsp N|*]
                            [--loose]
                              the project and its Library as Unity 6000.3 leaves it after the Editor's script
                              compile and uwrun compile's player pass (--loose: with a script outside every
                              .asmdef, which Unity compiles into Assembly-CSharp: an assembly with no "Asmdef")"""
import json
import os
import re
import sys

SC = "ScriptCompilationBuildProgram.Data.ScriptCompilationData"
CF = "BeeBuildProgramCommon.Data.ConfigurationData"
UNITY = "6000.3.30f1"
ENGINE_E = ["Managed/UnityEngine/UnityEngine.CoreModule.dll", "Managed/UnityEngine/UnityEditor.CoreModule.dll"]
ENGINE_P = ["PlaybackEngines/AndroidPlayer/Variations/il2cpp/Managed/UnityEngine.CoreModule.dll"]
NETSTANDARD = "NetStandard/ref/2.1.0/netstandard.dll"
MSCORLIB = "UnityReferenceAssemblies/unity-4.8-api/mscorlib.dll"
ANALYZERS = ["Tools/BuildPipeline/Unity.SourceGenerators/Unity.SourceGenerators.dll",
             "Tools/BuildPipeline/Unity.SourceGenerators/Unity.Properties.SourceGenerator.dll"]
EDITOR_DLLS = {ENGINE_E[0]: ["MonoBehaviour"], ENGINE_E[1]: ["EditorWindow"], ENGINE_P[0]: ["MonoBehaviour"],
               NETSTANDARD: ["Object"], MSCORLIB: ["Object"], ANALYZERS[0]: [], ANALYZERS[1]: []}
OPTIONS = ["/nowarn:0169", "/nowarn:0649"]
HEAD = ["UNITY_6000_3_30", "UNITY_6000_3", "UNITY_6000", "UNITY_ANDROID", "UNITY_64"]
EDITOR = ["UNITY_EDITOR", "UNITY_EDITOR_64", "UNITY_EDITOR_LINUX", "ENABLE_MONO", "UNITY_INCLUDE_TESTS", "DEBUG",
          "TRACE", "UNITY_ASSERTIONS"]
RT_TAIL = ["NETSTANDARD", "NETSTANDARD2_1", "CSHARP_7_OR_LATER", "CSHARP_7_3_OR_NEWER"]
ED_TAIL = ["NET_4_6", "NET_UNITY_4_8", "CSHARP_7_OR_LATER", "CSHARP_7_3_OR_NEWER", "UNITY_EDITOR_ONLY_COMPILATION"]
RUNNERS = ("UnityEngine.TestRunner", "UnityEditor.TestRunner")


def guid(n):
    return "%032x" % n


# name, version, folder hash, assemblies, plugins (path, types)
PACKAGES = [
    ("com.unity.ugui", "2.0.0", "a1b2c3d4e5f6", [
        {"name": "UnityEngine.UI", "dir": "Runtime", "guid": guid(0x101), "types": ["Button"],
         "versionDefines": [{"name": "com.unity.test-framework", "expression": "1.0",
                             "define": "PACKAGE_TEST_FRAMEWORK"}]},
        {"name": "UnityEditor.UI", "dir": "Editor", "guid": guid(0x102), "types": ["UIEditorThing"],
         "includePlatforms": ["Editor"], "references": ["UnityEngine.UI"]}], []),
    ("com.unity.test-framework", "1.4.5", "b2c3d4e5f6a1", [
        {"name": "UnityEngine.TestRunner", "dir": "UnityEngine.TestRunner", "guid": guid(0x103),
         "types": ["UnityTest"], "overrideReferences": True, "precompiledReferences": ["nunit.framework.dll"],
         "defineConstraints": ["UNITY_INCLUDE_TESTS"]},
        {"name": "UnityEditor.TestRunner", "dir": "UnityEditor.TestRunner", "guid": guid(0x104),
         "types": ["TestRunnerApi"], "includePlatforms": ["Editor"], "overrideReferences": True,
         "precompiledReferences": ["nunit.framework.dll"], "references": ["UnityEngine.TestRunner"]}], []),
    ("com.unity.ext.nunit", "2.0.5", "c3d4e5f6a1b2", [], [("net40/unity-custom/nunit.framework.dll", ["Test"])]),
]
EXTRA_PACKAGE = ("com.unity.extra", "1.0.0", "d4e5f6a1b2c3", [], [])

# folder under Assets/Game, its .asmdef (or .asmref: "reference"), the .meta's GUID, its scripts
PROJECT = [
    ("Core", {"name": "Game.Core",
              "versionDefines": [{"name": "Unity", "expression": "6000.3", "define": "UNITY_63_PLUS"}]},
     guid(0x201), {"Health.cs": "\n".join([
         "// fake-public: Health",
         "// fake-uses: Button MonoBehaviour Object",
         "// fake-warning CS0169: never shown: the template's options have /nowarn:0169",
         "#if !UNITY_63_PLUS",
         "// fake-error CS1001: UNITY_63_PLUS (versionDefines on Unity's version) is missing",
         "#endif",
         "#if PACKAGE_TEST_FRAMEWORK",
         "// fake-error CS1002: a package's version define reached a project assembly",
         "#endif",
         "#if UNITY_EDITOR",
         "// fake-uses: EditorWindow",
         "#else",
         "// fake-uses: Nothing_Of_The_Editor",
         "// fake-public: Nothing_Of_The_Editor",
         "#endif", ""])}),
    ("Logic", {"name": "Game.Logic", "references": ["Game.Core"]}, guid(0x202),
     {"Logic.cs": "// fake-public: Logic\n// fake-uses: Health Button\n"}),
    ("LogicExtra", {"reference": "Game.Logic"}, guid(0x2f0),
     {"Extra.cs": "// fake-public: Extra\n// fake-uses: Health\n"}),
    ("Net", {"name": "Game.Net", "references": ["GUID:" + guid(0x201)], "noEngineReferences": True}, guid(0x203),
     {"Net.cs": "// fake-public: Packet\n// fake-uses: Health Object\n"}),
    ("Editor", {"name": "Game.Editor", "includePlatforms": ["Editor"], "references": ["Game.Logic", "Game.Core"]},
     guid(0x204), {"Tools.cs": "// fake-uses: Logic Extra EditorWindow TestRunnerApi UIEditorThing Button\n"}),
    ("Tests", {"name": "Game.Tests", "includePlatforms": ["Editor"], "overrideReferences": True,
               "precompiledReferences": ["nunit.framework.dll"], "defineConstraints": ["UNITY_INCLUDE_TESTS"],
               "references": ["UnityEngine.TestRunner", "UnityEditor.TestRunner", "Game.Logic"]}, guid(0x205),
     {"LogicTests.cs": "// fake-uses: Test Logic TestRunnerApi UnityTest\n"}),
    ("PlayTests", {"name": "Game.PlayTests", "overrideReferences": True,
                   "precompiledReferences": ["nunit.framework.dll"], "defineConstraints": ["UNITY_INCLUDE_TESTS"],
                   "references": ["UnityEngine.TestRunner", "Game.Core"]}, guid(0x206),
     {"PlayTests.cs": "// fake-uses: Test UnityTest Health\n#if !UNITY_EDITOR\n"
                      "// fake-error CS1003: a test assembly in the player\n#endif\n"}),
    ("Desktop", {"name": "Game.Desktop", "excludePlatforms": ["Android"], "references": ["Game.Core"]}, guid(0x207),
     {"Desktop.cs": "// fake-uses: Health\n#if !UNITY_EDITOR\n"
                    "// fake-error CS1004: an assembly that excludes Android in the Android player\n#endif\n"}),
    ("PlayerOnly", {"name": "Game.PlayerOnly", "defineConstraints": ["!UNITY_EDITOR || FEATURE_Y"],
                    "references": ["Game.Core"]}, guid(0x208),
     {"Player.cs": "// fake-public: PlayerThing\n// fake-uses: Health\n#if UNITY_EDITOR\n"
                   "// fake-error CS1005: a player-only assembly in the Editor\n#endif\n"}),
    ("Optional", {"name": "Game.Optional", "defineConstraints": ["HAS_UGUI2"], "versionDefines": [
        {"name": "com.unity.ugui", "expression": "[2.0,3.0)", "define": "HAS_UGUI2"}]}, guid(0x209),
     {"Opt.cs": "// fake-public: Opt\n"}),
    ("Optional3", {"name": "Game.Optional3", "defineConstraints": ["HAS_UGUI3"], "versionDefines": [
        {"name": "com.unity.ugui", "expression": "3.0", "define": "HAS_UGUI3"}]}, guid(0x20a),
     {"Opt3.cs": "// fake-public: Opt3\n"}),
]
SETTINGS = """%YAML 1.1
%TAG !u! tag:unity3d.com,2011:
--- !u!129 &1
PlayerSettings:
  m_ObjectHideFlags: 0
  companyName: Lone Wolf
  productName: Test
  scriptingDefineSymbols:
    Android: WOLF_TEST
  additionalCompilerArguments: {}
  scriptingBackend:
    Android: 1
  apiCompatibilityLevel: 6
"""
FP_FILES = ("ProjectSettings/ProjectVersion.txt", "Packages/manifest.json", "Packages/packages-lock.json",
            "ProjectSettings/ProjectSettings.asset")


def pe(types):
    """A small file a PE reader takes for a whole DLL; its one section says which types it has."""
    payload = ("types: %s\n" % " ".join(types)).encode()
    head = bytearray(0x80)
    head[0:2] = b"MZ"
    head[0x3C:0x40] = (0x40).to_bytes(4, "little")
    head[0x40:0x44] = b"PE\0\0"
    head[0x46:0x48] = (1).to_bytes(2, "little")
    head[0x58 + 16:0x58 + 20] = len(payload).to_bytes(4, "little")
    head[0x58 + 20:0x58 + 24] = (0x80).to_bytes(4, "little")
    return bytes(head) + payload


def write(path, data):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "wb") as f:
        f.write(data.encode() if isinstance(data, str) else data)


def version(text, unity):
    m = re.match(r"^(\d+)(?:\.(\d+))?(?:\.(\d+))?(?:([abfpx])(\d+))?$", text)
    v = (int(m.group(1)), int(m.group(2) or 0), int(m.group(3) or 0))
    return v + ("xabfp".index(m.group(4) or "f"), int(m.group(5) or 0)) if unity else v


def met(expression, have, unity):
    e = expression.strip()
    if not e:
        return True
    v = version(have, unity)
    if e[0] not in "[(":
        return v >= version(e, unity)
    low, comma, high = e[1:-1].partition(",")
    if not comma:
        return v == version(low.strip(), unity)
    if low.strip() and not (v >= version(low.strip(), unity) if e[0] == "[" else v > version(low.strip(), unity)):
        return False
    if high.strip() and not (v <= version(high.strip(), unity) if e[-1] == "]" else v < version(high.strip(), unity)):
        return False
    return True


def project(root, packages):
    write(root + "/ProjectSettings/ProjectVersion.txt",
          "m_EditorVersion: %s\nm_EditorVersionWithRevision: %s (0123456789ab)\n" % (UNITY, UNITY))
    write(root + "/ProjectSettings/ProjectSettings.asset", SETTINGS)
    write(root + "/Packages/manifest.json", json.dumps({"dependencies": {p[0]: p[1] for p in packages}}, indent=2))
    write(root + "/Packages/packages-lock.json", json.dumps({"dependencies": {p[0]: {
        "version": p[1], "depth": 0, "source": "registry", "dependencies": {}} for p in packages}}, indent=2))
    for folder, d, g, files in PROJECT:
        name = (folder + ".asmref") if "reference" in d else (d["name"] + ".asmdef")
        write("%s/Assets/Game/%s/%s" % (root, folder, name), json.dumps(d, indent=4))
        write("%s/Assets/Game/%s/%s.meta" % (root, folder, name), "fileFormatVersion: 2\nguid: %s\n" % g)
        for f, text in files.items():
            write("%s/Assets/Game/%s/%s" % (root, folder, f), text)


def types_of(texts):
    return sorted(set(t for text in texts for m in re.finditer(r"// fake-public:(.*)", text)
                      for t in m.group(1).split()))


def compile_pass(root, data, p, ident, packages, player_define, odd, loose):
    """What Unity writes for one pass: the response files, the reference assemblies, then the inputdata."""
    dag = "Library/Bee/artifacts/%s.dag" % ident
    target = "Editor" if p == "E" else "Android"
    hashes = {k[0]: k[2] for k in packages}
    versions = {k[0]: k[1] for k in packages}
    plugins = ["Packages/%s/%s" % (k[0], rel) for k in packages for rel, _ in k[4]]
    asms = []
    for pname, _, _, defs, _ in packages:
        for d in defs:
            asms.append({"def": d, "name": d["name"], "guid": d["guid"], "package": True, "types": d["types"],
                         "asmdef": "Packages/%s/%s/%s.asmdef" % (pname, d["dir"], d["name"]),
                         "sources": ["Packages/%s/%s/%s.cs" % (pname, d["dir"], d["name"])]})
    added = {}
    for folder, d, g, files in PROJECT:
        if "reference" in d:
            added.setdefault(d["reference"], []).append((folder, files))
    for folder, d, g, files in PROJECT:
        if "reference" in d:
            continue
        parts = [(folder, files)] + added.get(d["name"], [])
        asms.append({"def": d, "name": d["name"], "guid": g, "package": False,
                     "types": types_of(t for _, fs in parts for t in fs.values()),
                     "asmdef": "Assets/Game/%s/%s.asmdef" % (folder, d["name"]),
                     "sources": sorted("Assets/Game/%s/%s" % (f, n) for f, fs in parts for n in fs)})
    if loose:
        asms.append({"def": {}, "name": "Assembly-CSharp", "guid": "", "package": False, "types": ["Loose"],
                     "asmdef": "", "sources": ["Assets/Loose.cs"]})
    chosen = []
    for a in asms:
        d = a["def"]
        include, exclude = d.get("includePlatforms", []), d.get("excludePlatforms", [])
        if (target not in include) if include else (target in exclude):
            continue
        a["editor_only"] = p == "E" and include == ["Editor"]
        if p == "E":
            base = HEAD + EDITOR + (ED_TAIL if a["editor_only"] else RT_TAIL)
        else:
            base = HEAD + ["ENABLE_IL2CPP"] + ([player_define] if player_define else []) + RT_TAIL
        extra = [v["define"] for v in d.get("versionDefines", []) if
                 (v["name"] == "Unity" and met(v["expression"], UNITY, True)) or
                 (v["name"] in versions and met(v["expression"], versions[v["name"]], False))]
        i = base.index("CSHARP_7_OR_LATER")
        a["defines"] = base[:i] + extra + base[i:]
        if all(any((x[1:] not in a["defines"]) if x.startswith("!") else (x in a["defines"])
                   for x in (y.strip() for y in c.split("||"))) for c in d.get("defineConstraints", [])):
            chosen.append(a)
    names = {a["name"] for a in chosen}
    by_guid = {a["guid"]: a["name"] for a in chosen}
    for a in chosen:
        d = a["def"]
        refs = []
        for r in d.get("references", []):
            n = by_guid.get(r[5:]) if r.startswith("GUID:") else (r if r in names else None)
            if n:
                refs.append(n)
        if not d.get("noEngineReferences") and a["name"] != "UnityEngine.UI" and a["name"] not in RUNNERS:
            refs += [n for n in (("UnityEngine.UI", "UnityEditor.UI") if p == "E" else ("UnityEngine.UI",))
                     if n in names and n != a["name"]]
        if a["editor_only"] and a["name"] not in RUNNERS:
            refs += [n for n in RUNNERS if n in names]
        a["refs"] = sorted(set(refs))
        engine = [] if d.get("noEngineReferences") else (ENGINE_E if p == "E" else ENGINE_P)
        bcl = MSCORLIB if a["editor_only"] else NETSTANDARD
        if d.get("overrideReferences"):
            mine = [x for x in plugins if x.rsplit("/", 1)[1] in d.get("precompiledReferences", [])]
        else:
            mine = plugins if p == "E" else []   # (the test framework's nunit: with UNITY_INCLUDE_TESTS only)
        a["prebuilt"] = ["%s/%s" % (data, x) for x in engine + [bcl]] + mine
        a["bcl"] = "%s/%s" % (data, os.path.dirname(bcl))

    def on_disk(x):
        if x.startswith("Packages/"):
            _, pname, rest = x.split("/", 2)
            return "Library/PackageCache/%s@%s/%s" % (pname, hashes[pname], rest)
        return x
    index = {a["name"]: i for i, a in enumerate(chosen)}
    entries = []
    for i, a in enumerate(chosen):
        name, d = a["name"], a["def"]
        lines = ["-target:library", '-out:"%s/%s.dll"' % (dag, name), '-refout:"%s/%s.ref.dll"' % (dag, name)]
        lines += ["-define:" + x for x in a["defines"]]
        lines += ['-r:"%s"' % x for x in sorted(on_disk(x) for x in a["prebuilt"])]
        lines += sorted('-r:"%s/%s.ref.dll"' % (dag, r) for r in a["refs"])
        lines += ['-analyzer:"%s/%s"' % (data, x) for x in sorted(ANALYZERS)]
        lines += ['"%s"' % on_disk(x) for x in a["sources"]]
        lines.append("-langversion:9.0")
        if d.get("allowUnsafeCode"):
            lines.append("/unsafe+")
        lines += ["/deterministic", "/optimize+", "/debug:portable", "/nologo", "/RuntimeMetadataVersion:v4.0.30319"]
        lines += OPTIONS + ["/utf8output", "/preferreduilang:en-US"]
        if a["package"]:
            lines.append("-warn:0")
        if odd in (name, "*"):
            lines.append("/features:not-in-fastcheck-model")
        lines.append('/additionalfile:"%s/%s.UnityAdditionalFile.txt"' % (dag, name))
        write("%s/%s/%s.rsp" % (root, dag, name), "\n".join(lines) + "\n")
        write("%s/%s/%s.rsp2" % (root, dag, name), ('/pathmap:"%s"=.\n' % root) if a["package"] else "")
        write("%s/%s/%s.UnityAdditionalFile.txt" % (root, dag, name), root)
        write("%s/%s/%s.ref.dll" % (root, dag, name), pe(a["types"]))
        write("%s/%s/%s.dll" % (root, dag, name), pe(a["types"]))
        entries.append({"Name": name, "SourceFiles": a["sources"], "Defines": a["defines"],
                        "PrebuiltReferences": a["prebuilt"], "References": sorted(index[r] for r in a["refs"]),
                        "AllowUnsafeCode": bool(d.get("allowUnsafeCode")), "RuleSet": "", "AnalyzerConfigPath": "",
                        "LanguageVersion": "9.0", "UseDeterministicCompilation": True,
                        "SuppressCompilerWarnings": a["package"],
                        "Analyzers": ["%s/%s" % (data, x) for x in ANALYZERS], "AdditionalFiles": [],
                        "Asmdef": a["asmdef"], "BclDirectories": [a["bcl"]], "CustomCompilerOptions": OPTIONS,
                        "DebugIndex": i, "SkipCodeGen": False, "Path": root})
        if not a["asmdef"]:
            del entries[-1]["Asmdef"]   # (as Unity writes a predefined assembly's)
    write("%s/Library/Bee/%s-inputdata.json" % (root, ident), json.dumps({
        CF: {"EditorContentsPath": data, "UnityVersion": UNITY, "Batchmode": True,
             "Packages": [{"Name": k[0], "ResolvedPath": "Library/PackageCache/%s@%s" % (k[0], k[2])}
                          for k in packages]},
        SC: {"Assemblies": entries, "OutputDirectory": "Library/ScriptAssemblies" if p == "E" else
             "Temp/WolfArenaPlayerScripts", "Debug": False, "BuildTarget": "Android", "Localization": "en-US"}},
        indent=1))


def main(argv):
    mode, root = argv[0], argv[1]
    if mode == "editor":
        for rel, types in EDITOR_DLLS.items():
            write(root + "/" + rel, pe(types))
        return
    packages = PACKAGES + ([EXTRA_PACKAGE] if "--extra-package" in argv else [])
    project(root, packages)    # (first: Unity's compile data is newer than what it was made from)
    if mode != "slot":
        return
    data = argv[2]
    odd = argv[argv.index("--odd-rsp") + 1] if "--odd-rsp" in argv else ""
    player_define = argv[argv.index("--player-define") + 1] if "--player-define" in argv else ""
    for pname, v, h, defs, plugins in packages:
        base = "%s/Library/PackageCache/%s@%s" % (root, pname, h)
        write(base + "/package.json", json.dumps({"name": pname, "version": v}))
        for d in defs:
            asmdef = {k: x for k, x in d.items() if k not in ("dir", "guid", "types")}
            write("%s/%s/%s.asmdef" % (base, d["dir"], d["name"]), json.dumps(asmdef, indent=4))
            write("%s/%s/%s.asmdef.meta" % (base, d["dir"], d["name"]), "fileFormatVersion: 2\nguid: %s\n" % d["guid"])
            write("%s/%s/%s.cs" % (base, d["dir"], d["name"]), "// fake-public: %s\n" % " ".join(d["types"]))
        for rel, types in plugins:
            write(base + "/" + rel, pe(types))
    loose = "--loose" in argv
    if loose:
        write(root + "/Assets/Loose.cs", "// fake-public: Loose\n")
    compile_pass(root, data, "E", "1300b0aE", packages, player_define, odd, loose)
    if "--no-player" not in argv:
        compile_pass(root, data, "P", "130e000P", packages, player_define, odd, loose)
        if "--old-player" in argv:   # (made before the slot's last mirror)
            old = max(os.stat(root + "/" + f).st_ctime for f in FP_FILES) - 100
            os.utime(root + "/Library/Bee/130e000P-inputdata.json", (old, old))


main(sys.argv[1:])
EOF

D="$T/editor/Data"
mkdir -p "$D/NetCoreRuntime/shared/Microsoft.NETCore.App/6.0.21" "$D/DotNetSdkRoslyn"
: > "$T/editor/Unity"
: > "$D/DotNetSdkRoslyn/csc.dll"
python3 "$T/gen.py" editor "$D"
cat > "$D/NetCoreRuntime/dotnet" << 'EOF'
#!/usr/bin/env python3
"""test_fastcheck's stand-in for the Unity Editor's .NET running its C# compiler:
  dotnet exec <roslyn>/csc.dll ... -out:<worker.dll> ... <worker.cs>       (builds fastcheck's worker)
  dotnet exec --runtimeconfig <rc> <worker.dll> <roslyn> <jobs> <threads> <temp>   (the worker: compiles)
The compiler reads markers in the scripts (test_fastcheck.sh says which)."""
import base64
import os
import re
import sys
import time


def log(text):
    if os.environ.get("FAKE_DOTNET_LOG"):
        with open(os.environ["FAKE_DOTNET_LOG"], "a") as f:
            f.write(text + "\n")


def pe(types):
    payload = ("types: %s\n" % " ".join(types)).encode()
    head = bytearray(0x80)
    head[0:2] = b"MZ"
    head[0x3C:0x40] = (0x40).to_bytes(4, "little")
    head[0x40:0x44] = b"PE\0\0"
    head[0x46:0x48] = (1).to_bytes(2, "little")
    head[0x58 + 16:0x58 + 20] = len(payload).to_bytes(4, "little")
    head[0x58 + 20:0x58 + 24] = (0x80).to_bytes(4, "little")
    return bytes(head) + payload


def types_of(path):
    with open(path, "rb") as f:
        m = re.search(rb"types:([^\n]*)", f.read()[0x80:])
    return set(m.group(1).decode().split()) if m else set()


def unquote(x):
    return x[1:-1] if len(x) > 1 and x[0] == x[-1] == '"' else x


def active(lines, defines):
    out, stack = [], []
    for n, line in enumerate(lines, 1):
        s = line.strip()
        m = re.match(r"^#if\s+(!?)\s*(\w+)$", s)
        if m:
            stack.append((m.group(2) in defines) != bool(m.group(1)))
        elif s == "#else":
            stack[-1] = not stack[-1]
        elif s == "#endif":
            stack.pop()
        elif all(stack):
            out.append((n, line))
    return out


def compile_job(cwd, args):
    rsp = [a[1:] for a in args if a.startswith("@")]
    if args[:2] != ["/nostdlib", "/noconfig"] or len(rsp) != 1:
        return 1, "error CS2007: the stand-in wants /nostdlib /noconfig @<response file>\n"
    with open(rsp[0], encoding="utf-8") as f:
        lines = f.read().splitlines()
    defines, refs, analyzers, sources, nowarn = set(), [], [], [], set()
    out = refout = extra = None
    warn0 = False
    for line in lines:
        if line.startswith("-define:"):
            defines.add(line[len("-define:"):])
        elif line.startswith("-r:"):
            refs.append(unquote(line[3:]))
        elif line.startswith("-analyzer:"):
            analyzers.append(unquote(line[len("-analyzer:"):]))
        elif line.startswith("-out:"):
            out = unquote(line[5:])
        elif line.startswith("-refout:"):
            refout = unquote(line[8:])
        elif line.startswith("/additionalfile:"):
            extra = unquote(line[len("/additionalfile:"):])
        elif line.startswith("/nowarn:"):
            nowarn.update(x.strip() for x in line[len("/nowarn:"):].split(","))
        elif line == "-warn:0":
            warn0 = True
        elif line.startswith('"'):
            sources.append(unquote(line))
    msgs, have = [], set()
    for r in refs + analyzers:
        path = os.path.join(cwd, r)
        if not os.path.isfile(path):
            msgs.append("error CS0006: Metadata file '%s' could not be found" % r)
        elif r in refs:
            have |= types_of(path)
    if not out or not refout or not extra or not os.path.isfile(extra):
        msgs.append("error CS2021: the stand-in wants -out, -refout and an existing /additionalfile")
    texts = {}
    for s in sources:
        if not os.path.isfile(os.path.join(cwd, s)):
            msgs.append("error CS2001: Source file '%s' could not be found." % s)
            continue
        with open(os.path.join(cwd, s), encoding="utf-8") as f:
            texts[s] = active(f.read().splitlines(), defines)
    own = set()
    for s, lines_in in texts.items():
        for n, line in lines_in:
            m = re.search(r"// fake-public:(.*)$", line)
            if m:
                own |= set(m.group(1).split())
    for s, lines_in in texts.items():
        for n, line in lines_in:
            col = line.find("//") + 1
            m = re.search(r"// fake-uses:(.*)$", line)
            for t in (m.group(1).split() if m else []):
                if t not in have and t not in own:
                    msgs.append("%s(%d,%d): error CS0246: The type or namespace name '%s' could not be found (are you "
                                "missing a using directive or an assembly reference?)" % (s, n, col, t))
            m = re.search(r"// fake-(error|warning) CS(\d+): (.*)$", line)
            if m and not (m.group(1) == "warning" and (warn0 or m.group(2) in nowarn)):
                msgs.append("%s(%d,%d): %s CS%s: %s" % (s, n, col, m.group(1), m.group(2), m.group(3)))
    failed = any(re.search(r"(^|: )error ", x) for x in msgs)
    if not failed:
        for path, types in ((out, ["Assembly"]), (refout, sorted(own))):
            with open(path, "wb") as f:
                f.write(pe(types))
    return (1 if failed else 0), "".join(x + "\n" for x in msgs)


def b64(text):
    return base64.b64encode(text.encode()).decode()


def main(argv):
    if argv[:1] != ["exec"]:
        return 2
    if argv[1] != "--runtimeconfig":
        outs = [a[5:] for a in argv if a.startswith("-out:")]
        if not argv[1].endswith("csc.dll") or len(outs) != 1 or not argv[-1].endswith(".cs") or \
                not os.path.isfile(argv[-1]):
            print("error: the stand-in builds the worker only")
            return 1
        with open(outs[0], "wb") as f:
            f.write(b"the stand-in's worker")
        log("build")
        return 0
    rc_file, dll, roslyn, jobs_file, threads, temp = argv[2:8]
    if not (os.path.isfile(rc_file) and os.path.isfile(dll) and os.path.isdir(roslyn) and os.path.isdir(temp)):
        sys.stderr.write("the worker's files are not there\n")
        return 1
    log("run %s %s" % (os.environ.get("TMPDIR", ""), os.environ.get("DOTNET_EnableDiagnostics", "")))
    if os.environ.get("FAKE_DOTNET_FAIL"):
        sys.stderr.write("the stand-in's worker crashed\n")
        return 134
    time.sleep(float(os.environ.get("FAKE_DOTNET_SLEEP") or 0))
    with open(jobs_file, encoding="utf-8") as f:
        jobs = [line.rstrip("\n").split("\t") for line in f if line.strip()]
    known = {j[0] for j in jobs}
    state, pending = {}, list(jobs)
    while pending:
        moved = False
        for j in list(pending):
            needs = [x for x in j[2].split(",") if x]
            if any(n in known and n not in state for n in needs):
                continue
            pending.remove(j)
            moved = True
            failed = [n for n in needs if state.get(n, 0) != 0]
            if failed:
                state[j[0]] = -1
                print("SKIP\t%s\t%s" % (j[0], ",".join(failed)))
                continue
            rc, text = compile_job(j[1], j[3].split("\x1f"))
            state[j[0]] = rc
            print("RESULT\t%s\t%d\t1\t1\t%s" % (j[0], rc, b64(text)))
        if not moved:
            print("FATAL\t" + b64("the jobs need each other"))
            return 3
    print("DONE\t1")
    return 0


sys.exit(main(sys.argv[1:]))
EOF
chmod +x "$D/NetCoreRuntime/dotnet"

# A slot set: <name> [gen.py options]: $T/slots-<name>/1, with an env.sh and a cache of its own.
make_slots() {
  local name="$1"; shift
  python3 "$T/gen.py" slot "$T/slots-$name/1" "$D" "$@"
  cat > "$T/env-$name.sh" << EOS
export UNITY_EDITOR="$T/editor/Unity"
export UNITY_CLI="$T/editor/unity-cli"
export UW_SLOT_DIR="$T/slots-$name"
export UW_SLOTS=1
export FASTCHECK_CACHE="$T/cache-$name"
EOS
}

P="$T/wt/LoneWolfArena/Unity"
A="$P/Assets/Game"
python3 "$T/gen.py" project "$P"
python3 "$T/gen.py" slot "$T/slots/1" "$D"
python3 "$T/gen.py" slot "$T/slots/2" "$D" --extra-package
cat > "$T/env.sh" << EOF
export UNITY_EDITOR="$T/editor/Unity"
export UNITY_CLI="$T/editor/unity-cli"
export UW_SLOT_DIR="$T/slots"
export UW_SLOTS=2
export FASTCHECK_CACHE="$T/cache"
EOF
ENVF="$T/env.sh"

# fastcheck with the env.sh in $ENVF: its output (stdout and stderr) in $out, its exit code in $rc.
fc() { out="$(UW_ENV="$ENVF" python3 "$FASTCHECK" "$@" 2>&1)"; rc=$?; }
has() { grep -qF -- "$1" <<< "$out"; }
lacks() { ! grep -qF -- "$1" <<< "$out"; }
lines_of() { grep -cF -- "$1" <<< "$out"; }
builds() { grep -c '^build' "$T/dotnet.log"; }
# (a run's files live in its cache's runs/ while it runs; nothing goes to the machine's temporary folder)
runs_left() { { find "$TMPDIR" -mindepth 1; find "$T" -maxdepth 3 -path "$T/cache*/runs/*"; } | grep -c .; }

# ------------------------------------------------------------------------------------------------ a clean run
touch "$T/before"
fc "$T/wt"
check "a clean project passes, cold (exit 0)" test "$rc" = 0
check "  it read the slots into its cache first" has "reading the slots' Libraries: the cache has nothing for this worktree"
check "  every slot" has "slot 2 read: 1300b0aE: 12 of 12 assemblies' response files are as fastcheck writes them"
check "  both of uwrun compile's passes by default: the Editor's, then the player's" \
  has "editor pass 8 assemblies, player pass 5 assemblies"
check "  13 compiled" has "fastcheck: 0 errors, 0 warnings, 13 assemblies, "
check "  the summary line is the last" grep -qE '^fastcheck: 0 errors, 0 warnings, 13 assemblies, [0-9]+\.[0-9] s$' <<< "$(tail -n 1 <<< "$out")"
check "  the compiler worker was built once" test "$(builds)" = 1
check "  the run's folder is gone" test "$(runs_left)" = 0
check "  the compiler's temporary files go to the run's folder in the cache; no diagnostics socket" \
  grep -qE "^run $T/cache/runs/run-[^/ ]+/tmp 0$" "$T/dotnet.log"
fc "$T/wt"
check "warm: exit 0, the slots not read again" test "$rc" = 0
check "  (no reading)" lacks "reading the slots"
check "  the worker not built again" test "$(builds)" = 1
check "  nothing written into the worktree it checks" test "$(find "$T/wt" -newer "$T/before" | grep -c .)" = 0
fc "$T/wt" --player
check "--player: the same, both passes (exit 0)" test "$rc" = 0 -a -n "$(grep -F '0 errors, 0 warnings, 13 assemblies' <<< "$out")"
fc "$T/wt" --editor-only
check "--editor-only: the Editor's pass alone (exit 0)" test "$rc" = 0
check "  every assembly but those whose constraints or platforms leave them out" \
  has "fastcheck: 0 errors, 0 warnings, 8 assemblies, "
check "  says the player's pass is not checked" has "uwrun compile's player pass is not checked"
fc "$T/wt" --player --editor-only
check "--player with --editor-only: usage (exit 2)" test "$rc" = 2
fc "$T/wt" --quiet
check "--quiet: the summary line alone" test "$(grep -c . <<< "$out")" = 1
json="$(UW_ENV="$ENVF" python3 "$FASTCHECK" "$T/wt" --json 2> /dev/null)"
check "--json: one JSON object with the counts" python3 -c '
import json, sys
d = json.loads(sys.argv[1])
assert d["errors"] == 0 and d["warnings"] == 0 and d["assemblies"] == 13 and d["exit"] == 0, d
assert d["diagnostics"] == [] and d["project"].endswith("LoneWolfArena/Unity"), d' "$json"
fc
check "no argument: usage (exit 2)" test "$rc" = 2
fc "$T/wt" --what
check "an unknown flag: usage (exit 2)" test "$rc" = 2
out="$(env -u UW_ENV python3 "$FASTCHECK" "$T/wt" 2>&1)"; rc=$?
check "no UW_ENV: exit 3, says how to run it" test "$rc" = 3 -a -n "$(grep -F 'UW_ENV is not set' <<< "$out")"
fc "$T"
check "no Unity project there: exit 3" test "$rc" = 3 -a -n "$(grep -F 'no Unity project in' <<< "$out")"

# ------------------------------------------------------------------------------------------- what it reports
printf '// the self-test'"'"'s broken script\n// fake-error CS0029: Cannot implicitly convert type '"'"'string'"'"' to '"'"'int'"'"'\n// fake-warning CS0219: The variable '"'"'unused'"'"' is assigned but its value is never used\n' > "$A/Logic/Broken.cs"
printf '// fake-warning CS0414: The field '"'"'X.y'"'"' is assigned but its value is never used\n' > "$A/Core/Warn.cs"
fc "$T/wt" --player
check "errors and warnings: exit 1" test "$rc" = 1
check "  an error as uwrun compile prints it" \
  has "Assets/Game/Logic/Broken.cs(2,1): error CS0029: Cannot implicitly convert type 'string' to 'int'"
check "  a warning" has "Assets/Game/Logic/Broken.cs(3,1): warning CS0219: The variable 'unused' is assigned but its value is never used"
check "  each line once over both passes" test "$(lines_of "Warn.cs(1,1): warning CS0414")" = 1 -a "$(lines_of "Broken.cs(2,1)")" = 1
check "  counted once" has "fastcheck: 1 errors, 2 warnings, 11 assemblies, "
check "  every message in uwrun compile's form" test "$(grep -cE '^[^ ].*\.cs\([0-9]+,[0-9]+\): (error|warning) [A-Z]+[0-9]+: ' <<< "$out")" = 3
check "  what needs the failed assembly is not compiled, as in Unity" \
  has "editor pass: 2 assemblies not compiled, as in Unity: they need Game.Logic, which failed (Game.Editor, Game.Tests)"
json="$(UW_ENV="$ENVF" python3 "$FASTCHECK" "$T/wt" --json 2> /dev/null)"
check "  --json has them" python3 -c '
import json, sys
d = json.loads(sys.argv[1])
assert d["errors"] == 1 and d["warnings"] == 2 and d["exit"] == 1, d
e = [x for x in d["diagnostics"] if x["severity"] == "error"][0]
assert (e["file"], e["line"], e["column"], e["code"], e["assembly"], e["pass"]) == (
    "Assets/Game/Logic/Broken.cs", 2, 1, "CS0029", "Game.Logic", "editor"), e' "$json"
rm "$A/Logic/Broken.cs" "$A/Core/Warn.cs"
fc "$T/wt" --player
check "removed scripts count at once (exit 0)" test "$rc" = 0

mkdir -p "$A/Logic/Sub/Deep" "$A/Logic/Samples~" "$A/Logic/.hidden"
printf '// fake-uses: Nowhere\n' > "$A/Logic/Sub/Deep/New.cs"
printf '// fake-error CS0103: a folder Unity ignores\n' > "$A/Logic/Samples~/Ignored.cs"
printf '// fake-error CS0103: a folder Unity ignores\n' > "$A/Logic/.hidden/Ignored.cs"
fc "$T/wt"
check "a new folder's script compiles at once (exit 1)" test "$rc" = 1
check "  in its assembly" has "Assets/Game/Logic/Sub/Deep/New.cs(1,1): error CS0246: The type or namespace name 'Nowhere' could not be found"
check "  folders Unity ignores (Samples~, .hidden) are left out" lacks "a folder Unity ignores"
rm -rf "$A/Logic/Sub"
fc "$T/wt"
check "a removed folder is gone at once (exit 0)" test "$rc" = 0
rm -rf "$A/Logic/Samples~" "$A/Logic/.hidden"

printf '// fake-public: Armor\n' > "$A/Core/Armor.cs"
printf '// fake-uses: Armor\n' > "$A/Logic/UsesArmor.cs"
fc "$T/wt" --player
check "an assembly compiles against the fresh output of the one it references, not the slot's (exit 0)" test "$rc" = 0
rm "$A/Core/Armor.cs"
fc "$T/wt"
check "  and sees a type go at once (exit 1)" test "$rc" = 1
check "  (CS0246)" has "Assets/Game/Logic/UsesArmor.cs(1,1): error CS0246: The type or namespace name 'Armor'"
rm "$A/Logic/UsesArmor.cs"

printf '// fake-uses: Button\n' > "$A/Net/UsesButton.cs"
printf '// fake-uses: Button UIEditorThing\n' > "$A/Desktop/UsesButton.cs"
fc "$T/wt"
check "noEngineReferences: no UnityEngine.UI from Unity (exit 1)" test "$rc" = 1
check "  (CS0246)" has "Assets/Game/Net/UsesButton.cs(1,1): error CS0246: The type or namespace name 'Button'"
check "  the others get UnityEngine.UI and, in the Editor, UnityEditor.UI" lacks "Desktop/UsesButton.cs"
rm "$A/Net/UsesButton.cs" "$A/Desktop/UsesButton.cs"

printf '// fake-uses: EditorWindow\n' > "$A/Logic/EditorApi.cs"
printf '// fake-warning CS0219: only the player compiles this\n' > "$A/PlayerOnly/Warn.cs"
fc "$T/wt" --editor-only
check "the Editor's pass: the Editor's references and defines (exit 0)" test "$rc" = 0
fc "$T/wt"
check "the player's pass: the player's references and defines (exit 1)" test "$rc" = 1
check "  (an Editor type in runtime code)" has "Assets/Game/Logic/EditorApi.cs(1,1): error CS0246: The type or namespace name 'EditorWindow'"
check "  and the assemblies only the player compiles" has "Assets/Game/PlayerOnly/Warn.cs(1,1): warning CS0219: only the player compiles this"
check "  (no Editor error: nothing said about the order of the passes)" lacks "come from the player pass alone"
printf '// fake-error CS0103: an error of the Editor pass\n' > "$A/Editor/EditorError.cs"
fc "$T/wt"
check "  with an Editor pass error too, the player's own errors are said to wait for uwrun's next run" \
  has "1 of the errors below come from the player pass alone: uwrun compile runs that pass only after an Editor pass without errors"
rm "$A/Logic/EditorApi.cs" "$A/PlayerOnly/Warn.cs" "$A/Editor/EditorError.cs"

printf '// fake-error CS0103: a script of an .asmref folder\n' > "$A/LogicExtra/Extra2.cs"
fc "$T/wt"
check "an .asmref folder's scripts compile in its assembly (exit 1)" test "$rc" = 1
check "  (its error)" has "Assets/Game/LogicExtra/Extra2.cs(1,1): error CS0103: a script of an .asmref folder"
rm "$A/LogicExtra/Extra2.cs"

printf '// fake-error CS0103: Optional compiles\n' > "$A/Optional/Bad.cs"
printf '// fake-error CS0103: Optional3 compiles\n' > "$A/Optional3/Bad.cs"
fc "$T/wt" --player
check "versionDefines on a package's version meet defineConstraints" has "Optional compiles"
check "  a version not met leaves the assembly out" lacks "Optional3 compiles"
check "  (one error, exit 1)" test "$rc" = 1 -a -n "$(grep -F 'fastcheck: 1 errors, 0 warnings' <<< "$out")"
rm "$A/Optional/Bad.cs" "$A/Optional3/Bad.cs"

# -------------------------------------------------------------------------------- Unity's assembly errors
# (Unity compiles no script while one of these is there: fastcheck compiles nothing either, and counts each line)
printf '// fake-error CS0103: compiled although an assembly definition is wrong\n' > "$A/Core/NotNow.cs"
mkdir -p "$A/Dup" "$A/Trailing" "$A/Comment" "$A/NoName" "$A/Two" "$A/Both" "$A/Array"
cp "$A/Desktop/Game.Desktop.asmdef" "$A/Dup/Game.Desktop.asmdef"
printf '{\n    "name": "Game.Trailing",\n    "references": [\n        "Game.Core",\n    ]\n}\n' > "$A/Trailing/Game.Trailing.asmdef"
printf '{\n    // a comment\n    "name": "Game.Comment"\n}\n' > "$A/Comment/Game.Comment.asmdef"
printf '{\n    "references": []\n}\n' > "$A/NoName/Game.NoName.asmdef"
printf '{"name": "Game.TwoA"}\n' > "$A/Two/Game.TwoA.asmdef"
printf '{"name": "Game.TwoB"}\n' > "$A/Two/Game.TwoB.asmdef"
printf '{"name": "Game.Both", "includePlatforms": ["Editor"], "excludePlatforms": ["Android"]}\n' > "$A/Both/Game.Both.asmdef"
printf '["Game.Array"]\n' > "$A/Array/Game.Array.asmdef"
for d in Dup Trailing Comment NoName Two Both Array; do printf '// fake-error CS0103: in %s\n' "$d" > "$A/$d/In.cs"; done
fc "$T/wt"
check "assembly definition errors: Unity's (exit 1)" test "$rc" = 1
check "  a name twice, for each file" has "Assembly with name 'Game.Desktop' already exists (Assets/Game/Dup/Game.Desktop.asmdef)"
check "  (both)" has "Assembly with name 'Game.Desktop' already exists (Assets/Game/Desktop/Game.Desktop.asmdef)"
check "  a trailing comma" has "JSON parse error: Invalid value. (Assets/Game/Trailing/Game.Trailing.asmdef)"
check "  a comment" has "JSON parse error: Missing a name for object member. (Assets/Game/Comment/Game.Comment.asmdef)"
check "  no name" has "Required property 'name' not set (Assets/Game/NoName/Game.NoName.asmdef)"
check "  two in a folder, for each file" has "Folder 'Assets/Game/Two/' contains multiple assembly definition files (Assets/Game/Two/Game.TwoA.asmdef)"
check "  (both)" has "Folder 'Assets/Game/Two/' contains multiple assembly definition files (Assets/Game/Two/Game.TwoB.asmdef)"
check "  both platform lists" has "Both 'excludePlatforms' and 'includePlatforms' are set. (Assets/Game/Both/Game.Both.asmdef)"
check "  no JSON object" has "JSON must represent an object type. (Assets/Game/Array/Game.Array.asmdef)"
check "  nothing compiled: no script's error shows" test "$(grep -c 'error CS' <<< "$out")" = 0
check "  (says so)" has "Unity compiles no script while an assembly definition has an error (the 9 below)"
check "  each counts" has "fastcheck: 9 errors, 0 warnings, 0 assemblies, "
json="$(UW_ENV="$ENVF" python3 "$FASTCHECK" "$T/wt" --json 2> /dev/null)"
check "  --json: each with its file" python3 -c '
import json, sys
d = json.loads(sys.argv[1])
assert d["errors"] == 9 and d["assemblies"] == 0 and d["exit"] == 1, d
r = [x for x in d["diagnostics"] if x["file"] == "Assets/Game/NoName/Game.NoName.asmdef"][0]
assert (r["code"], r["severity"], r["message"]) == ("asmdef", "error", "Required property \x27name\x27 not set"), r' "$json"
rm -rf "$A/Dup" "$A/Trailing" "$A/Comment" "$A/NoName" "$A/Two" "$A/Both" "$A/Array"

cp "$A/Core/Game.Core.asmdef" "$T/core.asmdef"
python3 -c '
import json, sys
d = json.load(open(sys.argv[1]))
d["references"] = ["Game.Logic"]
json.dump(d, open(sys.argv[1], "w"))' "$A/Core/Game.Core.asmdef"
fc "$T/wt"
check "a cycle is Unity's error (exit 1)" test "$rc" = 1
check "  Unity's words: the cycle's assemblies and every one that needs them" has "One or more cyclic dependencies detected between assemblies: Assets/Game/Core/Game.Core.asmdef, Assets/Game/Desktop/Game.Desktop.asmdef, Assets/Game/Editor/Game.Editor.asmdef, Assets/Game/Logic/Game.Logic.asmdef, Assets/Game/Net/Game.Net.asmdef, Assets/Game/PlayTests/Game.PlayTests.asmdef, Assets/Game/Tests/Game.Tests.asmdef"
check "  nothing compiled (no errors that are not there)" test "$(grep -c 'error CS' <<< "$out")" = 0
check "  one error" has "fastcheck: 1 errors, 0 warnings, 0 assemblies, "
cp "$T/core.asmdef" "$A/Core/Game.Core.asmdef"
cp "$A/Logic/Game.Logic.asmdef" "$T/logic.asmdef"
python3 -c '
import json, sys
d = json.load(open(sys.argv[1]))
d["references"] = ["Game.Core", "GUID:'"$(printf '%032x' 0x202)"'"]
json.dump(d, open(sys.argv[1], "w"))' "$A/Logic/Game.Logic.asmdef"
fc "$T/wt"
check "an assembly that references itself (here by GUID) is a cycle too (exit 1)" test "$rc" = 1
check "  with what needs it" has "One or more cyclic dependencies detected between assemblies: Assets/Game/Editor/Game.Editor.asmdef, Assets/Game/Logic/Game.Logic.asmdef, Assets/Game/Tests/Game.Tests.asmdef"
check "  nothing compiled" has "fastcheck: 1 errors, 0 warnings, 0 assemblies, "
cp "$T/logic.asmdef" "$A/Logic/Game.Logic.asmdef"
rm "$A/Core/NotNow.cs"

mkdir -p "$A/Logic/Gone" "$A/Logic/Empty"
printf '{"reference": "Game.Nowhere"}\n' > "$A/Logic/Gone/Gone.asmref"
printf '{"reference": ""}\n' > "$A/Logic/Empty/Empty.asmref"
printf '// fake-uses: Health\n// fake-error CS0103: compiled in Game.Logic\n' > "$A/Logic/Gone/InGone.cs"
printf '// fake-uses: Health\n// fake-warning CS0219: compiled in Game.Logic too\n' > "$A/Logic/Empty/InEmpty.cs"
fc "$T/wt"
check "an .asmref that names no assembly is not used, as Unity says (exit 1: its script's error)" test "$rc" = 1
check "  Unity's words" has "The Assembly Definition Reference file 'Assets/Game/Logic/Gone/Gone.asmref' will not be used. The reference to the Assembly Definition File with the name 'Game.Nowhere' could not be found."
check "  (no reference at all)" has "The Assembly Definition Reference file 'Assets/Game/Logic/Empty/Empty.asmref' will not be used. It does not contain a reference to an Assembly Definition File."
check "  its folder's scripts belong to the folder above (Game.Logic, with Game.Core)" has "Assets/Game/Logic/Gone/InGone.cs(2,1): error CS0103: compiled in Game.Logic"
check "  (both)" has "Assets/Game/Logic/Empty/InEmpty.cs(2,1): warning CS0219: compiled in Game.Logic too"
check "  (no other error)" has "fastcheck: 1 errors, 1 warnings, "
rm -rf "$A/Logic/Gone" "$A/Logic/Empty"

# -------------------------------------------------------------------------- the old kind of test assembly
mkdir -p "$A/OldTests"
printf '{"name": "Game.OldTests", "references": ["Game.Core"], "optionalUnityReferences": ["TestAssemblies"]}\n' > "$A/OldTests/Game.OldTests.asmdef"
printf '// fake-uses: Test UnityTest TestRunnerApi Health\n#if !UNITY_EDITOR\n// fake-error CS1006: a test assembly of the old kind in the player\n#endif\n#if !UNITY_INCLUDE_TESTS\n// fake-error CS1007: no UNITY_INCLUDE_TESTS\n#endif\n' > "$A/OldTests/OldTests.cs"
fc "$T/wt"
check "\"optionalUnityReferences\": [\"TestAssemblies\"]: a test assembly, nunit and the Test Runner (exit 0)" test "$rc" = 0
check "  in the Editor's pass only, as UNITY_INCLUDE_TESTS has it" has "editor pass 9 assemblies, player pass 5 assemblies"
rm -rf "$A/OldTests"

# ------------------------------------------------------------------------------- names Unity reads or skips
mkdir -p "$A/Logic/Thing.tmp" "$A/Logic/Dir (x)"
printf '// fake-error CS0103: a folder named *.tmp is compiled (Unity skips files *.tmp, not folders)\n' > "$A/Logic/Thing.tmp/InTmp.cs"
printf '// fake-error CS0103: in a path with parentheses\n' > "$A/Logic/Dir (x)/Paren.cs"
fc "$T/wt"
check "a folder named *.tmp: its scripts compile (exit 1)" has "Assets/Game/Logic/Thing.tmp/InTmp.cs(1,1): error CS0103: a folder named *.tmp is compiled"
json="$(UW_ENV="$ENVF" python3 "$FASTCHECK" "$T/wt" --json 2> /dev/null)"
check "--json: a path with parentheses keeps its file, line and column" python3 -c '
import json, sys
d = json.loads(sys.argv[1])
r = [x for x in d["diagnostics"] if "parentheses" in x["message"]][0]
assert (r["file"], r["line"], r["column"]) == ("Assets/Game/Logic/Dir (x)/Paren.cs", 1, 1), r' "$json"
rm -rf "$A/Logic/Thing.tmp" "$A/Logic/Dir (x)"

# ---------------------------------------------------------------------------------- what it cannot check
printf '// a script outside every assembly definition\n' > "$P/Assets/Loose.cs"
fc "$T/wt"
check "a script outside every .asmdef: not modelled (exit 3)" test "$rc" = 3
check "  says so" has "belong to no assembly definition"
rm "$P/Assets/Loose.cs"
mkdir -p "$P/Packages/com.local.thing"
fc "$T/wt"
check "an embedded package: not modelled (exit 3)" test "$rc" = 3 -a -n "$(grep -F 'packages embedded in Packages/' <<< "$out")"
rmdir "$P/Packages/com.local.thing"

mkdir -p "$A/Odd" "$A/Logic/Gone"
printf '{"name": "Game.Odd", "overrideReferences": true, "precompiledReferences": ["Other.dll"]}\n' > "$A/Odd/Game.Odd.asmdef"
printf '// fake-public: Odd\n' > "$A/Odd/Odd.cs"
printf '{"reference": "Game.Nowhere"}\n' > "$A/Logic/Gone/Gone.asmref"
printf '// fake-uses: Health\n' > "$A/Logic/Gone/InGone.cs"
fc "$T/wt"
check "a kind of assembly no slot compiled: exit 3" test "$rc" = 3
check "  the slots read again first" has "reading the slots' Libraries: the cache lacks a template for Assets/Game/Odd/Game.Odd.asmdef"
check "  then which and what to do" has "no template for Assets/Game/Odd/Game.Odd.asmdef (editor pass: runtime, with engine references, overrideReferences [Other.dll])"
check "  (uwrun compile)" has 'run `uwrun compile <worktree>` once'
check "  (the project read twice, around the slots' reading, with an .asmref that names no assembly: no Python error)" \
  lacks "Traceback"
rm -rf "$A/Odd" "$A/Logic/Gone"

cp "$P/Packages/manifest.json" "$T/manifest.json"
cp "$P/Packages/packages-lock.json" "$T/lock.json"
cp "$T/slots/2/Packages/manifest.json" "$T/slots/2/Packages/packages-lock.json" "$P/Packages/"
fc "$T/wt"
check "another lane's packages: the slot that has them serves (exit 0)" test "$rc" = 0
check "  (from the cache)" lacks "reading the slots"
python3 -c '
import json, sys
d = json.load(open(sys.argv[1]))
d["dependencies"]["com.unity.other"] = "9.9.9"
json.dump(d, open(sys.argv[1], "w"))' "$P/Packages/manifest.json"
fc "$T/wt"
check "packages no slot has: exit 3" test "$rc" = 3
check "  what differs, slot by slot" has "slot 1: not the same Packages/manifest.json and Packages/packages-lock.json; slot 2: not the same Packages/manifest.json"
check "  never guessed: uwrun compile" has 'fastcheck never guesses a package or settings change: run `uwrun compile <worktree>` once'
cp "$T/manifest.json" "$P/Packages/manifest.json"
cp "$T/lock.json" "$P/Packages/packages-lock.json"

cp "$P/ProjectSettings/ProjectSettings.asset" "$T/settings.asset"
sed -i 's/^  companyName: .*/  companyName: Another/' "$P/ProjectSettings/ProjectSettings.asset"
fc "$T/wt"
check "a setting that does not change compiling changes nothing (exit 0)" test "$rc" = 0
sed -i 's/WOLF_TEST/WOLF_TEST;FEATURE_Y/' "$P/ProjectSettings/ProjectSettings.asset"
fc "$T/wt"
check "compile settings no slot has: exit 3" test "$rc" = 3
check "  (says which)" has "slot 1: not the same compile settings (ProjectSettings/ProjectSettings.asset)"
cp "$T/settings.asset" "$P/ProjectSettings/ProjectSettings.asset"

# -------------------------------------------------------------------------------------- the player's data
make_slots noplayer --no-player
ENVF="$T/env-noplayer.sh"
fc "$T/wt"
check "no player data: exit 3 (the player's pass is part of the check)" test "$rc" = 3
check "  says why" has "no player pass: no slot's Library has Android player compile data fastcheck can use"
check "  after the Editor's pass" has "fastcheck: 0 errors, 0 warnings, 8 assemblies, "
fc "$T/wt" --player
check "  --player: the same (exit 3)" test "$rc" = 3
fc "$T/wt" --editor-only
check "  --editor-only: the Editor's pass alone, exit 0" test "$rc" = 0
make_slots oldplayer --old-player
ENVF="$T/env-oldplayer.sh"
fc "$T/wt" --player
check "player data older than the slot's last mirror, of the same state: used (exit 0)" test "$rc" = 0 -a -n "$(grep -F '13 assemblies' <<< "$out")"
make_slots otherplayer --old-player --player-define FEATURE_OTHER
ENVF="$T/env-otherplayer.sh"
fc "$T/wt" --player
check "  of another state of the project: not used (exit 3)" test "$rc" = 3
check "  (says which define)" has "its player compile data (130e000P) is from another state of the project (defines FEATURE_OTHER)"

# ------------------------------------------------------------------------------------- reading a slot safely
make_slots hook
ENVF="$T/env-hook.sh"
cp "$T/slots-hook/1/Library/Bee/artifacts/1300b0aE.dag/UnityEngine.UI.ref.dll" "$T/ui.ref.dll"
# (runs while fastcheck reads the slot: attempt 0 finds a reference assembly half written, attempt 1 its
# compile data rewritten after it was read, attempt 2 the slot as it is)
export HOOK_LOG="$T/hook.log" HOOK_SAVED="$T/ui.ref.dll"
export FASTCHECK_TEST_HOOK='d="$1/Library/Bee"; echo "$2" >> "$HOOK_LOG"
case "$2" in
  0) head -c 100 "$HOOK_SAVED" > "$d/half" && mv "$d/half" "$d/artifacts/1300b0aE.dag/UnityEngine.UI.ref.dll" ;;
  1) cp "$HOOK_SAVED" "$d/artifacts/1300b0aE.dag/UnityEngine.UI.ref.dll"; touch "$d/1300b0aE-inputdata.json" ;;
esac'
fc "$T/wt"
unset FASTCHECK_TEST_HOOK
check "a slot file half written or changed while it is read is read again (exit 0)" test "$rc" = 0
check "  three reads" test "$(tr '\n' ' ' < "$T/hook.log")" = "0 1 2 "
check "  the cache has the whole file" cmp -s "$T/ui.ref.dll" "$T/cache-hook/current/$(ls "$T/cache-hook/current")/E/UnityEngine.UI.ref.dll"

make_slots loose --loose
ENVF="$T/env-loose.sh"
fc "$T/wt" --refresh
check "a slot whose project has a script outside every .asmdef (Assembly-CSharp: no \"Asmdef\" in Unity's data) is read (exit 0)" test "$rc" = 0
check "  (read)" has "slot 1 read: 1300b0aE: 13 of 13 assemblies' response files are as fastcheck writes them"
check "  (no Python error)" lacks "Traceback"

python3 "$T/gen.py" slot "$T/slots-bad/1" "$D"
python3 "$T/gen.py" slot "$T/slots-bad/2" "$D"
python3 - "$T/slots-bad/1/Library/Bee/1300b0aE-inputdata.json" << 'EOS'
import json, sys
d = json.load(open(sys.argv[1]))
d["ScriptCompilationBuildProgram.Data.ScriptCompilationData"]["Assemblies"].append(5)
json.dump(d, open(sys.argv[1], "w"))
EOS
sed -e "s|$T/slots|$T/slots-bad|; s|$T/cache|$T/cache-bad|" "$T/env.sh" > "$T/env-bad.sh"
ENVF="$T/env-bad.sh"
fc "$T/wt"
check "a slot whose compile data fastcheck cannot read does not stop the run: the other slot serves (exit 0)" test "$rc" = 0
check "  says which and why" has "slot 1 not read: its compile data is not what fastcheck reads (AttributeError"
check "  (the other)" has "slot 2 read: 1300b0aE"
check "  (no Python error)" lacks "Traceback"

make_slots odd --odd-rsp Game.Logic
ENVF="$T/env-odd.sh"
fc "$T/wt" --player
check "a response file that is not as fastcheck writes it is not used" \
  has "1300b0aE: 11 of 12 assemblies' response files are as fastcheck writes them; not used (older than the compile data, or not modelled): Game.Logic"
check "  the others are (exit 0)" test "$rc" = 0
make_slots allodd --odd-rsp '*'
ENVF="$T/env-allodd.sh"
fc "$T/wt"
check "no response file as fastcheck writes it: the slot is not used (exit 3)" test "$rc" = 3
check "  says fastcheck needs an update" has "slot 1: none of its editor response files is what fastcheck's model gives (12 differ): fastcheck needs an update for this Unity"

# ----------------------------------------------------------------------------------------- the machine
ENVF="$T/env.sh"
export FASTCHECK_JOBS=1
(FAKE_DOTNET_SLEEP=2 UW_ENV="$ENVF" python3 "$FASTCHECK" "$T/wt" > "$T/first.txt" 2>&1) &
FIRST=$!
sleep 0.7
fc "$T/wt"
wait "$FIRST"; first_rc=$?
FIRST=""
unset FASTCHECK_JOBS
check "FASTCHECK_JOBS: a run waits while the machine's limit of runs compile" \
  test -n "$(cat "$T/first.txt" <(printf '%s\n' "$out") | grep -F 'waiting: 1 fastcheck run(s) already compile on this machine')"
check "  both pass" test "$rc" = 0 -a "$first_rc" = 0
export FAKE_DOTNET_FAIL=1
fc "$T/wt"
unset FAKE_DOTNET_FAIL
check "a compiler worker that fails: exit 3, says so" test "$rc" = 3 -a -n "$(grep -F "fastcheck's compiler worker failed" <<< "$out")"
check "no run's folder is left" test "$(runs_left)" = 0

if [ "$FAILS" = 0 ]; then
  echo "test_fastcheck: OK"
  exit 0
fi
echo "test_fastcheck: $FAILS check(s) FAILED"
exit 1
