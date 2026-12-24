#!/usr/bin/env python3
"""The three lists of the versions the game went out with, kept the same:

  tools/version_codes.txt                            every version code given out, and each one that was skipped
  server/diag/src/diag.js (NEWEST)                   the newest of them: the crash server takes no report from a
                                                     later build
  Unity/Assets/WolfArena/Scripts/Core/BuildInfo.cs   the releases: the next release build goes above them all
  (GodotReleases, UnityReleases)

  python3 LoneWolfArena/tools/qa/release_codes.py                                     is one of them behind? and the
                                                                                      next free code
  python3 LoneWolfArena/tools/qa/release_codes.py add <code> <x.y.z> [<YYYY-MM-DD>]   writes a release into all three
                                                                                      (the date: today in India)

THE DAY OF A RELEASE, in this order:
  1. build it with the next free code: Unity/Tools/build_apk.sh --release --version-code <n> --version-name <x.y.z>
  2. `add` it here and commit the three files (from then on no release build takes its code again)
  3. deploy the crash server with them (server/diag/README.txt, DEPLOY 6)
  4. only then does the APK leave the machine (the download site, a store, anybody's phone)

A code below the new one that nobody got is written down as skipped. A list that has the release already stays as it
is, so `add` also brings up the one that is behind. --game <folder> before all of it works on another copy of the
game's folder (a try; the tests).

Exit code: 0 the three are the same; 1 they are not (each fault printed, with the command that ends it); 2 not a
command, or a release that cannot be: nothing is written. The tests that ask it: tools/qa/test_release_tools.py and the
Unity project's Tests/Server/ServerVersionRulesTests.cs; server/diag/test/diag.test.mjs compares the first two.
"""
import datetime
import os
import re
import sys

CODES = "tools/version_codes.txt"
DIAG = "server/diag/src/diag.js"
INFO = "Unity/Assets/WolfArena/Scripts/Core/BuildInfo.cs"
SELF = "python3 LoneWolfArena/tools/qa/release_codes.py"
SKIPPED = "skipped"   # (what stands for the version name in the line of a code that nobody got)
LINE_RE = re.compile(r"([1-9][0-9]*) ([^ ]+) ([0-9]{4}-[0-9]{2}-[0-9]{2})")
NEWEST_RE = re.compile(r"^const NEWEST = ([0-9]+);$", re.M)
# (as BuildInfo.ReleaseNameProblem wants a release's name, and of at most 3 digits a number: the crash server's VER_RE)
NAME_RE = re.compile(r"(?:0|[1-9][0-9]{0,2})(?:\.(?:0|[1-9][0-9]{0,2})){1,3}")
SHIPPED_RE = re.compile(r'new\s+ShippedVersion\(\s*"([^"]*)"\s*,\s*([0-9]+)\s*\)')


class Refused(Exception):
    """Why nothing was done."""


def table_re(field):
    return re.compile(r"(\bShippedVersion\[\]\s+%s\s*=\s*)\{(.*?)\};" % field, re.S)


def numbers(name):
    return [int(n) for n in name.split(".")] if NAME_RE.fullmatch(name) else None


def lower(a, b):
    """Is the version name `a` lower than `b` ("1.15" is "1.15.0")? False when one of them is no plain name."""
    x, y = numbers(a), numbers(b)
    if x is None or y is None:
        return False
    n = max(len(x), len(y))
    return x + [0] * (n - len(x)) < y + [0] * (n - len(y))


class Lists:
    """What the three files say (their texts: {path: text})."""

    def __init__(self, texts):
        self.texts = dict(texts)
        self.given = []   # version_codes.txt: (code, name or SKIPPED), from top to bottom
        for line in self.texts[CODES].splitlines():
            if not line.strip() or line.startswith("#"):
                continue
            m = LINE_RE.fullmatch(line)
            if m is None:
                raise Refused("%s: no line of it: %s (<code> <x.y.z, or %s> <YYYY-MM-DD>)" % (CODES, line, SKIPPED))
            self.given.append((int(m[1]), m[2]))
        newest = NEWEST_RE.findall(self.texts[DIAG])
        if not self.given or len(newest) != 1:
            raise Refused("%s has no line of a code" % CODES if not self.given else "%s has no line const NEWEST = <code>;" % DIAG)
        self.newest = int(newest[0])
        self.godot, self.unity = self.table("GodotReleases"), self.table("UnityReleases")
        top = re.search(r"\bconst\s+int\s+TestCodeBase\s*=\s*([0-9]+)\s*;", self.texts[INFO])
        if not self.godot or top is None:
            raise Refused("%s has no GodotReleases or no TestCodeBase" % INFO)
        self.top = int(top[1])   # (a release's code is at most this: the test builds' are above it)

    def table(self, field):
        m = table_re(field).search(self.texts[INFO])
        if m is None:
            raise Refused("%s has no table %s" % (INFO, field))
        return [(int(code), name) for name, code in SHIPPED_RE.findall(re.sub(r"//[^\n]*", "", m[2]))]

    def highest(self):
        """The highest release: (code, name)."""
        return max(self.godot + self.unity)

    def next_free(self):
        return max(max(code for code, _ in self.given), self.newest, self.highest()[0]) + 1

    def releases(self):
        """Every release that one of the three knows went out: {code: name, or None when only its number is known}."""
        known = {code: name for code, name in self.given if name != SKIPPED}
        known.update(self.unity)
        if self.newest > max(code for code, _ in self.given):
            known.setdefault(self.newest, dict(self.godot).get(self.newest))
        return known

    def problems(self):
        """Where the three differ, one text each; the command that ends a difference comes with it."""
        out = []
        codes = [code for code, _ in self.given]
        given, unity, godot = dict(self.given), dict(self.unity), dict(self.godot)
        if codes != sorted(set(codes), reverse=True):
            out.append("%s: the newest code first, each code once" % CODES)
        gaps = sorted(set(range(min(codes), max(codes))) - set(codes))
        if gaps:
            out.append("%s says nothing of %s: a line for each, given out or %s" % (CODES, ", ".join(map(str, gaps)), SKIPPED))
        names = [name for name in given.values() if name != SKIPPED]
        for name in sorted({n for n in names if names.count(n) > 1}):
            out.append("%s: two codes have the version name %s" % (CODES, name))
        if [code for code, _ in self.unity] != sorted(unity):
            out.append("%s: UnityReleases goes from the oldest release to the newest, each code once" % INFO)
        known = self.releases()
        for code, name in sorted(known.items()):
            called = "%d (%s)" % (code, name) if name else str(code)
            write = "\n    -> %s add %d %s" % (SELF, code, name or "<x.y.z>")
            told = {n for n in (given.get(code), unity.get(code), godot.get(code)) if n is not None}
            if len(told) > 1:
                out.append("the code %d is %s: %s and %s do not say the same" % (code, " and ".join(sorted(told)), CODES, INFO))
                continue
            if code not in given:
                out.append("%s is behind: it lacks the release %s%s" % (CODES, called, write))
            if code not in unity and code not in godot:
                out.append("%s is behind: UnityReleases lacks the release %s, and the next build could take its code again%s"
                           % (INFO, called, write))
            if code == max(known) and code > self.newest:
                out.append("%s is behind: NEWEST is %d, and the crash server would take no report from the release %s%s"
                           % (DIAG, self.newest, called, write))
        return out

    def add(self, code, name, date):
        """The three with this release: (Lists, what was written). Raises Refused when it cannot be a release."""
        if not NAME_RE.fullmatch(name):
            raise Refused("the version name '%s' is not 2 to 4 numbers of at most 3 digits joined by \".\"" % name)
        given, unity, godot = dict(self.given), dict(self.unity), dict(self.godot)
        known = self.releases()
        if given.get(code) == SKIPPED:
            raise Refused("the code %d is written down as skipped: nobody got it; the next free code is %d" % (code, self.next_free()))
        for told in (known.get(code), godot.get(code)):
            if told not in (None, name):
                raise Refused("the code %d is the release %s's: two builds never share a code; the next free code is %d" % (code, told, self.next_free()))
        for other, called in known.items():
            if called == name and other != code:
                raise Refused("the version name %s went out with the code %d: a new release has a new name" % (name, other))
        if code not in known and code not in godot:
            best, called = self.highest()
            if code < self.next_free():
                raise Refused("the code %d is below %d, the next free one: Android installs an update only over a lower code" % (code, self.next_free()))
            if lower(name, called):
                raise Refused("the version name %s is lower than %s (the code %d's): players would see the version go back" % (name, called, best))
        if code > self.top:
            raise Refused("the code %d is above %d: the codes from there on are the test builds' (BuildInfo.TestCodeBase)" % (code, self.top))
        texts, did = dict(self.texts), []
        lines = [(code, name)] if code not in given else []
        lines += [(c, SKIPPED) for c in range(code - 1, max(given), -1)]
        if lines:
            texts[CODES] = with_lines(texts[CODES], lines, date)
            did.append("%s: %s" % (CODES, "; ".join("%d %s %s" % (c, n, date) for c, n in lines)))
        if code > self.newest:
            texts[DIAG] = NEWEST_RE.sub("const NEWEST = %d;" % code, texts[DIAG])
            did.append("%s: NEWEST = %d (was %d)" % (DIAG, code, self.newest))
        if code not in unity and code not in godot:
            texts[INFO] = with_release(texts[INFO], code, name)
            did.append('%s: UnityReleases has ("%s", %d)' % (INFO, name, code))
        after = Lists(texts)
        wrong = after.problems()
        if wrong:
            raise Refused("with this release the three lists would still differ:\n" + "\n".join("  " + w for w in wrong))
        return after, did


def with_lines(text, lines, date):
    """version_codes.txt with these (code, name) in their places, the newest first."""
    out = text.splitlines(keepends=True)
    if out and not out[-1].endswith("\n"):
        out[-1] += "\n"
    for code, name in lines:
        at = len(out)
        for i, line in enumerate(out):
            m = LINE_RE.fullmatch(line.rstrip("\n"))
            if m is not None and int(m[1]) < code:
                at = i
                break
        out.insert(at, "%d %s %s\n" % (code, name, date))
    return "".join(out)


def with_release(text, code, name):
    """BuildInfo.cs with this release in its place in UnityReleases."""
    m = table_re("UnityReleases").search(text)
    rows, at = [], None
    for line in m[2].split("\n"):
        entry, slashes, note = line.partition("//")
        found = SHIPPED_RE.search(entry)
        if found is not None:
            if int(found[2]) > code and at is None:
                at = len(rows)
            entry = "            " + entry.strip().rstrip(",") + "," + (" " if slashes else "")
        if line.strip():
            rows.append(entry + slashes + note)
    rows.insert(len(rows) if at is None else at, '            new ShippedVersion("%s", %d),' % (name, code))
    return text[:m.start()] + m[1].rstrip() + "\n        {\n" + "\n".join(rows) + "\n        };" + text[m.end():]


def read(game):
    texts = {}
    for path in (CODES, DIAG, INFO):
        try:
            with open(os.path.join(game, *path.split("/")), encoding="utf-8", newline="") as f:
                texts[path] = f.read()
        except OSError as error:
            raise Refused("cannot read %s: %s" % (path, error.strerror))
    return Lists(texts)


def write(game, before, after):
    for path, text in after.texts.items():
        if text != before.texts[path]:
            with open(os.path.join(game, *path.split("/")), "w", encoding="utf-8", newline="") as f:
                f.write(text)


def say(text):
    print("release_codes: " + text)


def main(args):
    game = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
    if args[:1] == ["--game"] and len(args) > 1:
        game, args = args[1], args[2:]
    try:
        lists = read(game)
        if args and args[0] == "add" and len(args) in (3, 4):
            india = datetime.timezone(datetime.timedelta(hours=5, minutes=30))
            date = args[3] if len(args) == 4 else datetime.datetime.now(india).date().isoformat()
            try:
                datetime.date.fromisoformat(date)
                good = LINE_RE.fullmatch("1 1.0 " + date) is not None
            except ValueError:
                good = False
            if not good:
                raise Refused("the date '%s' is not YYYY-MM-DD" % date)
            if not re.fullmatch(r"[1-9][0-9]{0,6}", args[1]):
                raise Refused("the version code '%s' is not a plain number" % args[1])
            after, did = lists.add(int(args[1]), args[2], date)
            write(game, lists, after)
            for text in did or ["nothing to do: the three have %s (%s) already" % (args[1], args[2])]:
                say(text)
            if did:
                say("commit them, then deploy the crash server (server/diag/README.txt, DEPLOY 6); only then does the APK leave the machine")
            return 0
        if args:
            print(__doc__.strip())
            return 2
        wrong = lists.problems()
        for text in wrong:
            say(text)
        if wrong:
            return 1
        newest = max(lists.releases())
        say("the three lists are the same: the newest release is %d (%s)" % (newest, lists.releases()[newest]))
        say("the next free code is %d; a version name above %s" % (lists.next_free(), lists.highest()[1]))
        return 0
    except Refused as error:
        say("%s; nothing written" % error if args else str(error))
        return 2 if args else 1


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
