using System;
using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using Rally.World;
using Unity.Collections;

namespace Rally.Tests.World
{
    /// <summary>Baked tracks phase 1 (plan_20261130_baked_tracks §2): the "GTNB" record and the height codec.</summary>
    public class BakeFormatTests
    {
        static readonly uint Smooth = BakeChunk.Id("SMTH"), Noise = BakeChunk.Id("NOIS"), Empty = BakeChunk.Id("EMPT");

        static byte[] Sample(out BakeHeader header, out List<BakeChunk> chunks)
        {
            var rnd = new Random(7);
            var smooth = new byte[50000];
            for (int i = 0; i < smooth.Length; i++) smooth[i] = (byte)(i / 100);
            var noise = new byte[3000];
            rnd.NextBytes(noise);
            chunks = new List<BakeChunk> { new BakeChunk(Smooth, smooth), new BakeChunk(Noise, noise), new BakeChunk(Empty, new byte[0]) };
            header = new BakeHeader { Generator = 42, Kind = (byte)TileKind.Coarse, I = -3, J = 3172, CreatedMs = 1.7e12 + 0.25 };
            return BakeFormat.Write(header, chunks);
        }

        [Test]
        public void Record_RoundTrip_HeaderAndEveryChunk()
        {
            var bytes = Sample(out var header, out var chunks);
            var rec = BakeRecord.Parse(bytes, out var error);
            Assert.IsNotNull(rec, error);
            Assert.AreEqual(BakeFormat.Version, rec.Header.Format);
            Assert.AreEqual(42u, rec.Header.Generator);
            Assert.AreEqual((byte)TileKind.Coarse, rec.Header.Kind);
            Assert.AreEqual(-3, rec.Header.I);
            Assert.AreEqual(3172, rec.Header.J);
            Assert.AreEqual(header.CreatedMs, rec.Header.CreatedMs);
            Assert.AreEqual(3, rec.Count);
            foreach (var c in chunks) CollectionAssert.AreEqual(c.Data, rec.Chunk(c.FourCC), BakeChunk.Name(c.FourCC));
            Assert.IsNull(rec.Chunk(BakeChunk.Id("NONE")));
            Assert.Less(bytes.Length, 50000 / 4, "the smooth chunk is deflated; the random one is stored raw, not grown");
            Assert.AreEqual("GTNB", Encoding.ASCII.GetString(bytes, 0, 4), "the magic reads as text in a hex dump");
        }

        [Test]
        public void Record_EveryFlippedByteIsRefusedBeforeAnythingIsInflated()
        {
            var bytes = Sample(out _, out _);
            // Every byte of the header and TOC, and a spread of body bytes: no flip may parse.
            int toc = BakeFormat.FixedHeader + 3 * BakeFormat.TocEntry + 4;
            var at = new List<int>();
            for (int i = 0; i < toc; i++) at.Add(i);
            for (int i = toc; i < bytes.Length; i += 97) at.Add(i);
            at.Add(bytes.Length - 1);
            foreach (int i in at)
            {
                var bad = (byte[])bytes.Clone();
                bad[i] ^= 0x10;
                Assert.IsNull(BakeRecord.Parse(bad, out var error), $"byte {i} flipped was accepted");
                Assert.IsNotNull(error);
            }
            var cut = new byte[bytes.Length - 1];
            Array.Copy(bytes, cut, cut.Length);
            Assert.IsNull(BakeRecord.Parse(cut, out var why), "a torn write");
            StringAssert.Contains("CRC", why);
            Assert.IsNull(BakeRecord.Parse(new byte[10], out _));
            Assert.IsNull(BakeRecord.Parse(null, out _));
        }

        [Test]
        public void Record_AnotherFormatIsRefusedByName()
        {
            var bytes = Sample(out _, out _);
            bytes[4] = (byte)(BakeFormat.Version + 1);
            Assert.IsNull(BakeRecord.Parse(bytes, out var error));
            StringAssert.Contains("format", error);
        }

        [Test]
        public void Crc32_IsTheZlibOne() => Assert.AreEqual(0xCBF43926u, Crc32.Of(Encoding.ASCII.GetBytes("123456789")));

        [Test]
        public void HeightCodec_RoundTripWithinHalfAMillimetre_AndStableOnReencode()
        {
            const int n = 257;
            var rnd = new Random(3);
            var h = new NativeArray<float>(n * n, Allocator.Temp);
            var back = new NativeArray<float>(n * n, Allocator.Temp);
            try
            {
                for (int r = 0; r < n; r++)
                    for (int c = 0; c < n; c++)
                        h[r * n + c] = (float)(1200 + 900 * Math.Sin(c / 40.0) * Math.Cos(r / 55.0) + rnd.NextDouble() * 3 - (r == 0 && c < 5 ? 1300 : 0));   // −100 … 2100 m
                var bytes = HeightCodec.Encode(h, n);
                Assert.AreEqual(n * n * 4, bytes.Length);
                HeightCodec.Decode(bytes, n, back);
                double worst = 0;
                for (int i = 0; i < h.Length; i++) worst = Math.Max(worst, Math.Abs(h[i] - back[i]));
                // 0.5 mm from rounding to the millimetre, plus half a float step at 2 km (0.06 mm) when the value is stored back.
                Assert.LessOrEqual(worst, 0.0005 + 0.00007, $"worst error {worst * 1000:0.000} mm");
                CollectionAssert.AreEqual(bytes, HeightCodec.Encode(back, n), "a restored grid encodes to the same bytes");
            }
            finally { h.Dispose(); back.Dispose(); }
        }

        [Test]
        public void HeightCodec_CarveDeltaOverTheRestoredBase_GivesTheCarvedMillimetres()
        {
            const int n = 33;
            var bas = new NativeArray<float>(n * n, Allocator.Temp);
            var carved = new NativeArray<float>(n * n, Allocator.Temp);
            var bas2 = new NativeArray<float>(n * n, Allocator.Temp);
            var carved2 = new NativeArray<float>(n * n, Allocator.Temp);
            try
            {
                for (int i = 0; i < bas.Length; i++) { bas[i] = 300.1234f + i * 0.0137f; carved[i] = i % n == 16 ? bas[i] - 1.25049f : bas[i]; }
                var b0 = HeightCodec.Encode(bas, n);
                var b1 = HeightCodec.Encode(carved, n, bas);
                int nonZero = 0;
                for (int i = 0; i < b1.Length; i++) if (b1[i] != 0) nonZero++;
                Assert.Less(nonZero, n * 4 * 2 + 8, "an uncarved sample stores 0 (the delta of the delta of one carved column)");
                HeightCodec.Decode(b0, n, bas2);
                HeightCodec.Decode(b1, n, carved2, bas2);
                for (int i = 0; i < carved.Length; i++) Assert.AreEqual(HeightCodec.Mm(carved[i]), HeightCodec.Mm(carved2[i]), $"sample {i}");
            }
            finally { bas.Dispose(); carved.Dispose(); bas2.Dispose(); carved2.Dispose(); }
        }
    }
}
