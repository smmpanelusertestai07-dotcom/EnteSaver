#!/usr/bin/env python3
"""The release's Android package and the SHA-256 of its signing certificate: the same in every place that names them.

tools/release_identity.txt says both (they are public), and the release build (Unity/Tools/build_apk.sh --release) reads
them there: it stops when the key in the key folder has another certificate. PLACES below are the copies: code that
cannot read that file.

  python3 LoneWolfArena/tools/qa/release_identity.py
      do they all say the same? One that does not is named, with the command that ends it.
  python3 LoneWolfArena/tools/qa/release_identity.py switch <package> <certificate's SHA-256>
      THE ONE SWITCH to a new package and a new certificate (a new name of the game): writes the file and every place,
      and says what is left to do. With the package and the certificate of today it brings back a place that differs.

A new package is a new app for every phone: it stands beside the old one, with nothing of it (no saves, no account but
the one a recovery code brings back). The same package with another certificate installs over no game at all. The new key
itself is made and kept by the owner alone; no script here reads, makes or names a key.
--game <folder> before all of it works on another copy of the game's folder (a try; the tests).

Exit code: 0 all the same; 1 a place differs; 2 not a command, or no package or certificate: nothing is written. The tests
that ask it: tools/qa/test_release_tools.py and the Unity project's Tests/Server/ServerVersionRulesTests.cs.
"""
import os
import re
import sys

IDENTITY = "tools/release_identity.txt"
SELF = "python3 LoneWolfArena/tools/qa/release_identity.py"
PACKAGE, CERTIFICATE = "package", "certificate"
FORMS = {
    PACKAGE: re.compile(r"[a-z][a-z0-9_]*(?:\.[a-z][a-z0-9_]*)+"),
    CERTIFICATE: re.compile(r"[0-9a-f]{64}"),
}
# (the test builds' own apps, never the release's: BuildInfo.cs, ProjectSetup.cs, GoldenBuild.cs)
TEST_APPS = ("com.lonewolf.arena.unity", "com.lonewolf.arena.unity.goldens", "com.lonewolf.arena.world")
# Where the code names the two itself: (file, which of the two, how it stands there).
PLACES = (
    ("Unity/Assets/WolfArena/Scripts/Core/BuildInfo.cs", PACKAGE, r'\bconst string ReleasePackage = "([^"]*)";'),
    ("Unity/Tools/uwrun.sh", PACKAGE, r'(?m)^RELEASE_PACKAGE="([^"]*)"'),
    ("server/dl/src/page.js", CERTIFICATE, r"(?m)^export const SIGNING_CERT_SHA256 = '([^']*)';"),
    ("server/dl/tools/pack.sh", PACKAGE, r'(?m)^GAME="([^"]*)"'),
    ("export_presets.cfg", PACKAGE, r'(?m)^package/unique_name="([^"]*)"'),
    ("tools/ci/emulator_test.sh", PACKAGE, r"\bPKG=([\w.]+)"),
    ("tools/qa/cloudphone/vsphone.py", PACKAGE, r'(?m)^PACKAGE = "([^"]*)"'),
    ("server/dl/test/pack.test.mjs", PACKAGE, r"(?m)^const PKG = '([^']*)';"),
)
# Tests that hold what the code says of the package, word for word: the switch writes the new one into them too.
TESTS = ("Unity/Assets/WolfArena/Tests/Editor/FramePacingOffTests.cs", "Unity/Assets/WolfArena/Tests/Editor/ReleaseModeTests.cs",
         "Unity/Tools/test_uwrun.sh", "server/dl/test/pack.test.mjs")


class Refused(Exception):
    """Why nothing was done."""


def renamed(text, old, new):
    """The text with the package `old` written as `new`: as it stands and with its dots escaped (in a test's regular
    expression), never inside a longer one (com.lonewolf.arena.unity, the test app)."""
    for dot in (".", "\\."):
        text = re.sub(r"(?<![\w.])%s(?!\w|\\?\.[a-z])" % re.escape(old.replace(".", dot)), lambda m: new.replace(".", dot), text)
    return text


def read(game, path):
    try:
        with open(os.path.join(game, *path.split("/")), encoding="utf-8", newline="") as f:
            return f.read()
    except OSError as error:
        raise Refused("cannot read %s: %s" % (path, error.strerror))


def identity(game):
    """{package: ..., certificate: ...} as tools/release_identity.txt has them."""
    text, out = read(game, IDENTITY), {}
    for kind, form in FORMS.items():
        found = re.findall(r"(?m)^%s ([^ \n]*)$" % kind, text)
        if len(found) != 1 or not form.fullmatch(found[0]):
            raise Refused("%s has no line '%s <...>' of the release's, or more than one" % (IDENTITY, kind))
        out[kind] = found[0]
    return out


def problems(game):
    """Each place that does not say what tools/release_identity.txt says, one text each, then the command that ends it."""
    want, out = identity(game), []
    for path, kind, form in PLACES:
        said = set(re.findall(form, read(game, path)))
        if not said:
            out.append("%s does not say the release's %s where it is looked for (PLACES in tools/qa/release_identity.py)" % (path, kind))
        elif said != {want[kind]}:
            out.append("%s is not in step: its %s is %s, the release's is %s (%s)"
                       % (path, kind, ", ".join(sorted(said - {want[kind]})), want[kind], IDENTITY))
    if out:
        out.append("-> %s switch %s %s" % (SELF, want[PACKAGE], want[CERTIFICATE]))
    return out


def switch(game, package, certificate):
    """Writes both everywhere: (the files that changed, the packages that were named there before)."""
    certificate = certificate.replace(":", "").lower()
    if not FORMS[PACKAGE].fullmatch(package) or package in TEST_APPS:
        raise Refused("'%s' cannot be the release's package (small letters, digits and _ in two or more parts joined by \".\"; no test app's)" % package)
    if not FORMS[CERTIFICATE].fullmatch(certificate):
        raise Refused("not the SHA-256 of a certificate (64 hex digits)")
    new, old = {PACKAGE: package, CERTIFICATE: certificate}, {identity(game)[PACKAGE]}
    texts = {path: read(game, path) for path in (IDENTITY, *(place[0] for place in PLACES), *TESTS)}
    before = dict(texts)
    for path, kind, form in ((IDENTITY, PACKAGE, r"(?m)^package ([^ \n]*)$"), (IDENTITY, CERTIFICATE, r"(?m)^certificate ([^ \n]*)$"), *PLACES):
        text = texts[path]
        if kind == PACKAGE:
            old.update(re.findall(form, text))
        # (from the last one to the first, so the ones before it stay where they were found)
        for m in reversed(list(re.finditer(form, text))):
            text = text[:m.start(1)] + new[kind] + text[m.end(1):]
        texts[path] = text
    old.discard(package)
    for path in TESTS:
        for name in old:
            texts[path] = renamed(texts[path], name, package)
    changed = [path for path in texts if texts[path] != before[path]]
    for path in changed:
        with open(os.path.join(game, *path.split("/")), "w", encoding="utf-8", newline="") as f:
            f.write(texts[path])
    return changed, sorted(old)


def mentions(game, package):
    """The other files of the game that still name this package (comments, documents, samples of tests)."""
    out = []
    for folder, folders, files in os.walk(game):
        folders[:] = sorted(d for d in folders if d not in ("node_modules", "Goldens", "assets", "Library", "Logs", "Temp", "obj", "bin", ".git", ".godot"))
        for name in sorted(files):
            if name.endswith((".cs", ".sh", ".py", ".mjs", ".js", ".txt", ".toml", ".cfg", ".gd", ".yml")):
                path = os.path.join(folder, name)
                with open(path, encoding="utf-8", errors="replace") as f:
                    text = f.read()
                if renamed(text, package, "") != text:
                    out.append(os.path.relpath(path, game).replace(os.sep, "/"))
    return out


def say(text):
    print("release_identity: " + text)


def main(args):
    game = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
    if args[:1] == ["--game"] and len(args) > 1:
        game, args = args[1], args[2:]
    try:
        if args and args[0] == "switch" and len(args) == 3:
            changed, old = switch(game, args[1], args[2])
            for path in changed or ["nothing: every place says so already"]:
                say("wrote " + path if changed else path)
            wrong = problems(game)
            if wrong:
                raise Refused("; ".join(wrong))
            if changed:
                say("left to do: 1. commit them  2. the key folder of the build machine gets the owner's key of this certificate")
                say("  3. Unity/Tools/install_uwrun.sh there (its copy names the package)  4. deploy the download page (server/dl)")
            for name in old:
                rest = mentions(game, name)
                say("%d other files still name %s in their words (comments, documents, samples): read them, and change what is no history:" % (len(rest), name))
                for path in rest:
                    say("  " + path)
            return 0
        if args:
            print(__doc__.strip())
            return 2
        wrong = problems(game)
        for text in wrong:
            say(text)
        if not wrong:
            say("every place says the same: package %(package)s, certificate %(certificate)s" % identity(game))
        return 1 if wrong else 0
    except Refused as error:
        say(str(error))
        return 2 if args else 1


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
