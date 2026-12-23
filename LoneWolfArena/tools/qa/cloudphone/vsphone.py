#!/usr/bin/env python3
"""Test Wolf Arena on a real phone rented from VSPhone, through the VSPhone OpenAPI.

The owner's keys never enter the repository. Put them in ~/.lonewolf/vsphone.env (chmod 600),
one per line:
    VSP_AK=<Access Key ID>
    VSP_SK=<Secret Access Key>
    VSP_PAD=<cloud phone code; optional while the account has a single phone>
Exported variables with the same names win over the file; VSP_KEYS names another file.

Only the endpoints in ALLOWED can be called, so this tool can never buy, renew, reset or
reflash a phone. Requests use the API's HMAC-SHA256 signature (VSPhone's docs call it V4).
Needs python3 with requests.

    vsphone.py pads                     list the account's phones
    vsphone.py sh 'COMMAND' [SECONDS]   run a shell command on the phone and print its output;
                                        what must never run there is refused (below), exit 3
    vsphone.py shot OUT.png             save the current screen
    vsphone.py tap X Y                  tap (screen pixels)
    vsphone.py swipe X1 Y1 X2 Y2 [MS]   drag
    vsphone.py install URL [APK]        have the phone download an APK and install it, wait until the
                                        phone has it and say its version; with the APK's file here, the
                                        one on the phone must be that very file (its SHA-256). Exit 1:
                                        the phone has no new version, or another file
    vsphone.py start | stop             open or close Wolf Arena
    vsphone.py --package NAME COMMAND   the same for another app of ours (the Unity test build is
                                        com.lonewolf.arena.unity); default com.lonewolf.arena

Every command except --help holds an exclusive lock on ~/.lonewolf/vsphone.lock (VSP_LOCK names
another file) while it talks to the phone, so two test runs (Godot and Unity) never drive a phone
at the same time; the second one waits.

NEVER ON A RENTED PHONE (refused(); every command of this tool goes through it): clearing an app's data;
removing, switching off, stopping or pressing at random in any app but the project's own, given by name
(OURS); a restart; its network off; a factory reset; clearing the log (logcat -c: read it with
logcat -d -t or -T); listing every process (ask with pidof NAME, ps -p, dumpsys meminfo NAME); changing
its settings (settings put) or what else stays so for every app: the screen's size (wm size), the battery it
says (dumpsys battery unplug), the date; deleting files that are not ours; and whatever cannot be read here,
as a script that lies on the phone. The phone belongs to somebody else, and the next test needs it as it was.
Unity/Tools/devicelab/settings_lab.sh changes all of these on purpose: it is for a phone of ours on a
cable, never for a rented one.
"""
import datetime
import fcntl
import hashlib
import hmac
import json
import os
import re
import shlex
import sys
import time

import requests

HOST = "api.vsphone.com"
PREFIX = "/vsphone/api/padApi/"
PACKAGE = "com.lonewolf.arena"
# The project's own apps: the release, the test app, the goldens app and the test-world app. Only these may be
# removed, stopped or pressed at random on a rented phone.
OURS = {PACKAGE, "com.lonewolf.arena", "com.lonewolf.arena.unity", "com.lonewolf.arena.unity.goldens", "com.lonewolf.arena.world"}
PACKAGE_RE = re.compile(r"[A-Za-z][A-Za-z0-9_]*(\.[A-Za-z][A-Za-z0-9_]*)+")  # also keeps it safe in a shell line
ALLOWED = {"infos", "asyncCmd", "executeScriptInfo", "getLongGenerateUrl", "uploadFileV3"}
FINISHED = {3, -1, -2, -3, -4}  # done, failed, partly failed, cancelled, timed out
INSTALL_S, INSTALL_LOOK_S = 600, 10  # how long an install may take, and how often the phone is asked for it

# What only starts the program after it: its own options that take a value, and how many words of its own stand before
# that program (timeout 5 pm .., xargs -I % pm .., if pm .., run-as NAME cat ..).
SHELLS = {"sh", "bash", "mksh", "ash", "su"}
RUNNERS = dict.fromkeys("command builtin nohup setsid busybox toybox toolbox if then elif else while until do ! {".split(), ("", 0))
RUNNERS.update({"timeout": ("-k -s", 1), "nice": ("-n", 0), "env": ("-u -C", 0), "xargs": ("-a -d -E -I -L -n -P -s", 0),
                "time": ("-f -o", 0), "exec": ("-a", 0), "watch": ("-n", 0), "taskset": ("", 1), "chroot": ("", 1), "runcon": ("", 1),
                "nsenter": ("-t", 0), "run-as": ("--user", 1)})

# Why a command must not run.
DATA = "it clears an app's data"
APPS = "it removes, switches off, stops or presses at random in an app that is not one of the project's own, given by name"
POWER = "it restarts or stops the phone"
NETWORK = "it changes the phone's network"
RESET = "it resets or wipes the phone, or can"
LOG = "it clears the phone's log (read it with logcat -d -t or -T)"
PROCESSES = "it lists every process (ask with pidof NAME, ps -p or dumpsys meminfo NAME)"
SETTINGS = "it changes the phone's settings"
FILES = "it deletes files that are not the project's own"
UNREAD = "what it runs cannot be read here (write the commands out)"

# The programs that never run, whatever stands after them; CHECKS has these and, below, those that depend on it.
NEVER = {
    POWER: "reboot shutdown halt poweroff stop start init",
    NETWORK: "iptables ip6tables iptables-restore ip6tables-restore nft ndc tc rfkill",
    RESET: "wipe recovery fastboot uncrypt blkdiscard sm vdc dpm locksettings mkfs mkfs.ext4 mkfs.f2fs mke2fs make_ext4fs newfs_msdos",
    UNREAD: "source app_process app_process64 dalvikvm",
}
CHECKS = {name: (lambda args, why=why: why) for why, names in NEVER.items() for name in names.split()}
# What an intent of `am` asks for, by a part of its name.
INTENTS = {
    RESET: ("master_clear", "factory_reset", "factoryreset", "wipe_data"),
    POWER: ("action.reboot", "action.shutdown", "request_shutdown"),
    APPS: ("intent.action.delete", "uninstall_package"),
    NETWORK: ("airplane_mode",),
}
# What a service of the phone changes for every app until somebody puts it back, by the words after its name (`cmd NAME ..`,
# `dumpsys NAME ..`; `wm ..` is `cmd window ..`). Asking and putting back (reset, unforce, enable) are none of these.
STAYS = {
    "window": r"(?!.* reset$)\S+ \S",
    "battery": r"set|unplug|suspend_input",
    "deviceidle": r"force-idle|step|disable",
    "uimode": r"\S+ \S",
    "power": r"set-",
    "thermalservice": r"override-status",
}


def settings():
    conf = {}
    path = os.environ.get("VSP_KEYS") or os.path.expanduser("~/.lonewolf/vsphone.env")
    if os.path.exists(path):
        with open(path, encoding="utf-8") as f:
            for line in f:
                key, sep, value = line.strip().partition("=")
                if sep and not key.startswith("#"):
                    conf[key.strip()] = value.strip()
    for key in ("VSP_AK", "VSP_SK", "VSP_PAD"):
        if os.environ.get(key):
            conf[key] = os.environ[key]
    if not conf.get("VSP_AK") or not conf.get("VSP_SK"):
        sys.exit("no VSPhone keys: put VSP_AK and VSP_SK in " + path)
    return conf


def signed_headers(body, access_key, secret_key):
    """HMAC-SHA256 over host, date, content type and body hash, with a per-day derived key."""
    x_date = datetime.datetime.now(datetime.timezone.utc).strftime("%Y%m%dT%H%M%SZ")
    day = x_date[:8]
    content_type = "application/json;charset=UTF-8"
    names = "content-type;host;x-content-sha256;x-date"
    canonical = "\n".join((
        "host:" + HOST,
        "x-date:" + x_date,
        "content-type:" + content_type,
        "signedHeaders:" + names,
        "x-content-sha256:" + hashlib.sha256(body).hexdigest(),
    ))
    to_sign = "\n".join(("HMAC-SHA256", x_date, day + "/armcloud-paas/request",
                         hashlib.sha256(canonical.encode()).hexdigest()))
    key = secret_key.encode()
    for part in (day, "armcloud-paas", "request"):
        key = hmac.new(key, part.encode(), hashlib.sha256).digest()
    signature = hmac.new(key, to_sign.encode(), hashlib.sha256).hexdigest()
    return {
        "content-type": content_type,
        "x-date": x_date,
        "x-host": HOST,
        "authorization": "HMAC-SHA256 Credential=%s, SignedHeaders=%s, Signature=%s"
                         % (access_key, names, signature),
    }


def call(endpoint, payload, strict=True):
    """POST to the API; on an error exit (strict) or return None (used while polling)."""
    if endpoint not in ALLOWED:
        sys.exit("endpoint not allowed: " + endpoint)
    conf = settings()
    body = json.dumps(payload, separators=(",", ":"), ensure_ascii=False).encode()
    try:
        reply = requests.post("https://" + HOST + PREFIX + endpoint, data=body, timeout=90,
                              headers=signed_headers(body, conf["VSP_AK"], conf["VSP_SK"]))
        answer = reply.json()
        problem = None if answer.get("code") == 200 else "%s %s" % (answer.get("code"), answer.get("msg"))
    except (requests.RequestException, ValueError) as error:
        answer, problem = {}, str(error)
    if problem:
        if strict:
            sys.exit("%s: %s" % (endpoint, problem))
        return None
    return answer.get("data")


def phones():
    return (call("infos", {"page": 1, "rows": 50}) or {}).get("pageData") or []


def pad():
    chosen = settings().get("VSP_PAD")
    if chosen:
        return chosen
    found = phones()
    if len(found) != 1:
        sys.exit("set VSP_PAD to one of: " + ", ".join(p["padCode"] for p in found))
    return found[0]["padCode"]


def check(*names):
    """Puts a rule into CHECKS: given a program's arguments, it says why that program must not run (nothing: it may)."""
    def put(rule):
        CHECKS.update(dict.fromkeys(names, rule))
        return rule
    return put


def verb(args):
    """`--user 0 uninstall -k NAME` -> ("uninstall", ["NAME"]): the words that are no options and no option's value."""
    said, words = [], iter(args)
    for word in words:
        if word in ("--user", "--versionCode", "--display", "--pid", "-t", "-T", "-p", "-d"):
            next(words, None)
        elif not word.startswith("-"):
            said.append(word)
    return (said[0], said[1:]) if said else ("", [])


def stays(service, rest):
    return SETTINGS if service in STAYS and re.match(STAYS[service], " ".join(rest)) else None


def our_file(path):
    """In a folder of one of our apps, or a thing of ours in the folder for temporary files."""
    parts = path.split("/")
    return ".." not in parts and bool(OURS.intersection(parts) or re.match(r"/data/local/tmp/\w", path))


@check("pm")
def _(args):
    what, rest = verb(args)
    if what in ("clear", "trim-caches"):
        return DATA
    if what in ("reset-permissions", "remove-user"):
        return SETTINGS
    if what == "uninstall-system-updates" or re.match(r"uninstall|disable|hide|suspend|archive", what) and \
            (not rest or rest[0].split("/")[0] not in OURS):
        return APPS


@check("am")
def _(args):
    what, rest = verb(args)
    asked = " ".join(args).lower()
    for why, parts in INTENTS.items():
        if any(part in asked for part in parts):
            return why
    if what in ("restart", "hang"):
        return POWER
    if what in ("force-stop", "stop-app", "kill", "kill-all", "crash") and (not rest or rest[0] not in OURS):
        return APPS


@check("cmd")
def _(args):
    """cmd package .. is pm .., cmd settings .. is settings ..; the others have words of their own."""
    service, rest = verb(args)
    after = args[args.index(service) + 1:] if service else []
    if service in ("testharness", "lock_settings", "device_policy", "recovery"):
        return RESET
    network = ("wifi", "connectivity", "phone", "netpolicy", "network_management", "ethernet", "tethering", "bluetooth_manager", "nfc")
    if service in network and not re.match(r"get|list|status|is-|help|$", rest[0] if rest else ""):
        return NETWORK
    name = {"package": "pm", "activity": "am"}.get(service, service)
    return CHECKS[name](after) if name in ("pm", "am", "settings", "device_config") else stays(service, rest)


@check("wm")
def _(args):
    what, rest = verb(args)
    return stays("window", [what] + rest)


@check("date")
def _(args):
    """A date given is set; +FORMAT and the values of -d, -r and -I only say one."""
    if "-s" in args or any(not re.match(r"[-+]", a) and before not in ("-d", "-r", "-I") for before, a in zip([""] + args, args)):
        return SETTINGS


@check("settings", "device_config")
def _(args):
    if {"put", "delete", "reset", "override"} & set(args):
        return SETTINGS


@check("content")
def _(args):
    if verb(args)[0] in ("insert", "update", "delete", "call", "write"):
        return SETTINGS


@check("setprop")
def _(args):
    name = args[0] if args else ""
    if not re.match(r"debug\.|log\.tag\.", name):
        return POWER if name.startswith(("sys.powerctl", "ctl.")) else SETTINGS


@check(">", "tee")                                        # (">": what a line writes to, see commands())
def _(args):
    if any(re.match(r"/(proc|sys|dev/block)/", a) for a in args):
        return SETTINGS


@check("svc")
def _(args):
    if args:
        return {"power": POWER if {"reboot", "shutdown"} & set(args) else SETTINGS}.get(args[0], NETWORK)


@check("ip", "ifconfig", "route")
def _(args):
    if {"down", "del", "delete", "flush", "add", "set", "replace", "change"} & set(args):
        return NETWORK


@check("logcat")
def _(args):
    """-c or --clear, also in one word with other options (-dc); not the c of a value (-v color, -bcrash)."""
    if "--clear" in args or any(re.match(r"-[^-bfmnrtTveGP]*c", a) for a in args):
        return LOG


@check("dmesg")
def _(args):
    if any(re.match(r"--clear$|-[a-zA-Z]*[cC]", a) for a in args):
        return LOG


@check("ps", "top", "htop", "lsof")
def _(args):
    if not any(re.match(r"-[Hbq]*p[\d,]*$|--pid\b", a) for a in args):
        return PROCESSES


@check("pgrep")
def _(args):
    if not OURS.intersection(args):
        return PROCESSES


@check("dumpsys")
def _(args):
    what, rest = verb(args)
    if "-l" in args or OURS.intersection(rest):           # (-l: only the services' names)
        return None
    if what in ("", "cpuinfo", "procstats", "processinfo") or what in ("meminfo", "gfxinfo") and not rest or \
            what == "activity" and (not rest or rest[0] in ("processes", "p", "lru", "oom", "o", "all")):
        return PROCESSES
    return stays(what, rest)


@check("monkey")
def _(args):
    """It presses at random: only inside our apps; one press opens the app named (what `start` does)."""
    inside = {name for option, name in zip(args, args[1:]) if option == "-p"}
    if not inside or not inside <= OURS and args[-1] != "1":
        return APPS


@check("pkill", "killall")
def _(args):
    if not OURS.intersection(args):
        return APPS


@check("kill")
def _(args):
    if args and args[-1] in ("-1", "0", "1"):
        return POWER


@check("service")
def _(args):
    if args[:1] == ["call"]:
        return UNREAD


@check("dd")
def _(args):
    if any(a.startswith("of=/dev/") for a in args):
        return RESET


@check("rm", "rmdir")
def _(args):
    many = any(re.match(r"--recursive$|-[a-zA-Z]*[rR]", a) for a in args)
    paths = [a for a in args if not a.startswith("-")]
    if any(re.match(r"/data/(data|user|user_de)/", path) for path in paths):
        return DATA
    if not paths or any((many or re.search(r"[*?\[$]", path)) and not our_file(path) for path in paths):
        return FILES                                      # (no path: xargs brings them)


@check("find")
def _(args):
    first = next((i for i, a in enumerate(args) if a.startswith("-")), len(args))
    runs = [args[i + 1:] for i, a in enumerate(args) if a in ("-exec", "-execdir", "-ok", "-okdir")]
    deletes = "-delete" in args or any(run[:1] == ["rm"] for run in runs)
    if deletes and not (first and all(our_file(path) for path in args[:first])):
        return FILES
    return next(filter(None, (refused_command(run) for run in runs if run[:1] != ["rm"])), None)


def commands(line):
    """The commands of a shell line, each as its words with the quotes off: `a 'b|c' && d` -> [a, b|c], [d]. What a command writes
    to is one of its own, [">", FILE]. ValueError: the quotes do not close."""
    line = re.sub(r"(^|[\s;&|()])\d+(?=[<>])", r"\1", line.replace("\\\n", " "))      # (2> FILE is > FILE here)
    parts = line.split("`")                                                       # (`a` is $(a))
    line = "".join(part + ("$(" if i % 2 == 0 else ")") for i, part in enumerate(parts[:-1])) + parts[-1]
    words = shlex.shlex(line, posix=True, punctuation_chars=";&|()<>\n")
    words.whitespace, words.whitespace_split, words.commenters = " \t\r", True, ""
    found, into = [], ""
    for word in words:
        if word and not word.strip(";&|()<>\n"):
            if re.search(r"[;|()\n]|&&|^&$", word):
                yield found
                found = []
            into = "" if not re.search(r"[<>][&|]?$", word) else ">" if ">" in word else "<"
        elif into:
            yield [into, word]
            into = ""
        else:
            found.append(word)
    yield found


def refused_command(words):
    """Why one command must not run, with its words ("" when it may)."""
    said = " ".join(words)
    while words:
        name = words[0].rsplit("/", 1)[-1]
        if re.match(r"[A-Za-z_]\w*=", words[0]):
            words = words[1:]                             # (a variable set before the program)
        elif " " in words[0]:
            return refused(" ".join(words))
        elif name == "eval":
            return refused(" ".join(words[1:]))
        elif name in SHELLS:
            words = words[1:]
            while words and (words[0].startswith("-") or name == "su" and re.fullmatch(r"root|shell|system|[\d,]+", words[0])):
                if re.fullmatch(r"-[a-z]*c", words[0]):
                    return refused(" ".join(words[1:]))
                words = words[2 if words[0] in ("-g", "-G", "-s", "-t", "-z", "-Z") else 1:]
            if name != "su" or not words:
                return "%s: %s" % (said, UNREAD)          # (a script that lies on the phone, or commands out of a pipe)
        elif name in RUNNERS:
            valued, own = RUNNERS[name]
            words = words[1:]
            for skipped in range(own + 1):
                while words and words[0].startswith("-"):
                    words = words[2 if words[0] in valued.split() else 1:]
                words = words[skipped < own:]
            if name == "run-as" and words and words[0].rsplit("/", 1)[-1] in ("rm", "rmdir"):
                return "%s: %s" % (said, DATA)            # (it stands in the app's own folder)
        else:
            break
    if not words:
        return ""
    why = CHECKS[name](words[1:]) if name in CHECKS else None
    if "$" in name or name.endswith(".sh") or re.match(r"\.|/(data|sdcard|storage|mnt)/", words[0]):
        why = UNREAD
    elif any(re.match(r"/proc/?$|/proc/[^/]*[*?\[]", a) for a in words[1:]):
        why = PROCESSES
    return "%s: %s" % (said, why) if why else ""


def refused(line):
    """Why a shell line must never run on a rented phone; "" when it may (NEVER ON A RENTED PHONE, above)."""
    try:
        found = list(commands(line))
    except ValueError:
        return "%s: %s" % (line, UNREAD)
    for words in found:
        why = refused_command(words)
        for inner in " ".join(words).split("$(")[1:]:     # (what a "$(..)" in quotes runs)
            why = why or refused(inner)
        if why:
            return why
    return ""


def shell(command, wait=90):
    """Run a shell command on the phone; returns (finished_ok, output). One that must never run there ends the program."""
    why = refused(command)
    if why:
        print("refused on a rented phone: " + why, file=sys.stderr)
        sys.exit(3)
    task = call("asyncCmd", {"padCodes": [pad()], "scriptContent": command})[0]["taskId"]
    deadline = time.time() + wait
    while time.time() < deadline:
        time.sleep(2.5)
        info = (call("executeScriptInfo", {"taskIds": [task]}, strict=False) or [{}])[0]
        if info.get("taskStatus") in FINISHED:
            return info.get("taskStatus") == 3, info.get("taskResult") or info.get("errorMsg") or ""
    return False, "no answer from the phone within %d s" % wait


def screenshot(path):
    shot = call("getLongGenerateUrl", {"padCodes": [pad()], "format": "png"})[0]
    if not shot.get("success"):
        sys.exit("screenshot failed: %s" % shot.get("reason"))
    image = requests.get(shot["url"], timeout=90)
    image.raise_for_status()
    with open(path, "wb") as f:
        f.write(image.content)


def run(command):
    ok, out = shell(command)
    if out.strip():
        print(out.rstrip())
    return 0 if ok else 1


def installed(package):
    """What the phone has of an app: versionCode, versionName, lastUpdateTime, codePath and sha256 (its APK's), {} when it is not
    installed; None when the phone gave no whole answer."""
    ok, out = shell("dumpsys package %s | grep -E 'versionCode=|versionName=|lastUpdateTime=|codePath='; "
                    "sha256sum $(pm path %s | head -n 1 | cut -d: -f2) < /dev/null; echo end" % (package, package))
    lines = [line.strip() for line in out.splitlines()]
    if not ok or not lines or lines[-1] != "end":
        return None
    found = {}
    for line in lines:
        said = re.match(r"(versionCode|versionName|lastUpdateTime|codePath)=(\S+(?: \d\d:\d\d:\d\d)?)", line)
        apk = re.match(r"([0-9a-f]{64})\s+/", line)
        if said:
            found.setdefault(said.group(1), said.group(2))
        elif apk:
            found.setdefault("sha256", apk.group(1))
    return found if found.get("lastUpdateTime") else {}


def version(app):
    return "%s (code %s, installed %s, SHA-256 %s)" % tuple(
        app.get(k, "?") for k in ("versionName", "versionCode", "lastUpdateTime", "sha256")) if app else "not installed"


def install(url, package, apk=None):
    """Have the phone download and install an APK, and wait until it is there: Android gives each install a new lastUpdateTime
    and a new folder, also when the version is the same as before. With `apk`, the file on the phone must be that one."""
    want = None
    if apk:
        with open(apk, "rb") as f:
            want = hashlib.sha256(f.read()).hexdigest()
    before = installed(package)
    if before is None:
        print("NOT INSTALLED: the phone does not say what it has of %s now" % package, file=sys.stderr)
        return 1
    print("%s now: %s" % (package, version(before)))
    task = call("uploadFileV3", {"padCodes": [pad()], "url": url, "autoInstall": 1,
                                 "packageName": package, "fileName": "WolfArena.apk"})
    print("install task", task[0]["taskId"], "- waiting for the phone, at most %d s" % INSTALL_S, flush=True)
    deadline = time.time() + INSTALL_S
    while time.time() < deadline:
        time.sleep(INSTALL_LOOK_S)
        app = installed(package)
        if not app or all(app.get(k) == before.get(k) for k in ("lastUpdateTime", "codePath")):
            continue                                      # (still the one before; or no answer just now)
        if want and app.get("sha256") != want:
            print("ANOTHER FILE: the phone has %s %s, not the APK given (SHA-256 %s)" % (package, version(app), want), file=sys.stderr)
            return 1
        print("installed: %s %s%s" % (package, version(app), ", the APK given" if want else ""))
        return 0
    print("NOT INSTALLED: %d s later the phone still has %s: %s. The download failed, or the app there is signed with another "
          "key, or it is newer." % (INSTALL_S, package, version(before)), file=sys.stderr)
    return 1


def phone_lock():
    """An open file holding the exclusive lock; it is released when the process ends."""
    path = os.environ.get("VSP_LOCK") or os.path.expanduser("~/.lonewolf/vsphone.lock")
    os.makedirs(os.path.dirname(path), mode=0o700, exist_ok=True)
    f = open(path, "a")
    fcntl.flock(f, fcntl.LOCK_EX)
    return f


def main(argv):
    package = PACKAGE
    if argv[:1] == ["--package"]:
        if len(argv) < 2 or not PACKAGE_RE.fullmatch(argv[1]):
            print("--package needs an Android package name such as com.lonewolf.arena.unity", file=sys.stderr)
            return 2
        package, argv = argv[1], argv[2:]
    if not argv or argv[0] in ("-h", "--help"):
        print(__doc__.strip())
        return 0
    cmd, rest = argv[0], argv[1:]
    why = refused(rest[0]) if cmd == "sh" and rest else ""
    if why:                                               # (before a lock is waited for, a key read or the phone asked)
        print("refused on a rented phone: " + why, file=sys.stderr)
        return 3
    lock = phone_lock()  # held until this command ends  # noqa: F841
    if cmd == "pads":
        for p in phones():
            print(p.get("padCode"), p.get("padType"), p.get("screenLayoutCode"),
                  "status", p.get("padStatus"))
        return 0
    if cmd == "sh" and rest:
        ok, out = shell(rest[0], int(rest[1]) if len(rest) > 1 else 90)
        print(out.rstrip())
        return 0 if ok else 1
    if cmd == "shot" and rest:
        screenshot(rest[0])
        return 0
    if cmd == "tap" and len(rest) == 2:
        return run("input tap %d %d" % (int(rest[0]), int(rest[1])))
    if cmd == "swipe" and len(rest) in (4, 5):
        x1, y1, x2, y2 = (int(v) for v in rest[:4])
        return run("input swipe %d %d %d %d %d" % (x1, y1, x2, y2, int(rest[4]) if len(rest) == 5 else 300))
    if cmd == "install" and len(rest) in (1, 2):
        return install(rest[0], package, *rest[1:])
    if cmd == "start":
        return run("monkey -p %s -c android.intent.category.LAUNCHER 1 >/dev/null && echo started" % package)
    if cmd == "stop":
        return run("am force-stop %s && echo stopped" % package)
    print(__doc__.strip())
    return 2


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
