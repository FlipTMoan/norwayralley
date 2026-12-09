using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;

namespace Rally.Tests.Edit.Core
{
    public class LongKeysTests
    {
        /// <summary>A block of road-index cells keyed the way RoadGraph / RibbonMesh / RoadNetwork pack them: (x &lt;&lt; 32) ^ z.</summary>
        static List<long> GridKeys(int x0, int z0, int n)
        {
            var keys = new List<long>(n * n);
            for (int i = 0; i < n; i++) for (int j = 0; j < n; j++) keys.Add(((long)(x0 + i) << 32) ^ (uint)(z0 + j));
            return keys;
        }

        static int Distinct(List<long> keys, IEqualityComparer<long> cmp)
        {
            var set = new HashSet<int>();
            foreach (var k in keys) set.Add(cmp.GetHashCode(k));
            return set.Count;
        }

        [Test]
        public void NeighbouringGridCellsGetDistinctHashes()
        {
            // 64 × 64 cells of 48 m around Oslo: long.GetHashCode (x ^ z) gave 216 hashes for 4 096 keys (2026-12-09).
            var keys = GridKeys(262000 / 48, 6649000 / 48, 64);
            Assert.Less(Distinct(keys, EqualityComparer<long>.Default), 300, "the default hash collides in rows (why LongKeys exists)");
            Assert.Greater(Distinct(keys, LongKeys.Comparer), keys.Count * 99 / 100, "LongKeys: nearly every cell its own hash");
            var fine = GridKeys(262000 / 8, 6649000 / 8, 128);
            Assert.Greater(Distinct(fine, LongKeys.Comparer), fine.Count * 99 / 100, "8 m junction cells too");
        }

        [Test]
        public void DictionaryWithLongKeysKeepsInsertionOrderAndLookups()
        {
            // The order a dictionary enumerates does not depend on its hash (insertion order with no removals): the road
            // build's results stay the same with the new comparer.
            var keys = GridKeys(5458, 138520, 20);
            var a = new Dictionary<long, int>(); var b = new Dictionary<long, int>(LongKeys.Comparer);
            for (int i = 0; i < keys.Count; i++) { a[keys[i]] = i; b[keys[i]] = i; }
            CollectionAssert.AreEqual(new List<long>(a.Keys), new List<long>(b.Keys));
            foreach (var k in keys) Assert.AreEqual(a[k], b[k]);
            Assert.IsFalse(b.ContainsKey(((long)5458 << 32) ^ 999u));
        }
    }
}
