using System.Collections.Generic;
using Rally.Core;

namespace Rally.Roads
{
    public static partial class RibbonMesh
    {
        /// <summary>
        /// The runs' segments by <see cref="GridCell"/> cell, for the questions "which roads are near here": all entries in one store, cell after cell, each cell's in the order they were put in and the
        /// cells in the order they were first met. A list for every cell was 16 000 lists for a dense tile: kept in a pool they were 9 MB for the whole visit, made anew with each build they asked for 8 to
        /// 16 MB in one frame, and the web heap grew by up to 80 MB for it (2026-12-28). Filled in two rounds: <see cref="Count"/> every entry, <see cref="Ready"/>, <see cref="Put"/> every entry.
        /// </summary>
        internal sealed class SegCells
        {
            // Cell key -> its number, open addressing, in blocks outside the managed heap: a dense square has 17,300 to 18,100 cells, and a Dictionary doubles at 17,519 to 0.9 MB in one piece, anew with
            // every build (the likely cause of the heap's step from 221 to 299 MB in one frame of .ov.ribbon, 2026-12-28). A slot holds number + 1, 0: free.
            readonly Blocks<long> keys = new Blocks<long>(); readonly Blocks<int> slots = new Blocks<int>(); int size;
            readonly Blocks<int> from = new Blocks<int>(), count = new Blocks<int>();
            readonly Blocks<(int strip, int seg)> items = new Blocks<(int strip, int seg)>();
            int cells;

            /// <summary>Empty; what it kept outside the managed heap is given back.</summary>
            public void Clear() { keys.Free(); slots.Free(); size = 0; from.Free(); count.Free(); items.Free(); cells = 0; }

            /// <summary>The slot of a cell, or the free one where it belongs.</summary>
            int Slot(long cell)
            {
                int i = LongKeys.Comparer.GetHashCode(cell) & (size - 1);
                while (slots[i] != 0 && keys[slots[i] - 1] != cell) i = (i + 1) & (size - 1);
                return i;
            }
            bool Find(long cell, out int c) { c = size == 0 ? -1 : slots[Slot(cell)] - 1; return c >= 0; }
            int Add(long cell)
            {
                if (cells * 2 >= size)   // at most half full
                {
                    slots.Free(); size = size == 0 ? 4096 : size * 2; slots.Room(size); for (int i = 0; i < size; i++) slots[i] = 0;
                    for (int c = 0; c < cells; c++) slots[Slot(keys[c])] = c + 1;
                }
                keys.Room(cells + 1); keys[cells] = cell; slots[Slot(cell)] = cells + 1;
                return cells++;
            }

            public void Count(long cell)
            {
                if (!Find(cell, out int c)) { c = Add(cell); from.Room(cells); count.Room(cells); count[c] = 0; }
                count[c]++;
            }

            public void Ready()
            {
                int at = 0; for (int c = 0; c < cells; c++) { from[c] = at; at += count[c]; count[c] = 0; }
                items.Room(at);
            }

            public void Put(long cell, int strip, int seg) { Find(cell, out int c); items[from[c] + count[c]++] = (strip, seg); }

            public bool TryGetValue(long cell, out Cell found) { bool any = Find(cell, out int c); found = any ? At(c) : default; return any; }
            Cell At(int c) => new Cell(keys[c], items, from[c], count[c]);

            public IEnumerable<Cell> Values { get { for (int c = 0; c < cells; c++) yield return At(c); } }

            public readonly struct Cell
            {
                readonly Blocks<(int strip, int seg)> items; readonly int from; public readonly int Count; public readonly long Key;
                public Cell(long key, Blocks<(int strip, int seg)> items, int from, int count) { Key = key; this.items = items; this.from = from; Count = count; }
                public (int strip, int seg) this[int i] => items[from + i];
                public Enumerator GetEnumerator() => new Enumerator(this);
                public struct Enumerator
                {
                    readonly Cell cell; int i;
                    public Enumerator(Cell cell) { this.cell = cell; i = -1; }
                    public bool MoveNext() => ++i < cell.Count;
                    public (int strip, int seg) Current => cell[i];
                }
            }
        }
    }
}
