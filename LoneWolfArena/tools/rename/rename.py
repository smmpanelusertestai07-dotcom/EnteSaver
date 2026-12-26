#!/usr/bin/env python3
"""rename.py: the game's new name, package, signing certificate and domain, everywhere in one step.

    rename.py --name "TWO WORDS" --short WORD --package a.b.c --domain example.com
              [--cert SHA256] [--words FILE] --check | --write [--root DIR] [--places] [--kept]

  --name     the new name, in letters and spaces; with an abbreviation in it as it is to be read, "Two WDS" (HOW IT IS WRITTEN)
  --short    the one word that stands for it where the old short name stood (the test app's label)
  --package  the new Android package; the test apps and the build stamp get the same endings as before
  --domain   the new domain; the servers' names on it are table.txt's rows [address ...]
  --cert     the new signing certificate's SHA-256 (64 hex digits, with or without ":"), for the download page
  --words    the new names of modes, maps, outfits, avatars, banners, sides and phrases (words.sample.txt)
  --check    changes nothing: says what would change, what is still open and what it does not know
  --write    makes the changes (all of them, or none when there is a place it does not know)
  --root     the folder that holds LoneWolfArena/ (default: the one this file is in)
  --places   prints every place, before and after; --kept prints every place that stays, with its row

table.txt, beside this file, is the one table: each kind of place where the old name (or a relative of it) stands,
with its decision CHANGE, KEEP or WORDS and the reason. This program holds no list of places: it reads the table,
finds the places by what stands there (never by line number), and stops at any place no row of the table covers.
So after a merge it is simply run again: it changes what is new, leaves what is done, and names what it does not know.

HOW IT IS WRITTEN: a place keeps its own way of writing: TWO WORDS, Two Words, two words, TwoWords, twowords,
Two%20Words, a phrase that a line end parts, a package with dots, slashes or escaped dots, a text as the hex digits of its
bytes (some goldens hold what the old game said in this way). "a" and "an" before the name follow the new word. A name
given all in capitals is "Two Wds" in a sentence; one given with small letters keeps the capitals it was given with.
What it never touches: file and folder names, .meta files (so every GUID stays), line endings, encodings and a file's
own rights. Only this folder's files name the old words after a run.

EXIT CODES: 0 done, nothing open | 1 a place that no row covers (file:line; nothing was written) | 2 wrong use, a
table or a words file that does not read, or a tree that has another new name already | 3 done, but something is
open: old words without a new word, no certificate, or a program of the table that did not end well afterwards.
"""
import argparse
import bisect
import collections
import configparser
import functools
import json
import os
import re
import subprocess
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
GAME = "LoneWolfArena"          # the game's folder in the repository (it keeps its name)
TABLE = "table.txt"
OWN = GAME + "/tools/rename/"   # this folder: it must name the old words

# Folders that are no part of the repository (made by builds, installs and editors), left out where git is not asked.
NOT_OURS = {".git", ".godot", ".wrangler", ".gradle", ".idea", ".vs", ".vscode", "__pycache__", "node_modules", "Library",
            "Temp", "Logs", "UserSettings", "MemoryCaptures", "Builds", "Build", "obj", "bin", "TestResults"}

DOES = ("CHANGE", "KEEP", "WORDS", "LOOK", "MAKE")
FIELDS = {"do", "files", "not", "in", "what", "line", "becomes", "why", "once", "done", "scope", "old", "exact", "stays", "near",
          "most", "all", "words", "run", "folder", "when", "fill", "with", "column"}
AROUND = 200                    # letters on each side of an old word that a row may look at

# a gap between two words of a phrase: a space, a URL's %20, or a line end with the next line's indent and comment mark
GAP = r"(?:[ \t\u00a0]+|%20|[ \t]*\r?\n[ \t]*(?:///?|\*|\#|--)?[ \t]*)"
# a dot of a package or an address: plain, escaped once or twice for a regular expression, or a folder's "/"
DOT = r"(?:\\{0,2}\.|/)"
# where a word starts: no letter before it, but a line end or a tab written as an escape may be ("\nTWO WORDS")
START = r"(?:(?<![A-Za-z])|(?<=(?<!\\)\\[nrt]))"


class Wrong(Exception):
    """Wrong use, or a table, words file or tree that this program cannot work with (exit code 2)."""


# ---------------------------------------------------------------- the new values

NAME_RE = re.compile(r"[A-Za-z]{2,}(?: [A-Za-z]{2,}){0,3}")
WORD_RE = re.compile(r"[A-Za-z]{2,}")
PACKAGE_RE = re.compile(r"[a-z][a-z0-9_]*(?:\.[a-z][a-z0-9_]*){1,4}")
DOMAIN_RE = re.compile(r"(?!-)[a-z0-9-]{1,63}(?<!-)(?:\.(?!-)[a-z0-9-]{1,63}(?<!-))*\.[a-z][a-z0-9-]{0,61}[a-z]")
JAVA_WORDS = set("""abstract assert boolean break byte case catch char class const continue default do double else enum extends
final finally float for goto if implements import instanceof int interface long native new package private protected public return
short static strictfp super switch synchronized this throw throws transient try void volatile while true false null""".split())
# what a new name must not hint at (table.txt, THE OLD WORDS)
OLD_HINTS = re.compile(r"(?i)w[o0]lf|wolves|\b(?:lone|pack|alpha|howl\w*|fangs?|lonewolf)\b")


class New:
    """The new name in every way it is written, the package, the addresses, the certificate and the new words."""

    def __init__(self, name, short, package, domain, cert=None):
        name = " ".join(name.split())
        if not NAME_RE.fullmatch(name):
            raise Wrong('--name: letters and single spaces only, one to four words: "TWO WORDS"')
        if not WORD_RE.fullmatch(short):
            raise Wrong("--short: one word of letters")
        for flag, value in (("--name", name), ("--short", short), ("--package", package.replace(".", " ")), ("--domain", domain)):
            if OLD_HINTS.search(value):
                raise Wrong("%s holds one of the old words" % flag)
        if not PACKAGE_RE.fullmatch(package) or JAVA_WORDS & set(package.split(".")):
            raise Wrong("--package: two to five parts of a-z, 0-9 and _, each starting with a letter, none a word of Java")
        if package.startswith(("com.example", "com.android", "com.google", "android.")):
            raise Wrong("--package: %s is not ours to use" % package)
        if not DOMAIN_RE.fullmatch(domain) or len(domain) > 200:
            raise Wrong("--domain: the bare domain in lower case, as example.com (no https://, no slash)")
        if package == domain:
            raise Wrong("--package: the same text as the domain; a package has its words the other way round (example.com -> com.example...)")
        if cert is not None:
            cert = cert.replace(":", "").strip().lower()
            if not re.fullmatch(r"[0-9a-f]{64}", cert):
                raise Wrong("--cert: 64 hex digits (apksigner's \"certificate SHA-256 digest\")")
        self.words = name.split(" ")
        self.short, self.package, self.domain, self.cert = short, package, domain, cert
        self.hosts = {}         # "api" -> "api.example.com" (the table's ADDRESS rows)
        self.new_words = {}     # (scope, OLD) -> new

    @property
    def upper(self):
        return " ".join(self.words).upper()

    @property
    def title(self):
        return titled(" ".join(self.words))

    @property
    def joined(self):
        return self.title.replace(" ", "")


def titled(text):
    """A capital a word. A text that has capitals and small letters keeps its capitals: "Two WDS" has an abbreviation."""
    keep = text not in (text.upper(), text.lower())
    return " ".join(w[:1].upper() + (w[1:] if keep else w[1:].lower()) for w in text.split(" "))


def cased(old, new, title=None):
    """`new` (words with spaces) in the letter case of `old`: all capitals, no capital, or a capital a word (`title`)."""
    letters = [c for c in old if c.isalpha()]
    if letters and all(c.isupper() for c in letters):
        return new.upper()
    if letters and all(c.islower() for c in letters):
        return new.lower()
    return title or titled(new)


def spaced(old, new):
    """`new` with `old`'s own gaps: a URL's %20, or a line end where `old` had one (between the first two words)."""
    gaps = re.findall(GAP, old)
    if not gaps:
        return new
    if "%20" in gaps:
        return new.replace(" ", "%20")
    broken = next((g for g in gaps if "\n" in g), None)
    return new if broken is None else new.replace(" ", broken, 1)


def dotted(old, new):
    """`new` (a.b.c) with the dots `old` was written with: ".", "\\.", "\\\\." or "/"."""
    dots = re.findall(DOT, old)
    return new.replace(".", dots[0]) if dots else new


def article(word):
    """"a" or "an" before `word`; two or three capitals are read letter by letter ("an FX", "a UK")."""
    if re.match(r"[A-Z]{2,3}(?![A-Za-z])", word):
        return "an" if word[0] in "AEFHILMNORSX" else "a"
    w = word.lower()
    if w.startswith(("one", "once", "eu", "uni", "use", "usu", "uti", "ura")):
        return "a"
    return "an" if w[:1] in "aeiou" or w.startswith(("hour", "honest", "honor", "honour", "heir")) else "a"


# ---------------------------------------------------------------- the table

def glob_re(glob):
    """A path pattern: ** any folders, * within one name, ? one character, {a,b} either."""
    out, i, depth = [], 0, 0
    while i < len(glob):
        c = glob[i]
        if glob.startswith("**/", i):
            out.append("(?:.*/)?")
            i += 3
            continue
        if glob.startswith("**", i):
            out.append(".*")
            i += 2
            continue
        if c == "*":
            out.append("[^/]*")
        elif c == "?":
            out.append("[^/]")
        elif c == "{":
            out.append("(?:")
            depth += 1
        elif c == "}" and depth:
            out.append(")")
            depth -= 1
        elif c == "," and depth:
            out.append("|")
        else:
            out.append(re.escape(c))
        i += 1
    return "".join(out)


class Places:
    """A list of path patterns, one a word; a pattern is under LoneWolfArena/ unless it starts with "/"."""

    def __init__(self, text):
        globs = [g[1:] if g.startswith("/") else GAME + "/" + g for g in text.split()]
        self.re = re.compile("|".join("(?:%s)" % glob_re(g) for g in globs) if globs else r"(?!)")
        self.named = {g for g in globs if not re.search(r"[*?{]", g)}       # (the files it names in full)

    def __contains__(self, path):
        return self.re.fullmatch(path) is not None


KINDS = {"code", "string", "comment", "text", "hex"}      # which part of a file a place is in (class Kinds)
MACRO = re.compile(r"@([A-Za-z._]+~?)@")
WORD = r"@([a-z][a-z ]*):([^@\n]+)@"     # the words file's new word for an old one, @size:DUO@, or for the one that a group holds, @size:<w>@
PIECE = re.compile(r"@([A-Za-z._]+~?)@|" + WORD + r"|\\g<(\w+)>|\\(\d)|\\([nt\\])")


class Row:
    """One row of the table: a kind of place and its decision."""

    def __init__(self, name, fields, new):
        self.name, self.new = name, new
        unknown = set(fields) - FIELDS
        if unknown:
            raise Wrong("%s [%s]: no field %s" % (TABLE, name, ", ".join(sorted(unknown))))
        self.do = fields.get("do", "")
        if self.do not in DOES:
            raise Wrong("%s [%s]: do is one of %s" % (TABLE, name, ", ".join(DOES)))
        self.why = " ".join(fields.get("why", "").split())
        if not self.why:
            raise Wrong("%s [%s]: no why" % (TABLE, name))
        self.fields = fields
        self.files = Places(fields.get("files", ""))
        self.but = Places(fields.get("not", ""))
        self.kinds = set(fields["in"].split()) if "in" in fields else KINDS
        bad = self.kinds - KINDS - {"path"}
        if bad:
            raise Wrong("%s [%s]: in: %s" % (TABLE, name, ", ".join(sorted(bad))))
        self.whole = fields.get("all") == "yes"
        self.once = fields.get("once") == "yes"
        self.wide = "**" in fields.get("files", "") and not self.once and "done" not in fields      # (looks only near an old word)
        self.scope, self.old = fields.get("scope"), fields.get("old")
        self.exact = fields.get("exact") == "yes"
        self.stays = fields.get("stays") == "yes"
        self.column = fields.get("column") == "yes"
        self.most = int(fields["most"]) if "most" in fields else None
        self.near = Places(fields["near"]) if "near" in fields else None
        what = fields.get("what")
        if self.do == "WORDS":
            if not self.scope or not self.old:
                raise Wrong("%s [%s]: WORDS needs scope and old" % (TABLE, name))
            if what is None:
                what = r"@start@%s(?![A-Za-z])" % GAP_BETWEEN.join(re.escape(w) for w in self.old.split(" "))
                if not self.exact:
                    what = "(?i:" + what + ")"
            fields.setdefault("becomes", "@word~@" if not self.exact else "@word@")
        elif self.do == "MAKE":
            if not fields.get("run") or not fields.get("folder"):
                raise Wrong("%s [%s]: MAKE needs run and folder" % (TABLE, name))
        elif not self.whole and what is None:
            raise Wrong("%s [%s]: no what" % (TABLE, name))
        self.words = fields.get("words", "").split()
        if self.do == "LOOK" and "path" not in self.kinds and not self.words:
            raise Wrong("%s [%s]: LOOK needs words (small letters; one of them is in everything it finds)" % (TABLE, name))
        if self.do == "WORDS":
            self.words = [max(re.findall("[a-z0-9]+", self.old.lower()), key=len)]
        self.what = self.pattern(what) if what is not None else None
        self.line = self.pattern(fields["line"]) if "line" in fields else None
        self.done = self.pattern(fields["done"]) if "done" in fields else None
        self.becomes = fields.get("becomes")
        if self.do == "CHANGE" and self.becomes is None:
            raise Wrong("%s [%s]: CHANGE needs becomes" % (TABLE, name))
        if self.once and self.done is None:
            raise Wrong("%s [%s]: once needs done (how the place looks afterwards)" % (TABLE, name))
        self.named = re.findall(WORD, "%s %s" % (self.becomes or "", fields.get("with", "")))      # (the words of the words file that it writes)

    def pattern(self, text):
        def macro(m):
            key = m.group(1)
            if key == "_":
                return GAP
            if key == ".":
                return DOT
            if key == "start":
                return START
            if key == "domain.":            # (its dots plain, or escaped in a pattern of the file)
                return DOT.join(re.escape(part) for part in self.new.domain.split("."))
            value = self.value(key, None)
            if value is None and key != "cert":
                raise Wrong("%s [%s]: @%s@ has no value here" % (TABLE, self.name, key))
            return r"(?!)" if value is None else re.escape(value)
        if text.startswith("(?i)"):
            text = "(?i:%s)" % text[4:]     # (so that rows can be joined to one pattern)
        try:
            return re.compile(MACRO.sub(macro, text), re.M)
        except re.error as error:
            raise Wrong("%s [%s]: %s" % (TABLE, self.name, error))

    def value(self, key, match):
        """What @key@ stands for; `match`: the place, for the keys that end in "~" (written as it was there)."""
        new = self.new
        plain = {"NAME": new.upper, "Name": new.title, "name": new.title.lower(), "Joined": new.joined, "JOINED": new.joined.upper(),
                 "joined": new.joined.lower(), "SHORT": new.short.upper(),
                 "package": new.package, "domain": new.domain, "cert": new.cert,
                 "package_parts": '", "'.join(new.package.split(".")),
                 "package_end": new.package[-15:].replace(".", "\\.")}      # (all a phone writes of an app's name in a crash's line)
        if key in plain:
            return plain[key]
        if key in new.hosts:
            return new.hosts[key]
        if match is None:
            return None
        there = match.groupdict().get("n") or match.group(0)
        if key == "name~":
            return spaced(there, cased(there, new.title, new.title))
        if key == "joined~":
            return cased(there, new.title, new.title).replace(" ", "")
        if key == "package~":
            return dotted(there, new.package.upper() if there.isupper() else new.package)
        if key == "domain~":
            return dotted(there, new.domain)
        if key == "domain_alone~":          # (in a pattern: not where it is a part of the package)
            before, held, after = new.package.partition(new.domain)
            return dotted(there, new.domain if not held else "(?<!%s)%s" % (before, new.domain) if before else "%s(?!%s)" % (new.domain, after))
        if key == "host~":                  # (the server's own part and the domain each in the case they had)
            own, dot, rest = new.hosts[match.group("w").lower()].partition(".")
            tail = there[len("wa-") + len(match.group("w")):]
            return dotted(there, (own.upper() if match.group("w").isupper() else own) + dot + (rest.upper() if tail.isupper() else rest))
        if key == "title_fits~":            # (a size in a style sheet: smaller for a word of more than ten letters)
            longest = max(len(w) for w in new.words)
            return there if longest <= 10 else "calc(%s * %.2f)" % (there, 1050 // longest / 100)
        if key == "bar_fits~":              # (the style sheet's sizes from 26 to 13 px: the first that has room for the name)
            sizes = (("h3", 12), ("h4", 14), ("xl", 15), ("l", 17), ("m", 19), ("s", 22))
            return next(("--fs-" + size for size, most in sizes if len(new.upper) <= most), "--fs-xs")
        if key == "word":
            return new.new_words[(self.scope, self.old)]
        if key == "word~":
            return spaced(there, cased(there, new.new_words[(self.scope, self.old)]))
        return None

    def ready(self, match):
        """Whether each word that this row writes has a new one. If not, the place is left to the rows below, which go word by
        word and say what is open."""
        return all(self.word(scope, old, match) is not None for scope, old in self.named)

    def word(self, scope, old, match):
        return self.new.new_words.get((scope, match.group(old[1:-1]) if old.startswith("<") else old))

    def new_text(self, match):
        def piece(m):
            key, scope, old, name, number, sign = m.groups()
            if scope is not None:
                return self.word(scope, old, match)
            if key is not None:
                value = self.value(key, match)
                if value is None:
                    raise Wrong("%s [%s]: @%s@ has no value here" % (TABLE, self.name, key))
                return value
            if sign is not None:
                return {"n": "\n", "t": "\t", "\\": "\\"}[sign]
            return match.group(name if name is not None else int(number)) or ""
        text = PIECE.sub(piece, self.becomes)
        if "fill" in self.fields:           # as long as it was before
            room = len(match.group(0)) - len(text)
            if room < 0:
                raise Wrong("%s [%s]: the new text is %d letters too long for this place" % (TABLE, self.name, -room))
            text += self.fields["fill"] * room
        return text

    @property
    def open(self):
        """An old word that the words file has no new word for, or a certificate that was not given."""
        if self.do == "WORDS":
            return (self.scope, self.old) not in self.new.new_words
        return self.do == "CHANGE" and "@cert@" in self.becomes and self.new.cert is None


GAP_BETWEEN = "@_@"


def read_table(path, new):
    reader = configparser.RawConfigParser(delimiters=("=",), comment_prefixes=("#",), inline_comment_prefixes=None, strict=True,
                                          empty_lines_in_values=False, default_section="no default")
    reader.optionxform = str
    try:
        with open(path, encoding="utf-8", newline=None) as f:
            reader.read_file(f)
    except (OSError, configparser.Error, UnicodeDecodeError) as error:
        raise Wrong("%s: %s" % (path, error))
    fields = [(name, dict(reader.items(name))) for name in reader.sections()]
    for name, f in fields:                  # the addresses first: the other rows name them
        if f.get("do") == "ADDRESS":
            if set(f) != {"do", "old_host", "new_host", "why"}:
                raise Wrong("%s [%s]: an ADDRESS has old_host, new_host and why" % (TABLE, name))
            new.hosts[f["old_host"][len("wa-"):]] = f["new_host"].replace("@domain@", new.domain)
    rows = [Row(name, f, new) for name, f in fields if f.get("do") != "ADDRESS"]
    if not any(r.do == "LOOK" for r in rows):
        raise Wrong("%s: no LOOK row (what the program looks for)" % path)
    asked = {(r.scope, r.old) for r in rows if r.do == "WORDS"}
    for r in rows:
        if r.do == "LOOK" and r.what.search(new.cert or ""):
            raise Wrong("--cert: %s (%s [%s])" % (r.why, TABLE, r.name))
        for scope, old in r.named:
            if (scope, old) not in asked and not (old.startswith("<") and any(s == scope for s, _ in asked)):
                raise Wrong('%s [%s]: the table has no %s "%s"' % (TABLE, r.name, scope, old))
    return rows


def read_words(path, rows, new):
    """The words file: one new word a line, "scope | OLD | NEW"; its rules are said in words.sample.txt."""
    asked = {}
    for r in rows:
        if r.do == "WORDS":
            asked.setdefault((r.scope, r.old), r)
    if path is None:
        return
    problems, given = [], {}
    try:
        with open(path, encoding="utf-8-sig") as f:
            lines = f.read().splitlines()
    except (OSError, UnicodeDecodeError) as error:
        raise Wrong("%s: %s" % (path, error))
    for number, line in enumerate(lines, 1):
        if not line.strip() or line.lstrip().startswith("#"):
            continue
        parts = [" ".join(p.split()) for p in line.split("|")]
        where = "%s:%d: " % (os.path.basename(path), number)
        if len(parts) != 3 or not all(parts):
            problems.append(where + 'one line is "scope | OLD | NEW"')
            continue
        scope, old, word = parts
        row = asked.get((scope, old))
        if row is None:
            problems.append(where + 'the table has no %s "%s"' % (scope, old))
            continue
        if (scope, old) in given:
            problems.append(where + '%s "%s" is there twice' % (scope, old))
        if row.exact:
            if not re.fullmatch(r"[A-Za-z0-9 ,.'!?-]+", word):
                problems.append(where + "letters, digits, spaces and , . ' ! ? - only")
        elif not re.fullmatch(r"[A-Z0-9]+(?:(?:%s |['-])[A-Z0-9]+)*" % (",?" if "," in old else ""), word):
            problems.append(where + "capital letters, digits and single spaces only (each place writes it in its own way)")
        if OLD_HINTS.search(word):
            problems.append(where + '"%s" holds one of the old words' % word)
        if row.most is not None and len(word) > row.most:
            problems.append(where + '"%s" has %d characters, and %s has room for %d' % (word, len(word), scope, row.most))
        given[(scope, old)] = word
    by_new = collections.defaultdict(list)
    for (scope, old), word in given.items():
        by_new[(scope, word.upper())].append(old)
    for (scope, word), olds in sorted(by_new.items()):
        if len(olds) > 1:
            problems.append('%s: %s would all be "%s"' % (os.path.basename(path), " and ".join('"%s"' % o for o in olds), word))
    if problems:
        raise Wrong("\n".join(problems))
    new.new_words.update(given)


# ---------------------------------------------------------------- the files

def files_of(root):
    """The repository's own files under the game's folder, and the workflow files: git's list where there is one."""
    where = [GAME, ".github"]
    try:
        top = subprocess.run(["git", "-C", root, "rev-parse", "--show-toplevel"], capture_output=True, text=True)
        if top.returncode == 0 and os.path.realpath(top.stdout.strip()) == os.path.realpath(root):
            got = subprocess.run(["git", "-C", root, "ls-files", "-z", "--cached", "--others", "--exclude-standard", "--", *where],
                                 capture_output=True)
            if got.returncode == 0:
                names = {n.decode("utf-8", "surrogateescape") for n in got.stdout.split(b"\0") if n}
                return sorted(n for n in names if os.path.isfile(os.path.join(root, n)) and not os.path.islink(os.path.join(root, n)))
    except OSError:
        pass
    out = []
    for start in where:
        for folder, folders, names in os.walk(os.path.join(root, start)):
            folders[:] = sorted(d for d in folders if d not in NOT_OURS)
            for name in names:
                path = os.path.join(folder, name)
                if not os.path.islink(path):
                    out.append(os.path.relpath(path, root).replace(os.sep, "/"))
    return sorted(out)


CSHARP = re.compile(r"""
    (?P<comment> //[^\n]* | /\*.*?(?:\*/|\Z) )
  | (?P<string>  (?:\$@|@\$|@)"(?:[^"]|"")*(?:"|\Z) | \$?"(?:\\.|[^"\\\n])*(?:"|$) )
  | '(?:\\.[^'\n]*|[^'\\\n])'
""", re.X | re.S | re.M)


class Kinds:
    """Which part of a C# file a place is in: "code", "string" or "comment"; any other file is "text", and a text that
    stands in a file as hex digits is "hex"."""

    def __init__(self, path, text, coded):
        self.text, self.starts, self.spans = text, None, []
        self.only = "hex" if coded else None if path.endswith(".cs") else "text"

    def fits(self, row, index):
        """Whether the row holds for this part. (A row for a part of C# files holds for the whole of any other file.)"""
        return row.kinds == KINDS or self.only == "text" and row.kinds != {"hex"} or self.at(index) in row.kinds

    def at(self, index):
        if self.only:
            return self.only
        if self.starts is None:
            self.starts = []
            for m in CSHARP.finditer(self.text):
                kind = m.lastgroup
                if kind:
                    self.starts.append(m.start())
                    self.spans.append((m.end(), kind))
        i = bisect.bisect_right(self.starts, index) - 1
        return self.spans[i][1] if i >= 0 and index < self.spans[i][0] else "code"


class Taken:
    """The parts of a text that a row already decided."""

    def __init__(self):
        self.starts, self.ends = [], []

    def free(self, a, b):
        i = bisect.bisect_left(self.starts, b)
        return i == 0 or self.ends[i - 1] <= a

    def take(self, a, b):
        i = bisect.bisect_left(self.starts, a)
        self.starts.insert(i, a)
        self.ends.insert(i, b)

    def covers(self, a, b):
        i = bisect.bisect_right(self.starts, a) - 1
        return i >= 0 and self.ends[i] >= b


Place = collections.namedtuple("Place", "path line row before after")


class Work:
    """What a run finds: the new texts, and each place by its row."""

    def __init__(self):
        self.texts = {}                     # path -> the new bytes
        self.changed, self.kept, self.open, self.unknown = [], [], [], []
        self.make = []                      # the MAKE rows whose files changed: programs to run afterwards


def line_at(text, index):
    a = text.rfind("\n", 0, index) + 1
    b = text.find("\n", index)
    return text[a:len(text) if b < 0 else b].rstrip("\r")


def shown(text, a, b):
    """The place in its line, short enough to read."""
    start, end = text.rfind("\n", 0, a) + 1, text.find("\n", b)
    end = len(text) if end < 0 else end
    lead = max(start, a - 60)
    tail = min(end, b + 60)
    return re.sub(r"\s+", " ", ("..." if lead > start else "") + text[lead:tail] + ("..." if tail < end else "")).strip()


ARTICLE = re.compile(r"(?<![A-Za-z0-9'-])([Aa]|[Aa]n|AN)([ \t]+)\Z")


def parts_near(words, text, low):
    """The parts of a text around these words (small letters; `low`: the text in small letters), none touching another."""
    if len(low) == len(text):
        at = []
        for w in words:
            i = low.find(w)
            while i >= 0:
                at.append((i, i + len(w)))
                i = low.find(w, i + 1)
        at.sort()
    else:                                   # (a letter that is two in small letters: the places would be wrong)
        at = [m.span() for m in re.finditer("|".join(map(re.escape, words)), text, re.I)]
    out = []
    for a, b in at:
        a, b = max(0, a - AROUND), min(len(text), b + AROUND)
        if out and a <= out[-1][1]:
            out[-1][1] = max(out[-1][1], b)
        else:
            out.append([a, b])
    return out


# a text written as hex digits, two for each byte (in small or in capital letters)
HEX = re.compile(r"(?<![0-9A-Za-z])(?:(?:[0-9a-f]{2}){4,}|(?:[0-9A-F]{2}){4,})(?![0-9A-Za-z])")
NO_TEXT = re.compile("[\x00-\x08\x0b\x0c\x0e-\x1f\x7f\udc80-\udcff]")    # what no text has: bytes, a length before a text


@functools.lru_cache(None)
def in_hex(words):
    """These words (given in small letters) as hex digits: in small letters, in capitals, and with a capital first."""
    return tuple(sorted({form(w).encode().hex() for w in words for form in (str.lower, str.upper, str.capitalize)}))


def one_text(path, text, rows, words, work, once, at=None):
    """Applies the rows, in the table's order, to one file's text: the new text, and the places into `work`. `at`: this
    text stands in that line of the file as hex digits."""
    kinds, taken, known, edits = Kinds(path, text, at is not None), Taken(), Taken(), []
    low, parts = text.lower(), {}

    def found(row):
        """The row's matches: all of them, or for a wide row those near an old word (near its own words, if it has some)."""
        if not row.wide and row.do != "LOOK":
            yield from row.what.finditer(text)
            return
        own = tuple(row.words) or words
        if own not in parts:
            parts[own] = parts_near(own, text, low)
        for a, b in parts[own]:
            yield from row.what.finditer(text, a, b)
    lines = [0] + [m.end() for m in re.finditer("\n", text)]

    def show(a, b):
        return ("" if at is None else "in hex: ") + shown(text, a, b)

    def number(index):
        return bisect.bisect_right(lines, index) if at is None else at

    if at is None and any(w in low for w in in_hex(words)):
        for m in HEX.finditer(text):
            inner = bytes.fromhex(m[0]).decode("utf-8", "surrogateescape")
            if any(w in inner.lower() for w in words):
                new = one_text(path, inner, rows, words, work, once, number(m.start()))
                if new != inner and NO_TEXT.search(inner):
                    work.unknown.append("%s:%d: in bytes, where a longer or shorter word does not fit: %s" % (path, number(m.start()), shown(inner, 0, 60)))
                elif new != inner:
                    new = new.encode("utf-8", "surrogateescape").hex()
                    edits.append((*m.span(), new.upper() if m[0].isupper() else new))
    for row in rows:
        if row.do == "LOOK" or row.what is None or "path" in row.kinds or path not in row.files or path in row.but:
            continue
        if row.done is not None:            # what this row made before: it stays, and `once` means once
            made = [m for m in row.done.finditer(text) if taken.free(*m.span())]
            for m in made:
                taken.take(*m.span())
                once[row.name + " done"].append("%s:%d" % (path, number(m.start())))
                work.kept.append(Place(path, number(m.start()), row, show(*m.span()), None))
            if made and row.once:
                continue
        for m in found(row):
            a, b = m.span()
            if (a == b and row.becomes is None) or not taken.free(a, b):
                continue
            if not kinds.fits(row, a):
                continue
            if row.line is not None and not row.line.search(line_at(text, a)):
                continue
            if not row.ready(m):
                if row.done is not None:
                    once[row.name].append("%s:%d" % (path, number(a)))
                if known.free(a, b):        # (a row knows the place: the rows below say what is open in it)
                    known.take(a, b)
                continue
            taken.take(a, b)
            if row.done is not None:
                once[row.name].append("%s:%d" % (path, number(a)))
            if row.do == "KEEP" or (row.stays and row.open):
                work.kept.append(Place(path, number(a), row, show(a, b), None))
                continue
            if row.open:
                work.open.append(Place(path, number(a), row, show(a, b), None))
                continue
            new = row.new_text(m)
            start = a
            if row.becomes in ("@name~@", "@word~@"):       # "a" or "an" before the name follows the new word
                before = ARTICLE.search(text, max(0, a - 8), a)
                if before and taken.free(before.start(), a):
                    said = before.group(1)
                    want = article(row.new.title if row.becomes == "@name~@" else new.lstrip().lower())
                    if said.lower() != want:
                        want = want.upper() if said.isupper() and new[:2].isupper() and len(want) > 1 else want
                        new = (want[:1].upper() + want[1:] if said[0].isupper() else want) + before.group(2) + new
                        start = before.start()
            if row.column:                  # in a table: what stands behind it keeps its column
                gap = re.compile(" {2,}").match(text, b)
                if gap:
                    new, b = new.ljust(gap.end() - start - 1) + " ", gap.end()
            if new != text[start:b]:
                edits.append((start, b, new))
                work.changed.append(Place(path, number(a), row, show(start, b), new))
    for row in rows:
        if row.do != "LOOK" or "path" in row.kinds or path not in row.files or path in row.but:
            continue
        for m in found(row):
            if not kinds.fits(row, m.start()):
                continue
            if not taken.covers(*m.span()) and not known.covers(*m.span()):
                work.unknown.append("%s:%d: %s" % (path, number(m.start()), show(*m.span())))
    edits.sort()
    out, last = [], 0
    for a, b, new in edits:
        if a < last:
            raise Wrong("%s:%d: two rows change the same words" % (path, number(a)))
        out += [text[last:a], new]
        last = b
    return "".join(out + [text[last:]])


def json_problem(path, before, after):
    """Why the new text of a .json file is not as good as the old one ("" when it is)."""
    def read(text):
        doubles = []

        def pairs(items):
            keys = [k for k, _ in items]
            doubles.extend(k for k, n in collections.Counter(keys).items() if n > 1)
            return dict(items)
        try:
            json.loads(text.lstrip("\ufeff"), object_pairs_hook=pairs)
        except ValueError as error:
            return None, str(error)
        return doubles, ""
    old, _ = read(before)
    if old is None:
        return ""                           # it was no JSON before
    new, why = read(after)
    if new is None:
        return "no JSON any more: " + why
    more = sorted(set(new) - set(old))
    return 'the name "%s" would be there twice in one list' % more[0] if more else ""


def look(root, rows):
    """Reads every file and works out the whole change; nothing is written."""
    work, once = Work(), collections.defaultdict(list)
    files = files_of(root)
    if not any(f.startswith(GAME + "/") for f in files):
        raise Wrong("%s: there is no %s/ in it" % (root, GAME))
    away = [r for r in rows if r.do == "KEEP" and r.whole]
    paths = [r for r in rows if r.do in ("KEEP", "LOOK") and "path" in r.kinds and not r.whole]
    need = [r for r in rows if r.what is not None and "path" not in r.kinds]
    words = tuple(sorted({w for r in need for w in r.words}))
    coded = in_hex(words)
    for path in files:
        if path.startswith(OWN):
            continue
        if any(path in r.files and path not in r.but for r in away):
            continue
        named = Taken()
        for r in paths:
            if path in r.files and path not in r.but:
                for m in r.what.finditer(path):
                    if r.do == "KEEP" and named.free(*m.span()):
                        named.take(*m.span())
                    elif r.do == "LOOK" and not named.covers(*m.span()):
                        work.unknown.append("%s: a new file with an old word in its name" % path)
        if path.endswith(".meta"):
            continue
        with open(os.path.join(root, path), "rb") as f:
            data = f.read()
        if b"\0" in data[:8192]:
            continue                        # a picture, a sound, a model: art_list.txt
        try:
            text = data.decode("utf-8")
        except UnicodeDecodeError:
            if re.search(rb"(?i)w[o0]lf|wolves", data):
                work.unknown.append("%s: not UTF-8, and an old word stands in it" % path)
            continue
        low = text.lower()
        mine = [r for r in need if path in r.files and path not in r.but]
        if all(r.wide or r.do == "LOOK" for r in mine) and not any(w in low for w in words) and not any(w in low for w in coded):
            continue
        new = one_text(path, text, mine, words, work, once)
        for r in mine:                      # (not `once`: the file may be missing, or be one of two; its place may not)
            if r.done is not None and not r.once and path in r.files.named \
                    and not any(p.rpartition(":")[0] == path for p in once[r.name] + once[r.name + " done"]):
                work.unknown.append("%s: [%s]: its place is gone: %s" % (path, r.name, r.why))
        if new != text:
            if path.endswith(".json"):
                why = json_problem(path, text, new)
                if why:
                    raise Wrong("%s: %s" % (path, why))
            work.texts[path] = new.encode("utf-8")
    for r in rows:
        if r.once:
            found, done = once.get(r.name, []), once.get(r.name + " done", [])
            if len(found) > 1:
                work.unknown.append("%s: [%s] is there %d times, not once" % (found[1], r.name, len(found)))
            elif not found and not done:
                work.unknown.append("[%s]: its place is gone (%s): %s" % (r.name, r.fields.get("files"), r.why))
        if r.do == "MAKE" and any(p in r.files and p not in r.but for p in work.texts) \
                and ("when" not in r.fields or os.path.isfile(os.path.join(root, GAME, r.fields["when"]))):
            work.make.append(r)
    return work


def run_after(root, rows):
    """Runs the programs of the MAKE rows (one makes a file of other files again, one is a check): the names of those that
    did not end well."""
    bad = []
    for r in rows:
        try:
            done = subprocess.run(r.fields["run"].split(), cwd=os.path.join(root, GAME, r.fields["folder"]), stdin=subprocess.DEVNULL,
                                  capture_output=True, text=True)
            said = "\n".join(filter(None, (done.stdout.strip(), done.stderr.strip()))) if done.returncode else ""
        except OSError as error:
            done, said = None, str(error)
        if done is None or done.returncode:
            bad.append(r.name)
            print("NOT WELL ENDED: [%s]: cd %s/%s && %s\n  %s" % (r.name, GAME, r.fields["folder"], r.fields["run"], said[-2000:].replace("\n", "\n  ")))
    return bad


def names_near(root, rows, new, renamed):
    """A new word that another thing of its kind has already: said before anything is written. In a tree that has the new
    name the run before put it there, and a later branch brought the old one back: a line to look at, no reason to stop.
    There a word that stands nowhere is said too: this program finds the old words only."""
    problems, looks, files = [], [], files_of(root)
    for r in rows:
        if r.do != "WORDS" or r.near is None or r.open:
            continue
        word = new.new_words[(r.scope, r.old)]
        for path in files:
            if path in r.near:
                with open(os.path.join(root, path), encoding="utf-8", errors="replace") as f:
                    text = f.read()
                has_old, has_new = (re.search(r'"%s"' % re.escape(w), text) for w in (r.old, word))
                if has_old and has_new:
                    problems.append('%s "%s": %s has a "%s" already' % (r.scope, r.old, path, word))
                elif not has_old and not has_new:
                    looks.append('%s "%s": neither it nor "%s" stands in %s; a word that the run before put there stays' % (r.scope, r.old, word, path))
    if problems and not renamed:
        raise Wrong("\n".join(sorted(set(problems))))
    return sorted({p + ": right if the run before put it there" for p in problems} | set(looks)) if renamed else []


# where a tree says itself what its game is called: the option, the file, its text there
NOW = (("--package", "Assets/WolfArena/Scripts/Core/BuildInfo.cs", r'\bconst\s+string\s+ReleasePackage\s*=\s*"([^"]*)"'),
       ("--short", "Assets/WolfArena/Scripts/Core/BuildInfo.cs", r'\bconst\s+string\s+TestWorldLabel\s*=\s*"(\S+)'),
       ("--domain", "Assets/WolfArena/Scripts/Core/TestWorldUrl.cs", r'\bconst\s+string\s+GAME_DOMAIN\s*=\s*"([^"]*)"'),
       ("--name", "ProjectSettings/ProjectSettings.asset", r"^  productName: (.+?)\s*$"))


def tree_state(root, new):
    """Whether this tree has the new name already, by its release package. One that has another new name, package, short
    name or domain is refused: this program finds the old words only, so a second new one would change nothing."""
    given = {"--package": new.package, "--short": new.short.upper(), "--domain": new.domain, "--name": new.title}
    renamed = False
    for flag, name, pattern in NOW:
        path = os.path.join(root, GAME, "Unity", name)
        try:
            with open(path, encoding="utf-8-sig") as f:
                m = re.search(pattern, f.read(), re.M)
        except OSError as error:
            if flag != "--package":
                continue                    # (only the package has to be there)
            raise Wrong("%s: %s" % (path, error.strerror))
        if m is None:
            if flag != "--package":
                continue
            raise Wrong("%s: no ReleasePackage" % path)
        if m.group(1) != given[flag] and not OLD_HINTS.search(m.group(1)):
            raise Wrong("%s: this tree has %s already: take the files as they were before that run (git restore), then run again"
                        % (flag, m.group(1)))
        renamed = renamed or flag == "--package" and m.group(1) == new.package
    return renamed


def warnings(root, new):
    """What is allowed but worth a look: said, never a reason to stop."""
    out = []
    if len(new.upper) > 13:
        out.append("the name has %d characters: a phone's home screen shows about 11 to 13 of them" % len(new.upper))
    letters = [w for w in new.words if len(w) < 4 and w.isupper()]
    if letters and new.title != " ".join(new.words):
        keep = letters if len(letters) < len(new.words) else letters[:1]
        out.append('in a sentence the name is "%s"; if %s is an abbreviation, give the name as it is to be read: --name "%s"'
                   % (new.title, " or ".join(keep), " ".join(w if w in keep else titled(w) for w in new.words)))
    folded = re.sub(r"[^a-z]", "", new.title.lower()).replace("l", "i").replace("rn", "m").replace("vv", "w")
    if len(folded) < 6:
        out.append('the name is short: with the setting reserved_names on, a player name that holds "%s" is refused' % new.joined.lower())
    try:
        with open(os.path.join(root, GAME, "server", "dl", "src", "build.js"), encoding="utf-8") as f:
            words = re.findall(r"'((?:\\'|[^'])*)'", re.search(r"const MONEY_WORDS = \[(.*?)\n\];", f.read(), re.S).group(1))
        money = re.compile(r"(?i)\b(?:%s)\b" % "|".join(w.replace("\\\\", "\\") for w in words))
        for text in (new.upper, re.sub(r"(?<=[a-z])(?=[A-Z])", " ", new.joined)):
            m = money.search(text)
            if m:
                out.append('the download page refuses the word "%s" (server/dl/src/build.js MONEY_WORDS), so it would refuse the name'
                           % m.group(0))
                break
    except (OSError, AttributeError, re.error):
        out.append("server/dl/src/build.js: its list of refused words was not read; look at it by hand")
    return out


# ---------------------------------------------------------------- what is said

def by_row(places):
    out = collections.OrderedDict()
    for p in places:
        out.setdefault(p.row.name, []).append(p)
    return out


def say(work, rows, new, args, write):
    order = {r.name: i for i, r in enumerate(rows)}
    print("NEW: %s | %s | %s | %s | %s | %s" % (new.upper, new.title, new.joined, new.short.upper(), new.package, new.domain))
    print("CHANGE: %d places in %d files" % (len(work.changed), len(work.texts)))
    for name, places in sorted(by_row(work.changed).items(), key=lambda x: order[x[0]]):
        print("  %-34s %5d in %3d files" % (name, len(places), len({p.path for p in places})))
        if args.places:
            for p in places:
                print("      %s:%d: %s  ->  %s" % (p.path, p.line, p.before, p.after))
    for r in work.make:
        print("THEN%s: [%s] %s" % ("" if write else " after --write", r.name, r.fields["run"]))
    print("KEEP: %d places" % len(work.kept))
    if args.kept:
        for name, places in sorted(by_row(work.kept).items(), key=lambda x: order[x[0]]):
            print("  %-34s %5d in %3d files" % (name, len(places), len({p.path for p in places})))
            if args.places:
                for p in places:
                    print("      %s:%d: %s" % (p.path, p.line, p.before))
    if work.open:
        print("OPEN: these old words stay, for nothing new was given")
        for name, places in sorted(by_row(work.open).items(), key=lambda x: order[x[0]]):
            row = places[0].row
            what = "--cert was not given" if row.do == "CHANGE" else '%s | %s | ?' % (row.scope, row.old)
            print("  %-34s %5d in %3d files   first: %s:%d   (%s)"
                  % (what, len(places), len({p.path for p in places}), places[0].path, places[0].line, name))
    if work.unknown:
        print("NOT KNOWN: %d places that no row of %s covers%s" % (len(work.unknown), TABLE, "; nothing was written" if write else ""))
        for u in work.unknown:
            print("  " + u)


def main(argv=None):
    parser = argparse.ArgumentParser(prog="rename.py", description="The game's new name, package, certificate and domain in one step.")
    parser.add_argument("--name", required=True)
    parser.add_argument("--short", required=True)
    parser.add_argument("--package", required=True)
    parser.add_argument("--domain", required=True)
    parser.add_argument("--cert")
    parser.add_argument("--words")
    parser.add_argument("--root", default=os.path.normpath(os.path.join(HERE, "..", "..", "..")))
    parser.add_argument("--places", action="store_true")
    parser.add_argument("--kept", action="store_true")
    parser.add_argument("--table", default=os.path.join(HERE, TABLE), help=argparse.SUPPRESS)
    how = parser.add_mutually_exclusive_group(required=True)
    how.add_argument("--check", action="store_true")
    how.add_argument("--write", action="store_true")
    args = parser.parse_args(argv)
    try:
        new = New(args.name, args.short, args.package, args.domain, args.cert)
        rows = read_table(args.table, new)
        read_words(args.words, rows, new)
        near = names_near(args.root, rows, new, tree_state(args.root, new))
        work = look(args.root, rows)
    except Wrong as error:
        print("rename.py: %s" % error, file=sys.stderr)
        return 2
    say(work, rows, new, args, args.write)
    for line in near + warnings(args.root, new):
        print("LOOK AT: " + line)
    if work.unknown:
        return 1
    if args.write:
        for path, data in sorted(work.texts.items()):
            with open(os.path.join(args.root, path), "r+b") as f:
                f.write(data)
                f.truncate()
        print("WRITTEN: %d files" % len(work.texts))
        if run_after(args.root, work.make):
            return 3
    return 3 if work.open else 0


if __name__ == "__main__":
    sys.exit(main())
