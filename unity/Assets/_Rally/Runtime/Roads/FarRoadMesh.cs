using System.Collections;
using System.Collections.Generic;
using Rally.Core;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.Roads
{
    /// <summary>
    /// A far tile's roads on phones (2026-12-28, tasks/plan_20261130_baked_tracks.md (d)): each run a flat strip between its two edges, with every point its line needs, in the road's own material, so asphalt,
    /// centre line, rain and snow are the full road's. No shoulders, kerbs, junction corners or car parks: from 400 m off they are a pixel or two. The full surface (<see cref="RibbonMesh"/>) takes its
    /// place before the car comes near. The car's ground is the road data, as for the full one.
    /// </summary>
    public static class FarRoadMesh
    {
        /// <summary>A strip leaves its line by at most this, across and up (m), and has a point at least this often.</summary>
        const float Across = 0.25f, Up = 0.15f, MaxStep = 60f;
        const int RunsPerStep = 64;

        /// <summary>The strips of <paramref name="lines"/> this tile owns, relative to <paramref name="origin"/>; null: no road.</summary>
        public static IEnumerator BuildSteps(List<RoadPolyline> lines, Utm33 origin, Bounds25833 own, System.Action<Mesh> done)
        {
            var v = new ChunkList<Vertex>(); var tarmac = new ChunkList<int>(); var gravel = new ChunkList<int>(); var keep = new List<int>();
            int run = 0;
            foreach (var line in lines)
            {
                if (++run % RunsPerStep == 0) yield return null;
                var s = line.Samples; if (s == null || s.Count < 2) continue;
                float half = line.Lanes.Half, along = RibbonMesh.AlongScale(line.WayLength) / 4f; int kmh = line.Kmh > 0 ? line.Kmh : RoadMarkings.DefaultKmh(line.Kind);
                float code = half + 16 * (RoadMarkings.RibbonCode(RoadMarkings.Centre(kmh, false, line.Oneway != 0 || line.Roundabout), RoadMarkings.Wide(kmh, half)) | line.Style);
                var idx = line.Paved ? tarmac : gravel; int last = -1;
                Points(s, keep);
                for (int k = 0; k + 1 < keep.Count; k++)
                {
                    int i = keep[k], j = keep[k + 1];
                    // Where the run goes into the ground nothing is drawn; the tile that has the piece's middle draws it.
                    if (s[i].Covered && s[j].Covered || s[i].Tunnel && s[j].Tunnel || !RibbonMesh.Owns(own, (s[i].P + s[j].P) / 2)) { last = -1; continue; }
                    if (last < 0) last = Row(i);
                    int b = Row(j);
                    idx.Add(last); idx.Add(last + 1); idx.Add(b); idx.Add(last + 1); idx.Add(b + 1); idx.Add(b); last = b;
                }
                int Row(int i)
                {
                    double2 d = s[math.min(i + 1, s.Count - 1)].P - s[math.max(i - 1, 0)].P; var n = new double2(-d.y, d.x) / math.max(math.length(d), 1e-6) * half;
                    float y = s[i].RoadY + RoadConstants.RoadLift + RoadConstants.SurfaceLift(0, half); int at = v.Count;
                    for (int side = -1; side <= 1; side += 2)
                    {
                        var p = s[i].P + n * side - new double2(origin.E, origin.N);
                        v.Add(new Vertex { Pos = new float3((float)p.x, y, (float)p.y), Normal = new float3(0, 1, 0), Uv = new float2(side < 0 ? 0 : 1, s[i].S * along), Uv1 = new float2(code, 0), Uv2 = RibbonMesh.NoMouth });
                    }
                    return at;
                }
            }
            if (v.Count == 0) { done(null); yield break; }
            yield return null;
            var mesh = new Mesh { name = "FarRoadMesh", indexFormat = v.Count > ushort.MaxValue ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertexBufferParams(v.Count,
                new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3), new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.Float32, 3),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2), new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.Float32, 2),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord2, VertexAttributeFormat.Float32, 2), new VertexAttributeDescriptor(VertexAttribute.TexCoord3, VertexAttributeFormat.Float32, 2));
            using (var a = v.ToNative()) mesh.SetVertexBufferData(a, 0, 0, a.Length);
            mesh.subMeshCount = 2;
            using (var a = tarmac.ToNative()) mesh.SetIndices(a, MeshTopology.Triangles, 0, false);
            using (var a = gravel.ToNative()) mesh.SetIndices(a, MeshTopology.Triangles, 1, false);
            mesh.RecalculateBounds();
            v.Free(); tarmac.Free(); gravel.Free();
            if (!Application.isEditor) mesh.UploadMeshData(true);
            done(mesh);
        }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        struct Vertex { public float3 Pos, Normal; public float2 Uv, Uv1, Uv2, Uv3; }

        /// <summary>The points of a run its strip needs: its ends, where it starts and stops being drawn, on a bridge every one, and else so that the line between two leaves the road by little.</summary>
        public static void Points(List<RoadSample> s, List<int> keep)
        {
            keep.Clear();
            for (int i = 0; i < s.Count;)
            {
                keep.Add(i);
                if (i == s.Count - 1) break;
                int j = i + 1;
                while (j + 1 < s.Count && s[j + 1].S - s[i].S <= MaxStep && Plain(s, j) && Straight(s, i, j + 1)) j++;
                i = j;
            }
        }

        static bool Plain(List<RoadSample> s, int j) => !s[j].Bridge && !s[j].Portal && s[j].Covered == s[j - 1].Covered && s[j].Covered == s[j + 1].Covered && s[j].Tunnel == s[j - 1].Tunnel && s[j].Tunnel == s[j + 1].Tunnel;

        static bool Straight(List<RoadSample> s, int a, int b)
        {
            double2 d = s[b].P - s[a].P; double l = math.length(d); if (l < 1e-3) return true;
            for (int k = a + 1; k < b; k++)
            {
                double2 q = s[k].P - s[a].P; double t = math.saturate(math.dot(q, d) / (l * l));
                if (math.abs(q.x * d.y - q.y * d.x) / l > Across || math.abs(math.lerp(s[a].RoadY, s[b].RoadY, (float)t) - s[k].RoadY) > Up) return false;
            }
            return true;
        }
    }
}
