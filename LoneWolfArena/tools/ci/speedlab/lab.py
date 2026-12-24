#!/usr/bin/env python3
"""The game's own SPEED TEST on real phones of a phone lab, from our side: one command, and about twenty minutes later the
numbers. The lab's side is the job "speedlab" of .github/workflows/lonewolf-arena.yml, by hand only; this starts it.

  lab.py start --apk <file> --link-env <NAME> --phones <id,id,id> --out <folder> [--rounds 1|2] [--ref <branch>]
        starts the job, waits for its end (a line a minute), brings the results home, opens them and prints them.
        --apk       a TEST build of the game (a release has no speed test)
        --link-env  the environment variable with the app's address, a private https link to that very file. It must work until
                    the job has fetched it, which is the first thing it does. It is never printed, and no argument, so that no
                    list of processes and no shell history has it.
        --phones    the lab's names of the phones; each phone is one of the lab's five free runs of a day
        --out       a private folder outside of every repository. The key that opens the results is made there.
        --rounds    2: the test runs twice on each phone, the second time on the phone that the first has warmed (default 1)
        --ref       the branch whose job, driver and packages are used (default main); it must be on GitHub
  lab.py wait --out <folder>
        goes on with a run that start has begun, when this program was stopped in between or GitHub's answer did not come
  lab.py read <folder> [<another folder>]
        the numbers as a table; of two folders before and after, side by side. A folder is what start made, or one with the
        plain files of a phone of our own (speedtest.txt, slowframe.txt), or one that holds several of either kind.

Exit codes: 0 fine, 1 no (the last line says why), 2 wrong use.
"""
import argparse
import base64
import collections
import hashlib
import io
import json
import os
import re
import shutil
import subprocess
import sys
import tarfile
import time
import zipfile

HERE = os.path.dirname(os.path.abspath(__file__))
WORKFLOW = "lonewolf-arena.yml"
JOB = "speedlab"
ARTIFACT = "speedlab-results"
EVERY_S = 60            # a line of the waiting
LONGEST_S = 80 * 60     # the job's own limit is an hour, and it may wait for a machine first
FIND_S = 120            # GitHub lists a run some seconds after its start
RUNS = "repos/{owner}/{repo}/actions/workflows/%s/runs?event=workflow_dispatch&per_page=50" % WORKFLOW
LAST_WORDS = 12         # so many lines of the lab's own words are printed when a phone brought nothing


class No(Exception):
    """Why it cannot go on, in one sentence without anything private."""


class Refused(No):
    """GitHub understood a request and did not do it."""


def say(*words):
    print(*words, flush=True)


# ====================================================================== the numbers

STEP = re.compile(r"^(\d+)/(\d+) ([^:]+): (.*)$")
FACTS = ("PHONE", "ANDROID", "CHIP", "GRAPHICS", "MEMORY", "THIS APP", "SCREEN", "HEAT", "BUILD")
WORDS = ("BEST LEVEL FOR THIS PHONE", "SLOW PART", "HELPS MOST")
LAB_FOLDER = re.compile(r"^(.+)-(\d+)-[A-Za-z_]+-(?:landscape|portrait)$")     # <phone>-<Android>-<language>-<how it lies>
OF_A_PHONE = ("phone.txt", "result.txt", "speedtest.txt", "round1_speedtest.txt")
LAB_LOG = "logcat"      # the lab's own copy of a phone's log, in the folder above the driver's files


class Round:
    """One speed test: what the game wrote of it."""

    def __init__(self, label=""):
        self.label = label
        self.facts, self.steps, self.words, self.slow, self.sums = {}, collections.OrderedDict(), {}, [], []
        self.why = ""               # the test ended without numbers: the game's words
        self.state, self.app_mb = {}, ""

    def line(self, text):
        """Takes what stands behind the tag of a line."""
        step = STEP.match(text)
        name, _, value = text.partition(": ")
        if step:
            parts = step.group(4).split()
            self.steps[step.group(3)] = dict(zip(parts[::2], parts[1::2]))
        elif name in FACTS:
            self.facts[name] = value
        elif name in WORDS:
            self.words[name] = value
        elif name in ("stopped", "not started"):
            self.why = text
        elif re.match(r"\d+ ms: ", text):
            self.slow.append(text)
        elif text.startswith(("sum ", "memory ")):
            self.sums.append(text)      # (a match's end: its pictures, and the memory the app has then)

    def fill(self, other):
        """Takes from another reading of the same test what this one lacks (a phone's script may have cut a line short)."""
        for mine, more in ((self.facts, other.facts), (self.words, other.words), (self.steps, other.steps)):
            for key, value in more.items():
                if len(value) > len(mine.get(key, "")):
                    mine[key] = value
        self.slow += [s for s in other.slow if s not in self.slow]
        self.sums += [s for s in other.sums if s not in self.sums]
        self.why = self.why or other.why


def text(path):
    try:
        with open(path, encoding="utf-8", errors="replace") as f:
            return f.read()
    except OSError:
        return ""


def lines(content):
    """What stands behind the tag in each of the game's lines: whole lines of the log, or the ones that a phone's script cut
    down to "S ..." and "F ..."."""
    for line in content.splitlines():
        m = re.search(r"\b(?:SPEEDTEST|SLOWFRAME) (.*)$", line) or re.match(r"[SF] (.*)$", line)
        if m:
            yield m.group(1).rstrip()


def read_round(contents, label=""):
    """One test out of the texts of several files; a text that holds more than one test gives its last."""
    found = []
    for content in contents:
        r = Round(label)
        for text_ in lines(content):
            if text_.startswith("begins"):
                slow, r = r.slow, Round(label)
                r.slow = slow       # (pictures of the way to the hall, before the test itself)
            r.line(text_)
        found.append(r)
    found.sort(key=lambda r: -len(r.steps))
    for other in found[1:]:
        found[0].fill(other)
    return found[0] if found else Round(label)


def table_of(content):
    """The driver's "name: value" lines."""
    return dict(line.split(": ", 1) for line in content.splitlines() if ": " in line)


def app_memory(content):
    """The app's memory out of Android's own report (dumpsys meminfo), in MB."""
    total = re.search(r"TOTAL PSS:\s+([\d,]+)", content) or re.search(r"^\s*TOTAL\s+([\d,]+)", content, flags=re.M)
    graphics = re.search(r"^\s*Graphics:\s+([\d,]+)", content, flags=re.M)
    mb = [round(int(m.group(1).replace(",", "")) / 1024) if m else None for m in (total, graphics)]
    return "" if mb[0] is None else "%d MB%s" % (mb[0], ", of it graphics %d MB" % mb[1] if mb[1] is not None else "")


class Phone:
    """A phone's folder: its facts and its rounds."""

    def __init__(self, name, folder):
        self.name = name
        self.facts = table_of(text(os.path.join(folder, "phone.txt")))
        self.result = text(os.path.join(folder, "result.txt")).strip()
        self.rounds = []
        for n in (1, 2):
            path = os.path.join(folder, "round%d_" % n)
            if os.path.exists(path + "speedtest.txt"):
                r = read_round([text(path + "speedtest.txt"), text(path + "slowframe.txt")], "round %d%s" % (n, ", warm" if n == 2 else ""))
                r.state, r.app_mb = table_of(text(path + "state.txt")), app_memory(text(path + "memory.txt"))
                self.rounds.append(r)
        if not self.rounds:
            plain = sorted(f for f in os.listdir(folder) if (f.endswith(".txt") or f == LAB_LOG) and f not in ("phone.txt", "result.txt", "driver.txt"))
            r = read_round([text(os.path.join(folder, f)) for f in plain], "")
            if r.steps or r.facts or r.why:
                self.rounds.append(r)

    def fact(self, name):
        return next((r.facts[name] for r in self.rounds if name in r.facts), "-")

    def chip(self):
        """The chip as the game reads it, and as the phone's system names it when that says more."""
        game, own = self.fact("CHIP"), " ".join(self.facts.get(k, "") for k in ("chip maker", "chip")).strip()
        own = own if own.strip("- ") else self.facts.get("board", "")
        return ", ".join(x for x in ([] if own in game else [own]) + [game] if x.strip("- ")) or "-"

    def memory(self):
        return self.fact("MEMORY") if self.fact("MEMORY") != "-" else self.facts.get("memory", "-")


def phones(root):
    """[(the phone's name, its folder)] of every phone below a folder, or the folder itself."""
    out, walk = [], sorted(os.walk(root))
    found = [folder for folder, _, files in walk if any(f in files for f in OF_A_PHONE)]
    # (where the driver's files did not come back, the game's lines still stand in the lab's own log)
    found += [folder for folder, _, files in walk if LAB_LOG in files and not any(f == folder or f.startswith(folder + os.sep) for f in found)
              and "SPEEDTEST " in text(os.path.join(folder, LAB_LOG))]
    for folder in sorted(found):
        parts = os.path.relpath(folder, root).split(os.sep)
        lab = next((LAB_FOLDER.match(p).group(1) for p in parts if LAB_FOLDER.match(p)), None)
        out.append((lab or os.path.basename(os.path.abspath(folder)), folder))
    names = [name for name, _ in out]
    return [(name if names.count(name) == 1 else os.path.relpath(folder, root).split(os.sep)[0] + "/" + name, folder) for name, folder in out]


# ---------------------------------------------------------------- the tables

COLUMNS = (("FPS", "fps", 6), ("slowest", "slowest", 9), ("processor", "cpu", 11), ("draw", "draw", 7), ("chip", "gpu", 7))
LEVELS = ("LOW", "MEDIUM", "HIGH", "EXTREME")
LEGEND = ("FPS: pictures a second. slowest: the slowest picture of the step. processor, draw, chip: how long each of them works on a "
          "picture. All but FPS in ms; - what the phone does not tell.")
MOST_SLOW = 5


def overview(all_phones):
    """A line for each phone and round: the four levels, FPS and in brackets the slowest picture."""
    rows = [["PHONE", "MODEL", "MEMORY"] + list(LEVELS) + ["BEST LEVEL", "SLOW PART"]]
    for p in all_phones:
        for r in p.rounds or [Round()]:
            level = ["%s (%s)" % (r.steps[n].get("fps", "-"), r.steps[n].get("slowest", "-")) if n in r.steps else "-" for n in LEVELS]
            best = r.words.get(WORDS[0], "") or ("no numbers" if r.why or not r.steps else "-")
            rows.append([p.name + (", " + r.label if len(p.rounds) > 1 else ""), p.fact("PHONE") if p.fact("PHONE") != "-" else p.facts.get("model", "-"),
                         p.memory().split(",")[0]] + level + [best, r.words.get(WORDS[1], "-")])
    width = [max(len(row[i]) for row in rows) for i in range(len(rows[0]))]
    return ["FPS on each level, in brackets the slowest picture in ms"] + ["  ".join(cell.ljust(w) for cell, w in zip(row, width)).rstrip() for row in rows]


def slow_picture(line):
    """"134 ms: cpu 120.1 ..., garbage 1, FIGHT 45.2 s, TeamArena, with heat, screen rate" in the table's words: what stands
    before the garbage is work (or a wait for a free core), what stands behind it is where the picture was."""
    head, _, marks = line.partition(", with ")
    ms, _, rest = head.partition(": ")
    parts = rest.split(", ")
    at = next((i for i, part in enumerate(parts) if part.startswith("garbage ")), len(parts))
    work = [part for part in parts[:at + 1] if part != "garbage 0"]
    return "%s, %s (%s), beside it: %s" % (ms, " ".join(parts[at + 1:]) or "-", ", ".join(work), marks or "-")


def side_by_side(columns):
    """The steps of one or two tests beside each other, then their words. columns: [(what stands above it, Round)]."""
    names = list(dict.fromkeys(n for _, r in columns for n in r.steps))
    first = max([len(n) for n in names] + [18]) + 2
    wide = sum(w for _, _, w in COLUMNS)
    out = []
    if len(columns) > 1:
        out.append(" " * first + "   ".join(title.center(wide) for title, _ in columns).rstrip())
    out.append("step".ljust(first) + "   ".join("".join(head.rjust(w) for head, _, w in COLUMNS) for _ in columns))
    for n in names:
        out.append(n.ljust(first) + "   ".join("".join(r.steps.get(n, {}).get(key, "-").rjust(w) for _, key, w in COLUMNS) for _, r in columns))
    for what, value in (("BEST LEVEL", lambda r: r.words.get(WORDS[0], "-")), ("SLOW PART", lambda r: r.words.get(WORDS[1], "-")),
                        ("HELPS MOST", lambda r: r.words.get(WORDS[2], "-")), ("NO NUMBERS", lambda r: r.why),
                        ("memory", lambda r: "%s; this app %s" % (r.facts.get("MEMORY", "-"), r.facts.get("THIS APP", "-"))),
                        ("Android's count", lambda r: r.app_mb), ("heat", heat), ("the end", ending)):
        for i, (title, r) in enumerate(columns):
            if value(r):
                out.append(what.ljust(first) + (title + ": " if len(columns) > 1 else "") + value(r))
    for title, r in columns:
        slowest = sorted(r.slow, key=lambda s: -int(s.split(" ")[0]))[:MOST_SLOW]
        out.append("longest pictures".ljust(first) + (title + ": " if len(columns) > 1 else "")
                   + ("none over 50 ms" if not slowest else "%d over 50 ms, the longest:" % len(r.slow)))
        out += ["  " + slow_picture(s) for s in slowest]
        out += ["  " + s for s in r.sums]
    return out


def heat(r):
    parts = [r.facts.get("HEAT", "")] + ["%s %s" % (k, r.state[k]) for k in ("battery before", "battery after", "heat after") if k in r.state]
    return "; ".join(p for p in parts if p)


def ending(r):
    if not r.state:
        return ""
    ended = next(("%s %s" % (k, r.state[k]) for k in ("ended after", "given up after") if k in r.state), "")
    return ended + ("" if r.state.get("alive at the end") != "no" else "; THE GAME WAS GONE AT THE END")


def about(p):
    """What the head of a phone's table says."""
    model = p.fact("PHONE") if p.fact("PHONE") != "-" else " ".join(p.facts.get(k, "") for k in ("maker", "model")).strip() or "-"
    out = ["== %s: %s, Android %s" % (p.name, model, p.fact("ANDROID") if p.fact("ANDROID") != "-" else p.facts.get("android", "-")),
           "   chip: %s; graphics: %s" % (p.chip(), p.fact("GRAPHICS")), "   memory: %s" % p.memory(),
           "   screen: %s%s" % (p.fact("SCREEN"), " (the phone: %s)" % p.facts["screen"] if "screen" in p.facts else ""),
           "   build: %s" % (p.fact("BUILD") if p.fact("BUILD") != "-" else p.facts.get("game", "-"))]
    return out + (["   %s" % p.result.upper()] if p.result and p.result != "finished" else [])


def report(before, after=None):
    """The lines that read prints for one folder, or for two."""
    old = [Phone(name, folder) for name, folder in phones(before)]
    new = [Phone(name, folder) for name, folder in phones(after)] if after else []
    for folder, found in ((before, old), (after, new)):
        if folder and not found:
            raise No("no phone's numbers lie in %s" % folder)
    out = []
    if not after:
        out += overview(old) + [""]
        for p in old:
            out += about(p) + [""]
            if p.rounds:
                out += side_by_side([(r.label, r) for r in p.rounds]) + [""]
        return out + [LEGEND]
    if len(old) == len(new) == 1:
        pairs = [(old[0], new[0])]
    else:
        pairs = [(o, n) for o in old for n in new if o.name == n.name]
    if not pairs:
        raise No("no phone stands in both folders")
    for title, some in (("BEFORE", old), ("AFTER", new)):
        out += [title] + overview(some) + [""]
    for o, n in pairs:
        out += about(o) + ([] if o.name == n.name else about(n)) + [""]
        for i in range(max(len(o.rounds), len(n.rounds))):
            two = [(title, p.rounds[i]) for title, p in (("before", o), ("after", n)) if i < len(p.rounds)]
            label = two[0][1].label if max(len(o.rounds), len(n.rounds)) > 1 else ""
            out += side_by_side([(title + (", " + label if label else ""), r) for title, r in two]) + [""]
    alone = [p.name for p in old + new if not any(p in pair for pair in pairs)]
    return out + (["only in one of the two folders: " + ", ".join(alone)] if alone else []) + [LEGEND]


# ====================================================================== the run

def gh(*args, body=None):
    """GitHub's answer (bytes) to one request of its REST interface; {owner}/{repo} is this repository."""
    run = subprocess.run(["gh", "api"] + list(args) + (["--input", "-"] if body is not None else []), cwd=HERE,
                         input=json.dumps(body).encode() if body is not None else None, capture_output=True)
    if run.returncode:
        said = run.stderr.decode(errors="replace").strip()
        raise (Refused if re.search(r"\bHTTP 4\d\d\b", said) else No)("GitHub said no (%s)" % (said.splitlines() or ["without a word"])[0][:200])
    return run.stdout


def asked(path):
    return json.loads(gh(path))


def openssl(*args, data=None):
    run = subprocess.run(["openssl"] + list(args), input=data, capture_output=True)
    if run.returncode:
        raise No("openssl %s did not work" % args[0])
    return run.stdout


def keep(path, content):
    """Writes a file that only this user reads."""
    with os.fdopen(os.open(path, os.O_WRONLY | os.O_CREAT | os.O_TRUNC, 0o600), "wb") as f:
        f.write(content)


def private_folder(path):
    """The folder of a run: made for this user alone, outside of every repository, and new."""
    path = os.path.abspath(path)
    there = path
    while not os.path.isdir(there):
        there = os.path.dirname(there)
    if subprocess.run(["git", "-C", there, "rev-parse", "--git-dir"], capture_output=True).returncode == 0:
        raise No("--out: a private folder outside of every repository, not %s" % path)
    if os.path.isdir(path) and os.listdir(path):
        raise No("--out: %s holds something already; a run has a folder of its own (lab.py wait goes on with one that was begun)" % path)
    os.makedirs(path, mode=0o700, exist_ok=True)
    os.chmod(path, 0o700)
    return path


def start(o):
    link = os.environ.get(o.link_env, "")
    if not re.fullmatch(r"https://[^\s\"'\\]+", link):
        raise No("%s: no https address in this environment variable" % o.link_env)
    if not re.fullmatch(r"[\w.-]+(,[\w.-]+){0,4}", o.phones):
        raise No("--phones: one to five names with commas")
    if not (zipfile.is_zipfile(o.apk) and "AndroidManifest.xml" in zipfile.ZipFile(o.apk).namelist()):
        raise No("--apk: %s is no Android app" % o.apk)
    with open(o.apk, "rb") as f:
        sha256 = hashlib.file_digest(f, "sha256").hexdigest()
    out = private_folder(o.out)
    key, notes = os.path.join(out, "key"), os.path.join(out, "run.json")
    say("the app: %.0f MB, sha256 %s..." % (os.path.getsize(o.apk) / 1e6, sha256[:12]))
    run = {"run": None, "known": [r["id"] for r in asked(RUNS)["workflow_runs"]], "phones": o.phones, "rounds": o.rounds, "ref": o.ref, "app_sha256": sha256}
    keep(key, openssl("genpkey", "-quiet", "-algorithm", "RSA", "-pkeyopt", "rsa_keygen_bits:3072"))
    public = openssl("pkey", "-in", key, "-pubout")
    # (written before the start: wait finds the run from here on, whatever becomes of GitHub's answer and of this program)
    keep(notes, json.dumps(run).encode())
    try:
        answer = gh("-X", "POST", "repos/{owner}/{repo}/actions/workflows/%s/dispatches" % WORKFLOW, body={
            "ref": o.ref, "return_run_details": True,
            "inputs": {"speedlab": o.phones, "app_link": link, "app_sha256": sha256, "results_key": base64.b64encode(public).decode(), "rounds": str(o.rounds)}})
    except Refused:
        # (nothing was begun: the folder is free for the same command once more)
        os.remove(key)
        os.remove(notes)
        raise
    except No as no:
        raise No("%s; the run may have begun: lab.py wait --out %s looks for it" % (no, out))
    # (GitHub names the run it has started; should it not, it is looked for)
    run["run"] = json.loads(answer).get("workflow_run_id") if answer.strip() else None
    keep(notes, json.dumps(run).encode())
    run = begun(out)
    say("started: run %s on %s, phones %s, %s" % (run["run"], o.ref, o.phones, "one round" if o.rounds == 1 else "two rounds"))
    return wait(out)


def begun(out):
    """What start wrote down of the run it began in this folder. A run without its number is looked for: the new one on that
    branch with our job in it."""
    notes = os.path.join(out, "run.json")
    try:
        run = json.loads(text(notes))
    except ValueError:
        raise No("no run was begun in %s" % out)
    until = time.monotonic() + FIND_S
    while run["run"] is None:
        new = [r["id"] for r in asked(RUNS)["workflow_runs"] if r["id"] not in run["known"] and r.get("head_branch") == run["ref"]]
        run["run"] = next((i for i in new if any(j["name"] == JOB and j.get("conclusion") != "skipped" for j in jobs(i))), None)
        if run["run"] is not None:
            keep(notes, json.dumps(run).encode())
        elif time.monotonic() > until:
            raise No("GitHub does not list the run (yet): lab.py wait --out %s looks again; a new start needs a folder of its own" % out)
        else:
            time.sleep(min(5, EVERY_S))
    return run


def jobs(run):
    return asked("repos/{owner}/{repo}/actions/runs/%s/jobs?per_page=50" % run)["jobs"]


def wait(out):
    """A line a minute until the run is over; then the results."""
    notes = begun(out)
    run, began, silent = notes["run"], time.monotonic(), 0
    while True:
        try:
            now = asked("repos/{owner}/{repo}/actions/runs/%s" % run)
            step = [s["name"] for j in jobs(run) if j["name"] == JOB for s in j.get("steps", []) if s.get("status") == "in_progress"]
            silent = 0
        except No:
            now, step, silent = {}, [], silent + 1
            if silent > 5:
                raise
        minutes = (time.monotonic() - began) / 60
        say("%s  %2.0f min  %s" % (time.strftime("%H:%M"), minutes, now.get("conclusion") or ": ".join([now.get("status", "GitHub does not answer")] + step)))
        if now.get("status") == "completed":
            break
        if minutes * 60 > LONGEST_S:
            raise No("it takes too long; lab.py wait --out %s goes on" % out)
        time.sleep(EVERY_S)
    return fetch(out, run, notes["phones"].split(","))


def what_the_job_said(run):
    """Where the job stopped, and what stands on the run's page of it."""
    for j in jobs(run):
        if j["name"] == JOB:
            for s in j.get("steps", []):
                if s.get("conclusion") == "failure":
                    say("the job stopped at: " + s["name"])
            for note in asked("repos/{owner}/{repo}/check-runs/%s/annotations" % j["id"]):
                say("  " + note.get("message", ""))


def fetch(out, run, wanted):
    """The results of a run that is over: brought, opened and printed; 0 when every phone that was asked for finished."""
    found = [a["id"] for a in asked("repos/{owner}/{repo}/actions/runs/%s/artifacts" % run)["artifacts"] if a["name"] == ARTIFACT and not a.get("expired")]
    if not found:
        what_the_job_said(run)
        raise No("the run has no results")
    # (the newest, should the run have been tried again)
    with zipfile.ZipFile(io.BytesIO(gh("repos/{owner}/{repo}/actions/artifacts/%s/zip" % max(found)))) as z:
        data, key = z.read("speedlab.data"), z.read("speedlab.key")
    folder = os.path.join(out, "results")
    unpack(data, key, os.path.join(out, "key"), folder)
    say("results: %s\n" % folder)
    came = {name: Phone(name, path).result for name, path in phones(folder)}
    if came:
        say("\n".join(report(folder)))
    said = [line for line in text(os.path.join(folder, "speedlab", "lab.txt")).splitlines() if line.strip()]
    if set(wanted) - set(came):
        say("\nof the phones without results:")
        what_the_job_said(run)
        say("\n".join("  " + line for line in said[-LAST_WORDS:]))
    bad = []
    for name in dict.fromkeys(wanted):
        if name not in came:        # (the job's own line about it: left out, or nothing came back)
            bad.append(next((line for line in reversed(said) if line.startswith(name + ": ")), name + ": no results"))
        elif came[name] != "finished":
            bad.append("%s: %s" % (name, came[name] or "not finished: it was cut off"))
    if bad:
        raise No("; ".join(bad))
    return 0


def unpack(data, key, private, folder):
    """Opens what the job has packed: `key` opened with our private key opens `data`, a tar of the results. The folder is new:
    what an earlier fetch has brought goes."""
    word = openssl("pkeyutl", "-decrypt", "-inkey", private, "-pkeyopt", "rsa_padding_mode:oaep", data=key)
    # (the word goes over a pipe of its own: neither a file nor the list of processes has it)
    end, begin = os.pipe()
    with os.fdopen(begin, "wb") as f:
        f.write(word)
    try:
        run = subprocess.run(["openssl", "enc", "-d", "-aes-256-cbc", "-pbkdf2", "-pass", "fd:%d" % end], input=data, capture_output=True, pass_fds=(end,))
    finally:
        os.close(end)
    if run.returncode:
        raise No("the results do not open with this folder's key")
    shutil.rmtree(folder, ignore_errors=True)
    os.makedirs(folder, mode=0o700)
    with tarfile.open(fileobj=io.BytesIO(run.stdout), mode="r:gz") as t:
        t.extractall(folder, filter="data")


def main(args):
    p = argparse.ArgumentParser(prog="lab.py", description="The game's own speed test on real phones of a phone lab (the head of this file).")
    sub = p.add_subparsers(dest="what", required=True)
    s = sub.add_parser("start")
    for name in ("--apk", "--link-env", "--phones", "--out"):
        s.add_argument(name, required=True)
    s.add_argument("--rounds", type=int, choices=(1, 2), default=1)
    s.add_argument("--ref", default="main")
    sub.add_parser("wait").add_argument("--out", required=True)
    r = sub.add_parser("read")
    r.add_argument("folder")
    r.add_argument("after", nargs="?")
    o = p.parse_args(args)
    if o.what == "start":
        return start(o)
    if o.what == "wait":
        return wait(os.path.abspath(o.out))
    say("\n".join(report(o.folder, o.after)))
    return 0


if __name__ == "__main__":
    try:
        sys.exit(main(sys.argv[1:]))
    except No as no:
        say("NO: %s" % no)
        sys.exit(1)
