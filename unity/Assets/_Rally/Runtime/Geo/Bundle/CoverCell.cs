using System;
using System.IO;

namespace Rally.Geo
{
    /// <summary>
    /// One GTCV file of the bundle's forest (bake/bake_cover.py is the spec and the writer): the species and crown cover of NIBIO's SR16 in an
    /// 8192 m cell, 16 m pixels near the roads and 32 m squares elsewhere, one crown class per square, and (when the file has them) the height of the wood every 64 m. The cell stays packed (~10 KB); a
    /// 2048 m tile (the game's coarse tile) is decoded when it is asked for, in a millisecond or two, and not kept: the world holds its own copy.
    /// </summary>
    public sealed class CoverCell
    {
        public const int TileM = 2048, Side = 4, TilePixels = 128;
        const int Quads = TilePixels / 2, Blocks = 8, HeaderBytes = 40;
        const int MFar = 0, MNear = 64, SNear = 320, SFar = 448, Crown = 576, Flag = 1216, Tall = 1220, Contexts = Tall + 640;
        const int Corners = TilePixels / 4 + 1;
        const int Seen = 9;
        static readonly int[] Rate = { 1, 2, 2, 3, 3, 3, 4, 4, 4, 4, 4, 4, 5, 5, 5, 5 };   // gtad.py

        /// <summary>The chance of a 0 each context starts from, of 256 (bake_cover.py PRIORS: the same bytes, counted over all of Norway).</summary>
        static readonly byte[] Priors = Convert.FromBase64String(
            "/lBVJ96cqCnEHT0It0RqD/RRlSb0lMMcwDFDDcVDnAf1Vq8y8K7JOOQ7RwzRh2cJ7oe4QPW02inVVGMh0maVA/tvfFHOkYwquyZMDpRmfxHxU3k86YObHbM+QxR5YksK" +
            "9XGQXOWbtULeP0cTr0NuC/Bfi1Xpm7E90EpIMF1JXAP7bIJNzJGMKLwmUg6QYoEP8VN5OemEnBy0PT8TfWNJCvZumVPkmrA74T51FKtGbgnvXoRR6JqwK9JMRzJlSVwD" +
            "+3x8U8uTjyq7KEwOk2F8D/SPez3phZ4etDxAFX1hTgf1a5Fc5Jm1Q948RxOuQm4L72GMVeictD3RTkcyYUpbA/hmgIDFiYCAgIBhHICAgxbtgICA1n2AgICAUB6AgGcN" +
            "7laAgNVxgICAgHsbgIB5DeRXgIC5cYCAgIBQNYCAbAVxNuLS4RwdYuXL7eTqkIvS5Bvuh+wcey4fU4jVaTEPb+GA5sXrTHG16sX68/iQmOXxUvmL+jetb32xl+afdjrP" +
            "3BnoeuwRaybub/fM93qhpvAT+HT6D5YfdiOWpY4hMTc3N5XBkxwUUpq62uvTg4jeoB/YfdkSgyUXTYbheCMKe14+7NjsGhFd7tL18PWTmd/tGvWW9BN+IhBSnOh4Hwdo" +
            "1qfp2fFUbMnsyvvy+Y+V4vNS+o37NKJheceg5qBhNsTjEvJ98QxqG/Ru+876dqKf9A37dPoNlRVvG6WglRIwJRVKm9qSEglNk8nd8cqHed6XFdOM1w12GQpEguN0FQVg" +
            "gKpt/qep/oAB/sj+/oCAgIDys/67bv6AAQH+mAGAgICAgICAgICAgICAgICAgICAgICAgICAgICAgICAgICAgICAgICAgICAgICAgICAgICAgICAgICAgICAgICAgICA" +
            "gP74/ujL/oABAQEBAYCAgID+8f7axv6AAQEBAQWAgICA/u/+yNf+gAEBAQEBgICAgP7s/sXJ/oABAQEBEICAgID+5v4B6v6AAf0BAf6AgICA/tn+A93+gAH4DwEBgICA" +
            "gP7K/gHd/oAB7wEBAYCAgID90P4Lyv6AAcQBAQGAgICA/bb+Acz+gAG8AQEBgICAgPu7/gPD/oABpQEBAYCAgID7dP4B0f6AAf6hAQGAgICA+X3+CMP+gAH+xyUBgICA" +
            "gPhC/gGq/oAB/v0BAYCAgID3Wf4Go/6AAf7+fQGAgICA9DT+AaD+gAH+6QEBgICAgPNI/hCV/oAB/v6JAYCAgIDtMP4Bn/6AAf5bAQGAgICA7j3+Doj+gAH+/kwBgICA" +
            "gOUY/gFv/oAB/v4BAYCAgIDmMP5ed/6AAf7+YwGAgICA2RP+AV3+gAH+/hEBgICAgN8o/lNp/oAB/v5iAYCAgIDKCv4BS/6AAf7+AQGAgICA0h7+dVn+gAH+/l8BgICA" +
            "gGIO/gE9/oAB/v7+/oCAgIDBGv5+TP6AAf7+VAGAgICAOAv+ATn+gAH+/v7+gICAgHEe/nxS/oAB/v7+l4CAgIAXCv4CL/6AAf7+/v6AgICARh/+llj+gAH+/v7+gICA" +
            "gB8D/qoS/oAB/v7+AYCAgIBNFv6XNv6AAf7+/geAgICADQT+8hD+gAEB/v4BgICAgEAX/rsv/oAB/v7+AYCAgPVjXhqA5Ir+urSSgPk2jpuM/oCAgICAgICAgICAgICA" +
            "gICAgID+8v7VooGABV600qj9gICAgICAgICAgICAgICAgICAgP7y+7TYi4ABfcfZ5PaAgID+zvCcnKWAAUuC8LXbgICA/uv9Q956gAe6u8TO+4CAgP7Z/lHAu4ANoKfm" +
            "2fuAgID+4v4W0ruABXG+wvP7gICA/sL+ZrysgANkn+bA/YCAgP7L/gjs1oBCGeGp4P2AgID+tf4n2L2ALiTGx9L+gICA/nP+CffhgBAN5Lvs/YCAgP18/jDYz4AXLbbI" +
            "zf6AgID+I/4Q+dWAZg/Rycz+gICA/Tj+MOfSgFkevcPR/oCAgP4N/hPu34AqGHzbxf6AgID4M/41w9iALiN9vNf+gICA/gb+MNDkgJohM+PF/oCAgPcX/kS224B+I0fD" +
            "zf6AgID7BP4mfueANiQg3cv+gICA7Bf+NXvdgE4iTKzF/oCAgPUE/k047ICLJiHFyP6AgIDjC/5QTOGAqCA6qL3+gICA4wP+NhzzgC0iLIHH/oCAgMQL/jY+44CPGUB/" +
            "tf6AgIDAA/5OEvOAxhw5ScD+gICAqgj+XiPlgMoaO2Gv/oCAgIQD/iQP9IBnDjg5tf6AgIB5CP5MINyAoho9WJT+gICATAX+ZRDrgOgRMzeX/oCAgFQH/pUX2oDOIjtE" +
            "hf6AgIAmAv40C92AuCQqL2j+gICAOAj+gBq4gL8nSU5m/oCAgBIF/rIMtIDnLi0oQP6AgIAeDv6uGKmA6SBASEj+gICABQf+lQtsgME+OiQk/oCAgB8c/r4ch4DwO05e" +
            "T/6AgIABU/7oGSCA9S1pOx/+gICAEWb+8B0+gPk2ZVY6/oCA");

        /// <summary>Height class 1–10 in 0.25 m: 0–2 m, 2–4 … 14–16, 16–17, over 17 (taken as 20); 0 = none (bake_cover.py HEIGHT_DM).</summary>
        static readonly int[] Quarters = { 0, 4, 12, 20, 28, 36, 44, 52, 60, 66, 80 };

        readonly byte[] bytes;
        /// <summary>The file holds the wood's heights.</summary>
        public readonly bool HasHeights;

        /// <summary>The file's bytes; throws <see cref="InvalidDataException"/> on a wrong magic, version, side or length.</summary>
        public CoverCell(byte[] bytes)
        {
            if (bytes == null || bytes.Length < HeaderBytes || bytes[0] != 'G' || bytes[1] != 'T' || bytes[2] != 'C' || bytes[3] != 'V') throw new InvalidDataException("not a GTCV cell");
            int version = BitConverter.ToUInt16(bytes, 4), side = bytes[6];
            if (version != 1 || side != Side || bytes[7] > 1) throw new InvalidDataException($"GTCV version {version}, side {side}, flags {bytes[7]}; expected 1, {Side} and 0 or 1");
            HasHeights = bytes[7] == 1;
            this.bytes = bytes;
            if (Start(Side * Side) != bytes.Length) throw new InvalidDataException("GTCV: bad lengths");
        }

        int Length(int tile) => BitConverter.ToUInt16(bytes, 8 + 2 * tile);

        int Start(int tile)
        {
            int at = HeaderBytes;
            for (int k = 0; k < tile; k++) at += Length(k);
            return at;
        }

        /// <summary>Fills a <see cref="TilePixels"/>² raster with the tile (column from the west, row from the south, 0–3): the species, and the
        /// crown as the WMS's ten colours read (<see cref="Sr16Colours.ClassifyDensity"/>). <see cref="CoverRaster.TreeHeight"/>
        /// where the file has heights. Damaged bytes give a wrong forest, never an exception.</summary>
        public void Read(int col, int row, CoverRaster to)
        {
            if (to.Width != TilePixels || to.Height != TilePixels) throw new ArgumentException($"raster {to.Width}×{to.Height}, expected {TilePixels}²");
            int tile = row * Side + col, length = Length(tile);
            if (length == 0) return;
            var coder = new Coder(bytes, Start(tile), length);
            coder.Read(to.Trees, to.Crown);
            if (HasHeights) to.TreeHeight = coder.Heights(to.Trees);
        }

        struct Coder
        {
            readonly byte[] data;
            readonly int end;
            readonly int[] chance, seen;
            uint code, range;
            int at;

            public Coder(byte[] data, int from, int length)
            {
                this.data = data; at = from; end = from + length;
                chance = new int[Contexts]; seen = new int[Contexts];
                for (int k = 0; k < Contexts; k++) { chance[k] = Priors[k] * 256 + 128; seen[k] = Seen; }
                code = 0; range = 0xFFFFFFFF;
                for (int k = 0; k < 4; k++) code = code << 8 | Next();
            }

            uint Next() => at < end ? data[at++] : 0u;   // the writer cuts trailing zeros

            int Bit(int i)
            {
                int p = chance[i], n = seen[i], rate = Rate[n], bit = 0;
                uint bound = (range >> 16) * (uint)(p < 256 ? 256 : p > 65280 ? 65280 : p);
                if (code >= bound) { bit = 1; code -= bound; range -= bound; chance[i] = p - (p >> rate); }
                else { range = bound; chance[i] = p + ((65536 - p) >> rate); }
                if (n < 15) seen[i] = n + 1;
                while (range < 1u << 24) { range <<= 8; code = code << 8 | Next(); }
                return bit;
            }

            public void Read(byte[] trees, byte[] crown)
            {
                var near = new int[Blocks * Blocks];
                for (int r = 0; r < Blocks; r++)
                    for (int k = 0; k < Blocks; k++)
                        near[r * Blocks + k] = Bit(Flag + (k > 0 ? near[r * Blocks + k - 1] : 0) + (r > 0 ? 2 * near[(r - 1) * Blocks + k] : 0));

                const int w = TilePixels + 5, qw = Quads + 2;
                var g = new byte[w * w];                    // species, pixel (y, x) at (y + 3, x + 3)
                var q = new byte[(Quads + 1) * qw];         // crown class 1–10, square (y, x) at (y + 1, x + 1)
                for (int y = 0; y < Quads; y++)
                    for (int x = 0; x < Quads; x++)
                    {
                        bool fine = near[y / (Quads / Blocks) * Blocks + x / (Quads / Blocks)] != 0;
                        int wooded = 0, far = fine ? 1 : 2;
                        for (int a = 0; a < (fine ? 4 : 1); a++)
                        {
                            int o = (2 * y + 3 + (a >> 1)) * w + 2 * x + 3 + (a & 1);
                            int west = g[o - 1], south = g[o - w], sw = g[o - w - 1];
                            int se = !fine ? g[o - w + 2] : a < 3 ? g[o - w + 1] : south;
                            int i = (west > 0 ? 1 : 0) + (south > 0 ? 2 : 0) + (sw > 0 ? 4 : 0) + (se > 0 ? 8 : 0) + (g[o - 1 - far] > 0 ? 16 : 0) + (g[o - (1 + far) * w] > 0 ? 32 : 0);
                            if (Bit(i + (fine ? MNear + 64 * a : MFar)) == 0) continue;
                            i = (fine ? SNear : SFar) + 2 * (west + 4 * south + 16 * sw);
                            byte v = Bit(i) != 0 ? (byte)3 : Bit(i + 1) != 0 ? (byte)2 : (byte)1;
                            wooded++;
                            g[o] = v;
                            if (!fine) g[o + 1] = g[o + w] = g[o + w + 1] = v;
                        }
                        if (wooded == 0) continue;
                        int c = (y + 1) * qw + x + 1, mean = Mean(q, c, qw, out int weight);
                        int at0 = Crown + 16 * (2 * mean + ((fine ? wooded < 4 : weight < 6) ? 1 : 0)), node = 1;
                        for (int b = 0; b < 4; b++) node = node * 2 + Bit(at0 + node);
                        q[c] = (byte)(Math.Min(node - 16, 9) + 1);
                    }
                for (int y = 0; y < TilePixels; y++)
                    for (int x = 0; x < TilePixels; x++)
                    {
                        int k = y * TilePixels + x;
                        trees[k] = g[(y + 3) * w + x + 3];
                        crown[k] = trees[k] > 0 ? CrownByte[q[(y / 2 + 1) * qw + x / 2 + 1]] : (byte)0;
                    }
            }

            /// <summary>The corners' height classes, after the squares; then the height in each wooded pixel, between its four corners.</summary>
            public byte[] Heights(byte[] trees)
            {
                const int zw = Corners + 2;
                var z = new byte[(Corners + 1) * zw];   // corner (y, x) at (y + 1, x + 1)
                for (int y = 0; y < Corners; y++)
                    for (int x = 0; x < Corners; x++)
                    {
                        if (!Wooded(trees, y, x)) continue;
                        int o = (y + 1) * zw + x + 1, node = 1;
                        int at0 = Tall + 16 * (2 * Mean(z, o, zw, out _) + (Math.Abs(z[o - 1] - z[o - zw]) > 1 ? 1 : 0));
                        for (int b = 0; b < 4; b++) node = node * 2 + Bit(at0 + node);
                        z[o] = (byte)Math.Min(node - 16, 10);
                    }
                var height = new byte[TilePixels * TilePixels];
                for (int y = 0; y < TilePixels; y++)
                    for (int x = 0; x < TilePixels; x++)
                    {
                        if (trees[y * TilePixels + x] == 0) continue;
                        int o = ((y >> 2) + 1) * zw + (x >> 2) + 1, fy = 2 * (y & 3) + 1, fx = 2 * (x & 3) + 1, total = 0, weight = 0;
                        for (int a = 0; a < 4; a++)
                        {
                            int v = Quarters[z[o + (a >> 1) * zw + (a & 1)]];
                            if (v == 0) continue;
                            int k = (a > 1 ? fy : 8 - fy) * ((a & 1) > 0 ? fx : 8 - fx);
                            total += k * v; weight += k;
                        }
                        if (weight > 0) height[y * TilePixels + x] = (byte)((2 * total + weight) / (2 * weight));
                    }
                return height;
            }

            /// <summary>Is there a tree in the up to four 64 m squares round the corner?</summary>
            static bool Wooded(byte[] trees, int y, int x)
            {
                for (int r = Math.Max(4 * y - 4, 0); r < Math.Min(4 * y + 4, TilePixels); r++)
                    for (int c = Math.Max(4 * x - 4, 0); c < Math.Min(4 * x + 4, TilePixels); c++)
                        if (trees[r * TilePixels + c] != 0) return true;
                return false;
            }

            /// <summary>The mean of the classes west, south (weight 2), south-west and south-east (1) of o, in halves: 1–19; 0 where all are 0.</summary>
            static int Mean(byte[] q, int o, int w, out int weight)
            {
                int west = q[o - 1], south = q[o - w], sw = q[o - w - 1], se = q[o - w + 1];
                weight = (west > 0 ? 2 : 0) + (south > 0 ? 2 : 0) + (sw > 0 ? 1 : 0) + (se > 0 ? 1 : 0);
                return weight > 0 ? (2 * (2 * west + 2 * south + sw + se) + weight / 2) / weight - 1 : 0;
            }
        }

        /// <summary>Crown class 1–10 → the raster's byte, as Sr16Source makes it of the picture: (class − 0.5) / 10 × 255.</summary>
        static readonly byte[] CrownByte = MakeCrownBytes();
        static byte[] MakeCrownBytes()
        {
            var b = new byte[11];
            for (int k = 1; k <= 10; k++) b[k] = (byte)Math.Round((k - 1 + 0.5f) / 10 * 255);
            return b;
        }
    }
}
