#!/usr/bin/env python3
"""Port meter: how much of the Godot game (LoneWolfArena/scripts, autoload) has a C# counterpart under Unity/Assets.

Reads git objects only (git ls-tree / git cat-file), so it measures any ref without a checkout.

  python3 port_meter.py [--repo DIR] [--refs "origin/main ulane/*"] [--godot-ref origin/main]
                        [--lanes FILE] [--lifecycle-share 1.0] [--top N] [--explain FILE.gd] [--out FILE]

--refs: space separated refs or globs (git for-each-ref patterns); the result is their UNION (matched on any).
        The first plain ref is also reported alone as "main".
--lanes: optional text with "=== LANE name ..." blocks (running_lanes.txt); a file is owned by the lane whose block
         mentions its file name.

How a Godot function counts as ported (first hit wins, strongest first):
  ref   a C# line cites "<file>.gd" together with the function's own name (any case style)
  trk   the ported_from tracker lines of that file name the function and a same-name member exists
  ctx   PascalCase(name) is declared in a C# file that is the file's counterpart (cites "<file>.gd", or is
        Pascal(<file>).cs / its class)
        (a member whose body is a stub that throws NotYet / NotImplementedException does not count as declared)
  cite  a member's comment cites "<file>.gd <name>" but no same-name member exists: counts 0.5
  trkw  only the tracker names it, no same-name member: counts 0.25
  glob  PascalCase(name) is declared somewhere in the C# scripts, the name is distinctive (2+ words or 9+ letters)
        and no other Godot file has a function of that name
Names say little about a port that gave its members other names: Tools/port_map.tsv holds a reader's verdict on every
function these rules could not find (22 Dec: both sides opened, and checked again by others), and its verdict wins:
  PORTED  under another name, or merged   PART  a part is missing: counts 0.5   NOT  missing
  SKIP    needs no port (left out of the counts)
  Whoever ports one of its functions changes its row in the same commit (check_project.py refuses a row that names no
  function of the Godot game). --by-name counts without it.
Godot engine callbacks are "lifecycle": lines counted, no same-name match required.
Lines still to port = lines of unmatched non-lifecycle functions
  + lifecycle lines (x --lifecycle-share) when the file has no C# counterpart at all
  + the file's lines outside functions (consts, vars, signals), in proportion to its unmatched function lines.
"""
import argparse, fnmatch, os, re, subprocess, sys
from collections import defaultdict

WEIGHT = {"cite": 0.5, "trkw": 0.25, "part": 0.5}  # cited / named in the tracker but no same-name member: part credit (a tracker also names what is NOT ported)
LIFECYCLE = {"_ready", "_process", "_physics_process", "_input", "_unhandled_input", "_unhandled_key_input",
             "_notification", "_draw", "_init", "_enter_tree", "_exit_tree", "_gui_input", "_shortcut_input"}
GODOT_DIRS = ("LoneWolfArena/scripts/", "LoneWolfArena/autoload/")
UNITY_ROOT = "LoneWolfArena/Unity/Assets/"
TRACKER_DIR = "LoneWolfArena/Unity/Tools/ported_from/"
MAP_FILE = "LoneWolfArena/Unity/Tools/port_map.tsv"


def git(repo, *args, raw=False, inp=None):
    r = subprocess.run(["git", "-C", repo] + list(args), capture_output=True, input=inp)
    if r.returncode != 0:
        raise RuntimeError("git %s: %s" % (" ".join(args), r.stderr.decode("utf8", "replace")))
    return r.stdout if raw else r.stdout.decode("utf8", "replace")


def expand_refs(repo, spec):
    out = []
    for tok in spec.split():
        if any(c in tok for c in "*?["):
            names = git(repo, "for-each-ref", "--format=%(refname:short)", "refs/heads", "refs/remotes").split()
            hit = sorted(n for n in names if fnmatch.fnmatch(n, tok) and not n.endswith("/HEAD"))
            out += hit
        else:
            out.append(tok)
    seen, res = set(), []
    for r in out:
        if r not in seen:
            seen.add(r); res.append(r)
    return res


def read_blobs(repo, ref, prefixes, suffixes):
    """{path: text} for every file under prefixes with one of suffixes at ref."""
    ls = git(repo, "ls-tree", "-r", "--full-tree", ref, "--", *prefixes)
    items = []
    for line in ls.splitlines():
        meta, path = line.split("\t", 1)
        if path.endswith(suffixes):
            items.append((meta.split()[2], path))
    if not items:
        return {}
    req = "".join(sha + "\n" for sha, _ in items).encode()
    data = git(repo, "cat-file", "--batch", raw=True, inp=req)
    res, pos = {}, 0
    for sha, path in items:
        nl = data.index(b"\n", pos)
        size = int(data[pos:nl].split()[2])
        res[path] = data[nl + 1:nl + 1 + size].decode("utf8", "replace")
        pos = nl + 1 + size + 1
    return res


def pascal(name):
    return "".join(p[:1].upper() + p[1:] for p in name.lstrip("_").split("_") if p)


def words_of(name):
    return [p for p in name.lstrip("_").split("_") if p]


FUNC_RE = re.compile(r"^(\s*)(?:static\s+)?func\s+([A-Za-z_]\w*)\s*\(")


def parse_gd(text):
    """-> (total_lines, [(name, first_line, nlines)]) """
    lines = text.split("\n")
    if lines and lines[-1] == "":
        lines.pop()
    funcs = []
    i, n = 0, len(lines)
    while i < n:
        m = FUNC_RE.match(lines[i])
        if not m:
            i += 1; continue
        ind = len(m.group(1).expandtabs(4))
        j = i + 1
        last = i
        while j < n:
            s = lines[j]
            st = s.strip()
            if st and not st.startswith("#"):
                cur = len(s) - len(s.lstrip())
                cur = len(s[:cur].expandtabs(4))
                if cur <= ind:
                    break
                last = j
            elif st.startswith("#"):
                pass
            j += 1
        funcs.append((m.group(2), i + 1, last - i + 1))
        i = last + 1
    return len(lines), funcs


CMT_RE = re.compile(r"//[^\n]*")
HEAD_RE = re.compile(r"\)\s*(;|\{\s*\}|\{\s*return\s+(?:default|null|false|0|\"\")\s*;\s*\})")  # no body / empty body / constant stub
DECL_RE = re.compile(
    r"^\s*(?:\[[^\]]*\]\s*)*(?:(?:public|private|internal|protected|static|override|virtual|sealed|async|unsafe|partial|"
    r"extern|abstract|readonly|new|const)\s+)*(?!return\b|else\b|new\b|throw\b|await\b|case\b|var\b|using\b)"
    r"[\w<>\[\],.?()]+\s+(\w+)\s*(?:\(|<[^>\n]*>\s*\(|\{|=>|=|;)")
NEG_RE = re.compile(r"not ported|not yet|NOT PORTED|left out|deferred|DEFERRED|stub|OWNER CHANGE|not in this|none of", re.I)
STUB_RE = re.compile(r"throw\s+(?:new\s+)?(?:NotYet|NotImplemented\w*|NotPorted\w*)\b|\"not ported")
CITE_RE = re.compile(r"([A-Za-z0-9_]+)\.gd\b[:\s]*((?:[A-Za-z_]\w*(?:\(\))?\s*(?:,|/|and|&)\s*)*[A-Za-z_]\w*)?")
WORD_RE = re.compile(r"[A-Za-z_]\w*")


class Unity:
    """Index of one ref's C#: declared names, files, gd citations."""

    def __init__(self, files, trackers):
        self.decl_all = set()
        self.decl_by_file = {}
        self.cites = defaultdict(set)      # stem -> files citing "<stem>.gd"
        self.cite_names = defaultdict(set)   # stem -> names cited right after "<stem>.gd" on a member's comment
        self.stem_files = defaultdict(set)   # stem -> files named Pascal(stem).cs
        self.cs_lines = 0
        for path, text in files.items():
            d = set()
            tl = text.split("\n")
            # a member that only throws NotYet / NotImplemented is a stub, not a port: blank it with its comments
            for li, line in enumerate(tl):
                if not DECL_RE.match(line):
                    continue
                head = CMT_RE.sub("", "\n".join(tl[li:li + 4]))
                sm = STUB_RE.search(head) or (HEAD_RE.search(head) if "(" in line else None)
                if sm:
                    for k in range(li, min(li + head[:sm.end()].count("\n") + 1, len(tl))):
                        tl[k] = ""
                    k = li - 1
                    while k >= 0 and tl[k].strip().startswith(("//", "[")):
                        tl[k] = ""; k -= 1
            text = "\n".join(tl)
            files[path] = text
            for li, line in enumerate(tl):
                m = DECL_RE.match(line)
                if m:
                    d.add(m.group(1))
                if ".gd" in line:
                    k = li
                    if not m:
                        k = li + 1
                        while k < len(tl) and k < li + 6 and tl[k].strip().startswith(("//", "[")):
                            k += 1
                    on_decl = k < len(tl) and bool(DECL_RE.match(tl[k]))
                    for cm in CITE_RE.finditer(line):
                        self.cites[cm.group(1)].add(path)
                        if on_decl:
                            for w in WORD_RE.findall(cm.group(2) or ""):
                                self.cite_names[cm.group(1)].add(w)
            self.cs_lines += text.count("\n") + 1
            self.decl_by_file[path] = d
            self.decl_all |= d
        self.files = files
        self.trackers = trackers  # godot path -> text (all lines for it)
        self.base_index = defaultdict(list)
        for p in files:
            self.base_index[os.path.basename(p)[:-3]].append(p)

    def counterparts(self, stem):
        s = set(self.cites.get(stem, ()))
        for p in self.base_index.get(pascal(stem), ()):
            s.add(p)
        return s


def parse_trackers(files):
    """-> {godot path: joined text of its tracker lines}"""
    res = defaultdict(str)
    for path, text in files.items():
        cur = None
        for line in text.split("\n"):
            if not line.strip() or line.startswith("#"):
                continue
            if not line[0].isspace():
                tok = line.split()[0]
                cur = tok if tok.endswith(".gd") else None
            if cur:
                res[cur] += line + "\n"
    return res


def parse_map(text):
    """port_map.tsv -> {godot path: {function: PORTED | PART | NOT | SKIP}}"""
    res = defaultdict(dict)
    for line in text.split("\n")[1:]:
        cells = line.split("\t")
        if len(cells) >= 3:
            if cells[2] not in ("PORTED", "PART", "NOT", "SKIP"):
                sys.exit("port_map.tsv: no such verdict: " + line)
            res[cells[0]][cells[1]] = cells[2]
    return res


STATUS = (("all of it", "ALL"), ("so far", "PART"), ("not yet", "NOT"))


def tracker_status(txt):
    if not txt:
        return "-"
    low = txt.lower()
    found = [code for word, code in STATUS if word in low]
    if not found:
        return "listed"
    return "/".join(found)


def match_file(g, uni, ambiguity, verdicts):
    """-> {func index: reason}"""
    stem = g["stem"]
    cps = uni.counterparts(stem)
    cp_decl = set()
    for p in cps:
        cp_decl |= uni.decl_by_file.get(p, set())
    cited = uni.cite_names.get(stem, set())
    trk = uni.trackers.get(g["path"], "")
    out = {}
    for idx, (name, _first, _n) in enumerate(g["funcs"]):
        verdict = verdicts.get(name)
        if verdict:
            if verdict != "NOT":
                out[idx] = "part" if verdict == "PART" else "map"
            continue
        if name in LIFECYCLE:
            continue
        bare = name.lstrip("_")
        pas = pascal(name)
        reason = None
        snake_re = re.compile(r"(?<![A-Za-z0-9_])_?%s(?![A-Za-z0-9_])" % re.escape(bare))
        decl_any = pas in uni.decl_all or (pas[:1].lower() + pas[1:]) in uni.decl_all
        in_cp = pas in cp_decl or (pas[:1].lower() + pas[1:]) in cp_decl
        in_trk = len(bare) >= 4 and any(not NEG_RE.search(trk[max(0, m_.start() - 140):m_.end() + 140])
                                         for m_ in snake_re.finditer(trk))
        in_cite = len(bare) >= 4 and (name in cited or bare in cited)
        if in_cite and decl_any:
            reason = "ref"
        elif in_cp:
            reason = "ctx"
        elif in_trk and decl_any:
            reason = "trk"
        elif (len(words_of(name)) >= 2 or len(bare) >= 9) and ambiguity[name] == 1 and pas in uni.decl_all:
            reason = "glob"
        elif in_cite:
            reason = "cite"
        elif in_trk:
            reason = "trkw"
        if reason:
            out[idx] = reason
    return out


def lane_owners(path):
    if not path:
        return {}
    cur = None
    blocks = {}
    for line in open(path, encoding="utf8", errors="replace"):
        m = re.match(r"=== LANE (\S+)", line)
        if m:
            cur = m.group(1); blocks[cur] = ""
        elif cur:
            blocks[cur] += line
    return blocks


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--repo", default=os.path.dirname(os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))) )
    ap.add_argument("--refs", default="origin/main")
    ap.add_argument("--godot-ref", default=None)
    ap.add_argument("--lanes")
    ap.add_argument("--lifecycle-share", type=float, default=1.0)
    ap.add_argument("--top", type=int, default=0, help="only print the N biggest files by lines still to port")
    ap.add_argument("--explain", help="print every function of this .gd with its match reason")
    ap.add_argument("--skip", default="", help="space separated <file>.gd:<func> that are NOT to be ported (owner decisions); left out of the counts")
    ap.add_argument("--by-name", action="store_true", help="count by names alone, without port_map.tsv")
    ap.add_argument("--out")
    a = ap.parse_args()
    repo = a.repo
    refs = expand_refs(repo, a.refs)
    if not refs:
        sys.exit("no refs")
    gref = a.godot_ref or refs[0]
    skip = set(a.skip.split())
    maps = {r: parse_map("" if a.by_name else read_blobs(repo, r, [MAP_FILE], (".tsv",)).get(MAP_FILE, "")) for r in refs}
    newest = next((m for m in reversed(list(maps.values())) if m), {})
    maps = {r: m or newest for r, m in maps.items()}        # (a ref from before the map: names would call its half ones whole)
    judged = defaultdict(set)       # godot path -> the functions a map calls missing or in part: they count, callbacks too
    for m in maps.values():
        for path, rows in m.items():
            stem = os.path.basename(path)[:-3]
            skip |= {"%s.gd:%s" % (stem, f) for f, v in rows.items() if v == "SKIP"}
            judged[path] |= {f for f, v in rows.items() if v in ("PART", "NOT")}

    gfiles = read_blobs(repo, gref, [d.rstrip("/") for d in GODOT_DIRS], (".gd",))
    gfiles = {p: t for p, t in gfiles.items() if "/tests/" not in p}
    godot = []
    ambiguity = defaultdict(int)
    for p in sorted(gfiles):
        total, funcs = parse_gd(gfiles[p])
        stem = os.path.basename(p)[:-3]
        dropped = [f for f in funcs if "%s.gd:%s" % (stem, f[0]) in skip]
        funcs = [f for f in funcs if f not in dropped]
        total -= sum(f[2] for f in dropped)  # a function the owner dropped is not part of what is to be ported
        godot.append({"path": p[len("LoneWolfArena/"):], "stem": stem, "total": total, "funcs": funcs})
        for name in {f[0] for f in funcs}:
            ambiguity[name] += 1

    per_ref = []
    for r in refs:
        cs = read_blobs(repo, r, [UNITY_ROOT.rstrip("/")], (".cs",))
        cs = {p: t for p, t in cs.items() if "/Tests/" not in p and "/Library/" not in p}
        trk = parse_trackers(read_blobs(repo, r, [TRACKER_DIR.rstrip("/")], (".txt",)))
        uni = Unity(cs, trk)
        res = {}
        for g in godot:
            res[g["path"]] = match_file(g, uni, ambiguity, maps[r].get(g["path"], {}))
        per_ref.append((r, uni, res))

    def combine(sel):
        comb = {}
        for g in godot:
            m = {}
            for _, _, res in sel:
                for k, v in res[g["path"]].items():
                    if WEIGHT.get(v, 1.0) > WEIGHT.get(m.get(k), 1.0 if k in m else -1.0):
                        m[k] = v
            comb[g["path"]] = m
        return comb

    def has_cp(sel, g):
        return any(uni.counterparts(g["stem"]) or uni.trackers.get(g["path"]) for _, uni, _ in sel)

    def measure(sel, weight=None):
        weight = WEIGHT if weight is None else weight
        comb = combine(sel)
        rows = {}
        for g in godot:
            m = comb[g["path"]]
            fl = sum(f[2] for f in g["funcs"])
            free = LIFECYCLE - judged[g["path"]]
            life = sum(f[2] for f in g["funcs"] if f[0] in free)
            req = [(i, f) for i, f in enumerate(g["funcs"]) if f[0] not in free]
            claimed = sel[0][1].trackers.get(g["path"], "")
            # ("all of it" in the tracker: half credits are full, but not a reader's "in part")
            wt = {"part": weight["part"]} if tracker_status(claimed) == "ALL" else weight
            unm = sum(f[2] * (1.0 - wt.get(m.get(i), 1.0)) if i in m else f[2] for i, f in req)
            reql = sum(f[2] for _, f in req)
            cp = has_cp(sel, g)
            still = unm + (0 if cp else life * a.lifecycle_share)
            nonfn = g["total"] - fl
            denom = reql + (0 if cp else life)
            frac = (still / denom) if denom else (0 if cp else 1)
            still_total = still + nonfn * (frac if not cp or unm else 0)
            if not cp and not req:
                still_total = g["total"] * a.lifecycle_share
            rows[g["path"]] = dict(lines=g["total"], nfunc=len(g["funcs"]), nreq=len(req),
                                   matched=sum(1 for i, _ in req if i in m), life=life, cp=cp,
                                   unm_lines=unm, still=int(round(still_total)),
                                   status=tracker_status(sel[0][1].trackers.get(g["path"], "")),
                                   status_all=tracker_status(next((u.trackers.get(g["path"]) for _, u, _ in sel[::-1]
                                                                    if u.trackers.get(g["path"])), "")))
        return rows, comb

    main_sel = [per_ref[0]]
    rows_main, comb_main = measure(main_sel)
    rows_u, comb_u = measure(per_ref)
    lanes = lane_owners(a.lanes)
    bounds = {}
    for title, sel in (("main", main_sel), ("union", per_ref)):
        bounds[title] = [sum(r["still"] for r in measure(sel, w)[0].values())
                         for w in ({"cite": 1.0, "trkw": 1.0, "part": 1.0}, {"cite": 0.0, "trkw": 0.0, "part": 0.0})]

    def owner(g):
        base = os.path.basename(g["path"])
        return ",".join(l for l, t in lanes.items() if re.search(r"(?<![\w])%s(?![\w])" % re.escape(base), t)) or ""

    out = []
    P = out.append
    P("PORT METER  godot=%s  main=%s  union=%s" % (gref, refs[0], " ".join(refs)))
    tot = sum(g["total"] for g in godot)
    for title, rows in (("main", rows_main), ("union", rows_u)):
        st = sum(r["still"] for r in rows.values())
        P("%-6s godot lines %d  still to port %d  ported %.1f%% by lines  files %d  funcs %d  matched %d/%d (non-lifecycle)" % (
            title, tot, st, 100.0 * (tot - st) / tot, len(godot), sum(r["nfunc"] for r in rows.values()),
            sum(r["matched"] for r in rows.values()), sum(r["nreq"] for r in rows.values())))
    for title in ("main", "union"):
        lo, hi = bounds[title]
        P("%-6s margin: the unsure matches (in part, or cited / in a tracker without a same-name member) none .. all counted: ported %.1f%% .. %.1f%%"
          % (title, 100.0 * (tot - hi) / tot, 100.0 * (tot - lo) / tot))
    P("C# lines (scripts, no tests): main %d, union of refs %d" % (per_ref[0][1].cs_lines,
                                                                    max(u.cs_lines for _, u, _ in per_ref)))
    P("")
    P("%-34s %5s %4s %4s %4s %4s %5s %5s %-9s %-14s %s" % ("file", "lines", "fns", "req", "main", "unio", "stM", "stU", "tracker", "lane", "mainstill->unionstill"))
    order = sorted(godot, key=lambda g: -rows_u[g["path"]]["still"])
    if a.top:
        order = order[:a.top]
    for g in order:
        m, u = rows_main[g["path"]], rows_u[g["path"]]
        P("%-34s %5d %4d %4d %4d %4d %5d %5d %-9s %-14s" % (
            g["path"], m["lines"], m["nfunc"], m["nreq"], m["matched"], u["matched"], m["still"], u["still"],
            u["status_all"], owner(g) or ("NO LANE" if u["still"] else "-")))
    if a.explain:
        g = next((g for g in godot if g["path"].endswith(a.explain)), None)
        P("")
        P("EXPLAIN %s" % a.explain)
        for i, (name, first, n) in enumerate(g["funcs"] if g else []):
            P("  %5d %4d %-40s main=%-5s union=%-5s%s" % (first, n, name, comb_main[g["path"]].get(i, "-"),
                                                       comb_u[g["path"]].get(i, "-"), "  (lifecycle)" if name in LIFECYCLE else ""))
    text = "\n".join(out) + "\n"
    if a.out:
        open(a.out, "w").write(text)
    sys.stdout.write(text)


if __name__ == "__main__":
    main()
