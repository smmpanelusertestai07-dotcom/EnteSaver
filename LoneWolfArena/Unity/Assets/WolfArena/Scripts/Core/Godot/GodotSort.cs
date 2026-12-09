// Godot 4.7.2's sort (core/templates/sort_array.h, SortArray): what Array.sort(), Array.sort_custom(),
// PackedXArray.sort() and every other sort in the engine run. An introsort: below 17 elements an insertion sort
// (stable), above it median-of-3 quicksort partitions down to runs of 16, a heapsort where the partitions go
// 2 * floor(log2(n)) levels deep, then one insertion sort over the whole range. It is NOT stable past 16
// elements, and the order it leaves equal elements in is its own: List<T>.Sort, Array.Sort and LINQ's OrderBy
// leave them differently (even 3 elements: keys [3, 3, 1] give 2, 0, 1 here and 2, 1, 0 in List.Sort), so a
// ported sort that can meet equal keys gives another order with them. GV.Sort / GV.SortCustom call this.
// Checked against Godot itself, comparator call by comparator call (Goldens/Core/sort.json).
//
// Godot Engine: MIT licence, Copyright (c) 2014-present Godot Engine contributors, (c) 2007-2014 Juan
// Linietsky, Ariel Manzur.
//
// "bad comparison function; sorting will be broken": Godot (the editor build that made the goldens) checks the
// comparator where a broken one (not a strict "less": a <= b, or one that changes its mind) would run past the
// range, prints that error and stops that scan (sort.json "bad"); a release export may not check every sort
// (C++ undefined behaviour there). This port always checks and never leaves the range.
using System;
using System.Collections.Generic;

namespace WolfArena.Core
{
    internal static class GodotSort
    {
        /// SortArray's INTROSORT_THRESHOLD.
        const int IntrosortThreshold = 16;

        internal const string BadCompare = "bad comparison function; sorting will be broken";

        /// SortArray<T, Comparator>::sort(p_array, p_len) over the whole list.
        internal static void Sort<T>(IList<T> a, Func<T, T, bool> less)
        {
            if (a == null) throw new ArgumentNullException(nameof(a));
            if (less == null) throw new ArgumentNullException(nameof(less));
            new Sorter<T>(a, less).SortRange(0, a.Count);
        }

        sealed class Sorter<T>
        {
            readonly IList<T> a;
            readonly Func<T, T, bool> compare;

            internal Sorter(IList<T> a, Func<T, T, bool> compare)
            {
                this.a = a;
                this.compare = compare;
            }

            int MedianOf3Index(int aIndex, int bIndex, int cIndex)
            {
                T x = a[aIndex], y = a[bIndex], z = a[cIndex];
                if (compare(x, y))
                {
                    if (compare(y, z)) return bIndex;
                    if (compare(x, z)) return cIndex;
                    return aIndex;
                }
                if (compare(x, z)) return aIndex;
                if (compare(y, z)) return cIndex;
                return bIndex;
            }

            static int Bitlog(int n)
            {
                int k;
                for (k = 0; n != 1; n >>= 1) ++k;
                return k;
            }

            // --- heap / heapsort ---------------------------------------------------------------------------

            void PushHeap(int first, int holeIdx, int topIndex, T value)
            {
                int parent = (holeIdx - 1) / 2;
                while (holeIdx > topIndex && compare(a[first + parent], value))
                {
                    a[first + holeIdx] = a[first + parent];
                    holeIdx = parent;
                    parent = (holeIdx - 1) / 2;
                }
                a[first + holeIdx] = value;
            }

            void PopHeap(int first, int last, int result, T value)
            {
                a[result] = a[first];
                AdjustHeap(first, 0, last - first, value);
            }

            void PopHeap(int first, int last) => PopHeap(first, last - 1, last - 1, a[last - 1]);

            void AdjustHeap(int first, int holeIdx, int len, T value)
            {
                int topIndex = holeIdx;
                int secondChild = 2 * holeIdx + 2;
                while (secondChild < len)
                {
                    if (compare(a[first + secondChild], a[first + (secondChild - 1)])) secondChild--;
                    a[first + holeIdx] = a[first + secondChild];
                    holeIdx = secondChild;
                    secondChild = 2 * (secondChild + 1);
                }
                if (secondChild == len)
                {
                    a[first + holeIdx] = a[first + (secondChild - 1)];
                    holeIdx = secondChild - 1;
                }
                PushHeap(first, holeIdx, topIndex, value);
            }

            void SortHeap(int first, int last)
            {
                while (last - first > 1) PopHeap(first, last--);
            }

            void MakeHeap(int first, int last)
            {
                if (last - first < 2) return;
                int len = last - first;
                int parent = (len - 2) / 2;
                while (true)
                {
                    AdjustHeap(first, parent, len, a[first + parent]);
                    if (parent == 0) return;
                    parent--;
                }
            }

            void PartialSort(int first, int last, int middle)
            {
                MakeHeap(first, middle);
                for (int i = middle; i < last; i++)
                {
                    if (compare(a[i], a[first])) PopHeap(first, middle, i, a[i]);
                }
                SortHeap(first, middle);
            }

            // --- quicksort ---------------------------------------------------------------------------------------

            /// Godot's partitioner: the scans compare with the pivot element wherever the swaps have moved it, but
            /// stop at the index where the pivot started (so the pivot is compared with itself once it has moved).
            int Partitioner(int first, int last, int pivot)
            {
                int unmodifiedFirst = first;
                int unmodifiedLast = last;
                int pivotAt = pivot;
                while (true)
                {
                    while (first != pivot && compare(a[first], a[pivotAt]))
                    {
                        if (first == unmodifiedLast - 1)
                        {
                            GodotLog.Error(BadCompare);
                            break;
                        }
                        first++;
                    }
                    last--;
                    while (last != pivot && compare(a[pivotAt], a[last]))
                    {
                        if (last == unmodifiedFirst)
                        {
                            GodotLog.Error(BadCompare);
                            break;
                        }
                        last--;
                    }
                    if (!(first < last)) return first;
                    T t = a[first];
                    a[first] = a[last];
                    a[last] = t;
                    if (pivotAt == first) pivotAt = last;
                    else if (pivotAt == last) pivotAt = first;
                    first++;
                }
            }

            void Introsort(int first, int last, int maxDepth)
            {
                while (last - first > IntrosortThreshold)
                {
                    if (maxDepth == 0)
                    {
                        PartialSort(first, last, last);
                        return;
                    }
                    maxDepth--;
                    int cut = Partitioner(first, last, MedianOf3Index(first, first + (last - first) / 2, last - 1));
                    Introsort(cut, last, maxDepth);
                    last = cut;
                }
            }

            // --- insertion sort ------------------------------------------------------------------------------------

            void UnguardedLinearInsert(int last, T value)
            {
                int next = last - 1;
                while (compare(value, a[next]))
                {
                    if (next == 0)
                    {
                        GodotLog.Error(BadCompare);
                        break;
                    }
                    a[last] = a[next];
                    last = next;
                    next--;
                }
                a[last] = value;
            }

            void LinearInsert(int first, int last)
            {
                T val = a[last];
                if (compare(val, a[first]))
                {
                    for (int i = last; i > first; i--) a[i] = a[i - 1];
                    a[first] = val;
                }
                else
                {
                    UnguardedLinearInsert(last, val);
                }
            }

            void InsertionSort(int first, int last)
            {
                if (first == last) return;
                for (int i = first + 1; i != last; i++) LinearInsert(first, i);
            }

            void UnguardedInsertionSort(int first, int last)
            {
                for (int i = first; i != last; i++) UnguardedLinearInsert(i, a[i]);
            }

            void FinalInsertionSort(int first, int last)
            {
                if (last - first > IntrosortThreshold)
                {
                    InsertionSort(first, first + IntrosortThreshold);
                    UnguardedInsertionSort(first + IntrosortThreshold, last);
                }
                else
                {
                    InsertionSort(first, last);
                }
            }

            internal void SortRange(int first, int last)
            {
                if (first != last)
                {
                    Introsort(first, last, Bitlog(last - first) * 2);
                    FinalInsertionSort(first, last);
                }
            }
        }
    }
}
