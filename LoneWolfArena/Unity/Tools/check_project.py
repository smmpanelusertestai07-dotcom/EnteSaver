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
- No BuildKeys.Release.cs* in any folder of the project (Scripts/App/BuildKeys.Release.cs, its .meta, a copy
  beside an APK or in Logs/): the release build's generated keys file exists only inside a build slot, never
  in a worktree or in git (PLAN 2.11; .gitignore ignores the name in every folder).
- Every mktemp in the project's shell scripts handles its failure on the same line (`T="$(mktemp -d)" ||
  exit 3`): with a failed mktemp (a full disk, a TMPDIR that is not there) "$T/bin/python3" is the
  machine's own /bin/python3, and the lanes run as root.
- Core/BuildInfo.cs's Version, VersionCode and ReleasePackage are the Godot game's in the same worktree
  (project.godot config/version; every export preset's version/name, version/code and package/unique_name
  in export_presets.cfg; scripts/server_api.gd VERSION_CODE), as tests/server_unit.gd checks the Godot side:
  a pin that moves them fails here until BuildInfo.cs follows (Tools/ported_from/core.txt). A Unity folder
  without the Godot game around it (no ../project.godot) skips this.
- Every row of Tools/port_map.tsv (the port meter's verdicts) names a function of the Godot game in the same worktree
  (../scripts, ../autoload), once: the meter looks a verdict up by the function's name, so a row that names a
  signal, a variable or a function since renamed counts for nothing. A Godot change that renames or drops one
  changes its row too. Skipped without ../project.godot.
- The culture rule (PLAN 2.9) over Assets/WolfArena/Scripts/** (the Godot game reads and writes 1.5 in every
  language, cases letters by its own rules and compares and sorts strings by code point; C# follows the phone's
  language unless told otherwise): no float / double / decimal Parse or TryParse (or Convert.ToDouble, ToSingle,
  ToDecimal) without CultureInfo.InvariantCulture; no string.Format or AppendFormat without
  CultureInfo.InvariantCulture first; no ToUpper / ToLower but GStr's (Godot's own tables: ToUpperInvariant,
  ToLowerInvariant and ToUpper(CultureInfo.InvariantCulture) use .NET's, which differ); strings compared,
  sorted and searched only ordinally: string.Compare, CompareTo, Sort, OrderBy / ThenBy and StartsWith / EndsWith /
  IndexOf / LastIndexOf on strings without an ordinal comparer, the culture comparers (StringComparer.CurrentCulture
  or InvariantCulture, StringComparison.CurrentCulture or InvariantCulture, Comparer<string>.Default, CompareInfo)
  and a SortedDictionary / SortedList / SortedSet of strings without StringComparer.Ordinal. Line-based: it reads
  only code (comments and the inside of string literals are blanked) and knows a string by what the same file
  declares (string, string[], List<string>, Dictionary<string, ...>, a method that returns one), so it misses
  some; numbers' ToString and $"{x}" are left to the de-DE test run and the IL2CPP golden runner (PLAN 3.6).
  A line that really means a culture carries `// culture-ok: <why>` (each one is reviewed at the merge).
- No element of a char[] is changed in place (r[i]++, r[i] += 1, ref r[i]) in Assets/WolfArena/Scripts/**: on the phone
  other elements may then be read before the change is stored (char_in_place_problems tells why; no test on this machine
  can see it).
- No text of the C# under Assets/WolfArena (Scripts and Tests) holds half a character, "\\ud800" without its other half:
  the phone's build stores another sign in its place (half_character_problems; no test on this machine can see it).
- ProjectSettings: companyName "Wolf Arena", no Unity Cloud project or organization id, every Unity
  service and data opt-in off; the Android saves in internal storage (AndroidPreferredDataLocation 2,
  ForceInternal, as the Godot game's user://; ForceSDCardPermission 0, write access internal); no
  keystore or alias in Unity, and no C# under Assets that gives Unity one (Tools/build_apk.sh signs a
  release APK with apksigner: Unity would write the password into the build slot in plain text).
- The release build's hardening (the sp-secure lane; release_settings_problems, json_types_problems,
  manifest_value_problems, url_problems, hardening_problems): ProjectSettings keep downloads over HTTP not allowed
  (insecureHttpOption 0), Strip Engine Code on, Android on IL2CPP, IL2CPP's stack traces without file names and
  line numbers (no il2cppStacktraceInformation Android 1: source paths in the APK) and its C++ configuration not
  Debug (no il2cppCompilerConfiguration Android 0; Unity's values: Debug 0, Release 1, Master 2; a fast test APK sets
  Debug for its build only); every class a runtime script reads with
  JsonUtility.FromJson<T> has a preserve="all" line in a link.xml under Assets (a release build strips at the
  level High: the linker cannot see what JsonUtility fills by name), and every link.xml parses; no XML or C# under
  Assets (tests aside) sets android:debuggable, android:allowBackup or android:usesCleartextTraffic to true,
  permits cleartext in a network security config or trusts a certificate authority a user installed; every
  http:// or ws:// address in Assets/WolfArena/Scripts is this machine's (127.0.0.1, localhost, [::1]: the tests'
  servers) or an XML namespace, so the game talks to its servers over HTTPS and WSS only; and the hardening's own
  files are there (SecurityManifestSetup.cs, ReleaseHardening.cs, BuildTools calling ReleaseHardening.Prepare).
- THE ONE RELEASE SWITCH (sp-release; release_switch_problems, release_table_problems): ServerConfig.LiveWrites is
  exactly `#if WA_LIVE_WRITES` true, else false; BuildInfo.LiveWritesDefine names that define, and nothing else sets
  it (no ProjectSettings define or compiler argument, no .rsp file or asmdef under Assets naming it, no #define, no
  string of the runtime code but BuildInfo's, no dotnet project but Dotnet/WolfArena.ReleaseBuild.Tests, which must
  be there): only BuildTools' release mode does, for the one release build, and BuildTools calls ReleaseMode.Decide,
  Apply, WithDefines and Restore; the project holds the test app (applicationIdentifier Android
  com.lonewolf.arena.unity, AndroidBundleVersionCode above BuildInfo.TestCodeBase); BuildInfo.GodotReleases ends with
  the Godot game's export presets' version/name and version/code (a release's versionCode goes above it; skipped
  without ../project.godot).
- THE LIVE-TEST BUILD (sp-release; live_test_switch_problems): ServerConfig.LiveTest is exactly `#if WA_LIVE_TEST`
  true, else false; BuildInfo.LiveTestDefine names that define, and nothing else sets it (the same places as the
  live-writes define: no ProjectSettings define, no .rsp file or asmdef under Assets naming it, no #define, no string
  of the runtime code but BuildInfo's, no dotnet project but Dotnet/WolfArena.LiveTestBuild.Tests, which must be
  there): only the release mode does, for the one build Tools/build_apk.sh --live-test asks for. Nor is the text with
  that build's test accounts (LiveTestAccounts.*, BuildInfo.LiveTestAccountsResource) anywhere under Assets: the
  release mode writes it for that one build and takes it away after.
- THE TEST-WORLD BUILD (test_world_switch_problems): the same for its define WA_TEST_WORLD (BuildInfo.TestWorldDefine,
  Dotnet/WolfArena.TestWorldBuild.Tests, Tools/build_apk.sh --test-world), which has two switches, one for each side that
  never sees the other: ServerConfig.TestWorld and RelayConfig.TestWorld; and the text with its world's address
  (TestWorldAddress.*, BuildInfo.TestWorldResource: a secret) is never anywhere under Assets. Its second kind, with money
  (test_money_switch_problems): the same for the define beside it, WA_TEST_WORLD_MONEY (BuildInfo.TestWorldMoneyDefine,
  ServerConfig.TestWorldMoney, Dotnet/WolfArena.TestWorldMoneyBuild.Tests, which alone sets both), and TestWorldBuild.cs
  refuses to compile with it alone.
- THE NAME OF THE GRIEVANCE OFFICER (officers_name_problems): a person's, and the repository is public. The text with it
  (LegalOfficer.*, Login.OFFICER_RESOURCE), which a release alone carries, is never anywhere under Assets.
- Packages: only from Unity (built in, or the registry https://packages.unity.com): no scopedRegistries,
  every manifest dependency a plain version (no git URL, file: path or tarball), every packages-lock.json
  entry built in or from that registry; no Unity service, analytics, cloud or AI package at any depth
  (FORBIDDEN_PREFIXES, as ProjectSetup's lists); every package but the engine's own modules named in
  Assets/WolfArena/Licences.txt.
Exit code 0: all good; 1: problems (each printed as one line).
"""
import bisect
import collections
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
RELEASE_KEYS = "BuildKeys.Release.cs"
# A shell script's mktemp call ($(mktemp ...), `mktemp ...` or a mktemp command) and what follows it on its line
# (the failure must be handled there: `|| exit`).
MKTEMP = re.compile(r"(?:\$\(|`|^)\s*mktemp\b(.*)$")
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
    """The release build's keys file (its .meta, a copy) in any folder of the project, the ones git ignores
    (Logs/, Library/, Builds/) too: never outside a build slot."""
    found = []
    for base, dirs, files in os.walk(root):
        dirs.sort()
        found += sorted(os.path.join(base, n) for n in files + dirs if n.startswith(RELEASE_KEYS))
    return ["%s: the release build's keys file never sits in a worktree or in git (uwrun writes it only into its "
            "build slot, from Tools/build_apk.sh --release's pipe): delete it" % os.path.relpath(p, root) for p in found]


# The release build's hardening (the sp-secure lane).
JSON_FROM = re.compile(r"\bJsonUtility\s*\.\s*FromJson\s*<\s*([A-Za-z_][\w.]*)\s*>")
# A manifest or network security config value that undoes the hardening, as XML or as a C# string ("...\"true\"").
MANIFEST_BANS = [
    (re.compile(r'\bandroid:debuggable\s*=\s*\\?"true'), "android:debuggable=\"true\" (another app could read the game's memory and files)"),
    (re.compile(r'\bandroid:allowBackup\s*=\s*\\?"true'), "android:allowBackup=\"true\" (the account key and the save in a backup)"),
    (re.compile(r'\bandroid:usesCleartextTraffic\s*=\s*\\?"true'), "android:usesCleartextTraffic=\"true\" (traffic without TLS)"),
    (re.compile(r'\bcleartextTrafficPermitted\s*=\s*\\?"true'), "cleartextTrafficPermitted=\"true\" (traffic without TLS)"),
    (re.compile(r'<certificates\s+src\s*=\s*\\?"user'), "<certificates src=\"user\"> (a certificate authority the user installed)"),
]
QUOTED_URL = re.compile(r'"(?:http|ws)://([^"]*)"')
LOCAL_HOSTS = ("127.0.0.1", "localhost", "[::1]")
XML_NAMESPACES = ("schemas.android.com/", "www.w3.org/")


def platform_value(text, key, platform="Android"):
    """A ProjectSettings.asset per-platform map's value for `platform` ("key:\n    Android: 1" or "key: {Android: 1}"):
    the value as text, or None when the map does not name the platform (Unity's default)."""
    m = re.search(r"^([ \t]*)%s:[ \t]*(\{[^}\n]*\})?[ \t]*$" % re.escape(key), text, re.M)
    if m is None:
        return None
    if m.group(2) is not None:
        inline = re.search(r"(?:^|[{,\s])%s:\s*([^,}\s]+)" % re.escape(platform), m.group(2)[1:-1])
        return inline.group(1) if inline else None
    indent = len(m.group(1))
    for line in text[m.end():].split("\n")[1:]:
        if not line.strip():
            continue
        if len(line) - len(line.lstrip()) <= indent:
            break
        entry = re.match(r"\s*%s:\s*(\S+)\s*$" % re.escape(platform), line)
        if entry:
            return entry.group(1)
    return None


def release_settings_problems(text):
    """ProjectSettings.asset's settings every APK has for the release build's hardening (ProjectSetup sets them)."""
    out = []
    if not re.search(r"^\s*insecureHttpOption: 0\s*$", text, re.M):
        out.append("ProjectSettings: insecureHttpOption must be 0 (downloads over HTTP not allowed: the game talks to its "
                   "servers over HTTPS only; ProjectSetup.ApplyPlayer and `uwrun setup`)")
    if not re.search(r"^\s*stripEngineCode: 1\s*$", text, re.M):
        out.append("ProjectSettings: stripEngineCode must be 1 (Strip Engine Code: ProjectSetup.ApplyPlayer and `uwrun setup`)")
    if platform_value(text, "scriptingBackend") != "1":
        out.append("ProjectSettings: scriptingBackend must be IL2CPP for Android (Android: 1; ProjectSetup.ApplyPlayer)")
    if platform_value(text, "il2cppStacktraceInformation") == "1":
        out.append("ProjectSettings: il2cppStacktraceInformation must not be Android: 1 (file names and line numbers put the "
                   "source paths into the APK; a release build is MethodOnly: ReleaseHardening)")
    # Unity's Il2CppCompilerConfiguration: Debug = 0, Release = 1 (Unity's default: the map names no Android), Master = 2.
    if platform_value(text, "il2cppCompilerConfiguration") == "0":
        out.append("ProjectSettings: il2cppCompilerConfiguration must not be Android: 0 (Debug: no C++ optimisation; a fast "
                   "test APK sets it for its build only, BuildTools.PrepareFast; a release build is Master: ReleaseHardening)")
    return out


def json_types_problems(root):
    """Every class a runtime script (Assets/WolfArena/Scripts, the Editor's aside) reads with JsonUtility.FromJson<T>
    has a preserve="all" line in a link.xml under Assets; every link.xml there parses."""
    out = []
    kept = set()
    assets = os.path.join(root, "Assets")
    for base, dirs, files in walk(assets):
        dirs.sort()
        for name in sorted(files):
            if name != "link.xml":
                continue
            path = os.path.join(base, name)
            try:
                tree = ET.parse(path)
            except (OSError, ET.ParseError) as error:
                out.append("%s: not valid XML: %s" % (os.path.relpath(path, root), error))
                continue
            for t in tree.getroot().iter("type"):
                if t.get("preserve") == "all":
                    kept.add(re.split(r"[./]", t.get("fullname", ""))[-1])
    scripts = os.path.join(assets, "WolfArena", "Scripts")
    for base, dirs, files in walk(scripts):
        dirs.sort()
        if os.path.relpath(base, scripts).split(os.sep)[0] == "Editor":
            continue
        for name in sorted(files):
            if not name.endswith(".cs"):
                continue
            path = os.path.join(base, name)
            with open(path, encoding="utf-8-sig", errors="replace") as f:
                code = blank_csharp(f.read())
            for m in JSON_FROM.finditer(code):
                simple = m.group(1).split(".")[-1]
                if simple not in kept:
                    out.append("%s:%d: JsonUtility.FromJson<%s>: %s has no preserve=\"all\" line in a link.xml (a release "
                               "build strips at the level High, and the linker cannot see what JsonUtility fills by name: "
                               "add it to Assets/WolfArena/link.xml, a nested class as Outer/Inner)"
                               % (os.path.relpath(path, root), code.count("\n", 0, m.start()) + 1, m.group(1), simple))
    return out


def manifest_value_problems(root):
    """No XML or C# under Assets (the tests' data and comments aside) sets a manifest or network security config value
    that undoes the hardening (MANIFEST_BANS)."""
    out = []
    assets = os.path.join(root, "Assets")
    for base, dirs, files in walk(assets):
        dirs.sort()
        if "Tests" in os.path.relpath(base, assets).split(os.sep):
            continue
        for name in sorted(files):
            if not name.endswith((".xml", ".cs")):
                continue
            path = os.path.join(base, name)
            with open(path, encoding="utf-8-sig", errors="replace") as f:
                text = f.read()
            if name.endswith(".xml"):
                # (an XML comment says what it likes: its line breaks stay, so the line numbers do)
                text = re.sub(r"<!--.*?-->", lambda m: "\n" * m.group().count("\n"), text, flags=re.S)
            for number, line in enumerate(text.split("\n"), 1):
                if name.endswith(".cs") and line.lstrip().startswith(("//", "*", "/*")):
                    continue
                for rule, why in MANIFEST_BANS:
                    if rule.search(line):
                        out.append("%s:%d: %s" % (os.path.relpath(path, root), number, why))
    return out


def url_problems(root):
    """Every quoted http:// or ws:// address in Assets/WolfArena/Scripts (comments aside) is this machine's or an XML
    namespace (or the scheme alone, which a URL check compares with): the game's servers over HTTPS and WSS only."""
    out = []
    for base, dirs, files in walk(os.path.join(root, "Assets", "WolfArena", "Scripts")):
        dirs.sort()
        for name in sorted(files):
            if not name.endswith(".cs"):
                continue
            path = os.path.join(base, name)
            with open(path, encoding="utf-8-sig", errors="replace") as f:
                for number, line in enumerate(f, 1):
                    if line.lstrip().startswith(("//", "*", "/*")):
                        continue
                    for m in QUOTED_URL.finditer(line):
                        rest = m.group(1)
                        if rest == "" or rest.startswith(LOCAL_HOSTS) or rest.startswith(XML_NAMESPACES):
                            continue
                        out.append("%s:%d: %s: the game talks to its servers over https:// and wss:// only (plain "
                                   "http:// and ws:// only to this machine, for the tests)"
                                   % (os.path.relpath(path, root), number, m.group(0)))
    return out


def hardening_problems(root):
    """The release build's hardening is there: its two Editor files, and BuildTools calling it."""
    out = []
    editor = os.path.join(root, "Assets", "WolfArena", "Scripts", "Editor")
    for name in ("SecurityManifestSetup.cs", "ReleaseHardening.cs"):
        if not os.path.isfile(os.path.join(editor, name)):
            out.append("Assets/WolfArena/Scripts/Editor/%s is missing (the release build's hardening, the sp-secure lane)" % name)
    tools = os.path.join(editor, "BuildTools.cs")
    if os.path.isfile(tools):
        with open(tools, encoding="utf-8-sig", errors="replace") as f:
            if "ReleaseHardening.Prepare(" not in blank_csharp(f.read()):
                out.append("Assets/WolfArena/Scripts/Editor/BuildTools.cs: no build calls ReleaseHardening.Prepare (every "
                           "release build is hardened)")
    return out


# THE ONE RELEASE SWITCH (sp-release; Tools/AGENTS.txt: RELEASE BUILD): ServerConfig.LiveWrites is true only where the
# define BuildInfo.LiveWritesDefine is set, and only BuildTools' release mode (ReleaseMode) sets it, for the one
# release build; the project always holds the test app.
LIVE_WRITES_DEFINE = "WA_LIVE_WRITES"
SERVER_CONFIG = os.path.join("Assets", "WolfArena", "Scripts", "Server", "ServerConfig.cs")
LIVE_WRITES_SWITCH = re.compile(r"^#if WA_LIVE_WRITES[ \t]*\n[ \t]*public const bool LiveWrites = true;[ \t]*\n#else[ \t]*\n"
                                r"[ \t]*public const bool LiveWrites = false;[ \t]*\n#endif[ \t]*$", re.M)
LIVE_WRITES_TESTS = os.path.join("Dotnet", "WolfArena.ReleaseBuild.Tests", "WolfArena.ReleaseBuild.Tests.csproj")
TEST_PACKAGE = "com.lonewolf.arena.unity"


def release_switch_problems(root):
    """The live-writes define is ServerConfig's one switch and set only by the release mode; BuildTools stamps every
    build through ReleaseMode; the project holds the test app (its package, a test build's versionCode)."""
    out = []

    def read(rel_path):
        try:
            with open(os.path.join(root, rel_path), encoding="utf-8-sig", errors="replace") as f:
                return f.read()
        except OSError:
            return None

    config = read(SERVER_CONFIG)
    if config is not None:
        if LIVE_WRITES_SWITCH.search(config) is None or len(re.findall(r"\bLiveWrites\s*=", config)) != 2:
            out.append("%s: ServerConfig.LiveWrites must be exactly `#if %s` / `public const bool LiveWrites = true;` / "
                       "`#else` / `public const bool LiveWrites = false;` / `#endif` (only the release build writes to "
                       "the live server: ReleaseMode)" % (SERVER_CONFIG, LIVE_WRITES_DEFINE))
    info = read(BUILD_INFO)
    if info is not None:
        if not re.search(r'\bconst\s+string\s+LiveWritesDefine\s*=\s*"%s"\s*;' % LIVE_WRITES_DEFINE, info):
            out.append('%s: no `const string LiveWritesDefine = "%s"` (the define ReleaseMode sets and ServerConfig reads)'
                       % (BUILD_INFO, LIVE_WRITES_DEFINE))
    tools = read(os.path.join("Assets", "WolfArena", "Scripts", "Editor", "BuildTools.cs"))
    if tools is not None:
        code = blank_csharp(tools)
        for call in ("ReleaseMode.Decide(", "ReleaseMode.Apply(", "ReleaseMode.WithDefines(", "ReleaseMode.Restore("):
            if call not in code:
                out.append("Assets/WolfArena/Scripts/Editor/BuildTools.cs: no %s (every build's package, version and "
                           "live-writes define come from the release mode)" % call[:-1])
    # (where a define could be set: the project's settings, a compiler response file, an assembly's version defines,
    # a #define; a define name in the runtime code's strings; the dotnet projects but the release's own tests)
    settings = read(os.path.join("ProjectSettings", "ProjectSettings.asset"))
    if settings is not None:
        if LIVE_WRITES_DEFINE in settings:
            out.append("ProjectSettings/ProjectSettings.asset: holds %s (a project's defines never do: only the release "
                       "mode sets it, for the one release build)" % LIVE_WRITES_DEFINE)
        package = platform_value(settings, "applicationIdentifier")
        if package is not None and package != TEST_PACKAGE:
            out.append("ProjectSettings/ProjectSettings.asset: the Android package is %s: a project always holds the test "
                       "app's, %s (ProjectSetup.AndroidId; the release's package is ReleaseMode's, for its one build)"
                       % (package, TEST_PACKAGE))
        code = re.search(r"^\s*AndroidBundleVersionCode:\s*(\d+)\s*$", settings, re.M)
        base = re.search(r"\bconst\s+int\s+TestCodeBase\s*=\s*(\d+)\s*;", info or "")
        if code is not None and base is not None and int(code.group(1)) <= int(base.group(1)):
            out.append("ProjectSettings/ProjectSettings.asset: AndroidBundleVersionCode %s is no test build's (above %s: "
                       "BuildInfo.TestCodeBase); a release's code is ReleaseMode's, for its one build"
                       % (code.group(1), base.group(1)))
    assets = os.path.join(root, "Assets")
    scripts = os.path.join(assets, "WolfArena", "Scripts")
    for base, dirs, files in walk(assets):
        for name in sorted(files):
            path = os.path.join(base, name)
            if not name.endswith((".rsp", ".asmdef", ".cs")):
                continue
            with open(path, encoding="utf-8-sig", errors="replace") as f:
                text = f.read()
            if LIVE_WRITES_DEFINE not in text:
                continue
            shown = os.path.relpath(path, root)
            if name.endswith((".rsp", ".asmdef")):
                out.append("%s: names %s (only the release mode sets it, for the one release build)" % (shown, LIVE_WRITES_DEFINE))
                continue
            for number, line in enumerate(text.split("\n"), 1):
                if re.match(r"\s*#\s*define\s+%s\b" % LIVE_WRITES_DEFINE, line):
                    out.append("%s:%d: #define %s (only the release mode sets it, for the one release build)"
                               % (shown, number, LIVE_WRITES_DEFINE))
            if os.path.commonpath([path, scripts]) == scripts and shown != BUILD_INFO:
                # (a string literal of the code: blank_csharp keeps its quotes and offsets, blanks comments whole)
                for literal in re.finditer(r'"[^"\n]*"', blank_csharp(text)):
                    if LIVE_WRITES_DEFINE in text[literal.start():literal.end()]:
                        out.append('%s:%d: a string names %s: use BuildInfo.LiveWritesDefine (the one place the name '
                                   'is written)' % (shown, text.count("\n", 0, literal.start()) + 1, LIVE_WRITES_DEFINE))
    dotnet = os.path.join(root, "Dotnet")
    for base, dirs, files in walk(dotnet):
        for name in sorted(files):
            path = os.path.join(base, name)
            shown = os.path.relpath(path, root)
            if name.endswith((".csproj", ".props", ".targets", ".rsp")) and shown != LIVE_WRITES_TESTS:
                with open(path, encoding="utf-8-sig", errors="replace") as f:
                    if LIVE_WRITES_DEFINE in f.read():
                        out.append("%s: sets %s (only %s does: the release build's own tests)"
                                   % (shown, LIVE_WRITES_DEFINE, LIVE_WRITES_TESTS))
    if os.path.isdir(dotnet) and not os.path.isfile(os.path.join(root, LIVE_WRITES_TESTS)):
        out.append("%s is missing (the release build's LiveWrites tests, built with %s)" % (LIVE_WRITES_TESTS, LIVE_WRITES_DEFINE))
    return out


# THE TWO TEST BUILDS THAT TALK TO A REAL SERVER, each with a define of its own that only BuildTools' release mode sets, for
# the one build Tools/build_apk.sh is asked for: a define's switch (or switches) in the code, the text the build carries and
# its own dotnet tests (one_build_problems looks at all of it).
OneBuild = collections.namedtuple("OneBuild", "define, constant, switches, reads, tests, tests_what, asset, asset_what, build")


def one_build_switch(name, define):
    """The one form of a build's switch `name`: true under the define, else false."""
    return re.compile(r"^#if %s[ \t]*\n[ \t]*public const bool %s = true;[ \t]*\n#else[ \t]*\n"
                      r"[ \t]*public const bool %s = false;[ \t]*\n#endif[ \t]*$" % (define, name, name), re.M)


# THE LIVE-TEST BUILD (sp-release; plan S28): ServerConfig.LiveTest is true only where the define
# BuildInfo.LiveTestDefine is set, and only BuildTools' release mode sets it, for the one build Tools/build_apk.sh
# --live-test asks for (WolfArena.Server.LiveTestBuild: what such a build may send to the live server).
LIVE_TEST_DEFINE = "WA_LIVE_TEST"
LIVE_TEST_TESTS = os.path.join("Dotnet", "WolfArena.LiveTestBuild.Tests", "WolfArena.LiveTestBuild.Tests.csproj")
LIVE_TEST_ACCOUNTS = "LiveTestAccounts"   # BuildInfo.LiveTestAccountsResource: the live-test build's accounts (ReleaseMode)
LIVE_TEST_BUILD = OneBuild(
    LIVE_TEST_DEFINE, "LiveTestDefine",
    ((SERVER_CONFIG, "ServerConfig", "LiveTest", "only the live-test build talks to the live server within LiveTestBuild's rules: "
      "ReleaseMode"),),
    "ServerConfig reads", LIVE_TEST_TESTS, "the live-test build's gate tests", LIVE_TEST_ACCOUNTS,
    "the live-test build's test accounts are never in the project (the release mode writes them for that one build and takes "
    "them away after)", "the one live-test build")

# THE TEST-WORLD BUILD: ServerConfig.TestWorld and RelayConfig.TestWorld (two switches: Server and Net.Protocol never see
# each other) are true only where the define BuildInfo.TestWorldDefine is set, for the one build Tools/build_apk.sh
# --test-world asks for (WolfArena.Server.TestWorldBuild: a build whose servers are a private test world of ours).
TEST_WORLD_DEFINE = "WA_TEST_WORLD"
TEST_WORLD_TESTS = os.path.join("Dotnet", "WolfArena.TestWorldBuild.Tests", "WolfArena.TestWorldBuild.Tests.csproj")
TEST_WORLD_ADDRESS = "TestWorldAddress"   # BuildInfo.TestWorldResource: the world's address, a secret (ReleaseMode)
RELAY_CONFIG = os.path.join("Assets", "WolfArena", "Scripts", "Net.Protocol", "Cloud", "Cloud.Connection.cs")
TEST_WORLD_BUILD = OneBuild(
    TEST_WORLD_DEFINE, "TestWorldDefine",
    ((SERVER_CONFIG, "ServerConfig", "TestWorld", "only the test-world build talks to a private test world: TestWorldBuild, ReleaseMode"),
     (RELAY_CONFIG, "RelayConfig", "TestWorld", "the relay's side of ServerConfig.TestWorld, the same define: TestWorldBuild, ReleaseMode")),
    "ServerConfig and RelayConfig read", TEST_WORLD_TESTS, "the test-world build's own tests", TEST_WORLD_ADDRESS,
    "the test world's address is a secret and never in the project (the release mode writes it for the one test-world build "
    "and takes it away after)", "the one test-world build")

# ITS SECOND KIND, WITH MONEY (Tools/build_apk.sh --test-world <file> --test-money): the same build with one define more, never
# without the first: ServerConfig.TestWorldMoney, and TestWorldBuild.cs stops the compiler where it stands alone.
TEST_MONEY_DEFINE = "WA_TEST_WORLD_MONEY"
TEST_MONEY_TESTS = os.path.join("Dotnet", "WolfArena.TestWorldMoneyBuild.Tests", "WolfArena.TestWorldMoneyBuild.Tests.csproj")
TEST_WORLD_RULES = os.path.join("Assets", "WolfArena", "Scripts", "Server", "TestWorldBuild.cs")
TEST_MONEY_BUILD = OneBuild(
    TEST_MONEY_DEFINE, "TestWorldMoneyDefine",
    ((SERVER_CONFIG, "ServerConfig", "TestWorldMoney", "only the test-world build with money makes the money's calls to its world: "
      "TestWorldBuild, ReleaseMode"),),
    "ServerConfig reads", TEST_MONEY_TESTS, "the own tests of the test-world build with money", TEST_WORLD_ADDRESS,
    TEST_WORLD_BUILD.asset_what, "the one test-world build with money")
NEVER_ALONE = re.compile(r"^#if %s && !%s[ \t]*\n#error [^\n]+\n#endif[ \t]*$" % (TEST_MONEY_DEFINE, TEST_WORLD_DEFINE), re.M)


def one_build_problems(root, build, also=()):
    """The build's define is what its switches read, and set by nothing in the project (the release mode alone sets it, for
    the one build): the same places release_switch_problems looks at for the live-writes define. Nor is the text the build
    carries in the project. `also`: the dotnet projects of a build that has this define too."""
    out = []
    named = re.compile(r"\b%s\b" % build.define)

    def read(rel_path):
        try:
            with open(os.path.join(root, rel_path), encoding="utf-8-sig", errors="replace") as f:
                return f.read()
        except OSError:
            return None

    for path, holder, name, why in build.switches:
        config = read(path)
        if config is not None:
            if one_build_switch(name, build.define).search(config) is None or len(re.findall(r"\b%s\s*=" % name, config)) != 2:
                out.append("%s: %s.%s must be exactly `#if %s` / `public const bool %s = true;` / "
                           "`#else` / `public const bool %s = false;` / `#endif` (%s)"
                           % (path, holder, name, build.define, name, name, why))
    info = read(BUILD_INFO)
    if info is not None and not re.search(r'\bconst\s+string\s+%s\s*=\s*"%s"\s*;' % (build.constant, build.define), info):
        out.append('%s: no `const string %s = "%s"` (the define ReleaseMode sets and %s)'
                   % (BUILD_INFO, build.constant, build.define, build.reads))
    settings = read(os.path.join("ProjectSettings", "ProjectSettings.asset"))
    if settings is not None and named.search(settings):
        out.append("ProjectSettings/ProjectSettings.asset: holds %s (a project's defines never do: only the release mode "
                   "sets it, for %s)" % (build.define, build.build))
    assets = os.path.join(root, "Assets")
    scripts = os.path.join(assets, "WolfArena", "Scripts")
    for base, dirs, files in walk(assets):
        for name in sorted(files):
            path = os.path.join(base, name)
            if name.split(".", 1)[0] == build.asset:
                out.append("%s: %s" % (os.path.relpath(path, root), build.asset_what))
                continue
            if not name.endswith((".rsp", ".asmdef", ".cs")):
                continue
            with open(path, encoding="utf-8-sig", errors="replace") as f:
                text = f.read()
            if not named.search(text):
                continue
            shown = os.path.relpath(path, root)
            if name.endswith((".rsp", ".asmdef")):
                out.append("%s: names %s (only the release mode sets it, for %s)" % (shown, build.define, build.build))
                continue
            for number, line in enumerate(text.split("\n"), 1):
                if re.match(r"\s*#\s*define\s+%s\b" % build.define, line):
                    out.append("%s:%d: #define %s (only the release mode sets it, for %s)"
                               % (shown, number, build.define, build.build))
            if os.path.commonpath([path, scripts]) == scripts and shown != BUILD_INFO:
                # (a string literal of the code: blank_csharp keeps its quotes and offsets, blanks comments whole)
                for literal in re.finditer(r'"[^"\n]*"', blank_csharp(text)):
                    if named.search(text[literal.start():literal.end()]):
                        out.append('%s:%d: a string names %s: use BuildInfo.%s (the one place the name '
                                   'is written)' % (shown, text.count("\n", 0, literal.start()) + 1, build.define, build.constant))
    dotnet = os.path.join(root, "Dotnet")
    for base, dirs, files in walk(dotnet):
        for name in sorted(files):
            path = os.path.join(base, name)
            shown = os.path.relpath(path, root)
            if name.endswith((".csproj", ".props", ".targets", ".rsp")) and shown != build.tests and shown not in also:
                with open(path, encoding="utf-8-sig", errors="replace") as f:
                    if named.search(f.read()):
                        out.append("%s: sets %s (only %s does: %s)" % (shown, build.define, build.tests, build.tests_what))
    if os.path.isdir(dotnet) and not os.path.isfile(os.path.join(root, build.tests)):
        out.append("%s is missing (%s, built with %s)" % (build.tests, build.tests_what, build.define))
    return out


def live_test_switch_problems(root):
    """The live-test build's define, its one switch ServerConfig.LiveTest and its test accounts."""
    return one_build_problems(root, LIVE_TEST_BUILD)


def test_world_switch_problems(root):
    """The test-world build's define, its two switches (the server's and the relay's) and its world's address."""
    return one_build_problems(root, TEST_WORLD_BUILD, (TEST_MONEY_TESTS,))


def test_money_switch_problems(root):
    """The define of the test-world build with money: its switch, and that it never stands without the test world's."""
    out = [p for p in one_build_problems(root, TEST_MONEY_BUILD) if TEST_WORLD_BUILD.asset_what not in p]   # (said once: above)
    rules = os.path.join(root, TEST_WORLD_RULES)
    if os.path.isfile(rules):
        with open(rules, encoding="utf-8-sig", errors="replace") as f:
            if NEVER_ALONE.search(f.read()) is None:
                out.append("%s: no `#if %s && !%s` / `#error ...` / `#endif` (the money define never stands alone)"
                           % (TEST_WORLD_RULES, TEST_MONEY_DEFINE, TEST_WORLD_DEFINE))
    return out


LEGAL_OFFICER = "LegalOfficer"   # Login.OFFICER_RESOURCE: the grievance officer's name, which a release carries (ReleaseMode)


def officers_name_problems(root):
    """The text with the grievance officer's name is in no folder of the project: the release mode writes it for one release."""
    return ["%s: the grievance officer's name is a person's and never in the project (the release mode writes it for a release "
            "and takes it away after)" % os.path.relpath(os.path.join(base, name), root)
            for base, dirs, files in walk(os.path.join(root, "Assets")) for name in sorted(files)
            if name.split(".", 1)[0] == LEGAL_OFFICER]


def shipped_versions(text, field):
    """BuildInfo.cs's table `field` (GodotReleases, UnityReleases) as [(name, code)]; None when it is not there."""
    m = re.search(r"\bShippedVersion\[\]\s+%s\s*=\s*\{(.*?)\};" % field, text, re.S)
    if m is None:
        return None
    body = re.sub(r"//[^\n]*", "", m.group(1))
    return [(n, int(c)) for n, c in re.findall(r'new\s+ShippedVersion\(\s*"([^"]*)"\s*,\s*([0-9]+)\s*\)', body)]


def release_table_problems(root):
    """BuildInfo.GodotReleases ends with the Godot game's release (export_presets.cfg's version/name and version/code,
    the last one it went out with): a release's versionCode must go above it. None without ../project.godot."""
    godot = os.path.normpath(os.path.join(root, ".."))
    if not os.path.isfile(os.path.join(godot, "project.godot")):
        return []
    try:
        with open(os.path.join(root, BUILD_INFO), encoding="utf-8-sig", errors="replace") as f:
            info = f.read()
        with open(os.path.join(godot, "export_presets.cfg"), encoding="utf-8", errors="replace") as f:
            presets = f.read()
    except OSError as error:
        return ["%s or ../export_presets.cfg: cannot read it (%s)" % (BUILD_INFO, error.strerror)]
    table = shipped_versions(info, "GodotReleases")
    if not table:
        return ["%s: no GodotReleases table (BuildInfo.ShippedVersion[]: every version the Godot game went out with)"
                % BUILD_INFO]
    pairs = set(zip(re.findall(r'^version/name="?([^"\n]*)"?\s*$', presets, re.M),
                    (int(c) for c in re.findall(r'^version/code="?([0-9]+)"?\s*$', presets, re.M))))
    out = []
    top = max(table, key=lambda v: v[1])
    for name, code in sorted(pairs, key=lambda v: v[1]):
        if (name, code) not in table:
            out.append("%s: GodotReleases lacks the Godot game's %s (versionCode %d, export_presets.cfg): add it, "
                       "a release's code goes above it" % (BUILD_INFO, name, code))
        elif code != top[1]:
            out.append("%s: GodotReleases goes above the Godot game's %s (versionCode %d, export_presets.cfg) with %s "
                       "(versionCode %d): it holds only what the Godot game went out with" % (BUILD_INFO, name, code, top[0], top[1]))
    return out


def mktemp_problems(text):
    """A shell script's mktemp whose failure goes unnoticed: [(line, why)]. Only code is read (a line's # comment
    is not); the line must handle the failure after the mktemp (`|| exit 3`, `|| { ...; exit 3; }`)."""
    out = []
    for number, line in enumerate(text.split("\n"), 1):
        if line.lstrip().startswith("#"):
            continue
        m = MKTEMP.search(line)
        if m and "||" not in m.group(1):
            out.append((number, "a mktemp whose failure goes unnoticed: add `|| exit 3` (or a message and exit) on "
                                "its line; with no folder, \"$T/...\" names the machine's own files"))
    return out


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


PORT_MAP = os.path.join("Tools", "port_map.tsv")
# A function of a GDScript file, its inner classes' too (the ones Tools/port_meter.py reads).
GDSCRIPT_FUNC = re.compile(r"^[ \t]*(?:static[ \t]+)?func[ \t]+([A-Za-z_]\w*)[ \t]*\(", re.M)


def port_map_problems(root):
    """The rows of Tools/port_map.tsv against the Godot game around the Unity folder `root` (../scripts,
    ../autoload): one line per row that names a file or a function that is not there, or one an earlier row
    names. None without ../project.godot (a Unity folder on its own)."""
    godot = os.path.normpath(os.path.join(root, ".."))
    if not os.path.isfile(os.path.join(godot, "project.godot")):
        return []
    functions = {}      # "scripts/x.gd" -> its functions
    for folder in ("scripts", "autoload"):
        for base, _, files in os.walk(os.path.join(godot, folder)):
            for name in files:
                if name.endswith(".gd"):
                    path = os.path.join(base, name)
                    with open(path, encoding="utf-8", errors="replace") as f:
                        functions[os.path.relpath(path, godot).replace(os.sep, "/")] = set(GDSCRIPT_FUNC.findall(f.read()))
    try:
        with open(os.path.join(root, PORT_MAP), encoding="utf-8") as f:
            rows = f.read().split("\n")
    except OSError as error:
        return ["%s: cannot read it (%s): it holds the port meter's verdicts" % (PORT_MAP, error.strerror)]
    out = []
    seen = {}
    for number, row in enumerate(rows, 1):
        if number == 1 or not row:      # (the head; the end of the file)
            continue
        cells = row.split("\t")
        if len(cells) != 4:
            out.append("%s:%d: not a row (the Godot file, the function, the verdict, where the C# is; tabs between)"
                       % (PORT_MAP, number))
            continue
        name, func = cells[:2]
        if name not in functions:
            out.append("%s:%d: the Godot game has no %s" % (PORT_MAP, number, name))
        elif func not in functions[name]:
            out.append("%s:%d: %s has no function %s: the port meter looks a verdict up by the function's name, so this "
                       "row counts for nothing (name the function it means, or take it out)" % (PORT_MAP, number, name, func))
        elif (name, func) in seen:
            out.append("%s:%d: %s %s has a row already (line %d)" % (PORT_MAP, number, name, func, seen[name, func]))
        else:
            seen[name, func] = number
    return out


# ---- The culture rule (PLAN 2.9) --------------------------------------------------------------------------------
CULTURE_SCOPE = os.path.join("Assets", "WolfArena", "Scripts")
# A line that really means a culture (none should): `// culture-ok: <why>` on the line the finding names.
CULTURE_OK = re.compile(r"//.*\bculture-ok:\s*\S")
PARSE_WHY = ("%s without CultureInfo.InvariantCulture reads numbers in the phone's language (de-DE reads \"1.5\" as "
             "15): pass CultureInfo.InvariantCulture, or read through GodotJson (PLAN 2.9)")
FORMAT_WHY = ("%s without CultureInfo.InvariantCulture first writes numbers in the phone's language (de-DE writes "
              "1,5): %s(CultureInfo.InvariantCulture, ...), or GStr (PLAN 2.9)")
CASE_WHY = ("%s does not case letters as Godot does: ToUpper() / ToLower() follow the phone's language (tr-TR turns "
            "\"i\" into a dotted capital I), the invariant forms the runtime's own tables, not Godot's (.NET leaves the "
            "dotless i, U+0131, as it is where Godot gives \"I\"; the class library IL2CPP builds for the phone "
            "upper-cases 973 letters of the BMP where Godot upper-cases 1198): GStr.ToUpper / GStr.ToLower, Godot's "
            "own tables (PLAN 2.9)")
# (ordinal is UTF-16 order: Godot's code-point order, but for a character past U+FFFF against one from U+E000)
ORDINAL_NOTE = ("ordinal is Godot's code-point order except for characters past U+FFFF: Tools/AGENTS.txt, CODE AND "
                "TESTS, CULTURE")
COMPARE_WHY = ("string.Compare without StringComparison.Ordinal compares by the phone's language: "
               "string.CompareOrdinal(a, b) or StringComparison.Ordinal (PLAN 2.9; " + ORDINAL_NOTE + ")")
COMPARER_WHY = ("%s compares strings by a language's rules: StringComparer.Ordinal or StringComparison.Ordinal "
                "(PLAN 2.9; " + ORDINAL_NOTE + ")")
SORTED_WHY = ("a %s of strings without StringComparer.Ordinal keeps its keys in the phone's language order: pass "
              "StringComparer.Ordinal (PLAN 2.9; " + ORDINAL_NOTE + ")")
COMPARE_TO_WHY = ("CompareTo on strings compares by the phone's language: string.CompareOrdinal(a, b) (PLAN 2.9; "
                  + ORDINAL_NOTE + ")")
SORT_WHY = ("Sort of strings without a comparer sorts by the phone's language: pass StringComparer.Ordinal (PLAN 2.9; "
            + ORDINAL_NOTE + ")")
ORDER_BY_WHY = ("%s on a string key without a comparer sorts by the phone's language: %s(key, StringComparer.Ordinal) "
                "(PLAN 2.9; " + ORDINAL_NOTE + ")")
SEARCH_WHY = ("%s with a string and no StringComparison compares by the phone's language (and skips some characters): "
              "add StringComparison.Ordinal (Godot's begins_with, ends_with and find are exact; PLAN 2.9)")

_NOT_NEWLINE = re.compile(r"[^\n]")
_CODE_TOKEN = re.compile(r"//|/\*|\$@\"|@\$\"|\$\"|@\"|\"|'")
_HOLE_TOKEN = re.compile(r"//|/\*|\$@\"|@\$\"|\$\"|@\"|\"|'|[()\[\]{}:]")
_STRING_STOP = {(False, False): re.compile(r"[\"\\\n]"), (False, True): re.compile(r"[\"\\\n{}]"),
                (True, False): re.compile(r"\""), (True, True): re.compile(r"[\"{}]")}
_CHAR_LITERAL = re.compile(r"'(?:\\[^\n]?[^'\n]{0,8}|[^'\\\n])'")


def blank_csharp(text):
    """`text` (C#) with every comment and the inside of every string and char literal turned into spaces, its line
    breaks kept (so offsets and line numbers stay): the culture rule reads only code. The quotes stay (a rule sees
    that a string literal is there); the holes of an interpolated string stay code ($"{s.ToUpper()}"), their
    format ({x:F2}) does not."""
    out = []
    n = len(text)

    def keep(a, b):
        out.append(text[a:b])

    def blank(a, b):
        out.append(_NOT_NEWLINE.sub(" ", text[a:b]))

    def code(i, hole):
        # Code from i to the end, or (hole) up to the '}' that closes an interpolation hole: returns its index.
        depth = 0
        token = _HOLE_TOKEN if hole else _CODE_TOKEN
        while True:
            m = token.search(text, i)
            if m is None:
                keep(i, n)
                return n
            t, j = m.group(), m.start()
            keep(i, j)
            i = j + 1
            if t == "//":
                end = text.find("\n", j)
                i = n if end < 0 else end
                blank(j, i)
            elif t == "/*":
                end = text.find("*/", j + 2)
                i = n if end < 0 else end + 2
                blank(j, i)
            elif t.endswith('"'):
                keep(j, m.end())
                i = string(m.end(), "@" in t, "$" in t)
            elif t == "'":
                c = _CHAR_LITERAL.match(text, j)
                keep(j, j + 1)
                if c is not None:
                    blank(j + 1, c.end() - 1)
                    keep(c.end() - 1, c.end())
                    i = c.end()
            elif t in "([{":
                depth += 1
                keep(j, i)
            elif t in ")]":
                depth -= 1
                keep(j, i)
            elif t == "}":
                if depth <= 0:
                    return j
                depth -= 1
                keep(j, i)
            elif text.startswith("::", j) or depth > 0:     # (global::X, or a ':' inside brackets)
                i = j + 2 if text.startswith("::", j) else i
                keep(j, i)
            else:   # the hole's format ({x:F2}): blank up to the closing '}'
                end = text.find("}", j)
                end = n if end < 0 else end
                blank(j, end)
                return end

    def string(i, verbatim, interpolated):
        # The inside of a string literal from i (after its opening quote): returns the index after its end.
        stop = _STRING_STOP[(verbatim, interpolated)]
        while True:
            m = stop.search(text, i)
            if m is None:
                blank(i, n)
                return n
            t, j = m.group(), m.start()
            blank(i, j)
            if t == '"' and not (verbatim and text.startswith('""', j)):
                keep(j, j + 1)
                return j + 1
            if t == "\n":   # (a regular string that does not close ends with its line)
                return j
            if t == "{" and not text.startswith("{{", j):
                keep(j, j + 1)
                i = code(j + 1, True)
                if i < n:
                    keep(i, i + 1)
                    i += 1
                continue
            if t == "}" and not text.startswith("}}", j):
                i = j + 1           # (a lone '}')
            else:
                i = min(j + 2, n)   # '""' in a verbatim string, a backslash escape, '{{' or '}}'
            blank(j, i)

    code(0, False)
    return "".join(out)


_BRACKET = re.compile(r"[()\[\]{}]")
_ARG_SPLIT = re.compile(r"[()\[\]{},]")
_NAME_AT_END = re.compile(r"(@?[A-Za-z_]\w*)\s*(?:<[^<>()]*(?:<[^<>()]*>[^<>()]*)*>)?\s*$")
_CAST_TO_STRING = re.compile(r"\s*\(\s*string\s*\??\s*\)")
_STRING_LITERAL_START = re.compile(r"\s*(?:[$@]{0,2}\"|\(\s*string\s*\??\s*\))")


def _call_args(code, i):
    """code[i] is a call's '(': the text up to its ')' (to the end when it never closes)."""
    depth = 0
    for m in _BRACKET.finditer(code, i):
        if m.group() in "([{":
            depth += 1
        else:
            depth -= 1
            if depth == 0:
                return code[i + 1:m.start()]
    return code[i + 1:]


def _split_args(args):
    """A call's top-level arguments ([] for none)."""
    if not args.strip():
        return []
    parts, depth, start = [], 0, 0
    for m in _ARG_SPLIT.finditer(args):
        c = m.group()
        if c in "([{":
            depth += 1
        elif c in ")]}":
            depth -= 1
        elif depth == 0:
            parts.append(args[start:m.start()])
            start = m.end()
    parts.append(args[start:])
    return parts


def _open_before(code, j):
    """code[j] is ')' or ']': the index of the bracket that opens it (None when none does)."""
    depth = 0
    for k in range(j, -1, -1):
        c = code[k]
        if c in ")]}":
            depth += 1
        elif c in "([{":
            depth -= 1
            if depth == 0:
                return k
    return None


def _tail(code, end):
    """The last part of the expression that ends just before code[end]: (kind, name, start). kind: "literal" (a
    string literal, or a parenthesized cast to string), "call" (name(...)), "index" (name[...]), "name" (a name or
    a member), "paren" (another parenthesized expression) or None."""
    j = end - 1
    while j >= 0 and code[j] in " \t\r\n?!":     # (a?.x, a!.x)
        j -= 1
    if j < 0:
        return None, None, 0
    c = code[j]
    if c == '"':
        k = code.rfind('"', 0, j)
        while k > 0 and code[k - 1] in "@$":
            k -= 1
        return "literal", None, max(k, 0)
    if c in ")]":
        k = _open_before(code, j)
        if k is None:
            return None, None, 0
        m = _NAME_AT_END.search(code, max(0, k - 200), k)
        if m:
            return ("call" if c == ")" else "index"), m.group(1).lstrip("@"), m.start(1)
        inside = code[k + 1:j]
        if c == ")" and (_CAST_TO_STRING.match(inside) or inside.rstrip().endswith('"')):
            return "literal", None, k
        return "paren", None, k
    m = _NAME_AT_END.search(code, max(0, j - 200), j + 1)
    if m:
        return "name", m.group(1).lstrip("@"), m.start(1)
    return None, None, j


def _dot_before(code, start):
    """The index of the '.' just before code[start] (a member access), or None."""
    k = start - 1
    while k >= 0 and code[k] in " \t\r\n":
        k -= 1
    return k if k >= 0 and code[k] == "." else None


_NAME = r"(@?[A-Za-z_]\w*)"
_DECLARED = r"(?=\s*(?:[=;,)\]{&|?:]|in\b))"     # (a field, a local, a parameter, a pattern: is string s &&)
_STRING_T = r"string\s*\??"
_STRINGS_T = (r"(?:(?:List|IList|IReadOnlyList|ICollection|IReadOnlyCollection|IEnumerable|HashSet|ISet|SortedSet|Queue|"
              r"Stack|LinkedList)\s*<\s*string\s*\??\s*>|string\s*\??\s*(?:\[\s*\]\s*)+)\s*\??")
_STRING_DICT_T = (r"(?:Dictionary|IDictionary|IReadOnlyDictionary|SortedDictionary|SortedList|ConcurrentDictionary)"
                  r"\s*<\s*string\s*\??\s*,[^;=(){}]*?>\s*\??")
_METHOD = r"\s*(?:<[^<>()]*>)?\s*\("
_VAR = r"\bvar\s+" + _NAME + r"\s*=\s*"
_DECL_STRING = re.compile(r"\b" + _STRING_T + r"\s+" + _NAME + _DECLARED)
_DECL_STRING_METHOD = re.compile(r"\b" + _STRING_T + r"\s+" + _NAME + _METHOD)
_DECL_STRINGS = re.compile(r"\b" + _STRINGS_T + r"\s+" + _NAME + _DECLARED)
_DECL_STRINGS_METHOD = re.compile(r"\b" + _STRINGS_T + r"\s+" + _NAME + _METHOD)
_DECL_STRING_DICT = re.compile(r"\b" + _STRING_DICT_T + r"\s+" + _NAME + _DECLARED)
_VAR_STRING = re.compile(_VAR + r"(?:[$@]{0,2}\"|(?:string|String)\s*\.\s*(?:Empty|Join|Concat|Format)\b)")
_VAR_STRINGS = re.compile(_VAR + r"(?:new\s+(?:List|HashSet|SortedSet|Queue|Stack|LinkedList)\s*<\s*string\s*\??\s*>"
                          r"|new\s+string\s*\[|new\s*\[\s*\]\s*\{\s*[$@]{0,2}\"|[^;]*\.\s*Split\s*\([^;]*\)\s*;)")
_VAR_STRING_DICT = re.compile(_VAR + r"new\s+(?:Dictionary|SortedDictionary|SortedList|ConcurrentDictionary)"
                              r"\s*<\s*string\s*\??\s*,")
_FOREACH = re.compile(r"\bforeach\s*\(\s*var\s+" + _NAME + r"\s+in\s+" + _NAME + r"\s*\)")
# Methods that return a string, and LINQ steps that keep a collection's element type.
_STRING_METHODS = {"ToString", "Substring", "Substr", "Trim", "TrimStart", "TrimEnd", "ToUpperInvariant",
                   "ToLowerInvariant", "ToUpper", "ToLower", "Replace", "PadLeft", "PadRight", "Normalize", "Insert",
                   "Remove", "Join", "Concat", "Format"}
_SAME_ELEMENTS = {"ToList", "ToArray", "ToHashSet", "Distinct", "Where", "Skip", "Take", "Reverse", "AsEnumerable"}


class _Strings:
    """What one C# file (its blanked code) declares as strings: names, methods that return a string, collections of
    strings (and methods that return one), dictionaries with string keys. The rule's only knowledge of types."""

    def __init__(self, code):
        def names(*patterns):
            return {m.group(1).lstrip("@") for p in patterns for m in p.finditer(code)}

        self.scalars = names(_DECL_STRING, _VAR_STRING)
        self.methods = names(_DECL_STRING_METHOD)
        self.collections = names(_DECL_STRINGS, _VAR_STRINGS)
        self.collection_methods = names(_DECL_STRINGS_METHOD)
        self.dicts = names(_DECL_STRING_DICT, _VAR_STRING_DICT)
        for m in _FOREACH.finditer(code):
            if m.group(2).lstrip("@") in self.collections:
                self.scalars.add(m.group(1).lstrip("@"))

    def string_at(self, code, end):
        """The expression that ends before code[end] is a string, as far as this file shows."""
        kind, name, _ = _tail(code, end)
        return (kind == "literal" or (kind == "call" and (name in _STRING_METHODS or name in self.methods))
                or (kind == "name" and name in self.scalars) or (kind == "index" and name in self.collections))

    def strings_at(self, code, end):
        """The expression that ends before code[end] is a collection of strings, as far as this file shows."""
        kind, name, start = _tail(code, end)
        if kind == "name" and name in self.collections:
            return True
        dot = _dot_before(code, start)
        if kind == "name" and name == "Keys" and dot is not None:
            kind, name, _ = _tail(code, dot)
            return kind == "name" and name in self.dicts
        if kind == "call" and (name in self.collection_methods or name == "Split"):
            return True
        return kind == "call" and name in _SAME_ELEMENTS and dot is not None and self.strings_at(code, dot)

    def is_string(self, arg):
        """A call's argument is a string: a string literal, a cast to string, or a string by the file."""
        return bool(_STRING_LITERAL_START.match(arg)) or self.string_at(arg, len(arg.rstrip()))


_INVARIANT = re.compile(r"(?:\bCultureInfo\s*\.\s*|(?<![\w.]))InvariantCulture\b|\bNumberFormatInfo\s*\.\s*InvariantInfo\b")
_ORDINAL = re.compile(r"\bOrdinal(?:IgnoreCase)?\b|\bCompareOrdinal\b")
_PARSE = re.compile(r"\b(?:(?:float|double|decimal|Single|Double|Decimal)\s*\.\s*(?:Try)?Parse"
                    r"|Convert\s*\.\s*To(?:Double|Single|Decimal))\s*\(")
_FORMAT = re.compile(r"(?:\b(?:string|String)\s*\.\s*Format|\.\s*AppendFormat)\s*\(")
_CASE = re.compile(r"\.\s*(ToUpper|ToLower)(Invariant)?\s*\(")
_GODOT_CASE = {"GStr"}      # (GStr.ToUpper / ToLower: Godot's own tables, the port's only way)
_COMPARE = re.compile(r"\b(?:string|String)\s*\.\s*Compare\s*\(")
_CULTURE_COMPARER = re.compile(r"\bString(?:Comparer|Comparison)\s*\.\s*(?:CurrentCulture|InvariantCulture)(?:IgnoreCase)?\b"
                               r"|\bStringComparer\s*\.\s*Create\s*\(|\bComparer\s*<\s*string\s*\??\s*>\s*\.\s*Default\b"
                               r"|\bCompareInfo\b")
_SORTED_NEW = re.compile(r"\bnew\s+(Sorted(?:Dictionary|List|Set))\s*(?=<\s*string\s*\??\s*[,>])")
_SORTED_TARGET_NEW = re.compile(r"\b(Sorted(?:Dictionary|List|Set))\s*<\s*string\s*\??\s*[,>][^;=(){}]*=\s*new\s*\(")
_ANGLE = re.compile(r"[<>]")
_OPEN_PAREN = re.compile(r"\s*\(")
_COMPARE_TO = re.compile(r"\.\s*CompareTo\s*\(")
_STRING_COMPARISON_T = re.compile(r"\b(?:Comparison|IComparer)\s*<\s*string\s*\??\s*>"
                                  r"|\bFunc\s*<\s*string\s*\??\s*,\s*string\s*\??\s*,\s*int\s*>")
_SORT = re.compile(r"\.\s*Sort\s*\(")
_ORDER_BY = re.compile(r"\.\s*(OrderBy|OrderByDescending|ThenBy|ThenByDescending)\s*\(")
_LAMBDA = re.compile(r"\s*\(?\s*(@?[A-Za-z_]\w*)\s*\)?\s*=>\s*(.*?)\s*$", re.S)
_SEARCH = re.compile(r"\.\s*(StartsWith|EndsWith|IndexOf|LastIndexOf)\s*\(")


def _after_generics(code, i):
    """code[i] is a generic argument list's '<': the index after its '>' (the end when it never closes)."""
    depth = 0
    for m in _ANGLE.finditer(code, i):
        depth += 1 if m.group() == "<" else -1
        if depth == 0:
            return m.end()
    return len(code)


def _called(match):
    """The call a match names, without spaces and its '(' (double.Parse, AppendFormat)."""
    return re.sub(r"\s+", "", match.group()).rstrip("(").lstrip(".")


def culture_problems(text):
    """The culture rule (PLAN 2.9) on one C# file: [(line, why)] in line order, a finding once per line."""
    code = blank_csharp(text)
    lines, code_lines = text.split("\n"), code.split("\n")
    starts = [0] + [m.end() for m in re.finditer(r"\n", code)]
    strings = _Strings(code)
    found = set()

    def number(at):
        return bisect.bisect_right(starts, at)

    def report(at, why):
        if CULTURE_OK.search(lines[number(at) - 1]) is None:
            found.add((number(at), why))

    def args(m):
        return _call_args(code, m.end() - 1)

    for m in _PARSE.finditer(code):
        if not _INVARIANT.search(args(m)):
            report(m.start(), PARSE_WHY % _called(m))
    for m in _FORMAT.finditer(code):
        parts = _split_args(args(m))
        if not parts or not _INVARIANT.search(parts[0]):
            report(m.start(), FORMAT_WHY % (_called(m), _called(m)))
    for m in _CASE.finditer(code):
        # (every other case mapping: the phone's language, a CultureInfo's, the invariant culture's or .NET's own)
        if _tail(code, m.start())[1] not in _GODOT_CASE:
            report(m.start(), CASE_WHY % (m.group(1) + (m.group(2) or "") + "()"))
    for m in _COMPARE.finditer(code):
        if not _ORDINAL.search(args(m)) and not _CULTURE_COMPARER.search(args(m)):     # (a culture comparer: below)
            report(m.start(), COMPARE_WHY)
    for m in _CULTURE_COMPARER.finditer(code):
        report(m.start(), COMPARER_WHY % _called(m))
    for m in _SORTED_NEW.finditer(code):
        after = _OPEN_PAREN.match(code, _after_generics(code, m.end()))
        given = _call_args(code, after.end() - 1) if after else ""     # (none: new() {...} or new X<...> { ... })
        if not _ORDINAL.search(given):
            report(m.start(), SORTED_WHY % m.group(1))
    for m in _SORTED_TARGET_NEW.finditer(code):
        if not _ORDINAL.search(args(m)):
            report(m.start(), SORTED_WHY % m.group(1))
    for m in _COMPARE_TO.finditer(code):
        parts = _split_args(args(m))
        if (strings.string_at(code, m.start()) or (parts and strings.is_string(parts[0]))
                or _STRING_COMPARISON_T.search(code_lines[number(m.start()) - 1])):
            report(m.start(), COMPARE_TO_WHY)
    for m in _SORT.finditer(code):
        given = args(m)
        parts = _split_args(given)
        kind, name, _ = _tail(code, m.start())
        if kind == "name" and name == "Array":      # Array.Sort(names[, comparer])
            sorted_strings = bool(parts) and strings.strings_at(parts[0], len(parts[0].rstrip()))
            parts = parts[1:]
        else:
            sorted_strings = strings.strings_at(code, m.start())
        if sorted_strings and not parts:
            report(m.start(), SORT_WHY)
        elif sorted_strings and not _ORDINAL.search(given) and _COMPARE_TO.search(given):
            report(m.start(), COMPARE_TO_WHY)
    for m in _ORDER_BY.finditer(code):
        parts = _split_args(args(m))
        if len(parts) != 1:
            continue    # (a comparer is given: a culture one is found above)
        key = _LAMBDA.match(parts[0])
        if key is None:     # a method group
            keyed = parts[0].strip().lstrip("@") in strings.methods
        elif key.group(2) == key.group(1):      # the elements themselves (n => n)
            keyed = strings.strings_at(code, m.start())
        else:
            keyed = strings.string_at(key.group(2), len(key.group(2)))
        if keyed:
            report(m.start(), ORDER_BY_WHY % (m.group(1), m.group(1)))
    for m in _SEARCH.finditer(code):
        given = args(m)
        parts = _split_args(given)
        if not parts or _ORDINAL.search(given) or _CULTURE_COMPARER.search(given) or not strings.is_string(parts[0]):
            continue
        # (IndexOf of a List or an array compares with Equals: only a string's own IndexOf counts)
        if m.group(1) in ("StartsWith", "EndsWith") or strings.string_at(code, m.start()):
            report(m.start(), SEARCH_WHY % m.group(1))
    return sorted(found)


# ---- A character changed in place -------------------------------------------------------------------------------
CHAR_IN_PLACE_WHY = ("%s[...] is a char[]'s element changed in place (or handed on by reference): the phone's compiler may "
                     "read another element before the change is stored; write %s[i] = (char)(%s[i] + 1), as "
                     "GodotNumbers.FormatFixed does")
_CHAR_ARRAY_HINT = re.compile(r"\bchar\s*\[|\bToCharArray\b")
_CHAR_ARRAY = re.compile(r"\bchar\s*\[\s*\]\s*\??\s*(@?[A-Za-z_]\w*)|"
                         r"\b(@?[A-Za-z_]\w*)\s*=\s*(?:new\s+char\s*\[|[^;={}]*\bToCharArray\s*\()")
_CHANGED_AFTER = re.compile(r"\s*(?:\+\+|--|(?:[-+*/%&|^]|<<|>>)=)")
_CHANGED_BEFORE = re.compile(r"(?:\+\+|--|\b(?:ref|out)\s)\s*(?:this\s*\.\s*)?$")


def char_in_place_problems(text):
    """r[i]++ (or r[i] += 1, ref r[i]) on a char[] in one C# file: [(line, why)] in line order.

    IL2CPP reads and writes such an element through its address, as a uint16_t and an int16_t, and everywhere else in
    the method as a char16_t. Unity compiles the Android build with -fstrict-aliasing, so clang takes the two for
    different memory: on 22 Dec 2026 the phone read r[0] before the raised digit was stored and wrote 9.97 and 0.96 with
    one decimal as "0.0", while every test on Mono and .NET was right. The other element types are written as
    themselves or as their signed twin, which C++ allows. A name is a char[] when the same file declares it so."""
    if _CHAR_ARRAY_HINT.search(text) is None:
        return []
    code = blank_csharp(text)
    found = set()
    for name in {(a or b).lstrip("@") for a, b in _CHAR_ARRAY.findall(code)}:
        for m in re.finditer(r"\b%s\s*(?=\[)" % re.escape(name), code):
            end = m.end() + len(_call_args(code, m.end())) + 2
            if _CHANGED_AFTER.match(code, end) or _CHANGED_BEFORE.search(code, max(0, m.start() - 40), m.start()):
                found.add((code.count("\n", 0, m.start()) + 1, CHAR_IN_PLACE_WHY % (name, name, name)))
    return sorted(found)


_HALF_CHARACTER = re.compile(r"\\u([dD][89a-fA-F][0-9a-fA-F]{2})")
_LOW_HALF_NEXT = re.compile(r"\\u[dD][c-fC-F][0-9a-fA-F]{2}")
_HIGH_HALF_BEFORE = re.compile(r"\\u[dD][89abAB][0-9a-fA-F]{2}\Z")
_PLUS_A_TEXT = re.compile(r"\s*\+\s*\$?\"")
_A_TEXT_PLUS = re.compile(r"\"\s*\+\s*\Z")
HALF_CHARACTER_WHY = ("a text holds half a character (%s without its other half): IL2CPP stores each text of the source as UTF-8, which "
                      "has no half characters, so the phone's app has U+FFFD there; make it while the game runs: new string('%s', 1)")


def half_character_problems(text):
    """A string literal with half a character ("a\\ud800b", or '\\ud800' + "b", which the compiler makes one literal of) in one
    C# file: [(line, why)] in line order.

    Seen on 23 Dec 2026: two tests that passed in the Editor and under .NET failed in the phone's app, whose build had
    turned the half of an emoji in their texts into U+FFFD. A text that is typed, read or cut while the game runs keeps its
    halves. new string(new[] { 'a', '\\ud800' }) and new string('\\ud800', 1) are made then, so they are right on a phone too."""
    if _HALF_CHARACTER.search(text) is None:
        return []
    code = blank_csharp(text)
    found = []
    for m in _HALF_CHARACTER.finditer(text):
        at, end = m.span()
        before = len(text[:at]) - len(text[:at].rstrip("\\"))
        if before % 2 == 1:
            continue        # ("\\\\ud800": a backslash and five letters)
        start = code.rfind("\n", 0, at) + 1
        if code[at] != " ":
            continue        # (not inside a literal or a comment: a name's escape)
        quotes = [i for i in range(start, at) if code[i] == '"']
        if len(quotes) % 2 == 1:
            opening = quotes[-1]
            if "@" in code[max(0, opening - 2):opening]:
                continue    # (a verbatim string has no escapes)
            high = m.group(1)[1] in "89abAB"
            if _LOW_HALF_NEXT.match(text, end) if high else _HIGH_HALF_BEFORE.search(text[max(0, at - 6):at]):
                continue
        elif code[at - 1:at] == "'" and code[end:end + 1] == "'":
            if not (_PLUS_A_TEXT.match(code, end + 1) or _A_TEXT_PLUS.search(code[start:at - 1])):
                continue    # (a char on its own)
        else:
            continue        # (a comment)
        found.append((code.count("\n", 0, at) + 1, HALF_CHARACTER_WHY % (m.group(), m.group())))
    return sorted(set(found))


def half_character_scan(root):
    """half_character_problems over every .cs file under root's Assets/WolfArena (the tests too: a phone runs them)."""
    out = []
    for base, dirs, files in walk(os.path.join(root, "Assets", "WolfArena")):
        dirs.sort()
        for name in sorted(files):
            if name.endswith(".cs"):
                path = os.path.join(base, name)
                with open(path, encoding="utf-8-sig", errors="replace") as f:
                    text = f.read()
                for line, why in half_character_problems(text):
                    out.append("%s:%d: %s" % (os.path.relpath(path, root), line, why))
    return out


def culture_scan(root):
    """The rules that read code (the culture rule, a char[] changed in place) over every .cs file under root's
    Assets/WolfArena/Scripts: one line per finding."""
    out = []
    for base, dirs, files in walk(os.path.join(root, CULTURE_SCOPE)):
        dirs.sort()
        for name in sorted(files):
            if name.endswith(".cs"):
                path = os.path.join(base, name)
                with open(path, encoding="utf-8-sig", errors="replace") as f:
                    text = f.read()
                for line, why in culture_problems(text) + char_in_place_problems(text):
                    out.append("%s:%d: %s" % (os.path.relpath(path, root), line, why))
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
            if ext == ".sh" or (ext == "" and os.path.basename(base) == "githooks"):
                with open(path, encoding="utf-8", errors="replace") as f:
                    for number, why in mktemp_problems(f.read()):
                        problem("%s:%d: %s" % (rel(path), number, why))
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
    for check in (json_types_problems, manifest_value_problems, url_problems, hardening_problems, release_switch_problems,
                  live_test_switch_problems, test_world_switch_problems, test_money_switch_problems, officers_name_problems):
        for line in check(ROOT):
            problem(line)
    for line in godot_version_problems(ROOT) + release_table_problems(ROOT) + port_map_problems(ROOT):
        problem(line)
    for line in culture_scan(ROOT) + half_character_scan(ROOT):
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
        if not re.search(r"^\s*enableFrameTimingStats: 1\s*$", text, re.M):
            problem("ProjectSettings: enableFrameTimingStats must be 1 (FrameTimingManager in every build, for PerfGovernor; "
                    "ProjectSetup.ApplyPlayer and `uwrun setup`; without it ProjectSetupTests.TheProjectSettingsCheckOut "
                    "fails and BuildTools refuses every APK)")
        for line in release_settings_problems(text):
            problem(line)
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
