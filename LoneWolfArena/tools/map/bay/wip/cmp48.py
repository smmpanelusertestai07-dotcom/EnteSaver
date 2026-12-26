# cmp48.py <folder of the new map>: what of the committed map's order stayed (landings, places for things, houses, signs), and what is new
import rd, math, collections, os, sys
A = rd.read(os.path.join(os.path.dirname(os.path.abspath(__file__)), '../../../../Unity/Assets/WolfArena/Resources/Art/map/bay/bay.bytes')); B = rd.read(os.path.join(sys.argv[1], 'bay.bytes'))
near = lambda a, b: all(abs(p - q) < 1e-4 if isinstance(p, float) else p == q for p, q in zip(a, b))
print('landings 0..19 the same:', all(near(a, b) for a, b in zip(A['landings'], B['landings'])))
same = [near(a, b) for a, b in zip(A['loot'], B['loot'])]; print('loot, first', len(A['loot']), 'the same:', sum(same), 'first other', same.index(False) if False in same else None)
for k in ('houses', 'signs', 'waters', 'places', 'groups'): print(k, len(A[k]), len(B[k]), all(near(a, b) for a, b in zip(A[k], B[k])))
print('loot worth', collections.Counter(l[3] for l in A['loot']), collections.Counter(l[3] for l in B['loot']))
L = B['loot']; d = sorted((math.dist(L[i][:3], L[j][:3]), i, j) for i in range(len(L)) for j in range(i)); print('nearest two places for things', [(round(q[0], 2), q[1], q[2]) for q in d[:6]])
P = [p for p in B['places']][:9]; c = collections.Counter()
for l in L:
    k = min(range(9), key=lambda n: max(abs(l[0] - P[n][2]), abs(l[2] - P[n][3]))); c[P[k][0] if max(abs(l[0] - P[k][2]), abs(l[2] - P[k][3])) < 48 else 'river land'] += 1
print(c)
D = B['landings']; print('boats nearest', sorted(round(min(math.dist((a[0], a[2]), (b[0], b[2])) for b in D if b is not a), 1) for a in D)[:12])
print('things within 25 m of each landing', [sum(math.dist((a[0], a[2]), (l[0], l[2])) < 25 for l in L) for a in D])
