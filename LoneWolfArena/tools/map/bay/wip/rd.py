# reads a bay.bytes into plain lists: groups, shapes, places, landings, loot, houses, signs, nodes, edges, waters
import struct
def read(p):
    d = open(p, 'rb').read(); n = struct.unpack_from('<10i', d, 4); o = [44]
    def s8(): k = d[o[0]]; t = d[o[0] + 1:o[0] + 1 + k].decode(); o[0] += 1 + k; return t
    def take(f): v = struct.unpack_from(f, d, o[0]); o[0] += struct.calcsize(f); return v
    r = {}
    r['groups'] = [(s8(), *take('<2b')) for _ in range(n[0])]
    r['shapes'] = [take('<8B8f') for _ in range(n[1])]
    r['places'] = [(s8(), s8(), *take('<2fi12f')) for _ in range(n[2])]
    r['landings'] = [take('<4f') for _ in range(n[3])]
    r['loot'] = [take('<3fi') for _ in range(n[4])]
    r['houses'] = [take('<5f2if') for _ in range(n[5])]
    r['signs'] = [(*take('<6f3B3B'), s8()) for _ in range(n[6])]
    r['nodes'] = [take('<3f') for _ in range(n[7])]
    r['edges'] = [take('<2H') for _ in range(n[8])]
    r['waters'] = [take('<i12f') for _ in range(n[9])]
    assert o[0] == len(d), (o[0], len(d)); return r
