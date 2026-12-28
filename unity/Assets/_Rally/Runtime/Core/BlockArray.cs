using System;

namespace Rally.Core
{
    /// <summary>
    /// An array in blocks of 4 096 values, for one of a megabyte or more: the web player's collector has to find an array in one piece, and in a heap that is in pieces it made the heap grow by 32 MB in a
    /// frame that asked for 1.9 (the junction pieces' index and a painted sign, a drive into central Oslo, 2026-12-28). It does not grow; <see cref="ChunkList{T}"/> does.
    /// </summary>
    public sealed class BlockArray<T> where T : struct
    {
        const int Bits = 12, Size = 1 << Bits;
        readonly T[][] blocks;
        public readonly int Length;

        public BlockArray(int length)
        {
            Length = length; blocks = new T[(length + Size - 1) >> Bits][];
            for (int b = 0; b < blocks.Length; b++) blocks[b] = new T[Math.Min(Size, length - (b << Bits))];
        }

        public ref T this[int i] => ref blocks[i >> Bits][i & (Size - 1)];
    }
}
