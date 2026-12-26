"""MONSOON BAY, the things: puts every finished thing into the app's three files, props.jpg (one picture for all things),
plants.png (one with cut-out edges for all plants) and things.bytes (near, far and coarse forms, solid boxes).
python3 pack.py <work folder> <folder with the finished bought things: name.glb, name_far.glb, name.jpg> <out folder>"""
import json, os, struct, sys
import numpy as np
from PIL import Image
import afar

HEROES = ['cinema', 'chimney', 'tank', 'signal', 'clock', 'bus', 'stand', 'pump', 'teashed', 'rack', 'chilli', 'banyan', 'crate', 'sacks', 'pipe_low', 'pipe_high', 'stone']
BOUGHT = ['boat', 'tea_stall', 'rickshaw', 'hand_pump', 'market_stall', 'wall_corner', 'nets', 'trailer', 'tractor', 'water_pump', 'clay_mixer', 'hand_cart', 'sack_wall', 'barrel_group', 'trolley_wood', 'jute_heap', 'brick_stack', 'brick_stack_b', 'brick_row', 'cement_pipes']
PLANTS = ['palm', 'palm_tall', 'banana_plant', 'bamboo', 'tree', 'banyan_top', 'rice', 'reeds', 'grass', 'lotus', 'flowers']
NO_COVER = ('hand_pump', 'banana')
WIDE, HIGH = 4096, 2048
# the room of each thing in the picture (full to the last corner): about forty dots for each metre of its sides, more where there is writing or where people hide
ROOM = {(1024, 1024): 'cinema', (1024, 512): 'tank bus pump teashed', (512, 1024): 'chimney', (512, 512): 'signal clock stand banyan boat tea_stall rickshaw market_stall tractor sack_wall trolley_wood',
        (256, 512): 'brick_stack brick_stack_b', (512, 256): 'rack chilli wall_corner nets trailer hand_cart jute_heap cement_pipes', (256, 256): 'crate sacks hand_pump water_pump clay_mixer barrel_group brick_row pipe_low'}
ROOM = {n: size for size, names in ROOM.items() for n in names.split()}
LIKE = {'pipe_high': 'pipe_low'}                                               # the same parts at another slope: they share one place in the picture
INSIDE = {'stone': ('tank', 752, 384, 128, 128)}                               # a small picture in a corner that another one leaves empty


def glb(path):
    """-> positions, normals, uvs, triangles in the app's left-handed room (x right, y up, z to the back)"""
    d = open(path, 'rb').read(); n = struct.unpack_from('<I', d, 12)[0]; j = json.loads(d[20:20 + n]); b = d[28 + n:]
    def get(i):
        a = j['accessors'][i]; v = j['bufferViews'][a['bufferView']]; t = {5126: '<f4', 5125: '<u4', 5123: '<u2', 5121: 'u1'}[a['componentType']]; k = {'SCALAR': 1, 'VEC2': 2, 'VEC3': 3, 'VEC4': 4}[a['type']]; o = v.get('byteOffset', 0) + a.get('byteOffset', 0); s = v.get('byteStride') or k * np.dtype(t).itemsize
        return np.array([np.frombuffer(b, t, k, o + r * s) for r in range(a['count'])]) if s != k * np.dtype(t).itemsize else np.frombuffer(b, t, a['count'] * k, o).reshape(-1, k)
    out = []; at = 0; ids = []
    for m in j['meshes']:
        for p in m['primitives']: A = p['attributes']; out.append((get(A['POSITION']), get(A['NORMAL']), get(A['TEXCOORD_0']))); ids.append(get(p['indices']).reshape(-1, 3).astype(np.int64) + at); at += len(out[-1][0])
    p, q, u = (np.concatenate([o[i] for o in out]).astype(float) for i in range(3)); t = np.concatenate(ids); flip = np.array((1, 1, -1.0)); return p * flip, q * flip, np.stack([u[:, 0], 1 - u[:, 1]], 1), t[:, ::-1]


def cells(names, step=256):
    """where each picture goes: the large ones first, each on a multiple of its own size, so that the small copies of the picture do not mix neighbours"""
    used = np.zeros((HIGH // step, WIDE // step), bool); out = {}
    for name in sorted(names, key=lambda n: (-ROOM[n][0] * ROOM[n][1], -ROOM[n][1], n)):
        w, h = (v // step for v in ROOM[name]); spot = next(((y, x) for y in range(0, len(used), h) for x in range(0, len(used[0]), w) if not used[y:y + h, x:x + w].any()), None)
        if spot is None: raise SystemExit('no room for ' + name)
        used[spot[0]:spot[0] + h, spot[1]:spot[1] + w] = True; out[name] = (spot[1] * step, spot[0] * step)
    return out


def quiet(a, most=.52):
    """nothing in the world shouts: strong colours are pulled back"""
    a = a.astype(float) / 255; hi, lo = a.max(-1), a.min(-1); s = (hi - lo) / np.maximum(hi, 1e-6); k = np.where(s > most, (most + (s - most) * .35) / np.maximum(s, 1e-6), 1.0)[..., None]; return (np.clip(hi[..., None] - (hi[..., None] - a) * k, 0, 1) * 255).astype('uint8')


def main(work, bought, out):
    things, pics = [], {}
    for n in HEROES:
        p = os.path.join(work, 'things', n)
        if not os.path.exists(p + '.npz'): print('missing', n); continue
        d = np.load(p + '.npz'); pics[n] = Image.open(p + '.png').convert('RGB'); things.append((n, 0, d['boxes'] * np.array((1, 1, -1, 1, 1, 1.0)), [tuple(d[f + '_' + k] for k in 'pnut') for f in ('near', 'far')]))
    lists = {t['name']: t for t in json.load(open(os.path.join(bought, 'list.json')))}
    for n in BOUGHT:
        p = os.path.join(bought, n); pics[n] = Image.open(p + '.jpg').convert('RGB'); b = [] if n in NO_COVER else [(*q['middle'], *q['size']) for q in lists[n]['server_boxes_x_height_z_m']]; things.append((n, 0, np.array(b, float).reshape(-1, 6) * np.array((1, 1, -1, 1, 1, 1.0)), [glb(p + '.glb'), glb(p + '_far.glb')]))
    at = cells([n for n in pics if n not in LIKE and n not in INSIDE]); sheet = np.full((HIGH, WIDE, 3), 128, 'uint8')
    for n in at: x, y = at[n]; im = pics[n]; a = quiet(np.asarray(im.resize(ROOM[n], Image.LANCZOS))); sheet[y:y + a.shape[0], x:x + a.shape[1]] = a
    for n, (host, dx, dy, w, h) in INSIDE.items():
        x, y = at[host][0] + dx, at[host][1] + dy; spot = sheet[y:y + h, x:x + w]; assert np.ptp(spot.reshape(-1, 3), axis=0).max() < 3, 'the corner for %s is not empty any more' % n
        sheet[y:y + h, x:x + w] = quiet(np.asarray(pics[n].resize((w, h), Image.LANCZOS))); at[n], ROOM[n] = (x, y), (w, h)
    os.makedirs(out, exist_ok=True); Image.fromarray(sheet).save(os.path.join(out, 'props.jpg'), quality=90, subsampling=0, optimize=True); o = bytearray(b'BPT2' + struct.pack('<i', len(things) + len(PLANTS)))
    small, cards = afar.forms({n: (np.asarray(f[0][0], float), np.asarray(f[0][2], float), f[0][3], np.asarray(pics[n].resize((512, 512), Image.LANCZOS), np.float32) / 255) for n, _, _, f in things if n in BOUGHT + ['sacks']})          # (the landmarks keep their far form: they are seen from everywhere)
    leaves = np.array(Image.open(os.path.join(work, 'plants.png')).convert('RGBA')); assert leaves.shape[:2] == small.shape[:2]
    c = leaves[..., :3].astype(float); grey = c.mean(2, keepdims=True); leaves[..., :3] = np.clip((grey + (c - grey) * .84) * (.80, .77, .78), 0, 255)          # (monsoon leaves are dark; the sun of the map makes them light again)
    Image.fromarray(np.hstack([leaves, (np.clip(small, 0, 1) * 255 + .5).astype('uint8')]), 'RGBA').save(os.path.join(out, 'plants.png'), optimize=True)
    for n, kind, boxes, forms in things:
        own = LIKE.get(n, n); x, y = at[own]; w, h = ROOM[own]; o += bytes([len(n)]) + n.encode() + struct.pack('<BB', kind, len(boxes)) + np.asarray(boxes, '<f4').tobytes()
        for p, q, u, t in forms + [cards.get(n, ((), (), (), ()))]: o += struct.pack('<HH', len(p), len(t))
        for p, q, u, t in forms: o += pack(p, q, np.stack([(x + np.clip(u[:, 0], 0, 1) * w) / WIDE, 1 - (y + (1 - np.clip(u[:, 1], 0, 1)) * h) / HIGH], 1), None, t)
        if n in cards: p, q, u, t = cards[n]; o += pack(p, q, u * (.5, 1) + (.5, 0), None, t)
        print('%-14s near %5d far %5d afar %4d triangles, %d boxes, picture %d x %d' % (n, len(forms[0][3]), len(forms[1][3]), len(cards[n][3]) if n in cards else 0, len(boxes), w, h))
    for n in PLANTS:
        d = np.load(os.path.join(work, 'things', n + '.npz')); forms = [tuple(d[f + '_' + k] for k in 'pnust') for f in ('near', 'far')]; o += bytes([len(n)]) + n.encode() + struct.pack('<BB', 1, 0)
        for f in forms: o += struct.pack('<HH', len(f[0]), len(f[4]))
        o += struct.pack('<HH', 0, 0)
        for p, q, u, w, t in forms: o += pack(p, q, u * (.5, 1), w, t)          # (the left half of the picture; the right one shows the things from afar)
        print('%-14s near %5d far %5d triangles' % (n, len(forms[0][4]), len(forms[1][4])))
    open(os.path.join(out, 'things.bytes'), 'wb').write(o); print('things', len(things), 'bytes', len(o), 'picture', os.path.getsize(os.path.join(out, 'props.jpg')))


def pack(p, q, u, sway, t):
    """fourteen bytes a corner: place in mm, normal, a spare byte (a plant's sway), place in the picture; then the triangles"""
    v = np.zeros(len(p), np.dtype([('p', '<i2', 3), ('n', 'i1', 3), ('s', 'u1'), ('u', '<u2', 2)])); q = q / np.maximum(np.linalg.norm(q, axis=1), 1e-9)[:, None]
    v['p'], v['n'], v['s'], v['u'] = np.rint(p * 1000), np.rint(q * 127), 255 if sway is None else np.rint(np.clip(sway, 0, 1) * 255), np.rint(np.clip(u, 0, 1) * 65535); return v.tobytes() + np.asarray(t, '<u2').tobytes()


if __name__ == '__main__': main(*sys.argv[1:4])
