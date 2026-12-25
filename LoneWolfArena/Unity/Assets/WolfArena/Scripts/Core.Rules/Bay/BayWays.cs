// The shortest way between two points of MONSOON BAY's net of ways (BayMap.Ways), engine-free: A* with the water in it. A way
// through deep water costs much more, a point on a bank or bridge that is gone is closed. Its lists are made once.
using System;

namespace WolfArena.Core.Rules.Bay
{
    public sealed class BayWays
    {
        const float CELL = 10f;
        const int ALONE = 8;                                      // fewer points than this hang together: no land, one leaves it
        readonly BayMap map;
        readonly GVec3[] at;
        readonly int[] from, to;
        readonly float[] cost;
        readonly int[] came, mark, heap;
        readonly float[] key;
        readonly int[] cellFrom, cellItems;
        readonly float[] levels = new float[BayPlaces.FIELDS + 2];
        readonly int side = (int)(2f * BayMap.HALF / CELL);
        int run, waiting;

        /// <summary>The region each point lies in (BayWater.Region), and the group of the map it stands on (0: none).</summary>
        public readonly int[] Region, Stands;
        public int Looked { get; private set; }                  // points the last search looked at

        public BayWays(BayMap map, BayWater water)
        {
            this.map = map;
            at = map.Ways;
            from = map.WayFrom;
            to = map.WayTo;
            int n = at.Length;
            cost = new float[n];
            came = new int[n];
            mark = new int[n];
            heap = new int[to.Length + n + 1];
            key = new float[heap.Length];
            Region = new int[n];
            Stands = new int[n];
            land = new int[n];
            line = new int[n];
            many = new int[n + 1];
            many[0] = ALONE;                                      // (of a point in the water nothing is known)
            var count = new int[side * side + 1];
            for (int i = 0; i < n; i++)
            {
                Region[i] = water.Region(at[i].x, at[i].z);
                count[Cell(at[i].x, at[i].z) + 1]++;
            }
            for (int c = 0; c < side * side; c++)
                count[c + 1] += count[c];
            cellFrom = (int[])count.Clone();
            cellItems = new int[n];
            for (int i = 0; i < n; i++)
                cellItems[count[Cell(at[i].x, at[i].z)]++] = i;
            foreach (BayShape s in map.Shapes)
            {
                if (s.Group == 0 || !s.Body(out GVec3 c, out GVec3 h, out GVec3 x, out GVec3 y, out GVec3 z))
                    continue;
                for (int i = 0; i < n; i++)
                {
                    GVec3 d = at[i] - c;
                    float up = d.x * y.x + d.y * y.y + d.z * y.z;
                    if (up > h.y - 0.15f && up < h.y + 0.5f && Math.Abs(d.x * x.x + d.y * x.y + d.z * x.z) < h.x + 0.05f
                        && Math.Abs(d.x * z.x + d.y * z.y + d.z * z.z) < h.z + 0.05f)
                        Stands[i] = s.Group;
                }
            }
        }

        readonly int[] land, line, many;
        double spreadAt = -99.0;

        /// <summary>Which ground hangs together now, without deep water and without what is about to go: looked at once a second.</summary>
        public void Spread(BayWater water)
        {
            if (water.Time >= spreadAt && water.Time < spreadAt + 1.0)
                return;
            spreadAt = water.Time;
            for (int r = 0; r < levels.Length; r++)
                levels[r] = water.LevelOf(r, water.Time + 10.0);
            Array.Clear(land, 0, land.Length);
            int lands = 0;
            for (int i = 0; i < land.Length; i++)
            {
                if (land[i] != 0 || !Walks(i, water))
                    continue;
                land[i] = ++lands;
                int n = 0, done = 0;
                line[n++] = i;
                while (done < n)
                {
                    int p = line[done++];
                    for (int e = from[p]; e < from[p + 1]; e++)
                    {
                        int j = to[e];
                        if (land[j] != 0 || !Walks(j, water))
                            continue;
                        land[j] = lands;
                        line[n++] = j;
                    }
                }
                many[lands] = n;
            }
        }

        bool Walks(int i, BayWater water) => levels[Region[i]] - at[i].y <= (float)BayWater.HIP && Open(i, water);

        public bool Dry(int i) => land[i] != 0;

        /// <summary>One comes from a to b on foot (Spread); from a point in the water nothing is known: true.</summary>
        public bool Reaches(int a, int b) => b >= 0 && (a < 0 || land[a] == 0 || land[a] == land[b]);

        int Cell(float x, float z) => Clamp((int)((x + BayMap.HALF) / CELL)) + side * Clamp((int)((z + BayMap.HALF) / CELL));
        int Clamp(int i) => i < 0 ? 0 : i >= side ? side - 1 : i;

        public bool Open(int point, BayWater water) => Stands[point] == 0 || water.GoneAt(Stands[point]) > water.Time + 4.0;

        /// <summary>The nearest open point; one a storey higher or lower counts as far. -1: none within 30 m. `not`: another one.
        /// A point left alone when the bridge went (a stair's landing) counts only where there is no other: from there one jumps.</summary>
        public int Nearest(GVec3 p, BayWater water, int not = -1)
        {
            int i = Nearest(p, water, not, ALONE);
            return i >= 0 ? i : Nearest(p, water, not, 0);
        }

        int Nearest(GVec3 p, BayWater water, int not, int least)
        {
            int cx = Clamp((int)((p.x + BayMap.HALF) / CELL)), cz = Clamp((int)((p.z + BayMap.HALF) / CELL)), best = -1;
            float bestD = float.MaxValue;
            for (int ring = 1; ring <= 3; ring += 2)
            {
                for (int z = Math.Max(cz - ring, 0); z <= Math.Min(cz + ring, side - 1); z++)
                    for (int x = Math.Max(cx - ring, 0); x <= Math.Min(cx + ring, side - 1); x++)
                        for (int k = cellFrom[z * side + x]; k < cellFrom[z * side + x + 1]; k++)
                        {
                            int i = cellItems[k];
                            float dx = at[i].x - p.x, dy = at[i].y - p.y, dz = at[i].z - p.z, d = dx * dx + dz * dz + 9f * dy * dy;
                            if (d >= bestD || i == not || many[land[i]] < least || !Open(i, water))
                                continue;
                            bestD = d;
                            best = i;
                        }
                if (best >= 0)
                    break;
            }
            return best;
        }

        /// <summary>The way from a to b into `path`, a first; how many points it has, 0: there is none (or it is longer than `path`).
        /// `own`: a man's own number: two men take different ways where two are as good.</summary>
        public int Find(int a, int b, BayWater water, int[] path, int own = 0)
        {
            Looked = 0;
            if (a < 0 || b < 0 || !Open(b, water))
                return 0;
            for (int r = 0; r < levels.Length; r++)
                levels[r] = water.LevelOf(r, water.Time + 8.0);
            run++;
            waiting = 0;
            mark[a] = run;
            cost[a] = 0f;
            came[a] = -1;
            Push(a, Far(a, b));
            while (waiting > 0)
            {
                int i = Pop(out float k);
                if (k > cost[i] + Far(i, b) + 0.01f)
                    continue;                                    // (found shorter since)
                if (i == b)
                    return Back(b, path);
                Looked++;
                for (int e = from[i]; e < from[i + 1]; e++)
                {
                    int j = to[e];
                    if (!Open(j, water))
                        continue;
                    float c = cost[i] + Far(i, j) * Wet(j) * (1f + 0.2f * (((j * 73856093) ^ (own * 19349663)) & 15) / 15f);
                    if (mark[j] == run && c >= cost[j])
                        continue;
                    mark[j] = run;
                    cost[j] = c;
                    came[j] = i;
                    Push(j, c + Far(j, b));
                }
            }
            return 0;
        }

        /// <summary>How long the last way found is, water counted as longer, m.</summary>
        public float Length(int b) => mark[b] == run ? cost[b] : float.MaxValue;

        float Wet(int i)
        {
            float d = levels[Region[i]] - at[i].y;
            return d <= (float)BayWater.KNEE ? 1f : d <= (float)BayWater.HIP ? 1.3f : d <= (float)BayWater.CHEST ? 2.5f : 7f;
        }

        float Far(int i, int j)
        {
            float dx = at[i].x - at[j].x, dy = at[i].y - at[j].y, dz = at[i].z - at[j].z;
            return MathF.Sqrt(dx * dx + dy * dy + dz * dz);
        }

        int Back(int b, int[] path)
        {
            int n = 0;
            for (int i = b; i >= 0; i = came[i])
                n++;
            if (n > path.Length)
                return 0;
            for (int i = b, k = n; i >= 0; i = came[i])
                path[--k] = i;
            return n;
        }

        void Push(int i, float k)
        {
            if (waiting >= heap.Length)
                return;
            int c = waiting++;
            while (c > 0 && key[(c - 1) >> 1] > k)
            {
                heap[c] = heap[(c - 1) >> 1];
                key[c] = key[(c - 1) >> 1];
                c = (c - 1) >> 1;
            }
            heap[c] = i;
            key[c] = k;
        }

        int Pop(out float k)
        {
            int top = heap[0];
            k = key[0];
            int last = heap[--waiting];
            float lk = key[waiting];
            int c = 0;
            while (true)
            {
                int d = 2 * c + 1;
                if (d >= waiting)
                    break;
                if (d + 1 < waiting && key[d + 1] < key[d])
                    d++;
                if (key[d] >= lk)
                    break;
                heap[c] = heap[d];
                key[c] = key[d];
                c = d;
            }
            heap[c] = last;
            key[c] = lk;
            return top;
        }
    }
}
