using System;
using System.Collections.Generic;
using Unity.Collections;

namespace Rally.Core
{
    /// <summary>Blocks a <see cref="ChunkList{T}"/> keeps for the next list, at most this many of each type (a town tile's houses fill some 240 of 50 kB); few on phones.</summary>
    public static class ChunkRoom { public static int Kept = 256; }

    /// <summary>
    /// A growing list in blocks of <see cref="Size"/> values that are handed back and used again (<see cref="Free"/>). For the mesh builders: a
    /// List doubles into ever larger arrays, and each one left behind is a hole the web player's managed heap (which never shrinks) fills with
    /// something small, so the next tile's arrays make it grow again: 300 MB in use lay in a heap of 563 MB in Oslo (2026-12-27,
    /// tasks/plan_20261227_phone_memory.md). Main thread only.
    /// </summary>
    public sealed class ChunkList<T> where T : struct
    {
        const int Bits = 10;   // small blocks: the web's collector has to find each in one piece (4 096 values of 130 bytes were half a megabyte, 2026-12-28)
        public const int Size = 1 << Bits;
        static readonly Stack<T[]> kept = new Stack<T[]>();
        readonly List<T[]> blocks = new List<T[]>();

        public int Count { get; private set; }

        public T this[int i]
        {
            get => blocks[i >> Bits][i & (Size - 1)];
            set => blocks[i >> Bits][i & (Size - 1)] = value;
        }

        /// <summary>The value in its place, for large ones read often.</summary>
        public ref T Ref(int i) => ref blocks[i >> Bits][i & (Size - 1)];

        public void Add(T v)
        {
            if (Count >> Bits == blocks.Count) blocks.Add(kept.Count > 0 ? kept.Pop() : new T[Size]);
            blocks[Count >> Bits][Count & (Size - 1)] = v;
            Count++;
        }

        public void AddRange(ChunkList<T> other) { for (int i = 0; i < other.Count; i++) Add(other[i]); }

        public void CopyTo(NativeArray<T> to)
        {
            for (int b = 0, at = 0; at < Count; b++, at += Size) NativeArray<T>.Copy(blocks[b], 0, to, at, Math.Min(Size, Count - at));
        }

        /// <summary>A copy outside the managed heap, for the Mesh API (the caller disposes it).</summary>
        public NativeArray<T> ToNative()
        {
            var a = new NativeArray<T>(Count, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
            CopyTo(a);
            return a;
        }

        public T[] ToArray()
        {
            var a = new T[Count];
            for (int b = 0, at = 0; at < Count; b++, at += Size) Array.Copy(blocks[b], 0, a, at, Math.Min(Size, Count - at));
            return a;
        }

        /// <summary>Empty, its blocks ready for the next list.</summary>
        public void Free()
        {
            foreach (var b in blocks) if (kept.Count < ChunkRoom.Kept) kept.Push(b);
            blocks.Clear(); Count = 0;
        }
    }
}
