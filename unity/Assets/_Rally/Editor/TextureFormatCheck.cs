using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace Rally.Editor
{
    /// <summary>
    /// Reads the packed textures' formats out of a finished web build: the data file has them in ASTC (phones read it; a PC unpacks it), the car files in DXT (in ASTC they are half as large again to download).
    /// Unity takes the two from different settings and says nothing when one of them is not followed: a test build of 28 Dec 2026 had them the wrong way round.
    /// </summary>
    public static class TextureFormatCheck
    {
        /// <summary>Throws unless every packed texture of the build in <paramref name="outputDir"/> is in its file's format. <paramref name="tools"/>: the editor's Data/Tools, for WebExtract.</summary>
        public static string Check(string outputDir, string tools)
        {
            string tmp = Path.Combine(Path.GetTempPath(), "rally-formats-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmp);
            try
            {
                string archive = Path.Combine(tmp, "data");
                File.WriteAllBytes(archive, DataArchive(Directory.GetFiles(Path.Combine(outputDir, "Build"), "*.data.unityweb").Single()));
                int data = Count(archive, tools, "the data file", astc: true);
                int cars = 0;
                foreach (var f in Directory.GetFiles(Path.Combine(outputDir, "cars"), "*.bundle"))
                {
                    string car = Path.Combine(tmp, Path.GetFileName(f));
                    File.Copy(f, car);
                    cars += Count(car, tools, Path.GetFileName(f), astc: false);
                }
                if (data == 0 || cars == 0) throw new Exception($"texture formats: found {data} packed textures in the data file and {cars} in the car files; the check no longer reads this Unity's files");
                return $"texture formats: {data} in ASTC in the data file, {cars} in DXT in the car files";
            }
            finally { Directory.Delete(tmp, true); }
        }

        /// <summary>data.unity3d out of the Brotli-packed "UnityWebData1.0" file: its header has each file's offset, size and name.</summary>
        static byte[] DataArchive(string path)
        {
            using var all = new MemoryStream();
            using (var br = new BrotliStream(File.OpenRead(path), CompressionMode.Decompress)) br.CopyTo(all);
            var b = all.ToArray();
            int end = BitConverter.ToInt32(b, 16);
            for (int p = 20; p < end;)
            {
                int at = BitConverter.ToInt32(b, p), size = BitConverter.ToInt32(b, p + 4), n = BitConverter.ToInt32(b, p + 8);
                if (Encoding.UTF8.GetString(b, p + 12, n) == "data.unity3d") return b.AsSpan(at, size).ToArray();
                p += 12 + n;
            }
            throw new Exception("texture formats: no data.unity3d in " + path);
        }

        static int Count(string archive, string tools, string what, bool astc)
        {
            using (var p = Process.Start(new ProcessStartInfo(Path.Combine(tools, "WebExtract"), $"\"{archive}\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true }))
            {
                p.StandardOutput.ReadToEnd(); p.WaitForExit();
                if (p.ExitCode != 0) throw new Exception("texture formats: WebExtract could not open " + what);
            }
            int n = 0;
            foreach (var f in Directory.GetFiles(archive + "_data", "*", SearchOption.AllDirectories))
                foreach (var (name, format) in Packed(File.ReadAllBytes(f)))
                {
                    if (IsAstc(format) != astc) throw new Exception($"texture formats: {name} in {what} is in format {format}, not {(astc ? "ASTC" : "DXT")}");
                    n++;
                }
            return n;
        }

        static bool IsAstc(int format) => format >= 48 && format <= 59;                                              // TextureFormat.ASTC_4x4 to ASTC_HDR_12x12
        static bool IsDxt(int format) => format == 10 || format == 12 || format >= 24 && format <= 29;               // DXT1, DXT5, BC4 to BC7, the crunched two

        /// <summary>The textures in a file Unity wrote: the name with its length before it, then (after one to three other fields) width, height, bytes, steps left out, format.</summary>
        static IEnumerable<(string name, int format)> Packed(byte[] b)
        {
            int At(int i) => BitConverter.ToInt32(b, i);
            bool Side(int v) => v >= 16 && v <= 8192 && (v & v - 1) == 0;
            for (int i = 0; i + 64 < b.Length; i += 4)
            {
                int n = At(i);
                if (n < 1 || n > 96 || i + 4 + n + 40 > b.Length) continue;
                bool text = true;
                for (int k = 0; k < n && text; k++) text = b[i + 4 + k] >= 32 && b[i + 4 + k] < 127;
                if (!text) continue;
                for (int j = i + 4 + (n + 3 & ~3), o = 0; o < 4; o++, j += 4)
                {
                    int format = At(j + 16);
                    if (!Side(At(j)) || !Side(At(j + 4)) || At(j + 8) <= 0 || At(j + 12) < 0 || At(j + 12) > 8 || !IsAstc(format) && !IsDxt(format)) continue;
                    yield return (Encoding.ASCII.GetString(b, i + 4, n), format);
                    break;
                }
            }
        }
    }
}
