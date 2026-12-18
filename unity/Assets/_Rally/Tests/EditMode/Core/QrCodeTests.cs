using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using NUnit.Framework;
using Rally.Core;

namespace Rally.Tests.Edit.Core
{
    /// <summary>
    /// The TEAM popup's QR encoder (Core/QrCode.cs, 2026-12-18): whole symbols against matrices made by segno 1.6.6 (BSD, pip; its
    /// one quirk, a whole 0x00 codeword after a stream that already ends on a byte boundary, patched to the standard's rule) at
    /// fixed masks, one per kind of symbol: version 1, versions 4 at M and Q with UTF-8, version 7 (version information) and
    /// version 10 (16-bit length); and a round trip through a small reader below (format BCH, Reed–Solomon syndromes, byte mode).
    /// </summary>
    public class QrCodeTests
    {
        // text, level, mask, version, rows as hex (each row's modules left to right, padded to whole hex digits)
        static readonly object[][] Vectors =
        {
            new object[] { "HELLO WORLD", QrCode.Ecc.M, 2, 1,
                "fe0bf8 825208 baeae8 baaae8 baaae8 82d208 feabf8 00a000 be33e0 617f60 b30e70 74fce0 8b6c28 00e840 fe5230 82e578 ba9128 ba8fc0 bac920 822ce0 feb8b0" },
            new object[] { "https://example.org/norwayralley/unity/?room=KQ7M", QrCode.Ecc.M, 5, 4,
                "fe6e623f8 82a822a08 babb9eae8 baa3b82e8 ba4fc9ae8 820b52208 feaaaabf8 00a198000 82e653670 5537570f0 ea47c86b0 0cac7a7f8 c7dd44f00 544c23678 62b5ee670 35f6a9468 ba0b41d88 59bb91268 f673f7178 093f1aef0 96eb20cc8 859c055c0 abf652510 8cb799570 d35208fd8 00fdf88b8 fe25c3ab0 820af98f8 ba5486fd0 ba6624d98 ba5f711b8 824c0a1e0 feeddbb50" },
            new object[] { "Grand Tour Norway – rom ÆØÅ æøå", QrCode.Ecc.Q, 7, 4,
                "fea9bd3f8 82184fa08 bac4d62e8 baf5d6ae8 ba2611ae8 829c89a08 feaaaabf8 00bcde000 57969df68 ac5636e58 37bfcce18 f4f45b848 4e9a87890 18b3c7858 fbcbacef0 b4b8d6ba8 1e765eb28 b5607c810 5b0e38ef8 e41f55598 b728639d8 389a5c7d0 c6d3e93c8 480167320 b2bedcfb8 0089798a8 feed34ad0 82e291898 ba0b72f98 ba8db8bd0 ba0522c88 828b451a0 fe01061f0" },
            new object[] { new string('y', 150), QrCode.Ecc.L, 1, 7,
                "fea08c2acbf8 82bb356ed208 ba5b32c452e8 ba45ded55ae8 ba808faabae8 82ab28eec208 feaaaaaaabf8 009cd8bba800 e6ba3faaa798 90a76bd55538 be04c2910928 9d9cd53babd0 8f52292aa290 f95f6bd55538 eb04c2910928 b1d4d53babd0 db0a292aa290 f0cf6bd55538 fa4cc2910928 4014d53babd0 cfba2faaaf90 488f68d558b8 faf4da910aa8 38c4d8bba8d0 afea2faaaf90 31a77ed54538 628cd41102a8 d884c53bbed0 fba222aab410 d0577ed54538 5e4cd41102a8 f54cc53bbed0 6a3e22aab410 b0197ed54538 0bb4d41102a8 79bcc53bbec8 9b022faabf88 009778d558b8 fe48ca911aa8 828ad8bba8d0 ba483faaaf90 ba6175555bb0 baecd1110ab0 82e4dbbbb540 fee22aaab108" },
            new object[] { new string('z', 200), QrCode.Ecc.M, 0, 10,
                "fe2865e666673f8 82c9c7bbbbbd208 ba31b01191132e8 ba4f90e766612e8 bac015bfe6652e8 82558da33bba208 feaaaaaaaaaabf8 004061a2eeef800 aa3c4b7f9999090 40b1887999981e8 beaef4044444418 5ddc6786eeefe98 4e3dccc999991c0 30b38ca199981e8 b6eaf20c4444418 4ddbe4aeeeefe90 5e395b3999991c0 10d6087999981e8 9ecb70044444418 79fa398aeeefe98 52794d5999991c0 1906447b99981e8 5e2300024444418 387a418f6eefe98 12a94d5919991c0 d886447999981e8 5fbd087f4444f98 38ee41e2eeee898 0ab3cd2b9998ac0 9899842399988e8 9fa8087e4445f98 60e5c1baeeeeb98 0731cbf19998940 fc1d03479998670 a66c0fc64445610 51c0437aeeeeb90 1b13d7299998948 dc1c186f9998668 8a6c8c264445618 79c09daaeeeeb98 175ba3719998940 d47c08479998668 0664c4464445618 bde895bb6eeeb98 1393fb729998940 dcec28419998668 a76ab4424445618 f874ddb8eeeeb98 02833b3f9998fc0 00e6082399998e8 fe69302a4445a98 8266d9e2eeef898 ba85beff9999fc0 ba600eaf9998ef0 ba8e34184445988 8265d8f8eeef990 fee7b3659998458" },
        };

        [TestCaseSource(nameof(Vectors))]
        public void MatchesAReferenceEncoderModuleForModule(string text, QrCode.Ecc ecc, int mask, int version, string hexRows)
        {
            var q = QrCode.EncodeText(text, ecc, mask);
            Assert.AreEqual(version, q.Version, "the smallest version that holds it");
            Assert.AreEqual(mask, q.Mask);
            var rows = hexRows.Split(' ');
            Assert.AreEqual(q.Size, rows.Length);
            for (int y = 0; y < q.Size; y++)
            {
                var want = string.Concat(rows[y].Select(c => Convert.ToString(Convert.ToInt32(c.ToString(), 16), 2).PadLeft(4, '0'))).Substring(0, q.Size);
                var got = new StringBuilder();
                for (int x = 0; x < q.Size; x++) got.Append(q[x, y] ? '1' : '0');
                Assert.AreEqual(want, got.ToString(), $"row {y}");
            }
        }

        [Test]
        public void EveryLevelAndLengthReadsBackWithItsOwnMask()
        {
            var texts = new List<string> { "", "a", "HELLO WORLD", "https://example.org/norwayralley/unity/?room=KQ7M", "Æ Ø Å · ÆØÅ æøå – ¡€!" };
            for (int n = 10; n <= 210; n += 25) texts.Add(new string((char)('a' + n % 26), n));
            foreach (var text in texts)
                foreach (QrCode.Ecc ecc in Enum.GetValues(typeof(QrCode.Ecc)))
                {
                    var bytes = Encoding.UTF8.GetBytes(text);
                    if (bytes.Length > QrCode.DataCodewords(QrCode.MaxVersion, ecc) - 3) continue;
                    var q = QrCode.EncodeText(text, ecc);
                    Assert.AreEqual(text, Read(q, out var level), $"{ecc} v{q.Version} mask {q.Mask}, {bytes.Length} bytes");
                    Assert.AreEqual(ecc, level);
                    if (q.Version > 1) Assert.Greater(bytes.Length + 2, QrCode.DataCodewords(q.Version - 1, ecc), "no smaller version would hold it");
                }
        }

        [Test]
        public void CapacityFollowsTheStandardAndTooLongThrows()
        {
            // Byte-mode capacities of ISO/IEC 18004 table 7 (characters): v1 M 14, v4 M 62, v7 L 154, v10 M 213, v10 H 119.
            Assert.AreEqual(14, QrCode.DataCodewords(1, QrCode.Ecc.M) - 2);
            Assert.AreEqual(62, QrCode.DataCodewords(4, QrCode.Ecc.M) - 2);
            Assert.AreEqual(154, QrCode.DataCodewords(7, QrCode.Ecc.L) - 2);
            Assert.AreEqual(213, QrCode.DataCodewords(10, QrCode.Ecc.M) - 3);
            Assert.AreEqual(119, QrCode.DataCodewords(10, QrCode.Ecc.H) - 3);
            Assert.AreEqual(1, QrCode.EncodeText(new string('x', 14)).Version);
            Assert.AreEqual(2, QrCode.EncodeText(new string('x', 15)).Version);
            Assert.AreEqual(10, QrCode.EncodeText(new string('x', 213)).Version);
            Assert.Throws<ArgumentException>(() => QrCode.EncodeText(new string('x', 214)));
        }

        [Test]
        public void ARoomLinkIsASmallLevelMCode()
        {
            // The join link as a GitHub Pages copy of the game makes it: version 4 or 5 (33-37 modules), 15 % recoverable.
            var q = QrCode.EncodeText("https://filiptobiasmoan.github.io/norwayralley/unity/?room=KQ7M");
            Assert.AreEqual(QrCode.Ecc.M, q.Level);
            Assert.LessOrEqual(q.Version, 5);
            Assert.AreEqual("https://filiptobiasmoan.github.io/norwayralley/unity/?room=KQ7M", Read(q, out _));
        }

        [Test]
        public void TheTextureIsOneTexelPerModuleWithAQuietZoneDarkOnWhite()
        {
            var q = QrCode.EncodeText("https://example.org/norwayralley/unity/?room=KQ7M");
            var px = Rally.UI.HudController.QrPixels(q, 4, out int n);
            Assert.AreEqual(q.Size + 8, n, "four light modules round it");
            UnityEngine.Color32 At(int x, int y) => px[(n - 1 - y) * n + x];   // top-left origin, as the code is read
            for (int i = 0; i < n; i++)
                foreach (var (x, y) in new[] { (i, 0), (i, 3), (0, i), (3, i), (i, n - 1), (n - 1, i) })
                    Assert.AreEqual(255, At(x, y).r, $"quiet zone at {x},{y}");
            for (int y = 0; y < q.Size; y++)
                for (int x = 0; x < q.Size; x++)
                    Assert.AreEqual(q[x, y] ? 0 : 255, At(x + 4, y + 4).r);
            Assert.AreEqual(0, At(4, 4).r, "the top-left finder's corner is dark: not upside down");
            Assert.AreEqual(0, At(n - 5, 4).r, "the top-right finder");
            Assert.AreEqual(255, At(n - 5, n - 5).r, "no finder bottom right");

            var tex = Rally.UI.HudController.QrTexture(q);
            try
            {
                Assert.AreEqual(n, tex.width); Assert.AreEqual(n, tex.height);
                Assert.AreEqual(UnityEngine.FilterMode.Point, tex.filterMode, "sharp modules when scaled up");
                Assert.AreEqual(1, tex.mipmapCount);
                Assert.IsFalse(tex.isReadable, "no CPU copy kept");
            }
            finally { UnityEngine.Object.DestroyImmediate(tex); }
        }

        // ---- a small reader, independent of the encoder's tables and drawing code --------------------------------------------

        // ISO/IEC 18004 table 9: error correction codewords per block and number of blocks, per level (L, M, Q, H) and version 1-10.
        static readonly int[,] EccLen = { { 7, 10, 15, 20, 26, 18, 20, 24, 30, 18 }, { 10, 16, 26, 18, 24, 16, 18, 22, 22, 26 }, { 13, 22, 18, 26, 18, 24, 18, 22, 20, 24 }, { 17, 28, 22, 16, 22, 28, 26, 26, 24, 28 } };
        static readonly int[,] BlockCount = { { 1, 1, 1, 1, 1, 2, 2, 2, 2, 4 }, { 1, 1, 1, 2, 2, 4, 4, 4, 5, 5 }, { 1, 1, 2, 2, 4, 4, 6, 6, 8, 8 }, { 1, 1, 2, 4, 4, 4, 5, 6, 8, 8 } };
        static readonly int[][] Align = { new int[0], new[] { 6, 18 }, new[] { 6, 22 }, new[] { 6, 26 }, new[] { 6, 30 }, new[] { 6, 34 }, new[] { 6, 22, 38 }, new[] { 6, 24, 42 }, new[] { 6, 26, 46 }, new[] { 6, 28, 50 } };

        /// <summary>The text in <paramref name="q"/>: format bits (BCH checked), unmasked, the codewords read in the zigzag, de-interleaved, every block's syndromes zero, then the byte-mode segment.</summary>
        static string Read(QrCode q, out QrCode.Ecc level)
        {
            int n = q.Size, v = (n - 17) / 4;
            Assert.AreEqual(n, v * 4 + 17);
            // Format, first copy: bits 0-7 down column 8 (skipping the timing row), 8-14 along row 8 leftwards.
            int fmt = 0;
            int[] fx = { 8, 8, 8, 8, 8, 8, 8, 8, 7, 5, 4, 3, 2, 1, 0 }, fy = { 0, 1, 2, 3, 4, 5, 7, 8, 8, 8, 8, 8, 8, 8, 8 };
            for (int i = 0; i < 15; i++) if (q[fx[i], fy[i]]) fmt |= 1 << i;
            int second = 0;
            for (int i = 0; i < 8; i++) if (q[n - 1 - i, 8]) second |= 1 << i;
            for (int i = 8; i < 15; i++) if (q[8, n - 15 + i]) second |= 1 << i;
            Assert.AreEqual(fmt, second, "both format copies agree");
            Assert.IsTrue(q[8, n - 8], "the dark module");
            fmt ^= 0x5412;
            int rem = fmt >> 10;
            for (int i = 0; i < 10; i++) rem = (rem << 1) ^ ((rem >> 9) * 0x537);
            Assert.AreEqual(fmt & 0x3FF, rem & 0x3FF, "format BCH");
            level = (fmt >> 13) switch { 1 => QrCode.Ecc.L, 0 => QrCode.Ecc.M, 3 => QrCode.Ecc.Q, _ => QrCode.Ecc.H };
            int mask = (fmt >> 10) & 7;
            Assert.AreEqual(q.Mask, mask);

            bool Function(int x, int y)
            {
                if (x < 9 && y < 9 || x >= n - 8 && y < 9 || x < 9 && y >= n - 8) return true;   // finders, separators, format
                if (x == 6 || y == 6) return true;                                               // timing
                var a = Align[v - 1];
                for (int i = 0; i < a.Length; i++)
                    for (int j = 0; j < a.Length; j++)
                    {
                        if (i == 0 && j == 0 || i == 0 && j == a.Length - 1 || i == a.Length - 1 && j == 0) continue;
                        if (Math.Abs(x - a[i]) <= 2 && Math.Abs(y - a[j]) <= 2) return true;
                    }
                if (v >= 7 && (x >= n - 11 && y < 6 || y >= n - 11 && x < 6)) return true;       // version information
                return false;
            }
            bool Mask(int x, int y) => mask switch
            {
                0 => (x + y) % 2 == 0, 1 => y % 2 == 0, 2 => x % 3 == 0, 3 => (x + y) % 3 == 0, 4 => (x / 3 + y / 2) % 2 == 0,
                5 => x * y % 2 + x * y % 3 == 0, 6 => (x * y % 2 + x * y % 3) % 2 == 0, _ => ((x + y) % 2 + x * y % 3) % 2 == 0,
            };
            var bits = new List<bool>();
            for (int right = n - 1; right >= 1; right -= 2)
            {
                if (right == 6) right = 5;
                bool up = ((right + 1) & 2) == 0;
                for (int k = 0; k < n; k++)
                    for (int j = 0; j < 2; j++)
                    {
                        int x = right - j, y = up ? n - 1 - k : k;
                        if (!Function(x, y)) bits.Add(q[x, y] ^ Mask(x, y));
                    }
            }
            int total = bits.Count / 8;
            var words = new byte[total];
            for (int i = 0; i < total * 8; i++) if (bits[i]) words[i / 8] |= (byte)(0x80 >> (i % 8));

            int L = (int)level, blocks = BlockCount[L, v - 1], ecc = EccLen[L, v - 1];
            int shortLen = total / blocks, longBlocks = total % blocks;
            var block = new List<byte>[blocks];
            for (int b = 0; b < blocks; b++) block[b] = new List<byte>();
            int w = 0;
            for (int j = 0; j < shortLen - ecc + 1; j++)
                for (int b = 0; b < blocks; b++)
                    if (j < shortLen - ecc || b >= blocks - longBlocks) block[b].Add(words[w++]);
            var data = block.SelectMany(b => b).ToList();
            for (int j = 0; j < ecc; j++) for (int b = 0; b < blocks; b++) block[b].Add(words[w++]);
            foreach (var b in block)
                for (int i = 0, alpha = 1; i < ecc; i++, alpha = Mul(alpha, 2))
                {
                    int s = 0;
                    foreach (var c in b) s = Mul(s, alpha) ^ c;
                    Assert.AreEqual(0, s, $"syndrome {i}");
                }

            int p = 0;
            int Take(int count) { int r = 0; for (int i = 0; i < count; i++, p++) r = r << 1 | ((data[p / 8] >> (7 - p % 8)) & 1); return r; }
            Assert.AreEqual(0b0100, Take(4), "byte mode");
            int len = Take(v <= 9 ? 8 : 16);
            var payload = new byte[len];
            for (int i = 0; i < len; i++) payload[i] = (byte)Take(8);
            Assert.AreEqual(0, Take(Math.Min(4, data.Count * 8 - p)), "terminator");
            return Encoding.UTF8.GetString(payload);
        }

        static int Mul(int a, int b)
        {
            int r = 0;
            while (b != 0) { if ((b & 1) != 0) r ^= a; a <<= 1; if ((a & 0x100) != 0) a ^= 0x11D; b >>= 1; }
            return r;
        }
    }
}
