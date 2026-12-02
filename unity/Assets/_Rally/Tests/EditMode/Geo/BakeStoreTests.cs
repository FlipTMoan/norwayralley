using System.IO;
using NUnit.Framework;
using Rally.Geo;

namespace Rally.Tests.Geo
{
    /// <summary>Baked tracks phase 1: the record stores behave alike (keys with '/' and ':', prefix listing, overwrite, delete).</summary>
    public class BakeStoreTests : NoSyncContext
    {
        static void Exercise(IBakeStore s)
        {
            Assert.IsNull(s.Get("r1/C1_2").Sync(), "missing key");
            s.Put("r1/C1_2", new byte[] { 1, 2, 3 }).Sync();
            s.Put("r1/F10_-20", new byte[] { 4 }).Sync();
            s.Put("r1/manifest", new byte[0]).Sync();
            s.Put("r10/C1_2", new byte[] { 9 }).Sync();
            s.Put("FACE:R1|50|L", new byte[] { 5, 6 }).Sync();
            CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, s.Get("r1/C1_2").Sync());
            CollectionAssert.AreEqual(new byte[0], s.Get("r1/manifest").Sync(), "an empty value is not a miss");
            s.Put("r1/C1_2", new byte[] { 7 }).Sync();
            CollectionAssert.AreEqual(new byte[] { 7 }, s.Get("r1/C1_2").Sync(), "overwritten");
            CollectionAssert.AreEqual(new[] { "r1/C1_2", "r1/F10_-20", "r1/manifest" }, s.Keys("r1/").Sync(), "one route's keys, not r10's");
            CollectionAssert.AreEqual(new[] { "FACE:R1|50|L" }, s.Keys("FACE:").Sync());
            Assert.AreEqual(5, s.Keys("").Sync().Count);
            s.Delete("r1/F10_-20").Sync();
            s.Delete("r1/nothing").Sync();
            Assert.IsNull(s.Get("r1/F10_-20").Sync());
            CollectionAssert.AreEqual(new[] { "r1/C1_2", "r1/manifest" }, s.Keys("r1/").Sync());
        }

        [Test] public void Memory() => Exercise(new MemoryBakeStore());

        [Test]
        public void File()
        {
            var dir = Path.Combine(Path.GetTempPath(), "rally-bakes-test-" + System.Guid.NewGuid().ToString("N"));
            try
            {
                Exercise(new FileBakeStore(dir));
                CollectionAssert.AreEqual(new[] { "r1/C1_2", "r1/manifest" }, new FileBakeStore(dir).Keys("r1/").Sync(), "a new store over the same folder sees the records");
            }
            finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
        }

        [Test]
        public void Idb_OutsideTheBrowser_IsEmpty()
        {
            var s = new IdbBakeStore();
            Assert.IsNull(s.Get("r1/C1_2").Sync());
            Assert.AreEqual(0, s.Keys("").Sync().Count);
        }
    }
}
