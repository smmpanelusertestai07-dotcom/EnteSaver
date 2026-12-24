#!/usr/bin/env python3
"""What the job "speedlab" of .github/workflows/lonewolf-arena.yml has to decide. Everything this prints stands in a public
log: which phones, finished or not, sizes, and nothing that came with the run's inputs or from the lab.

  job.py app <aapt2's badging> <BuildInfo.cs>
        the app must be a test build of our own game (the packages are the ones BuildInfo.cs has); prints its package
  job.py phones <the lab's list of phones> <ids with commas> <aapt2's badging> <devices.txt>
        which of the phones can be used, each with the newest Android the lab offers for it; devices.txt gets a line for each
        (what the lab's program wants behind --device), and nothing else than real phones ever gets one
  job.py done <the results' folder> <devices.txt>
        how it ended on each of them

Exit codes: 0 fine, 1 no (the last line says why), 2 wrong use.
"""
import json
import os
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.dont_write_bytecode = True
import lab  # noqa: E402  (beside this file: how the results lie in their folders)

MOST_PHONES = 5     # the lab's free runs of a day


class No(Exception):
    """Why the job cannot go on: one sentence for the public log."""


# ---------------------------------------------------------------- the app

def packages(build_info):
    """(the release's package, the packages of the test builds) as the game itself has them (BuildInfo.cs)."""
    release = re.search(r'\bstring ReleasePackage = "([\w.]+)";', build_info)
    world = re.search(r'\bstring TestWorldPackage = "([\w.]+)";', build_info)
    if not release:
        raise No("the game's own package was not found in BuildInfo.cs")
    return release.group(1), [release.group(1) + ".unity"] + ([world.group(1)] if world else [])


def our_app(badging, build_info):
    """The app's package, when it is a test build of our own game; anything else is refused, and its name is not said."""
    release, tests = packages(build_info)
    found = re.search(r"^package: name='([\w.]+)'", badging, flags=re.M)
    if not found:
        raise No("the file is no Android app")
    if found.group(1) == release:
        raise No("the app is our game's release build, which has no speed test: give a test build")
    if found.group(1) not in tests:
        raise No("the app is not our own game: refused")
    return found.group(1)


def needs(badging):
    """(the oldest Android, the kinds of processor) an app needs; no kinds: any."""
    api = re.search(r"^(?:minSdkVersion|sdkVersion):'(\d+)'", badging, flags=re.M)
    native = re.search(r"^native-code:(.*)$", badging, flags=re.M)
    return int(api.group(1)) if api else 0, re.findall(r"'([\w-]+)'", native.group(1)) if native else []


# ---------------------------------------------------------------- the phones

def newest(phone):
    """The newest Android the lab has this phone with (one that is out of phones just now does not count), or None."""
    empty = {v.get("versionId") for v in phone.get("perVersionInfo", []) if v.get("deviceCapacity") == "DEVICE_CAPACITY_NONE"}
    versions = [v for v in phone.get("supportedVersionIds", []) if v.isdigit() and v not in empty]
    return max(versions, key=int) if versions else None


def kinds(phone, version):
    """The kinds of processor of a phone (some stand there for one Android only: "34:arm64-v8a")."""
    out = []
    for abi in phone.get("supportedAbis", []):
        only, _, kind = abi.rpartition(":")
        if only in ("", version):
            out.append(kind)
    return out


def pick(phones, wanted, api, native):
    """[(id, its Android or None, why it is left out)], in the order asked for."""
    by_id = {p.get("id"): p for p in phones}
    out = []
    for name in dict.fromkeys(wanted):
        phone = by_id.get(name)
        version = newest(phone) if phone else None
        if not phone:
            why = "the lab has no such phone"
        elif phone.get("form") != "PHYSICAL":
            why = "it is no real phone"
        elif phone.get("accessDeniedReasons"):
            why = "the lab does not give it without an agreement"
        elif version is None:
            why = "the lab has none of it at the moment"
        elif int(version) < api:
            why = "its Android is too old for the app"
        elif native and kinds(phone, version) and not set(native) & set(kinds(phone, version)):
            why = "the app has nothing for its kind of processor"
        else:
            why = ""
        out.append((name, version if not why else None, why))
    return out


# ---------------------------------------------------------------- the end

def how(folder):
    """What the driver says of one phone: "finished", "not finished: <why>"."""
    try:
        with open(os.path.join(folder, "result.txt"), encoding="utf-8", errors="replace") as f:
            said = f.read().strip()
    except OSError:
        return "not finished: it was cut off"
    # (the driver's own words, and no others)
    return said if re.fullmatch(r"finished|not finished: [\w ,.:()'-]{1,200}", said) else "not finished"


def size(folder):
    files = [os.path.join(d, f) for d, _, names in os.walk(folder) for f in names]
    return "%d files, %.1f MB" % (len(files), sum(os.path.getsize(f) for f in files) / 1e6)


# ---------------------------------------------------------------- the command line

def text(path):
    with open(path, encoding="utf-8", errors="replace") as f:
        return f.read()


def main(args):
    if len(args) == 3 and args[0] == "app":
        print(our_app(text(args[1]), text(args[2])))
    elif len(args) == 5 and args[0] == "phones":
        api, native = needs(text(args[3]))
        found = pick(json.loads(text(args[1])), args[2].split(","), api, native)
        for name, version, why in found:
            print("%s: %s" % (name, "Android API " + version if version else "left out: " + why))
        use = [(name, version) for name, version, why in found if version]
        if not use:
            raise No("none of the phones can be used")
        if len(use) > MOST_PHONES:
            raise No("at most %d phones a run: the lab's free runs of a day" % MOST_PHONES)
        with open(args[4], "w", encoding="utf-8") as f:
            f.writelines("model=%s,version=%s,orientation=landscape\n" % u for u in use)
    elif len(args) == 3 and args[0] == "done":
        folders = {name: folder for name, folder in lab.phones(args[1])}
        ended = []
        for line in text(args[2]).splitlines():
            name = re.match(r"model=([\w.-]+),", line).group(1)
            ended.append(how(folders[name]) if name in folders else "no results")
            print("%s: %s%s" % (name, ended[-1], " (%s)" % size(folders[name]) if name in folders else ""))
        if any(e != "finished" for e in ended):
            raise No("not every phone finished")
    else:
        print(__doc__.strip(), file=sys.stderr)
        return 2
    return 0


if __name__ == "__main__":
    try:
        sys.exit(main(sys.argv[1:]))
    except No as no:
        print("::error::%s" % no, file=sys.stderr)      # (GitHub reads both; the other one may go into a variable)
        sys.exit(1)
