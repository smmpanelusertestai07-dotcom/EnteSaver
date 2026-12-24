"""More triangles on a body where nobody sees them: long, flat edges of its mesh are halved, and nothing else changes.

The simpler bodies for far fighters are made by the app's own importer (Scripts/Editor/Import/BodyLods.cs): each has half
the triangles of the one before, and a fighter is drawn in it from where its distance from the body is small enough on the
screen. KOEL had 19,800 triangles, 200 fewer than a body may have. With 50 edges halved the body with a quarter of hers
lies 29.8 mm off her at most instead of 30.7: she is drawn in it from nearer on, and a match with JUGNU's long hair in it
(jugnu_hair.py) has no more triangles than before.
An edge between two triangles gets a point in its middle (place, normal, place on the map and bones: the middle of its two
ends), and each of the two becomes two. Taken are the longest of the edges where the mesh is flat and both ends follow the
same bones, so that nothing shows in any pose; never one at a border or at a seam of the map, never two of one triangle.
All points that were there stay as they are.
Works on the built file, after meshy_fit.py. A file with as many triangles as it shall have is left alone.

usage: python3 tools/character/halve_edges.py [IN.glb [OUT.glb]]   (default: the Unity app's koel.glb, in place; the line in
                                                                     the manifest.json beside OUT is written too)
       python3 tools/character/halve_edges.py --check [GLB]        exit 1 if it has fewer triangles than it shall have
"""
import os
import sys

import numpy as np

import jugnu_hair as mesh

GLB = os.path.join(os.path.dirname(mesh.GLB), "koel.glb")
TRIANGLES = 19900
TURN = 20.0             # flat: degrees between its two triangles and between the normals of its two ends, together
BONES = 0.1             # the same bones: how much of the weight differs from end to end


def flat_edges(body):
    """(-length, end, end, triangle, triangle) of every edge that can be halved, the longest first."""
    pos, tri = body.pos, body.tri
    face = mesh.unit(np.cross(pos[tri[:, 1]] - pos[tri[:, 0]], pos[tri[:, 2]] - pos[tri[:, 0]]))
    _, place = np.unique(pos, axis=0, return_inverse=True)
    place = place.ravel()
    alone = np.bincount(place)[place] == 1            # (more than one point at a place: a seam)
    sides = {}
    for i, t in enumerate(tri.tolist()):
        for k in range(3):
            a, b = t[k], t[(k + 1) % 3]
            sides.setdefault((min(a, b), max(a, b)), []).append(i)
    found = []
    for (a, b), two in sides.items():
        if len(two) != 2 or not (alone[a] and alone[b]) or ((body.wgt[a] + body.wgt[b]) > 0).sum() > 4:
            continue
        turn = [np.degrees(np.arccos(np.clip(m @ n, -1, 1))) for m, n in ((face[two[0]], face[two[1]]), (body.nor[a], body.nor[b]))]
        if sum(turn) < TURN and np.abs(body.wgt[a] - body.wgt[b]).sum() < BONES:
            found.append((-np.linalg.norm(pos[a] - pos[b]), a, b, *two))
    return sorted(found)


def halve(body, n):
    tri, used, more = body.tri.tolist(), set(), []
    for length, a, b, one, two in flat_edges(body):
        if len(more) == n:
            break
        if one in used or two in used:
            continue
        used |= {one, two}
        middle = len(body.pos) + len(more)
        more.append((a, b))
        for i in (one, two):
            t = tri[i]
            k = next(k for k in range(3) if {t[k], t[(k + 1) % 3]} == {a, b})
            p, q, r = t[k], t[(k + 1) % 3], t[(k + 2) % 3]
            tri[i] = [p, middle, r]
            tri.append([middle, q, r])
        last = -length
    if len(more) < n:
        raise SystemExit("only %d edges can be halved" % len(more))
    a, b = np.array(more).T
    body.tri = np.array(tri)
    body.pos, body.uv, body.wgt = [np.concatenate([x, (x[a] + x[b]) / 2]) for x in (body.pos, body.uv, body.wgt)]
    body.nor = np.concatenate([body.nor, mesh.unit(body.nor[a] + body.nor[b])])
    print("  %d edges halved, the shortest of them %.0f mm" % (n, 1000 * last))


def main(args):
    check = "--check" in args
    paths = [a for a in args if a != "--check"]
    src = paths[0] if paths else GLB
    dst = paths[1] if len(paths) > 1 else src
    js, tables = mesh.read(src)
    body = mesh.Body(js, tables)
    lacks = (TRIANGLES - len(body.tri)) // 2
    if check or lacks <= 0:
        print("%s: %d triangles of %d" % (src, len(body.tri), TRIANGLES))
        return 1 if lacks > 0 else 0
    old, points = [t.copy() for t in tables], len(body.pos)
    halve(body, lacks)
    body.put(js, tables)
    at = js["meshes"][0]["primitives"][0]["attributes"]
    for i in at.values():                             # the points that were there: byte for byte
        tables[i][:points] = old[i]
    mesh.write(dst, js, tables)
    mesh.book(dst, body)
    print("%s: %d triangles, %d points" % (dst, len(body.tri), len(body.pos)))
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
