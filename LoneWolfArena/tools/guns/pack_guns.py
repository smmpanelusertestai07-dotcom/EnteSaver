#!/usr/bin/env python3
"""The game's files of the guns from what paint_guns.py left in its work folder (our own work).

    python3 pack_guns.py <work folder> [id ...]

Resources/Art/guns/<id>.bytes         the shape: 'GUN1', corners, indices, then the box it fills (its low corner and its three
                                      sides, metres), then 16 bytes a corner (place: 3 numbers of 16 bit from the low corner
                                      on, over the longest side, and one spare; normal: 3 of 8 bit and one spare; the
                                      picture's place: 2 of 16 bit), then the triangles' indices (16 bit). In the page's own
                                      space: the muzzle to +X, up +Y, the gun's right side toward -Z (GunView.cs).
Resources/Art/guns/<id>_base.bytes    its colour (JPG), read only while the page shows this gun
Resources/Art/guns/<id>_mask.bytes    its roughness, metal and height (JPG)
Resources/Art/guns/pick_<id>.png      the gun's picture for the cards and the gun pick, cut to the gun, at most 512 x 288: as
                                      large as a phone draws it
"""
import io
import os
import struct
import sys

import numpy as np
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, '..', '..', 'Unity', 'Assets', 'WolfArena', 'Resources', 'Art')
GUNS = ['ar', 'smg', 'lever', 'sg', 'pistol', 'sniper', 'ak', 'groza', 'bizon', 'm1917', 'sks', 'kar98k', 'sidearm']
MOST = 6000         # triangles a gun
PICK_FINER = 3      # (paint_guns.py)


def shape(work, gid):
    m = np.load(os.path.join(work, gid + '.mesh.npz'))
    turn = lambda a: np.stack([a[:, 1], a[:, 2], -a[:, 0]], 1).astype(np.float64)
    pos, nor, uv, tri = turn(m['pos']), turn(m['nor']), m['uv'].astype(np.float64), m['tri']
    if len(tri) > MOST:
        raise SystemExit('%s: %d triangles, at most %d' % (gid, len(tri), MOST))
    low, full = pos.min(0), np.ptp(pos, axis=0)
    size = float(full.max())
    rec = np.zeros(len(pos), np.dtype([('p', '<u2', 4), ('n', 'i1', 4), ('t', '<u2', 2)]))
    rec['p'][:, :3] = np.clip(np.rint((pos - low) / size * 65535.0), 0, 65535)
    rec['n'][:, :3] = np.clip(np.rint(nor / np.maximum(np.linalg.norm(nor, axis=1, keepdims=True), 1e-9) * 127.0), -127, 127)
    rec['t'] = np.clip(np.rint(uv * 65535.0), 0, 65535)
    one, back = np.unique(rec, return_inverse=True)
    if len(one) > 65535:
        raise SystemExit('%s: %d corners do not fit 16 bit' % (gid, len(one)))
    index = back.reshape(-1)[tri][:, [0, 2, 1]].astype('<u2')
    index = index[(index[:, 0] != index[:, 1]) & (index[:, 1] != index[:, 2]) & (index[:, 0] != index[:, 2])]
    head = b'GUN1' + struct.pack('<II6f', len(one), index.size, *low, *full)
    return head + one.tobytes() + index.tobytes(), len(index), len(one)


def jpg(path, quality, mode='RGB'):
    b = io.BytesIO()
    Image.open(path).convert(mode).save(b, 'JPEG', quality=quality, optimize=True, subsampling=2)
    return b.getvalue()


def small(path):
    """The picture at its size (paint_guns.py paints it PICK_FINER times as fine), its colours not darkened at the edge by the clear ground."""
    a = np.asarray(Image.open(path).convert('RGBA')).astype(np.float32) / 255.0
    w, h = a.shape[1] // PICK_FINER, a.shape[0] // PICK_FINER
    a[..., :3] *= a[..., 3:]
    parts = [np.asarray(Image.fromarray(a[..., k], 'F').resize((w, h), Image.LANCZOS)) for k in range(4)]
    b = np.clip(np.stack(parts, 2), 0, 1)
    b[..., :3] = np.where(b[..., 3:] > 0.002, b[..., :3] / np.maximum(b[..., 3:], 1e-4), 0)
    return Image.fromarray(np.rint(np.clip(b, 0, 1) * 255).astype(np.uint8), 'RGBA')


def main():
    work, ids = sys.argv[1], sys.argv[2:] or GUNS
    os.makedirs(os.path.join(OUT, 'guns'), exist_ok=True)
    total = 0
    for gid in ids:
        data, tris, corners = shape(work, gid)
        files = {'guns/%s.bytes' % gid: data,
                 'guns/%s_base.bytes' % gid: jpg(os.path.join(work, gid + '.base.png'), 80),
                 'guns/%s_mask.bytes' % gid: jpg(os.path.join(work, gid + '.mask.png'), 78)}
        for name, b in files.items():
            with open(os.path.join(OUT, *name.split('/')), 'wb') as f:
                f.write(b)
            total += len(b)
        small(os.path.join(work, gid + '.pick.png')).save(os.path.join(OUT, 'guns', 'pick_%s.png' % gid), optimize=True)
        print('%-8s %5d triangles %5d corners  %s KB' % (gid, tris, corners, ' + '.join(str(len(b) // 1024) for b in files.values())))
    print('together %.1f MB' % (total / 1048576.0))


main()
