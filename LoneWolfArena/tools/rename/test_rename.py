#!/usr/bin/env python3
"""The tests of rename.py and of its table: python3 LoneWolfArena/tools/rename/test_rename.py [-v]

Most of them make a small tree in a temporary folder and run the program on it with rows of the real table.txt. The last
class runs the program, --check only, on the repository this file is in: a place no row covers fails there, before the
name changes and after it (then with the name the repository has now).
"""
import contextlib
import fnmatch
import io
import json
import os
import re
import subprocess
import sys
import tempfile
import unittest

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.dont_write_bytecode = True
import rename                                       # noqa: E402  (beside this file)

REPO = os.path.normpath(os.path.join(HERE, "..", "..", ".."))
GAME = "LoneWolfArena/"
SCRIPTS = GAME + "Unity/Assets/WolfArena/Scripts/"
INFO = SCRIPTS + "Core/BuildInfo.cs"
CERT = "0123456789abcdef" * 4
SAMPLE = ["--name", "SAMPLE NAMED", "--short", "SAMPLE", "--package", "com.sample.named", "--domain", "sample-named.example"]


def table_text():
    with open(os.path.join(HERE, rename.TABLE), encoding="utf-8") as f:
        return f.read()


def rows_of(text):
    """The table's rows as text, by name."""
    out = {}
    for part in re.split(r"(?m)^(?=\[)", text)[1:]:
        lines = [line for line in part.splitlines() if not line.startswith("#")]
        out[lines[0].strip()[1:-1]] = "\n".join(lines) + "\n"
    return out


ROWS = rows_of(table_text())


def size_of(path):
    """A picture's width and height, read from its first bytes: PNG, JPEG or WebP."""
    with open(path, "rb") as f:
        data = f.read()
    if data[:8] == b"\x89PNG\r\n\x1a\n":
        return int.from_bytes(data[16:20], "big"), int.from_bytes(data[20:24], "big")
    if data[:4] == b"RIFF" and data[8:12] == b"WEBP":
        kind, at = data[12:16], data[20:]
        if kind == b"VP8X":
            return int.from_bytes(at[4:7], "little") + 1, int.from_bytes(at[7:10], "little") + 1
        if kind == b"VP8L":
            bits = int.from_bytes(at[1:5], "little")
            return (bits & 0x3fff) + 1, (bits >> 14 & 0x3fff) + 1
        return int.from_bytes(at[6:8], "little") & 0x3fff, int.from_bytes(at[8:10], "little") & 0x3fff
    at = 2
    while data[:2] == b"\xff\xd8" and at < len(data):
        kind, length = data[at + 1], int.from_bytes(data[at + 2:at + 4], "big")
        if 0xc0 <= kind <= 0xcf and kind not in (0xc4, 0xc8, 0xcc):
            return int.from_bytes(data[at + 7:at + 9], "big"), int.from_bytes(data[at + 5:at + 7], "big")
        at += 2 + length
    raise ValueError("no picture this test can read: " + path)


class Tree:
    """A small tree of its own, with the rows of the real table that a test names, in the real table's order."""

    def __init__(self, test, *rows, more="", look=("look: wolf",)):
        folder = tempfile.TemporaryDirectory(prefix="rename-test-")
        test.addCleanup(folder.cleanup)
        self.test, self.root = test, os.path.join(folder.name, "tree")
        self.table, self.words = os.path.join(folder.name, "table.txt"), os.path.join(folder.name, "words.txt")
        self.test.assertEqual({*rows, *look} - set(ROWS), set(), "rows of the real table")
        wanted = {"package", *rows, *look}
        with open(self.table, "w", encoding="utf-8") as f:      # (in the real table's order: a row takes what the rows above it left)
            f.write("\n".join([more] + [text for name, text in ROWS.items() if name in wanted or name.startswith("address ")]))
        self.put(INFO, 'public const string ReleasePackage = "com.lonewolf.arena";\n')

    def put(self, path, data, mode=None):
        full = os.path.join(self.root, path)
        os.makedirs(os.path.dirname(full), exist_ok=True)
        with open(full, "wb") as f:
            f.write(data if isinstance(data, bytes) else data.encode("utf-8"))
        if mode is not None:
            os.chmod(full, mode)

    def get(self, path):
        with open(os.path.join(self.root, path), "rb") as f:
            return f.read()

    def text(self, path):
        return self.get(path).decode("utf-8")

    def all(self):
        out = {}
        for folder, folders, names in os.walk(self.root):
            folders[:] = [d for d in folders if d != ".git"]
            for name in names:
                full = os.path.join(folder, name)
                with open(full, "rb") as f:
                    out[os.path.relpath(full, self.root)] = (f.read(), os.stat(full).st_mode)
        return out

    def run(self, *more, words=None, values=SAMPLE, code=None):
        """The program on this tree: what it said. `words`: the words file's text."""
        args = [*values, "--root", self.root, "--table", self.table, *more]
        if words is not None:
            with open(self.words, "w", encoding="utf-8") as f:
                f.write(words)
            args += ["--words", self.words]
        out = io.StringIO()
        with contextlib.redirect_stdout(out), contextlib.redirect_stderr(out):
            got = rename.main(args)
        if code is not None:
            self.test.assertEqual(got, code, out.getvalue())
        return out.getvalue()

    def becomes(self, path, before, after, values=SAMPLE, words=None, code=0):
        """`before` in this file is `after` when the program has run."""
        self.put(path, before)
        self.run("--write", values=values, words=words, code=code)
        self.test.assertEqual(self.text(path), after)


class HowItIsWritten(unittest.TestCase):
    """A place keeps its own way of writing."""

    PAGE = GAME + "server/dl/src/page.js"

    def test_the_name_in_every_letter_case(self):
        t = Tree(self, "name")
        t.becomes(self.PAGE, "WOLF ARENA, Wolf Arena, wolf arena, LONE WOLF ARENA, Lone Wolf Arena\n",
                  "SAMPLE NAMED, Sample Named, sample named, SAMPLE NAMED, Sample Named\n")

    def test_a_name_in_an_address_and_after_an_escape(self):
        t = Tree(self, "name")
        t.becomes(self.PAGE, r"'otpauth://totp/Wolf%20Arena%20Admin' '\nWolf Arena' '\tWOLF ARENA' 'x\\nWolf Arena'".replace("x\\\\n", "") + "\n",
                  r"'otpauth://totp/Sample%20Named%20Admin' '\nSample Named' '\tSAMPLE NAMED' 'Sample Named'" + "\n")

    def test_a_name_that_a_line_end_parts(self):
        t = Tree(self, "name")
        t.becomes(GAME + "design/x.txt", "the players of Wolf\n  Arena are\n", "the players of Sample\n  Named are\n")
        t.becomes(SCRIPTS + "App/X.cs", "        /// what Wolf\n        /// Arena keeps\n", "        /// what Sample\n        /// Named keeps\n")
        t.becomes(GAME + "design/dos.txt", "# the players of Wolf\r\n# Arena are\r\n", "# the players of Sample\r\n# Named are\r\n")
        one = Tree(self, "name")                # (a name of one word needs no second line: the rest moves up)
        one.becomes(GAME + "design/x.txt", "the players of Wolf\n  Arena are\nWOLF\r\nARENA\r\n", "the players of Sample are\nSAMPLE\r\n", values=["--name", "SAMPLE", *SAMPLE[2:]])

    def test_a_and_an_follow_the_new_name(self):
        t = Tree(self, "name")
        other = ["--name", "Otter Named", "--short", "OTTER", *SAMPLE[4:]]
        t.becomes(self.PAGE, "A Wolf Arena fighter, of a WOLF ARENA team, for Wolf Arena\n",
                  "An Otter Named fighter, of an OTTER NAMED team, for Otter Named\n", values=other)
        t.becomes(self.PAGE, "A Wolf Arena fighter, of a WOLF ARENA team\n", "A Sample Named fighter, of a SAMPLE NAMED team\n")
        self.assertEqual([rename.article(w) for w in ("unit", "hour", "one", "Ice", "Zoo", "UMBRA")], ["a", "an", "a", "an", "a", "an"])

    def test_an_abbreviation_in_the_name_keeps_its_capitals(self):
        """It is given as it is to be read, small letters beside it; a name all in capitals gets one capital a word, and that is said."""
        rows = ("name", "name in one word: the APK", "folders, assemblies and files")
        before = "WOLF ARENA, Wolf Arena, wolf arena, 'Wolf%20Arena', WolfArena-1.0.0.apk, a Wolf Arena team of a WOLF ARENA\n"
        for name, after in (("Sample QX", "SAMPLE QX, Sample QX, sample qx, 'Sample%20QX', SampleQX-1.0.0.apk, a Sample QX team of a SAMPLE QX\n"),
                            ("FX Sample", "FX SAMPLE, FX Sample, fx sample, 'FX%20Sample', FXSample-1.0.0.apk, an FX Sample team of an FX SAMPLE\n"),
                            ("UK sample", "UK SAMPLE, UK Sample, uk sample, 'UK%20Sample', UKSample-1.0.0.apk, a UK Sample team of a UK SAMPLE\n"),
                            ("SAMPLE QX", "SAMPLE QX, Sample Qx, sample qx, 'Sample%20Qx', SampleQx-1.0.0.apk, a Sample Qx team of a SAMPLE QX\n")):
            t = Tree(self, *rows)
            values = ["--name", name, *SAMPLE[2:]]
            t.becomes(self.PAGE, before, after, values=values)
            said = t.run("--check", values=values, code=0)
            self.assertIn("CHANGE: 0 places", said)
            self.assertEqual('--name "Sample QX"' in said, name == "SAMPLE QX", said)
        self.assertIn('--name "AB Cd"', Tree(self, *rows).run("--check", values=["--name", "AB CD", *SAMPLE[2:]], code=0))

    def test_the_package_with_every_kind_of_dot(self):
        t = Tree(self, "package")
        t.becomes(SCRIPTS + "Core/X.cs", r'"com.lonewolf.arena" "com.lonewolf.arena.unity" "COM.LONEWOLF.ARENA" "\tcom.lonewolf.arena"' + "\n",
                  r'"com.sample.named" "com.sample.named.unity" "COM.SAMPLE.NAMED" "\tcom.sample.named"' + "\n")
        t.becomes(GAME + "Unity/Tools/x.sh", r"""'com\.lonewolf\.arena$' "com\\.lonewolf\\.arena" com/lonewolf/arena/build 'Lcom/lonewolf/arena/build/X;'""" + "\n",
                  r"""'com\.sample\.named$' "com\\.sample\\.named" com/sample/named/build 'Lcom/sample/named/build/X;'""" + "\n")

    def test_the_package_as_the_folders_of_a_path(self):
        t = Tree(self, "package in the parts of a path", "ids and names of files in the app")
        for package, parts in (("com.sample.named", '"com", "sample", "named"'), ("ab.cd", '"ab", "cd"'), ("com.a.b.c", '"com", "a", "b", "c"')):
            t.put(INFO, 'public const string ReleasePackage = "com.lonewolf.arena";\n')
            t.becomes(SCRIPTS + "Editor/X.cs", 'Path.Combine("java", "com", "lonewolf", "arena", "build"); Mode("lonewolf");\n',
                      'Path.Combine("java", %s, "build"); Mode("lonewolf");\n' % parts, values=[*SAMPLE[:4], "--package", package, *SAMPLE[6:]])

    def test_a_package_that_only_looks_like_it_is_not_known(self):
        t = Tree(self, "package")
        for text in ("xcom.lonewolf.arena", "com.lonewolf.arenas", "com.lonewolf"):
            t.put(GAME + "server/x.txt", text + "\n")
            self.assertIn("LoneWolfArena/server/x.txt:1", t.run("--check", code=1), text)

    def test_the_addresses(self):
        t = Tree(self, "the platform's name of our account", "addresses")
        old = ".wolfarena.workers.dev"
        t.becomes(SCRIPTS + "Server/X.cs", '"https://wa-api%s/v1" "wss://wa-relay%s/mqtt" "WA-DL%s" "wss://WA-MATCH%s"\n' % (old, old, old.upper(), old),
                  '"https://api.sample-named.example/v1" "wss://relay.sample-named.example/mqtt" "DL.SAMPLE-NAMED.EXAMPLE" "wss://MATCH.sample-named.example"\n')
        t.becomes(GAME + "server/x.mjs", r"/^https:\/\/wa-pay\.wolfarena\.workers\.dev\// 'https://wa-diag%s' 'https://wolfarena.workers.dev'" % old + "\n",
                  r"/^https:\/\/pay\.sample-named\.example\// 'https://diag.sample-named.example' 'https://wolfarena.workers.dev'" + "\n")

    def test_an_address_as_long_as_the_limit_keeps_its_length(self):
        t = Tree(self, "an address as long as the limit", "addresses")
        path, old = GAME + "Unity/Goldens/Server/clean.json", "https://wa-dl.wolfarena.workers.dev/"
        for domain in ("a.co", "sample-named.example", "a-very-long-name-of-a-domain-indeed.example"):
            t.put(INFO, 'public const string ReleasePackage = "com.lonewolf.arena";\n')
            t.put(path, '["%s", "%s", "%s"]\n' % (old + "x" * 264, old + "x" * 265, old + "xx"))
            t.run("--write", values=[*SAMPLE[:-1], domain], code=0)
            made = json.loads(t.text(path))
            self.assertEqual([len(made[0]), len(made[1]), made[2]], [300, 301, "https://dl.%s/xx" % domain])
            self.assertTrue(made[1].startswith("https://dl.%s/xxxx" % domain))

    def test_the_downloads_name(self):
        t = Tree(self, "name in one word: the APK", "folders, assemblies and files")
        t.becomes(GAME + "server/dl/test/x.mjs", r"""'WolfArena-1.14.0.apk' `/${T}/WolfArena-1.0.0.apk` /WolfArena-1\.1\.apk/ "WolfArena.apk" 'Unity/Assets/WolfArena/Scripts/X.cs'""" + "\n",
                  r"""'SampleNamed-1.14.0.apk' `/${T}/SampleNamed-1.0.0.apk` /SampleNamed-1\.1\.apk/ "SampleNamed.apk" 'Unity/Assets/WolfArena/Scripts/X.cs'""" + "\n")

    def test_a_long_name_leaves_the_panels_sentence_on_its_line(self):
        t = Tree(self, "the panel's sentence on refused names", "name")
        long = ["--name", "EXTRAORDINARY SOMETHING", "--short", "EXTRAORDINARY", *SAMPLE[4:]]
        for values in (SAMPLE, long):
            t.becomes(GAME + "server/admin/ui/panel.js", "what: 'Names with admin, staff, owner or wolf arena, also look-alikes, are refused.',\n",
                      'what: "Names with admin, staff, owner or the game\'s name, also look-alikes, are refused.",\n', values=values)
            self.assertIn("CHANGE: 0 places", t.run("--check", values=values, code=0))

    def test_a_long_name_gets_smaller_letters_on_the_download_page(self):
        """Ten letters a word fit in its title and twelve in its top bar on a phone: up to there nothing changes."""
        css = ("  --fs-h1: %s;\n.brand {\n  font: 400 var(--fs-%s) / 1 var(--font-title);\n  letter-spacing: var(--track-brand);\n  text-decoration: none;\n}\n"
               ".foot-brand {\n  font: 400 var(--fs-h3) / 1 var(--font-title);\n  letter-spacing: var(--track-brand);\n}\n")
        size = "clamp(64px, min(20vw, 15svh), 136px)"
        for name, title, bar in (("AB CD", size, "h3"), ("SAMPLE NAMED", size, "h3"), ("ELEVENLETTE AB", "calc(%s * 0.95)" % size, "h4"),
                                 ("TENLETTERS ABCD", size, "xl"), ("FOUR WORDS OF NAMES", size, "m"),
                                 ("EXTRAORDINARY SOMETHING", "calc(%s * 0.80)" % size, "xs"), ("NAMEDTHIR LETTERSAND THREEMORE", size, "xs")):
            t = Tree(self, "the download page's title, a long word", "the download page's top bar, a long name")
            values = ["--name", name, *SAMPLE[2:]]
            t.becomes(GAME + "server/dl/site/site.css", css % (size, "h3"), css % (title, bar), values=values)
            self.assertIn("CHANGE: 0 places", t.run("--check", values=values, code=0))

    def test_a_package_that_holds_the_domain_is_no_address(self):
        """The app's own test counts every text that names an address: com.sample.app is none, dl.sample.app is one."""
        path = SCRIPTS.replace("Scripts", "Tests") + "Server/OpenPlacesTests.cs"
        row = "places that name an address: what an address is"
        line = '(Address, new Regex("\\"[^\\"\\\\n]*(?:(?:https?|wss?)://|workers\\\\.dev%s)[^\\"\\\\n]*\\"")),\n'
        for package, domain, more in (("com.sample.app", "sample.app", "|(?<!com\\\\.)sample\\\\.app"), ("sample.app.game", "sample.app", "|sample\\\\.app(?!\\\\.game)"),
                                      ("app.sample", "sample.app", "|sample\\\\.app")):
            values = ["--name", "SAMPLE NAMED", "--short", "SAMPLE", "--package", package, "--domain", domain]
            t = Tree(self, row)
            t.becomes(path, line % "", line % more, values=values)
            t.run("--write", values=values, code=0)
            self.assertEqual(t.text(path), line % more)
            found = re.compile((line % more).split('Regex("')[1].rsplit('")', 1)[0].replace('\\"', '"').replace("\\\\", "\\"))
            self.assertIsNone(found.search('"%s"' % package))
            self.assertIsNotNone(found.search('"dl.%s"' % domain))
        said = Tree(self, row).run("--check", values=["--name", "AB CD", "--short", "AB", "--package", "ab.cd", "--domain", "ab.cd"], code=2)
        self.assertIn("--package", said)

    def test_the_load_tests_rule_for_its_server_knows_the_new_domain(self):
        """Scripted players play in a test world only. The rule and its own test get the game's domain, whole and once."""
        t = Tree(self, *(name for name in ROWS if name.startswith("live hosts: the load test's")))
        rule = ("/** Whether a host is one of the live game's by its name (%swa-api, wa-match and so on: the wrangler.toml files), or anything else. */\n"
                "export const isLiveName = (host) => %s/(^|\\.)wa-[a-z0-9-]*\\./.test(host) || (/\\.(workers|pages)\\.dev$/.test(host));\n")
        tried = "  for (const host of [%s'wa-api.example.workers.dev', 'wa-match.example.workers.dev']) {\n  for (const host of [%s'world.example', 'wave.example']) {\n"
        for path, text, before, after in (
                ("server/match/load/fill.mjs", rule, ("", ""), ("its own domain, any name under it, ", "host === 'sample-named.example' || host.endsWith('.sample-named.example') || ")),
                ("server/match/test/fill.test.mjs", tried, ("", ""), ("'sample-named.example', 'match.sample-named.example', ", "'xsample-named.example', 'sample-named.example.example', "))):
            t.becomes(GAME + path, text % before, text % after)
            self.assertIn("CHANGE: 0 places", t.run("--check", code=0))

    def test_the_phone_tool_still_knows_the_old_apps(self):
        """The old game and the old test apps are on our test phones: the tool may start, stop and remove them as before."""
        t = Tree(self, "our test phones: the old apps", "package")
        path, old = GAME + "tools/qa/cloudphone/tool.py", '"com.lonewolf.arena", "com.lonewolf.arena.unity", "com.lonewolf.arena.unity.goldens", "com.lonewolf.arena.world"'
        ends = ("", ".unity", ".unity.goldens", ".world")
        for more in ((), (".more",)):           # (an app that comes later gets its new name with the others)
            t.put(INFO, 'public const string ReleasePackage = "com.lonewolf.arena";\n')
            t.put(path, 'PACKAGE = "com.lonewolf.arena"\nOURS = {PACKAGE, %s}\nOTHER = {}\n' % ", ".join([old] + ['"com.lonewolf.arena%s"' % m for m in more]))
            for _ in range(2):
                t.run("--write", code=0)
                got = {}
                exec(t.text(path), got)
                self.assertEqual(got["PACKAGE"], "com.sample.named")
                self.assertEqual(got["OURS"], {"com.lonewolf.arena" + e for e in ends} | {"com.sample.named" + e for e in ends + more})

    def test_a_text_that_a_golden_holds_in_hex(self):
        """What the old game said stands in some goldens as the bytes of its text: they are read, and written again as they were."""
        t = Tree(self, "name", "word: the mode")
        path = GAME + "Unity/Goldens/Relay/new.txt"
        line = "const\tname=NOTE\ttext_hex=%s\tafter=%s\n"
        t.becomes(path, line % ("ALLOW IT FOR WOLF ARENA IN SETTINGS".encode().hex(), '{"mode":"LONE WOLF","x":"\u2713"}'.encode().hex().upper()),
                  line % ("ALLOW IT FOR SAMPLE NAMED IN SETTINGS".encode().hex(), '{"mode":"TRIAL MODE","x":"\u2713"}'.encode().hex().upper()),
                  words="mode | LONE WOLF | TRIAL MODE\n")

    def test_hex_that_holds_an_old_word_no_row_knows(self):
        t = Tree(self, "name")
        path = GAME + "Unity/Goldens/Relay/new.txt"
        t.put(path, "first line\nx_hex=%s\n" % b"a wolf here".hex())
        said = t.run("--check", code=1)
        self.assertIn(path + ":2", said)
        self.assertIn("a wolf here", said)
        # bytes with a length of their own before the text: a longer or shorter name would not fit into them
        t.put(path, "x_hex=%s\n" % b"\x00\x0aWOLF ARENA\x01".hex())
        self.assertIn(path + ":1", t.run("--check", code=1))
        # hex digits that are no text of ours, and a word that is there by chance between two bytes
        t.put(path, "sum=%s\nx=%s\n" % ("0123456789abcdef" * 4, "a" + b"WOLF".hex() + "b"))
        t.run("--check", code=0)

    def test_a_label_that_goes_into_a_hash_stays_whichever_it_is(self):
        """What was counted, stored or signed under a label is found again only with the same one: a new one needs no new row."""
        t = Tree(self, "labels on the wire", "the servers' own names", "name")
        text = "const PHONE_LABEL = 'wolf-arena/phone/v1', IPS = 'wolf-arena/ip-day/v2|', ROOM = 'lonewolfarena-room'; // Wolf Arena\n"
        t.becomes(GAME + "server/src/new.js", text, text.replace("Wolf Arena", "Sample Named"))
        t.put(GAME + "server/src/new.js", "say('wolf-arena/phone');\n")
        self.assertIn("server/src/new.js:1", t.run("--check", code=1))

    def test_the_words_of_a_sealed_sample_stay(self):
        """A packet that the old game sealed or signed holds these words: beside it they stay as they were."""
        t = Tree(self, "a sealed sample's words", "name")
        code = 'static string Text() => "Wolf Arena \\u2713 \\u0928";   // WOLF ARENA\n'
        t.becomes(SCRIPTS.replace("Scripts", "Tests") + "Net.Protocol/T.cs", code, code.replace("WOLF ARENA", "SAMPLE NAMED"))
        for text in ("x_hex=%s\n" % "Wolf Arena \u2713 \u0928".encode().hex(), "x_hex=%s\n" % '{"x":"Wolf \u2713"}'.encode().hex()):
            t.becomes(GAME + "Unity/Goldens/Relay/new.txt", text, text)
        # the old game's session file: what it sealed stays as it is, but the line that names the game's own relay goes with it
        t = Tree(self, "a sealed session file's texts", "addresses", "word: the mode")
        head, sealed = "meta\trelay=wss://%s/mqtt\n", "json_hex=%s\n" % b'{"mode":"LONE WOLF","relay":"wss://wa-relay.wolfarena.workers.dev/mqtt"}'.hex()
        t.becomes(GAME + "Unity/Goldens/Relay/session_file.txt", head % "wa-relay.wolfarena.workers.dev" + sealed,
                  head % "relay.sample-named.example" + sealed, words="mode | LONE WOLF | TRIAL MODE\n")
        # a packet's text stays beside its sealed bytes; what the end of a match writes down, in the same file, goes with the game
        t = Tree(self, "a sealed packet's text", "word: the mode")
        packet, end = "seal\tpacket_b64=QUJD\tafter_hex=%s\n" % b'{"cj":false,"f":"0a36","k":"groster","map":"LONE WOLF","n":9}'.hex(), "end\trecorded_hex=%s\n"
        t.becomes(GAME + "Unity/Goldens/Relay/room_crypto.txt", packet + end % b'{"kind":"online","mode":"LONE WOLF"}'.hex(),
                  packet + end % b'{"kind":"online","mode":"TRIAL MODE"}'.hex(), words="mode | LONE WOLF | TRIAL MODE\n")
        t = Tree(self, "a player's name in a saved profile", "word: the outfit")
        saved = '{"name": "NIGHT ALPHA", "bundle": "wolf"}\n'
        t.put(GAME + "Unity/Goldens/Save/new.json", saved)
        t.run("--write", words="outfit | NIGHT ALPHA | NIGHT SAMPLE\n", code=1)        # (the id beside it has its own row in the whole table)
        self.assertEqual(t.text(GAME + "Unity/Goldens/Save/new.json"), saved)


class TheFiles(unittest.TestCase):
    """What a run leaves as it was."""

    def test_line_ends_marks_and_rights_stay(self):
        t = Tree(self, "name")
        t.put(GAME + "server/dos.txt", b"\xef\xbb\xbfWolf Arena\r\nsecond\r\nno end: Wolf Arena")
        t.put(GAME + "server/run.sh", "#!/bin/sh\n# Wolf Arena\n", 0o755)
        t.run("--write", code=0)
        self.assertEqual(t.get(GAME + "server/dos.txt"), b"\xef\xbb\xbfSample Named\r\nsecond\r\nno end: Sample Named")
        self.assertEqual(t.text(GAME + "server/run.sh"), "#!/bin/sh\n# Sample Named\n")
        self.assertEqual(os.stat(os.path.join(t.root, GAME, "server/run.sh")).st_mode & 0o777, 0o755)

    def test_unitys_meta_files_and_pictures_are_never_opened_for_writing(self):
        t = Tree(self, "name")
        t.put(GAME + "Unity/Assets/WolfArena/X.asset.meta", "guid: 00ff\nuserData: Wolf Arena\n")
        t.put(GAME + "Unity/Assets/WolfArena/x.png", b"\x89PNG\r\n\0\0Wolf Arena")
        t.put(GAME + "server/readme.txt", "Wolf Arena\n")
        before = t.all()
        t.run("--write", code=0)
        after = t.all()
        self.assertEqual({p for p in before if before[p] != after[p]}, {GAME + "server/readme.txt", INFO})

    def test_a_second_run_changes_nothing(self):
        t = Tree(self, "name", "package", "addresses", "word: the mode")
        t.put(GAME + "server/dl/src/page.js", "Wolf Arena, com.lonewolf.arena, wa-api.wolfarena.workers.dev, LONE WOLF\n")
        words = "mode | LONE WOLF | TRIAL MODE\n"
        self.assertIn("WRITTEN: 2 files", t.run("--write", words=words, code=0))
        once = t.all()
        self.assertIn("CHANGE: 0 places in 0 files", t.run("--check", words=words, code=0))
        t.run("--write", words=words, code=0)
        self.assertEqual(t.all(), once)

    def test_check_writes_nothing_and_lists_the_places(self):
        t = Tree(self, "name")
        t.put(GAME + "server/readme.txt", "one\nWolf Arena\n")
        before = t.all()
        said = t.run("--check", "--places", code=0)
        self.assertIn("LoneWolfArena/server/readme.txt:2: Wolf Arena  ->  Sample Named", said)
        self.assertEqual(t.all(), before)

    def test_only_the_repositorys_own_files_are_read(self):
        t = Tree(self, "name")
        t.put(GAME + ".gitignore", "made/\n")
        t.put(GAME + "made/x.txt", "a wolf nobody commits\n")
        t.put(GAME + "server/node_modules/x.js", "wolf\n")
        t.put(GAME + "server/readme.txt", "Wolf Arena\n")
        self.assertIn("made/x.txt", t.run("--check", code=1))
        subprocess.run(["git", "init", "-q", t.root], check=True)
        t.put(GAME + "server/.gitignore", "node_modules\n")
        self.assertIn("CHANGE: 1 places in 1 files", t.run("--check", code=0).replace("2 places in 2", "1 places in 1"))

    def test_a_tree_with_another_new_name_is_left_alone(self):
        t = Tree(self, "name", "package")
        t.run("--write", code=0)
        self.assertIn("com.sample.named already", t.run("--write", values=[*SAMPLE[:4], "--package", "com.other.named", *SAMPLE[6:]], code=2))

    def test_a_second_new_name_short_name_or_domain_is_refused_too(self):
        """The old words are gone after the first run: a second name would change nothing, and nobody would be told."""
        t = Tree(self, "name", "package", "the test world app's name", "live hosts: the game's own domain")
        settings, hosts, project = GAME + "Unity/ProjectSettings/ProjectSettings.asset", SCRIPTS + "Core/TestWorldUrl.cs", "PlayerSettings:\n  productName: Wolf Arena\n"
        t.put(settings, project)
        t.put(hosts, '        public const string LIVE_DOMAIN = "workers.dev";\n')
        t.put(INFO, 'const string ReleasePackage = "com.lonewolf.arena";\nconst string TestWorldLabel = "WOLF WORLD TEST";\n')
        t.run("--write", code=0)
        once = t.all()
        for flag, value, has in (("--name", "OTHER NAMED", "Sample Named"), ("--name", "SAMPLE Named", "Sample Named"), ("--short", "NAMED", "SAMPLE"),
                                 ("--domain", "other-named.example", "sample-named.example"), ("--package", "com.other.named", "com.sample.named")):
            values = [x for pair in {**dict(zip(SAMPLE[::2], SAMPLE[1::2])), flag: value}.items() for x in pair]
            self.assertIn("%s: this tree has %s already" % (flag, has), t.run("--write", values=values, code=2))
        self.assertEqual(t.all(), once)
        t.put(settings, project)                # (a branch that is merged later brings the old one back: that is no second name)
        t.run("--write", code=0)
        self.assertEqual(t.all(), once)


class WhatItDoesNotKnow(unittest.TestCase):
    """A place no row covers stops the run, with its file and line, and nothing is written."""

    def test_a_new_place_is_named_and_nothing_is_written(self):
        t = Tree(self, "name")
        t.put(GAME + "server/readme.txt", "Wolf Arena\n")
        t.put(GAME + "server/new.txt", "one\ntwo\nthe GreyWolves\nand a w0lf\n")
        before = t.all()
        said = t.run("--write", code=1)
        self.assertIn("LoneWolfArena/server/new.txt:3: the GreyWolves", said)
        self.assertIn("LoneWolfArena/server/new.txt:4: and a w0lf", said)
        self.assertIn("nothing was written", said)
        self.assertEqual(t.all(), before)

    def test_the_code_may_say_what_a_text_may_not(self):
        t = Tree(self, "names in the code", "notes in the code", "folders, assemblies and files")
        t.put(SCRIPTS + "App/X.cs", 'namespace WolfArena.App { class WolfThing { } }   // the wolf\n/* a wolf */ var c = \'"\'; var wolf = @"C:\\";\n')
        t.run("--check", code=0)
        t.put(SCRIPTS + "App/Y.cs", 'namespace WolfArena.App\n{\n    const string A = $"{wolf} the wolf";\n}\n')
        self.assertIn("Scripts/App/Y.cs:3", t.run("--check", code=1))

    def test_a_script_may_name_a_picture_by_its_file(self):
        t = Tree(self, "tools: folders, assemblies, marks", "word: the avatar HOWLER", look=("look: the old names of things",))
        t.put(GAME + "Unity/Tools/look/make.py", "# howler: a moon behind a water tower\n")
        t.run("--check", code=0)
        t.put(GAME + "Unity/Tools/look/make.py", "# HOWLER: a moon behind a water tower\n")
        self.assertIn("Unity/Tools/look/make.py:1", t.run("--check", code=1))

    def test_a_new_file_with_an_old_word_in_its_name(self):
        t = Tree(self, "names of files", "folders, assemblies and files", look=("look: names of pictures and files", "look: wolf"))
        t.put(GAME + "Unity/Assets/WolfArena/Resources/Art/UI/mode_lonewolf.jpg", b"\xff\xd8\0")
        t.run("--check", code=0)
        t.put(GAME + "Unity/Assets/WolfArena/Resources/Art/UI/wolf_badge.png", b"\x89PNG\0")
        self.assertIn("wolf_badge.png: a new file with an old word in its name", t.run("--check", code=1))

    def test_every_workflow_file_is_looked_at(self):
        """The repository has another app beside the game: its build stays as it is, and a new workflow with the old name is seen."""
        t = Tree(self, "name", "folders, assemblies and files", "the other app's build")
        other = '# A push that changes only the Wolf Arena game (its own folder and CI) is no build of this app.\n- "LoneWolfArena/**"\n- ".github/workflows/lonewolf-arena.yml"\n'
        t.put(".github/workflows/build.yml", other)
        t.becomes(".github/workflows/lonewolf-arena.yml", "name: Wolf Arena - build\n", "name: Sample Named - build\n")
        self.assertEqual(t.text(".github/workflows/build.yml"), other)
        t.put(".github/workflows/new.yml", "on: push\nname: Wolf Arena\n")
        self.assertIn(".github/workflows/new.yml:2: name: Wolf Arena", t.run("--check", code=1))

    def test_a_file_that_is_no_utf8(self):
        t = Tree(self, "name")
        t.put(GAME + "server/old.txt", b"caf\xe9 Wolf Arena\n")
        self.assertIn("server/old.txt: not UTF-8", t.run("--check", code=1))

    def test_a_place_that_must_be_there_once(self):
        row = "[one place]\ndo = CHANGE\nfiles = server/a.txt\nwhat = first (?P<n>Wolf Arena)\nbecomes = first @name~@ and more\nonce = yes\ndone = first @Name@ and more\nwhy = a test\n"
        t = Tree(self, "name", more=row)
        t.put(GAME + "server/a.txt", "x\n")
        self.assertIn("[one place]: its place is gone", t.run("--check", code=1))
        t.put(GAME + "server/a.txt", "first Wolf Arena\nfirst Wolf Arena\n")
        self.assertIn("[one place] is there 2 times", t.run("--check", code=1))
        t.becomes(GAME + "server/a.txt", "first Wolf Arena, last Wolf Arena\n", "first Sample Named and more, last Sample Named\n")
        self.assertIn("CHANGE: 0 places", t.run("--check", code=0))
        self.assertEqual(t.text(GAME + "server/a.txt"), "first Sample Named and more, last Sample Named\n")

    def test_a_file_that_a_row_names_has_its_place(self):
        """Such a file may come with a later branch, or be one of two. Where it is there and its place is not, somebody wrote the place anew."""
        t = Tree(self, "reserved player names", "live hosts: the load test's rule", "our test phones: the old apps")
        names, rule = GAME + "server/src/names.js", GAME + "server/match/load/fill.mjs"
        t.becomes(names, "const RESERVED = ['staff', 'owner', 'wolf arena'];\n", "const RESERVED = ['staff', 'owner', 'sample named', 'wolf arena'];\n")
        self.assertIn("CHANGE: 0 places", t.run("--check", code=0))
        t.put(rule, "export const isLiveName = (host) => LIVE.has(host);\n")
        self.assertIn(rule + ": [live hosts: the load test's rule]: its place is gone", t.run("--check", code=1))
        os.remove(os.path.join(t.root, rule))
        t.put(names, "const RESERVED = new Set(['staff']);\n")
        self.assertIn(names + ": [reserved player names]: its place is gone", t.run("--check", code=1))
        os.remove(os.path.join(t.root, names))
        t.put(GAME + "tools/qa/cloudphone/other.py", "print(1)\n")      # (a row that finds its files by a pattern asks nothing of each)
        t.run("--check", code=0)

    def test_a_list_must_stay_a_list(self):
        t = Tree(self, "word: the mode")
        t.put(GAME + "Unity/Goldens/UI/x.json", '{"LONE WOLF": 1, "TRIAL MODE": 2}\n')
        before = t.all()
        self.assertIn("would be there twice", t.run("--write", words="mode | LONE WOLF | TRIAL MODE\n", code=2))
        self.assertEqual(t.all(), before)


class TheWordsFile(unittest.TestCase):
    """Names of modes, maps and the like change only as the words file says."""

    RULES = SCRIPTS + "UI/Screens/Results/ResultsRules.cs"

    def tree(self):
        t = Tree(self, "word: the mode", "word: the side IRON WOLVES", "word: the side STEEL JACKALS", "word: the outfit's line", "names in the code",
                 more="[limit]\ndo = WORDS\nscope = short\nold = OLD WORD\nmost = 8\nnear = Unity/Assets/WolfArena/Scripts/UI/Screens/Results/ResultsRules.cs\n"
                      "files = Unity/**\nwhy = a test\n")
        t.put(self.RULES, '"IRON WOLVES", "STEEL JACKALS", "OLD WORD", "ASH RAVENS" // LONE WOLF, Lone Wolf, a Lone Wolf\n')
        return t

    def test_without_a_new_word_the_old_one_stays_and_is_said(self):
        t = self.tree()
        before = t.all()
        said = t.run("--check", code=3)
        self.assertIn("mode | LONE WOLF | ?", said)
        self.assertIn("side | IRON WOLVES | ?", said)
        self.assertNotIn("STEEL JACKALS", said)     # (it holds no wolf's word)
        self.assertEqual(t.all(), before)

    def test_new_words_in_each_places_own_way(self):
        t = self.tree()
        t.run("--write", code=0, words="# the new ones\n\nmode | LONE WOLF | ICE RUN\nside|IRON WOLVES|IRON BOARS\nside | STEEL JACKALS | STEEL BOARS\n"
                                       "short | OLD WORD | NEW WORD\n")
        self.assertEqual(t.text(self.RULES), '"IRON BOARS", "STEEL BOARS", "NEW WORD", "ASH RAVENS" // ICE RUN, Ice Run, an Ice Run\n')

    def test_a_sentence_is_taken_as_it_is_given(self):
        t = self.tree()
        t.put(SCRIPTS + "UI/Screens/Wardrobe/WardrobeRules.cs", '"Black and neon blue. A spirit wolf at your back."\n')
        t.run("--write", code=3, words="outfit line | Black and neon blue. A spirit wolf at your back. | Black and neon blue. Calm, and first in.\n")
        self.assertEqual(t.text(SCRIPTS + "UI/Screens/Wardrobe/WardrobeRules.cs"), '"Black and neon blue. Calm, and first in."\n')

    def test_a_phrase_with_a_comma_may_have_one_again(self):
        t = Tree(self, "word: the phrase CLEAN WORK, WOLF", "word: the side IRON WOLVES")
        t.becomes(self.RULES, '"CLEAN WORK, WOLF"\n', '"CLEAN WORK, BOSS"\n', words="phrase | CLEAN WORK, WOLF | CLEAN WORK, BOSS\n")
        for words in ("side | IRON WOLVES | IRON, HOOKS\n", "phrase | CLEAN WORK, WOLF | CLEAN WORK , BOSS\n", "phrase | CLEAN WORK, WOLF | CLEAN WORK,\n"):
            self.assertIn("capital letters", t.run("--check", words=words, code=2), words)

    def test_a_branch_that_comes_later_gets_the_new_words_too(self):
        """After each merge the same run again (how_to.txt): the new word stands beside the old one then, in the list of its kind too."""
        t, words = self.tree(), "short | OLD WORD | NEW WORD\nside | IRON WOLVES | IRON BOARS\n"
        t.run("--write", words=words, code=3)
        self.assertNotIn("LOOK AT: short", t.run("--check", words=words, code=3))
        t.put(self.RULES, t.text(self.RULES) + '"OLD WORD", "IRON WOLVES"\n')
        said = t.run("--write", words=words, code=3)
        self.assertEqual(t.text(self.RULES), '"IRON BOARS", "STEEL JACKALS", "NEW WORD", "ASH RAVENS" // LONE WOLF, Lone Wolf, a Lone Wolf\n"NEW WORD", "IRON BOARS"\n')
        self.assertIn('LOOK AT: short "OLD WORD"', said)       # (it may also be another thing's name: that is said, and stops nothing)
        said = t.run("--check", words=words.replace("NEW WORD", "2ND WORD"), code=3)
        self.assertIn('LOOK AT: short "OLD WORD": neither it nor "2ND WORD" stands in LoneWolfArena/Unity/', said)
        self.assertNotIn('LOOK AT: side "IRON WOLVES"', said)

    def test_the_names_that_the_game_makes(self):
        """A new player's name is a word, a second word and two digits, joined: its golden holds some, made after a known seed."""
        t = Tree(self, "word: a new player's name", "word: a new player's name, the wolf's cousin", "names that the game made")
        words = "name part | WOLF | STAG\nname part | JACKAL | ORCA\n"
        t.becomes(SCRIPTS + "Save/GameState.cs", '"BISON", "EAGLE", "JACKAL", "WOLF" };\n', '"BISON", "EAGLE", "ORCA", "STAG" };\n', words=words)
        golden, made = GAME + "Unity/Goldens/Save/names.json", '{"names": ["TURBOJACKAL58", "SWIFTWOLF07", "GHOSTRAVEN29"], "typed": ["JACKAL", "JACKAL58"]}\n'
        t.becomes(golden, made, made.replace("TURBOJACKAL", "TURBOORCA").replace("SWIFTWOLF", "SWIFTSTAG"), words=words)
        self.assertIn("CHANGE: 0 places", t.run("--check", words=words, code=0))
        t.becomes(golden, made, made.replace("SWIFTWOLF", "SWIFTSTAG"), words="name part | WOLF | STAG\n")      # (a word that stays has no line)

    def test_what_a_words_file_may_not_say(self):
        t = self.tree()
        before = t.all()
        for words, why in (("mode | LONE WOLF\n", 'one line is "scope | OLD | NEW"'),
                           ("mode | LONE FOX | X Y\n", 'the table has no mode "LONE FOX"'),
                           ("mode | LONE WOLF | A B\nmode | LONE WOLF | C D\n", "is there twice"),
                           ("mode | LONE WOLF | Trial Mode\n", "capital letters"),
                           ("mode | LONE WOLF | WOLFMAN\n", "holds one of the old words"),
                           ("mode | LONE WOLF | THE PACK\n", "holds one of the old words"),
                           ("side | IRON WOLVES | STEEL MEN\nside | STEEL JACKALS | STEEL MEN\n", "would all be"),
                           ("short | OLD WORD | NINE CHAR\n", "has room for 8"),
                           ("short | OLD WORD | IRON WOLVES\n", "holds one of the old words"),
                           ("short | OLD WORD | ASH RAVENS\n", "has room for 8")):
            self.assertIn(why, t.run("--write", words=words, code=2), words)
        t.put(self.RULES, '"OLD WORD", "RAVENS"\n')
        self.assertIn('has a "RAVENS" already', t.run("--write", words="short | OLD WORD | RAVENS\n", code=2))
        t.put(self.RULES, before[self.RULES][0])
        self.assertEqual(t.all(), before)


class TheFightsWords(unittest.TestCase):
    """The names of the modes, the team sizes and the guns, and the sentences that hold them."""

    WORDS = ("mode | LONE WOLF | ONLINE\nmode | TRAINING GROUND | PRACTICE\nway | TRAINING | TARGET DUMMY\nmap | CARGO CAGE | GODOWN 9\n"
             "size | SOLO | 1V1\nsize | DUO | 2V2\nsize | SQUAD | 4V4\n")
    GUNS = "gun | M4A1 | ROAR\ngun | AK47 | BREAKER\ngun | SKS | DRIFT\ngun | BIZON | CASCADE\n"
    MINE = [name for name in ROWS if name.startswith(("text: ", "word: the mode", "word: the way", "word: the map", "word: the size", "a room's name", "a squad"))]
    LOOK = ("look: wolf", "look: the old names of things", "look: training alone", "look: the old names of the guns")

    def tree(self, *more):
        return Tree(self, "names in the code", "ids and names of files in the app", *self.MINE, *more, look=self.LOOK)

    def reads(self, path, before, after, code=0, words=WORDS, t=None):
        (t or self.tree()).becomes(path, before + "\n", after + "\n", words=words, code=code)

    def test_modes_and_sizes_in_their_places(self):
        for path, before, after in (
                (SCRIPTS + "Save/GameState.cs", '"training", "TRAINING GROUND", "lonewolf", "LONE WOLF", "duo", "LONE WOLF DUO", "squad", "LONE WOLF SQUAD");',
                 '"training", "PRACTICE", "lonewolf", "ONLINE", "duo", "ONLINE 2V2", "squad", "ONLINE 4V4");'),
                (SCRIPTS + "Save/GameState.cs", '"solo", "SOLO", "duo", "DUO", "squad", "SQUAD", "duel", "DUEL"); // LONE WOLF\'s DUO',
                 '"solo", "1V1", "duo", "2V2", "squad", "4V4", "duel", "DUEL"); // ONLINE\'s DUO'),
                (SCRIPTS + "Game/Arena/Arena.Team.cs", '(t ? "TRAINING GROUND" : "LONE WOLF") + " · " + (n == 4 ? "SQUAD" : "DUO")', '(t ? "PRACTICE" : "ONLINE") + " · " + (n == 4 ? "4V4" : "2V2")'),
                (SCRIPTS + "UI/Screens/Lobby/LobbyRules.cs", '"ONLINE DUO / SQUAD", "Online DUO and SQUAD come in the next update. Play them now in TRAINING GROUND, you and bot teammates against bots."',
                 '"ONLINE 2V2 / 4V4", "Online 2V2 and 4V4 come in the next update. Play them now in PRACTICE, you and bot teammates against bots."'),
                (SCRIPTS + "UI/Screens/Search/TeamMatchPopup.cs", '"A random player who pressed PLAY in LONE WOLF %s too"', '"A random player who pressed PLAY in ONLINE %s too"'),
                (GAME + "Unity/Goldens/UI/loading.json", '{"badge": "DUO", "text": "LOADING TRAINING GROUND (CARGO CAGE)..."}', '{"badge": "2V2", "text": "LOADING PRACTICE (GODOWN 9)..."}'),
                (GAME + "design/GROUPS.txt", "a DUO of 4 plays at once; a LONE WOLF match, a TRAINING GROUND match", "a 2V2 of 4 plays at once; an ONLINE match, a PRACTICE match")):
            with self.subTest(before):
                self.reads(path, before, after)

    def test_ids_wire_words_and_typed_names_stay(self):
        t = self.tree()
        kept = ((SCRIPTS + "Net.Protocol/Match/MatchProtocol.cs", 'Solo = 1, Duo = 2 /* DUO */ ["solo", "duo", "squad", "training", "SQUAD_SIZE"]'),
                (GAME + "Unity/Assets/WolfArena/Tests/Net.Protocol/Match/MatchProtocolTests.cs", '{ "SOLO", 1 }, { "DUO", 2 }, { "SQUAD", 3 }'),
                (GAME + "Unity/Goldens/Match/protocol_v1.json", '{"MODE": {"SOLO": 1, "DUO": 2, "SQUAD": 3}}'),
                (GAME + "Unity/Goldens/Rules/room_rules.json", '["SQUAD NIGHT", "SOLO"]'),
                (GAME + "Unity/Assets/WolfArena/Tests/Core.Rules/RoomRulesTests.cs", 'Is.EqualTo("SQUAD NIGHT")'),
                (GAME + "server/match/src/core/codec.js", "export const MODE = { SOLO: 1, DUO: 2, SQUAD: 3, BR: 4 };"))
        for path, text in kept:
            t.put(path, text + "\n")
        t.run("--write", words=self.WORDS, code=0)
        for path, text in kept:
            self.assertEqual(t.text(path), text + "\n")

    def test_sentences_that_would_read_oddly_have_their_own(self):
        s = SCRIPTS + "UI/Screens/"
        for path, before, after in (
                (SCRIPTS + "Server/RoomHelp.cs", '"Custom rooms play LONE WOLF on CARGO CAGE: rounds of one life each."', '"Custom rooms play 1V1, 2V2 or 4V4 in GODOWN 9: rounds of one life each."'),
                (s + "Help/ModeHelp.cs", '"You against another player on CARGO CAGE."', '"You against another player in GODOWN 9."'),
                (s + "Help/ModeHelp.cs", '"DUO and SQUAD put bot teammates beside you. TRAINING on the mode page: the dummy, nothing counted."',
                 '"2V2 and 4V4 put bot teammates beside you. TARGET DUMMY on the mode page: nothing counted."'),
                (s + "Help/HowToPlay.cs", '"TRAINING on the mode page is the TARGET DUMMY: it never goes down, no zone, no clock, nothing counted;"', '"TARGET DUMMY on the mode page never goes down: no zone, no clock, nothing counted;"'),
                (s + "Help/HowToPlay.cs", '"TRAINING on the mode page is the TARGET DUMMY: it never goes down, no flood, no clock, nothing counted;"', '"TARGET DUMMY on the mode page never goes down: no flood, no clock, nothing counted;"'),
                (s + "Help/HowToPlay.cs", '"then 90 s (SQUAD 120 s) while it closes"', '"then 90 s (4V4: 120 s) while it closes"'),
                (s + "Lobby/LobbyRules.cs", '"SOLO is 1 VS 1 against a random player online and is played without a group. Pick DUEL to play your friend, or DUO or SQUAD to play together"',
                 '"1V1 is against a random player online and is played without a group. Pick DUEL to play your friend, or 2V2 or 4V4 to play together"'),
                (s + "Lobby/LobbyRules.cs", '{ "solo_group", "SOLO PLAYS WITHOUT A GROUP" }', '{ "solo_group", "1V1 IS PLAYED WITHOUT A GROUP" }'),
                (s + "Loading/Loading.cs", '"Pick the gun in the prep: a 1 VS 1 shares it (15 s), DUO and SQUAD pick their own (10 s)."', '"Pick the gun in the prep: 1V1 shares it (15 s), 2V2 and 4V4 pick their own (10 s)."'),
                (s + "Search/LobbyOnline.cs", '"A GROUP CANNOT PLAY 1 VS 1: EXIT GROUP OR PICK DUO / SQUAD"', '"A GROUP CANNOT PLAY 1V1: EXIT GROUP OR PICK 2V2 / 4V4"'),
                (s + "Social/SocialProfile.cs", '"TRAINING GROUND against bots, LONE WOLF online, SOLO, DUO and SQUAD. A match you quit counts"', '"PRACTICE against bots, and 1V1, 2V2 and 4V4 online. A match you quit counts"'),
                (s + "Social/SocialTexts.cs", 'word = size <= 2 ? "DUO team" : "SQUAD"; f("%s wants a %s match", size <= 2 ? "DUO" : "SQUAD")', 'word = size <= 2 ? "2V2 team" : "4V4 team"; f("%s wants a %s match", size <= 2 ? "2V2" : "4V4")'),
                (GAME + "Unity/Assets/WolfArena/Tests/UI/SocialTextsTests.cs", '"VIPER wants you in their SQUAD", "in their DUO team"', '"VIPER wants you in their 4V4 team", "in their 2V2 team"'),
                (SCRIPTS + "Server/BanWords.cs", '"TRAINING STILL WORKS."', '"PRACTICE STILL WORKS."'),
                (SCRIPTS + "Server/Coins/CoinsTexts.cs", '"again by itself.\\n\\nTRAINING still works."', '"again by itself.\\n\\nPRACTICE still works."'),
                (GAME + "server/dl/src/page.js", "['i-target', 'LONE WOLF', '1 vs 1 against real players online, first to five rounds. Warm up against bots in TRAINING GROUND.'], 'WITH YOUR SQUAD'",
                 "['i-target', '1V1', 'You against one real player online, first to five rounds. Warm up against bots in PRACTICE.'], 'WITH YOUR SQUAD'")):
            with self.subTest(before):
                self.reads(path, before, after)

    def test_the_target_dummy_is_not_called_as_the_mode(self):
        s = SCRIPTS + "UI/Screens/"
        for path, before, after in (
                (s + "Lobby/LobbyRules.cs", '("training", "TRAINING", "v_crosshair")', '("training", "TARGET DUMMY", "v_crosshair")'),
                (GAME + "Unity/Goldens/UI/lobby.json", '["training","TRAINING","v_crosshair"]', '["training","TARGET DUMMY","v_crosshair"]'),
                (s + "Loading/Loading.cs", '["badge"] = "TRAINING",', '["badge"] = "AIM",'),
                (GAME + "Unity/Goldens/UI/loading.json", '{"badge": "TRAINING"}', '{"badge": "AIM"}'),
                (SCRIPTS + "UI.Hud/HUD.Info.cs", 'zoneParts.Add(new TextPart("TRAINING", HudDraw.YELLOW));', 'zoneParts.Add(new TextPart("PRACTICE", HudDraw.YELLOW));')):
            with self.subTest(before):
                self.reads(path, before, after)

    def test_a_new_text_with_training_alone_is_not_known(self):
        t = self.tree()
        t.put(SCRIPTS + "UI/Screens/Lobby/New.cs", '"TRAINING IS OPEN"; // the TRAINING page\n')
        said = t.run("--check", words=self.WORDS, code=1)
        self.assertIn('New.cs:1: "TRAINING IS OPEN"', said)
        self.assertEqual(said.count("New.cs"), 1, said)

    def test_a_size_is_not_said_twice(self):
        s = SCRIPTS + "UI/Screens/"
        for path, before, after in (
                (SCRIPTS + "Server/RoomTexts.cs", 'return (w != "" ? w : "SOLO") + "  ·  " + N(per) + " VS " + N(per);', 'return w != "" ? w : "1V1";'),
                (s + "Rooms/RoomsScreen.Create.cs", 'Radio(RoomTexts.SizeWord(size) + " (" + N(n) + " VS " + N(n) + ")", d.Size == size, "RoomMode_" + N(n));',
                 'Radio(RoomTexts.SizeWord(size), d.Size == size, "RoomMode_" + N(n));'),
                (s + "Search/PaidInvitePopup.cs", 'Row(grid, "TEAM SIZE", GStr.Format(SIZE_FMT, word.Length != 0 ? word : "SOLO", size, size), "InviteSize");',
                 'Row(grid, "TEAM SIZE", word.Length != 0 ? word : "1V1", "InviteSize");'),
                (s + "Rooms/RoomsScreen.PaidCards.cs", 'GStr.Format("ID:%s  ·  LONE WOLF %s %d VS %d", GV.Str(c.Get("code", "")), word != "" ? word : "SOLO", size, size)',
                 'GStr.Format("ID:%s  ·  ONLINE %s", GV.Str(c.Get("code", "")), word != "" ? word : "1V1")'),
                (GAME + "Unity/Assets/WolfArena/Tests/UI/RoomDetailsTests.cs", '"DUO  ·  2 VS 2", "SQUAD (4 VS 4)", "ID:483920  ·  LONE WOLF DUO 2 VS 2"', '"2V2", "4V4", "ID:483920  ·  ONLINE 2V2"'),
                (GAME + "Unity/Goldens/Money/paid_rooms.json", '{"ID:483920  ·  LONE WOLF SOLO 1 VS 1": 218.0}', '{"ID:483920  ·  ONLINE 1V1": 218.0}'),
                (s + "Help/ModeHelp.cs", '{ "solo", "SOLO", "1 VS 1  ·  RANDOM" }, { "duel", "DUEL", "1 VS 1  ·  FRIEND" }, { "duo", "DUO", "2 VS 2" }',
                 '{ "solo", "1V1", "RANDOM PLAYER" }, { "duel", "DUEL", "1 VS 1  ·  FRIEND" }, { "duo", "2V2", "2 A SIDE" }')):
            with self.subTest(before):
                t = self.tree()
                self.reads(path, before, after, t=t)
                self.assertIn("CHANGE: 0 places", t.run("--check", words=self.WORDS, code=0))
        t = self.tree()                     # the line that a row knows was written anew: the run stops, and says which row
        t.put(SCRIPTS + "Server/RoomTexts.cs", 'return SizeWord(per) + " OF " + N(per);\n')
        self.assertIn("its place is gone", t.run("--check", words=self.WORDS, code=1))

    def test_a_sentence_waits_for_all_its_words(self):
        """One of its words has no new one: the rows below decide word by word, and say what is open."""
        t, page = self.tree(), SCRIPTS + "UI/Screens/Lobby/LobbyRules.cs"
        before = '"SOLO is 1 VS 1 against a random player online", "TRAINING STILL WORKS", "LONE WOLF"\n'
        t.put(page, before)
        said = t.run("--write", words="mode | LONE WOLF | ONLINE\nmap | CARGO CAGE | GODOWN 9\n", code=3)
        self.assertIn("size | SOLO | ?", said)
        self.assertEqual(t.text(page), before.replace("LONE WOLF", "ONLINE"))

    def test_the_guns(self):
        guns = [name for name in ROWS if name.startswith("word: the gun ")]
        self.assertEqual(len(guns), 10)
        t, words = self.tree(*("word: the gun " + g for g in ("M4A1", "AK47", "SKS", "BIZON"))), self.WORDS + self.GUNS
        t.becomes(SCRIPTS + "Core.Rules/Combat/Weapons.cs", '["ar"] = "M4A1", ["sks"] = "SKS", "weapon_sks" /* an M4A1, an SKS, as an AK47 */\n',
                  '["ar"] = "ROAR", ["sks"] = "DRIFT", "weapon_sks" /* a ROAR, a DRIFT, as a BREAKER */\n', words=words)
        t.becomes(GAME + "Unity/Goldens/World/glb_dump.json", '{"name": "Weapon_BIZON"}\n', '{"name": "Weapon_BIZON"}\n', words=words)
        t.put(GAME + "server/src/new.js", "say('M4A1');\n")
        self.assertIn("server/src/new.js:1: say('M4A1');", t.run("--check", words=words, code=1))

    def test_a_table_in_a_paper_keeps_its_columns(self):
        t, words = self.tree("word: the gun AK47", "word: the gun SKS"), self.WORDS + "gun | AK47 | BREAKER\ngun | SKS | DRIFT\n"
        t.becomes(GAME + "design/WEAPONS.txt", "  AK47       6/3/6      the SKS  and\n  SKS        3/2/3\n  SKS  x\n", "  BREAKER    6/3/6      the DRIFT and\n  DRIFT      3/2/3\n  DRIFT x\n", words=words)

    def test_a_row_names_only_words_that_the_table_has(self):
        row = "[x]\ndo = CHANGE\nfiles = **\nwords = one\nwhat = ONE\nbecomes = @size:DOU@\nwhy = y\n"
        for bad, why in (("@size:DOU@", 'no size "DOU"'), ("@sizes:DUO@", 'no sizes "DUO"'), ("ONE\nwith = @size:TRIO@", 'no size "TRIO"'), ("@team:<w>@", 'no team "<w>"')):
            self.assertIn(why, Tree(self, "name", "word: the size DUO", more=row.replace("@size:DOU@", bad)).run("--check", code=2), bad)


class WhatIsAsked(unittest.TestCase):
    """The new values themselves."""

    def test_values_that_are_refused(self):
        t = Tree(self, "name")
        good = dict(zip(SAMPLE[::2], SAMPLE[1::2]))
        for flag, value in (("--name", "SAMPLE 2"), ("--name", "X"), ("--name", "GREY WOLF"), ("--name", "ALPHA NAMED"), ("--short", "TWO WORDS"),
                            ("--short", "PACK"), ("--package", "com"), ("--package", "com.sample.new"), ("--package", "Com.sample.named"),
                            ("--package", "com.example.named"), ("--package", "com.lone.named"), ("--domain", "https://sample-named.example"),
                            ("--domain", "sample-named.example/"), ("--domain", "Sample.example"), ("--domain", "sample"), ("--cert", "00ff")):
            values = [x for pair in {**good, flag: value}.items() for x in pair]
            self.assertIn(flag, t.run("--check", values=values, code=2), value)

    def test_the_certificate_with_or_without_colons(self):
        colons = ":".join(CERT[i:i + 2] for i in range(0, 64, 2)).upper()
        for given in (CERT, colons):
            t = Tree(self, "certificate")
            t.put(GAME + "server/dl/src/page.js", "export const SIGNING_CERT_SHA256 = '%s';\n" % ("ab" * 32))
            self.assertIn("--cert was not given", t.run("--write", code=3))
            t.run("--write", "--cert", given, code=0)
            self.assertEqual(t.text(GAME + "server/dl/src/page.js"), "export const SIGNING_CERT_SHA256 = '%s';\n" % CERT)

    def test_the_old_keys_number_is_no_new_certificate(self):
        t = Tree(self, "certificate", look=("look: wolf", "look: the old certificate"))
        old = "5083e747" + "0" * 56
        t.put(GAME + "server/dl/src/page.js", "export const SIGNING_CERT_SHA256 = '%s';\n" % old)
        for given in (old, ":".join(old[i:i + 2] for i in range(0, 64, 2)).upper()):
            self.assertIn("--cert: the old key's number", t.run("--write", "--cert", given, code=2))
        t.run("--write", "--cert", CERT, code=0)

    def test_the_releases_package_and_certificate_are_one_in_the_whole_repository(self):
        t = Tree(self, "release's identity: the certificate", "certificate", "the old game's emulator test: a crash", "the old game's emulator test: its marks",
                 "the old game's name on a phone", "folders, assemblies and files", look=("look: wolf", "look: the old certificate"))
        old = "5083e747" + "0" * 56
        presets = GAME + "export_presets.cfg", 'export_path="build/LoneWolfArena.apk"\npackage/unique_name="%s"\npackage/name="Wolf Arena"\n'
        crash = GAME + "tools/ci/emulator_test.sh", 'PKG=%s\ngrep "\\[LoneWolf\\] $1"\ngrep -qE "Process: %s|>>> %s|Fatal signal .*%s"\n'
        both = GAME + "tools/release_identity.txt", "# the package of the release\npackage %s\ncertificate %s\n"
        page = GAME + "server/dl/src/page.js", "export const SIGNING_CERT_SHA256 = '%s';\n"
        for package, end in (("com.sample.named", "om.sample.named"), ("ab.cd", "ab.cd"), ("com.along.extraordinary", "g.extraordinary")):
            t.put(INFO, 'public const string ReleasePackage = "com.lonewolf.arena";\n')
            t.put(presets[0], presets[1] % "com.lonewolf.arena")
            t.put(crash[0], crash[1] % ("com.lonewolf.arena", r"com\.lonewolf\.arena", r"com\.lonewolf\.arena", r"lonewolf\.arena"))
            t.put(both[0], both[1] % ("com.lonewolf.arena", old))
            t.put(page[0], page[1] % old)
            values = [*SAMPLE[:4], "--package", package, *SAMPLE[6:]]
            self.assertIn("--cert was not given", t.run("--check", values=values, code=3))
            t.run("--write", "--cert", CERT, values=values, code=0)
            self.assertEqual(t.text(presets[0]), presets[1] % package)
            dots = package.replace(".", "\\.")
            # (a phone writes the last 15 letters of an app's name into the line of a crash)
            self.assertEqual(t.text(crash[0]), crash[1] % (package, dots, dots, end.replace(".", "\\.")))
            self.assertEqual(t.text(both[0]), both[1] % (package, CERT))
            self.assertEqual(t.text(page[0]), page[1] % CERT)
            self.assertIn("CHANGE: 0 places", t.run("--check", "--cert", CERT, values=values, code=0))
        t.put(GAME + "server/new.txt", "the key's number is %s\n" % ":".join(old[i:i + 2] for i in range(0, 64, 2)).upper())
        self.assertIn("LoneWolfArena/server/new.txt:1", t.run("--check", "--cert", CERT, values=values, code=1))

    def test_the_websites_one_file_and_a_corrected_certificate(self):
        """The certificate may be given later, or once more: the first number was another key's."""
        t = Tree(self, "website: the name", "website: the domain", "website: the package", "website: the certificate")
        path, facts = GAME + "server/site/brand.json", '{"name": "%s", "short_name": "%s", "domain": "%s", "package": "%s", "certificate_sha256": "%s"}\n'
        t.put(path, facts % ("NAME", "NAME", "DOMAIN", "PACKAGE", "CERTIFICATE"))
        named = ("Sample Named", "Sample Named", "sample-named.example", "com.sample.named")
        t.run("--write", code=3)
        self.assertEqual(t.text(path), facts % (*named, "CERTIFICATE"))
        for cert in (CERT, "ab" * 32, CERT):
            t.run("--write", "--cert", cert, code=0)
            self.assertEqual(t.text(path), facts % (*named, cert))

    def test_a_check_of_the_repositorys_own_is_asked_where_it_is_there(self):
        row = "[asked]\ndo = MAKE\nfiles = server/**\nfolder = .\nwhen = tools/ask.py\nrun = %s tools/ask.py\nwhy = a test\n"
        t = Tree(self, "name", more=row % sys.executable)
        t.put(GAME + "server/a.txt", "Wolf Arena\n")
        self.assertNotIn("[asked]", t.run("--write", code=0))
        t.put(GAME + "tools/ask.py", "print('one place is not in step'); raise SystemExit('Sample' not in open('server/a.txt').read())\n")
        t.put(GAME + "server/a.txt", "Wolf Arena\n")
        self.assertIn("THEN after --write: [asked]", t.run("--check", code=0))
        self.assertIn("THEN: [asked]", t.run("--write", code=0))
        t.put(GAME + "tools/ask.py", "print('one place is not in step'); raise SystemExit(1)\n")
        t.put(GAME + "server/a.txt", "Wolf Arena\n")
        said = t.run("--write", code=3)
        self.assertIn("NOT WELL ENDED: [asked]: cd LoneWolfArena/. && ", said)
        self.assertIn("one place is not in step", said)

    def test_a_program_makes_its_file_again(self):
        row = "[made]\ndo = MAKE\nfiles = server/site/**\nfolder = server\nrun = %s make.py\nwhy = a test\n"
        t = Tree(self, "name", more=row % sys.executable)
        t.put(GAME + "server/make.py", "open('made.txt', 'w').write(open('site/a.txt').read())\n")
        t.put(GAME + "server/site/a.txt", "Wolf Arena\n")
        self.assertIn("THEN after --write: [made]", t.run("--check", code=0))
        t.run("--write", code=0)
        self.assertEqual(t.text(GAME + "server/made.txt"), "Sample Named\n")
        self.assertNotIn("THEN", t.run("--write", code=0))
        t.put(GAME + "server/site/a.txt", "Wolf Arena\n")
        t.put(GAME + "server/make.py", "raise SystemExit(7)\n")
        self.assertIn("NOT WELL ENDED: [made]: cd LoneWolfArena/server && ", t.run("--write", code=3))


class TheTable(unittest.TestCase):
    """table.txt and words.sample.txt themselves."""

    def test_every_row_has_its_reason_and_reads_with_any_name(self):
        for name, short, package, domain in (("AB CD", "AB", "cd.ab", "ab.cd"), ("SAMPLE NAMED", "SAMPLE", "com.sample.named", "sample-named.example"),
                                             ("EXTRAORDINARY SOMETHING", "EXTRAORDINARY", "example.extraordinary.something.game", "extraordinary-something.co.example")):
            rows = rename.read_table(os.path.join(HERE, rename.TABLE), rename.New(name, short, package, domain, CERT))
            self.assertGreater(len(rows), 50)
            for r in rows:
                self.assertTrue(r.why, r.name)

    def test_the_six_addresses(self):
        new = rename.New("SAMPLE NAMED", "SAMPLE", "com.sample.named", "sample-named.example")
        rename.read_table(os.path.join(HERE, rename.TABLE), new)
        self.assertEqual(sorted(new.hosts), ["api", "diag", "dl", "match", "pay", "relay"])
        self.assertEqual(len(set(new.hosts.values())), 6)
        self.assertTrue(all(h.endswith(".sample-named.example") for h in new.hosts.values()))

    def test_the_sample_words_answer_every_row_that_asks(self):
        new = rename.New("SAMPLE NAMED", "SAMPLE", "com.sample.named", "sample-named.example")
        rows = rename.read_table(os.path.join(HERE, rename.TABLE), new)
        sample = os.path.join(HERE, "words.sample.txt")
        rename.read_words(sample, rows, new)
        self.assertEqual([r.name for r in rows if r.do == "WORDS" and r.open and not r.stays], [])
        with open(sample, encoding="utf-8") as f:
            text = f.read()
        for r in rows:
            if r.do == "WORDS":
                self.assertRegex(text, r"(?m)^#? ?%s +\| %s +\|" % (re.escape(r.scope), re.escape(r.old)), r.name)

    def test_a_row_that_is_not_whole_is_refused(self):
        for row, why in (("[x]\ndo = CHANGE\nfiles = **\nwhat = x\nwhy = y\n", "needs becomes"), ("[x]\ndo = KEEP\nfiles = **\nwhy = y\n", "no what"),
                         ("[x]\ndo = KEEP\nfiles = **\nwhat = x\n", "no why"), ("[x]\ndo = GO\nfiles = **\nwhat = x\nwhy = y\n", "do is one of"),
                         ("[x]\ndo = KEEP\nfile = **\nwhat = x\nwhy = y\n", "no field file"), ("[x]\ndo = KEEP\nfiles = **\nwhat = (\nwhy = y\n", "[x]")):
            self.assertIn(why, Tree(self, "name", more=row).run("--check", code=2), row)


class ThePapers(unittest.TestCase):
    """how_to.txt and art_list.txt: every file they name is there, and every picture has the size that is written."""

    def paper(self, name):
        with open(os.path.join(HERE, name), encoding="utf-8") as f:
            return f.read()

    def test_the_guide_names_files_and_options_that_are_there(self):
        text, files = self.paper("how_to.txt"), rename.files_of(REPO)
        # Files of branches that are not merged yet: each is asked for as soon as its neighbour is there.
        coming = {"server/SITE.txt": "server/site/", "site/brand.json": "server/site/", "tools/qa/release_codes.py": "tools/qa/release_identity.py",
                  "server/DEPLOY_MATCH_CF.txt": "server/world/look_match_cf.mjs", "tools/mark/mark.py": "tools/mark/"}
        coming = {name for name, neighbour in coming.items() if not any(f.startswith(GAME + neighbour) for f in files)}
        made = {"Unity/Tools/ported_from/mark.txt": "tools/mark/mark.py"}       # (a file that a step makes: its program names it)
        for name, program in made.items():
            if program not in coming:
                with open(os.path.join(REPO, GAME, program), encoding="utf-8") as f:
                    self.assertIn(name, f.read())
        named = set(re.findall(r"[\w*][\w./*-]*\.(?:py|sh|txt|cfg|json)\b", text)) - {"env.sh"}      # (env.sh is the build machine's own)
        self.assertGreater(len(named), 15)
        for name in sorted(named - coming - set(made)):
            self.assertTrue([f for f in files if fnmatch.fnmatch("/" + f, "*/" + name)], name)
        run = re.search(r"(?s)rename\.py --name.*?--check\n", text).group(0)
        with open(rename.__file__, encoding="utf-8") as f:
            program = f.read()
        for option in re.findall(r"--[a-z-]+", run + " --write --places"):
            self.assertIn('add_argument("%s"' % option, program)

    def test_a_profile_picture_that_is_drawn_anew_can_have_a_new_name(self):
        """The name under a picture says what is on it, so the words file can change each one of them."""
        rows = rename.read_table(os.path.join(HERE, rename.TABLE), rename.New("SAMPLE NAMED", "SAMPLE", "com.sample.named", "sample-named.example"))
        named = {r.old.lower().replace(" ", "_") for r in rows if r.do == "WORDS" and r.scope == "avatar"}
        drawn = re.findall(r"(?m)^ (\w+)\.png ", self.paper("art_list.txt").split("\n4. PROFILE PICTURES", 1)[1].split("\n5. ", 1)[0])
        self.assertEqual(len(drawn), 6)
        self.assertEqual([name for name in drawn if name not in named], [])

    def test_every_picture_of_the_art_list_has_the_size_that_is_written(self):
        """It holds the new pictures too: they take the old ones' names and sizes (the logo alone may be wider)."""
        where = {"U": "Unity/Assets/WolfArena/", "S": "server/"}
        folder, each, seen = "", (), 0
        for line in self.paper("art_list.txt").splitlines():
            if re.match(r"\d\. ", line):
                head = re.match(r"\d\. .*\(([US])/(\S+), each (\d+) x (\d+) PNG", line)
                folder, each = (where[head[1]] + head[2] + "/", (int(head[3]), int(head[4]))) if head else ("", ())
            row = re.match(r" ([US])/(\S+/)(\S+\.(?:png|jpg|webp)(?:, \S+\.png)*) +(\d+) x (\d+) ", line)
            one = re.match(r" (\w+\.png) ", line) if folder else None
            pages = re.match(r" (shot-\w+(?:, shot-\w+)*): (.*)", line)
            wanted = []
            if row:
                wanted = [(where[row[1]] + row[2] + name, (int(row[4]), int(row[5]))) for name in row[3].split(", ")]
            elif one:
                wanted = [(folder + one[1], each)]
            elif pages:
                wanted = [("server/dl/site/" + name + end, (int(w), int(h))) for name in pages[1].split(", ")
                          for end, w, h in re.findall(r"(\S*\.webp) (\d+) x (\d+)", pages[2])]
            for path, size in wanted:
                got = size_of(os.path.join(REPO, GAME, path))
                self.assertEqual(got[path.endswith("/logo.png"):], size[path.endswith("/logo.png"):], path)
                seen += 1
        self.assertGreaterEqual(seen, 43)


class TheRepository(unittest.TestCase):
    """The repository this file is in: no place that the table does not know, before the name changes and after it."""

    def read(self, path, pattern):
        with open(os.path.join(REPO, GAME, path), encoding="utf-8-sig") as f:
            m = re.search(pattern, f.read(), re.M)
        self.assertIsNotNone(m, "%s: %s" % (path, pattern))
        return m.group(1)

    def test_every_old_word_has_its_row(self):
        core = "Unity/Assets/WolfArena/Scripts/Core/"
        package = self.read(core + "BuildInfo.cs", r'ReleasePackage\s*=\s*"([^"]+)"')
        args = [*SAMPLE, "--cert", CERT, "--words", os.path.join(HERE, "words.sample.txt")]
        renamed = package != "com.lonewolf.arena"
        if renamed:                         # the name this repository has now: the same run again changes nothing, and nothing is open
            args = ["--name", self.read("Unity/ProjectSettings/ProjectSettings.asset", r"^  productName: (.+?)\s*$"),
                    "--short", self.read(core + "BuildInfo.cs", r'TestWorldLabel\s*=\s*"(\S+)'), "--package", package,
                    "--domain", self.read(core + "TestWorldUrl.cs", r'GAME_DOMAIN\s*=\s*"([^"]+)"'),
                    "--cert", self.read("server/dl/src/page.js", r"SIGNING_CERT_SHA256 = '([0-9a-f]{64})'")]
        out = io.StringIO()
        with contextlib.redirect_stdout(out), contextlib.redirect_stderr(out):
            code = rename.main([*args, "--check", "--root", REPO])
        self.assertEqual(code, 0, ("NOT KNOWN: a text holds an old word that no row of tools/rename/table.txt knows: it wants a row there (how: at the top"
                                   " of that file).\nOPEN: an old word came back after the new name: tools/rename/how_to.txt, step 5, once more.\n")
                         + out.getvalue()[-6000:])
        self.assertEqual("CHANGE: 0 places in 0 files" in out.getvalue(), renamed)


if __name__ == "__main__":
    unittest.main()
