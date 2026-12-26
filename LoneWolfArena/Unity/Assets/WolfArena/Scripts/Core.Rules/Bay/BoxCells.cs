// The boxes of a big map by cells of the ground: MotionWorld.UseCells. A body asks the cells it touches, not all 4,000 boxes;
// what it gets is what it got before, in the same order. A box added later (a sand-bag wall) is asked as ever.
using System;

namespace WolfArena.Core.Rules.Motion
{
    sealed class BoxCells
    {
        readonly float x0, z0, cell;
        readonly int nx, nz;
        readonly int[] from, items, seen;
        int asked;

        /// <summary>How many boxes lie in the cells: from this slot on each is asked every time.</summary>
        public readonly int Count;

        public BoxCells(Box[] boxes, int count, float cell)
        {
            this.cell = cell;
            Count = count;
            float x1 = float.MinValue, z1 = float.MinValue;
            x0 = z0 = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                x0 = Math.Min(x0, boxes[i].Min.x);
                z0 = Math.Min(z0, boxes[i].Min.z);
                x1 = Math.Max(x1, boxes[i].Max.x);
                z1 = Math.Max(z1, boxes[i].Max.z);
            }
            nx = Math.Max(1, (int)((x1 - x0) / cell) + 1);
            nz = Math.Max(1, (int)((z1 - z0) / cell) + 1);
            from = new int[nx * nz + 1];
            seen = new int[count];
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < count; i++)
                {
                    Range(boxes[i].Min, boxes[i].Max, out int a, out int b, out int c, out int d);
                    for (int z = c; z <= d; z++)
                        for (int x = a; x <= b; x++)
                            if (pass == 0)
                                from[z * nx + x + 1]++;
                            else
                                items[next[z * nx + x]++] = i;
                }
                if (pass == 1)
                    break;
                for (int k = 0; k < nx * nz; k++)
                    from[k + 1] += from[k];
                items = new int[from[nx * nz]];
                next = (int[])from.Clone();
            }
            next = null;
        }

        readonly int[] next;

        void Range(V3 min, V3 max, out int a, out int b, out int c, out int d)
        {
            a = Clamp((min.x - x0) / cell, nx);
            b = Clamp((max.x - x0) / cell, nx);
            c = Clamp((min.z - z0) / cell, nz);
            d = Clamp((max.z - z0) / cell, nz);
        }

        static int Clamp(float v, int n) => v <= 0f ? 0 : v >= n - 1 ? n - 1 : (int)v;

        /// <summary>The slots whose cells the space min .. max touches, each once, the lowest first (`inOrder` off: as they come, for who
        /// only asks whether anything is there).</summary>
        public int Near(V3 min, V3 max, int[] into, bool inOrder = true)
        {
            Range(min, max, out int a, out int b, out int c, out int d);
            asked++;
            int n = 0;
            for (int z = c; z <= d; z++)
                for (int x = a; x <= b; x++)
                    for (int k = from[z * nx + x]; k < from[z * nx + x + 1]; k++)
                        if (seen[items[k]] != asked)
                        {
                            seen[items[k]] = asked;
                            into[n++] = items[k];
                        }
            if (inOrder)
                Sort(into, n);
            return n;
        }

        // Array.Sort leaves a small piece of garbage each time in the app, and every body asks several times a tick
        static void Sort(int[] a, int n)
        {
            for (int gap = n / 2; gap > 0; gap /= 2)
                for (int i = gap; i < n; i++)
                {
                    int v = a[i], k = i;
                    for (; k >= gap && a[k - gap] > v; k -= gap)
                        a[k] = a[k - gap];
                    a[k] = v;
                }
        }
    }
}
