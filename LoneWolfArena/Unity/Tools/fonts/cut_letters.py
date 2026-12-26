#!/usr/bin/env python3
"""Cuts the game's letters from a free family (SIL OFL 1.1, npm @fontsource) as three plain static TTF files.

  nice -n 15 python3 -I cut_letters.py --from PACKAGE --out DIR [--rupee PACKAGE] [--digits 552,562]
       [--text 600] [--heavy 800] [--width 84] [--only text,caps,number]

PACKAGE = the unpacked npm folder (files/ and LICENSE in it). Two sorts are known by their file names:
  @fontsource/X            files/X-latin-600-normal.woff2, X-latin-ext-600-normal.woff2 and the same for the heavy weight
  @fontsource-variable/X   files/X-latin-wdth-normal.woff2, X-latin-ext-wdth-normal.woff2 (cut at --width and at each weight)
--rupee: the family the rupee sign is taken from when the first has none (the letters of the page kit: Sofia Sans).
--digits: the one width of the ten digits in the text and in the heavy weight, when the family has no equal digits of its own:
          0 6 8 9 are made narrower to it, the others stand in its middle (as the page kit's own file does it).
What it does to each cut, in this order:
 1 opens the file (a variable one is cut at the weight and the width: fontTools instancer);
 2 takes the rupee sign out of the ext file of the same weight, or out of --rupee's (none: it says so);
 3 keeps only KEEP's characters; no hints, no GSUB; kerning stays in text and caps, but never beside a digit (a
   changing number must not jump); it goes in number;
 4 puts the equal-width digits (feature tnum) on 0-9 (where the digits are of one width already: nothing);
 5 gives A-Z their letter space inside the glyph (half left, half right) and the word space the same;
 6 writes the line's top and bottom so that a capital stands exactly in the middle and a line is as high as with
   the first game's file of that place;
 7 adds an empty letter of no width for U+200B (Canvas2D.Escape writes it);
 8 puts the "outlines overlap" mark only on letters whose outlines do cross (the phone draws the others the fast way);
 9 scales the letters to 1000 units an em, writes names of our own and the licence into the file.
Same input = same bytes (no time stamp)."""
import argparse, copy, glob, hashlib, os, re, sys
from fontTools import subset
from fontTools.pens.recordingPen import DecomposingRecordingPen
from fontTools.ttLib import TTFont
from fontTools.ttLib.scaleUpem import scale_upem
from fontTools.ttLib.tables._g_l_y_f import Glyph
from fontTools.varLib.instancer import instantiateVariableFont, OverlapMode

CAPS = "ABCDEFGHIJKLMNOPQRSTUVWXYZ"
# ASCII, Latin-1 (accents of old names and of support letters), the marks of the app's own texts
KEEP = ([c for c in range(0x20, 0x7F)] + [c for c in range(0xA0, 0x100)]
        + [0x152, 0x153, 0x2013, 0x2014, 0x2018, 0x2019, 0x201C, 0x201D, 0x2022, 0x2026, 0x20AC, 0x20B9, 0x2212, 0x200B])
# name: (file, which weight, letter space of the capitals in 1/1000 em, line height in em, kerning, our own name of the file)
CUTS = {
    "text":   ("ui_semibold.ttf", "text",  20, 1.276, True, "Look Text"),
    "caps":   ("title.ttf",       "heavy", 30, 1.200, True, "Look Caps"),
    "number": ("number.ttf",      "heavy", 0,  1.433, False, "Look Number"),
}


def source(a, part, weight, package=None):
    """The file of the package for one part (latin, latin-ext) and weight, opened and cut; None: the package has none."""
    for how in ("wdth", "wght", str(weight)):
        found = [p for p in glob.glob(os.path.join(package or a.package, "files", "*-%s-%s-normal.woff2" % (part, how)))
                 if part != "latin" or "-latin-ext-" not in p]
        if found: break
    if not found: return None, ""
    f = TTFont(sorted(found)[0])
    how = "weight %d" % weight
    if "fvar" in f:
        axes = {x.axisTag: weight if x.axisTag == "wght" else a.width if x.axisTag == "wdth" else x.defaultValue for x in f["fvar"].axes}
        f = instantiateVariableFont(f, axes, inplace=True, overlap=OverlapMode.KEEP_AND_SET_FLAGS)
        if "wdth" in axes: how += ", width %g" % a.width
    if f["head"].unitsPerEm != 1000: scale_upem(f, 1000)
    return f, how


def borrow(font, other, cp):
    """The glyph of character cp from another file of the same design."""
    name = other.getBestCmap()[cp]
    g = copy.deepcopy(other["glyf"][name])
    assert not g.isComposite(), name
    new = name if name not in font.getGlyphOrder() else name + ".ext"
    font.setGlyphOrder(font.getGlyphOrder() + [new])
    font["glyf"].glyphs[new] = g
    font["glyf"].glyphOrder = font.getGlyphOrder()
    font["hmtx"].metrics[new] = other["hmtx"].metrics[name]
    for t in font["cmap"].tables:
        if t.isUnicode() and t.format != 14:
            t.cmap[cp] = new


def tabular(font, width):
    """The equal-width digits take the place of 0-9. Says how it is now."""
    def widths(): return {font["hmtx"][font.getBestCmap()[c]][0] for c in range(0x30, 0x3A)}
    if len(widths()) == 1: return "digits of one width as they are"
    m = {}
    if "GSUB" in font:
        gsub = font["GSUB"].table
        for i in {i for r in gsub.FeatureList.FeatureRecord if r.FeatureTag == "tnum" for i in r.Feature.LookupListIndex}:
            for st in gsub.LookupList.Lookup[i].SubTable:
                m.update(getattr(getattr(st, "ExtSubTable", st), "mapping", {}))
    for t in font["cmap"].tables:
        for cp in range(0x30, 0x3A):
            if cp in t.cmap and t.cmap[cp] in m:
                t.cmap[cp] = m[t.cmap[cp]]
    if len(widths()) == 1: return "digits of one width by tnum"
    # no such feature: every digit in the middle of one place (0 6 8 9 made as narrow as the place)
    cmap, glyf, hmtx = font.getBestCmap(), font["glyf"], font["hmtx"]
    most = width or max(widths())
    for cp in range(0x30, 0x3A):
        g = cmap[cp]; adv, _ = hmtx[g]; outline = glyf[g]
        assert not outline.isComposite(), g
        if chr(cp) in "0689" and adv > most: outline.coordinates.scale((most / adv, 1))
        else: outline.coordinates.translate((round((most - adv) / 2), 0))
        outline.coordinates.toInt(); outline.recalcBounds(glyf); hmtx[g] = (most, outline.xMin)
    return "digits set on one width by this tool"


def no_kerning_at_digits(font):
    """Takes every kerning pair out that has a digit in it."""
    digits = {font.getBestCmap()[c] for c in range(0x30, 0x3A)}
    for look in font["GPOS"].table.LookupList.Lookup:
        for st in look.SubTable:
            st = getattr(st, "ExtSubTable", st)
            if st.LookupType != 2: continue
            first = [i for i, g in enumerate(st.Coverage.glyphs) if g not in digits]
            if st.Format == 1:
                st.PairSet = [st.PairSet[i] for i in first]; st.PairSetCount = len(st.PairSet)
                for ps in st.PairSet:
                    ps.PairValueRecord = [r for r in ps.PairValueRecord if r.SecondGlyph not in digits]
                    ps.PairValueCount = len(ps.PairValueRecord)
            else:
                for d in digits:
                    st.ClassDef1.classDefs.pop(d, None); st.ClassDef2.classDefs.pop(d, None)
                assert not any(getattr(v, "XAdvance", 0) for r in st.Class1Record for v in [r.Class2Record[0].Value1] if v), "class 0 moves"
            st.Coverage.glyphs = [st.Coverage.glyphs[i] for i in first]


def crosses(font, g):
    """Whether the glyph's outlines cross each other or themselves."""
    pen = DecomposingRecordingPen(font.getGlyphSet()); font.getGlyphSet()[g].draw(pen)
    lines, cur, start = [], None, None
    for op, pts in pen.value:
        if op == "moveTo": cur = start = pts[0]; lines.append([cur])
        elif op == "lineTo": lines[-1].append(pts[0]); cur = pts[0]
        elif op == "qCurveTo":
            pts = list(pts)
            if pts[-1] is None:
                first = tuple((pts[-2][k] + pts[0][k]) / 2 for k in (0, 1)); cur = first; lines.append([cur]); pts = pts[:-1] + [first]
            on = []
            for i, p in enumerate(pts[:-1]):
                on.append((p, pts[i + 1] if i == len(pts) - 2 else tuple((p[k] + pts[i + 1][k]) / 2 for k in (0, 1))))
            for c, e in on:
                for s in range(1, 7):
                    t = s / 6; lines[-1].append(tuple((1 - t) ** 2 * cur[k] + 2 * t * (1 - t) * c[k] + t * t * e[k] for k in (0, 1)))
                cur = e
    seg = []
    for n, l in enumerate(lines):
        l = [p for i, p in enumerate(l) if i == 0 or p != l[i - 1]]
        if len(l) > 1 and l[0] == l[-1]: l = l[:-1]
        seg += [(n, i, len(l), l[i], l[(i + 1) % len(l)]) for i in range(len(l))]
    def side(a, b, c): return (b[0] - a[0]) * (c[1] - a[1]) - (b[1] - a[1]) * (c[0] - a[0])
    for x in range(len(seg)):
        n, i, k, a, b = seg[x]
        for m, j, _, c, d in seg[x + 1:]:
            if n == m and (abs(i - j) in (0, 1) or abs(i - j) == k - 1): continue
            if max(a[0], b[0]) <= min(c[0], d[0]) or max(c[0], d[0]) <= min(a[0], b[0]) or max(a[1], b[1]) <= min(c[1], d[1]) or max(c[1], d[1]) <= min(a[1], b[1]): continue
            if side(a, b, c) * side(a, b, d) < 0 and side(c, d, a) * side(c, d, b) < 0: return True
    return False


def cut(key, a, said):
    file, which, space, line, kern, full = CUTS[key]
    weight = getattr(a, which)
    f, how = source(a, "latin", weight)
    if f is None: sys.exit("no latin file of weight %d in %s/files" % (weight, a.package))
    makers = [a.package]
    if 0x20B9 not in f.getBestCmap():
        for package, part in ((a.package, "latin-ext"), (a.rupee, "latin"), (a.rupee, "latin-ext")):
            other = source(a, part, weight, package)[0] if package else None
            if other is not None and 0x20B9 in other.getBestCmap():
                borrow(f, other, 0x20B9)
                if package != a.package: makers.append(package); said.append("the rupee sign from " + os.path.basename(os.path.abspath(package)))
                break
        else: said.append("NO RUPEE SIGN")
    said.append(tabular(f, int(a.digits.split(",")[0 if which == "text" else 1]) if a.digits else 0))
    o = subset.Options()
    o.layout_features = ["kern"]
    o.hinting = False
    o.notdef_outline = True
    o.name_IDs = []
    o.legacy_kern = False
    o.drop_tables += ["GSUB", "GDEF", "STAT", "DSIG", "gasp", "meta"]
    o.recalc_bounds = True
    s = subset.Subsetter(o)
    s.populate(unicodes=[c for c in KEEP if c != 0x200B])
    s.subset(f)
    cmap = f.getBestCmap()
    lack = [chr(c) for c in KEEP if c not in cmap and c not in (0x200B, 0xAD, 0x20B9)]
    if lack: said.append("the family lacks " + " ".join(lack))
    glyf, hmtx = f["glyf"], f["hmtx"]
    # 5 letter space inside the capitals (accented ones are built from A-Z, or have an outline of their own)
    caps = {cmap[c] for c in [ord(c) for c in CAPS] + [c for c in range(0xC0, 0xDF) if c != 0xD7] + [0x152] if c in cmap}
    if space:
        for g in sorted(caps):
            outline = glyf[g]
            if outline.isComposite():
                assert outline.components[0].glyphName in caps, g
                for comp in outline.components[1:]: comp.x += space // 2
            else: outline.coordinates.translate((space // 2, 0))
        for g in caps: hmtx[g] = (hmtx[g][0] + space, hmtx[g][1] + space // 2)
        for g in {cmap[0x20], cmap[0xA0]}: hmtx[g] = (hmtx[g][0] + space, 0)
        for g in f.getGlyphOrder(): glyf[g].recalcBounds(glyf)
    # 7 the empty letter
    f.setGlyphOrder(f.getGlyphOrder() + ["uni200B"])
    glyf.glyphs["uni200B"] = Glyph()
    glyf.glyphOrder = f.getGlyphOrder()
    hmtx.metrics["uni200B"] = (0, 0)
    for t in f["cmap"].tables:
        if t.isUnicode():
            t.cmap[0x200B] = "uni200B"
    # 3 numbers stay equal wide
    if "GPOS" in f and not kern: del f["GPOS"]
    elif "GPOS" in f: no_kerning_at_digits(f)
    # 8 the overlap mark only where outlines do cross
    back = {}
    for c, g in cmap.items(): back.setdefault(g, chr(c))
    marked = []
    for g in f.getGlyphOrder():
        outline = glyf[g]
        if outline.numberOfContours == 0: continue
        x = crosses(f, g)
        if x: marked.append(back.get(g, g))
        if outline.isComposite():
            for i, comp in enumerate(outline.components):
                comp.flags = comp.flags | 0x0400 if x and i == 0 else comp.flags & ~0x0400
        else:
            outline.flags[0] = outline.flags[0] | 0x40 if x else outline.flags[0] & ~0x40
    said.append("outlines cross in " + (" ".join(sorted(marked)) or "no letter"))
    # 6 the line
    cap = f["OS/2"].sCapHeight or glyf[cmap[ord("H")]].yMax
    top = round((line * 1000 + cap) / 2)
    low = -(round(line * 1000) - top)
    h, o2 = f["hhea"], f["OS/2"]
    h.ascent, h.descent, h.lineGap = top, low, 0
    o2.sTypoAscender, o2.sTypoDescender, o2.sTypoLineGap = top, low, 0
    o2.usWinAscent, o2.usWinDescent = top, -low
    o2.usWeightClass = weight
    o2.sCapHeight = cap
    high = max((glyf[g].yMax, back.get(g, g)) for g in f.getGlyphOrder() if glyf[g].numberOfContours)
    deep = min((glyf[g].yMin, back.get(g, g)) for g in f.getGlyphOrder() if glyf[g].numberOfContours)
    if high[0] > top or deep[0] < low: said.append("a letter reaches out of the line: %s %s" % (high, deep))
    # 9 names: our own (a family may reserve its name for its unchanged files), the makers' copyright line, the licence
    copyr = "; ".join(" ".join(l[:l.index("This Font Software is licensed")].split())
                      for l in (open(os.path.join(m, "LICENSE"), encoding="utf-8").read() for m in makers))
    n = f["name"]
    n.names = []
    for i, v in {0: copyr, 1: full, 2: "Regular", 3: "1.000;LOOK;" + full.replace(" ", ""), 4: full, 5: "Version 1.000; cut at " + how,
                 6: full.replace(" ", ""), 13: "This Font Software is licensed under the SIL Open Font License, Version 1.1.",
                 14: "https://openfontlicense.org"}.items():
        n.setName(v, i, 3, 1, 0x409)
    f["head"].created = f["head"].modified = 3_849_984_000   # 1 January 2026, so that the bytes stay the same
    f["head"].macStyle = 0
    o2.fsSelection = (o2.fsSelection & ~0b100001) | 0b1000000
    f.recalcTimestamp = False
    f.flavor = None
    os.makedirs(a.out, exist_ok=True)
    path = os.path.join(a.out, file)
    f.save(path)
    return path


if __name__ == "__main__":
    p = argparse.ArgumentParser()
    p.add_argument("--from", dest="package", required=True)
    p.add_argument("--out", required=True)
    p.add_argument("--rupee")
    p.add_argument("--digits")
    p.add_argument("--text", type=int, default=600)
    p.add_argument("--heavy", type=int, default=800)
    p.add_argument("--width", type=float, default=84)
    p.add_argument("--only", default=",".join(CUTS))
    a = p.parse_args()
    for k in a.only.split(","):
        said = []
        out = cut(k, a, said)
        t = TTFont(out)
        cm = t.getBestCmap()
        print("%-16s %6d B  %3d letters  digits %s  line %d/%d  cap %d  %s\n    %s" % (
            os.path.basename(out), os.path.getsize(out), len(cm), sorted({t["hmtx"][cm[c]][0] for c in range(48, 58)}),
            t["hhea"].ascent, t["hhea"].descent, t["OS/2"].sCapHeight, hashlib.sha256(open(out, "rb").read()).hexdigest()[:12], "; ".join(said)))
