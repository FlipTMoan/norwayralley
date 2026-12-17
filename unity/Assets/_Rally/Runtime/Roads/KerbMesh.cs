using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Roads
{
    /// <summary>
    /// Kerbs (kantstein) along town streets (owner 2026-12-17: town and city roads get kerbs, not a gravel shoulder). A street whose style
    /// carries <see cref="RoadMarkings.KerbBit"/> (<see cref="RoadMarkings.IsTownStreet"/>, paved) gets a granite stone <see cref="RoadConstants.KerbWidth"/>
    /// wide and <see cref="RoadConstants.KerbRise"/> high on each side at the carriageway edge; the shoulder band beyond it is drawn as pavement
    /// (Rally/Road). Drawn only: the car's ground stays flush (no collider, no carve change), so a wheel over the kerb does not jolt.
    /// The kerb opens where another surface meets the street (a junction or area polygon, another road's carriageway: side roads,
    /// driveways, car parks) and is left out on bridges, in tunnels and galleries and on samples lying on another road (<see cref="RoadSample.Covered"/>).
    /// One vertex-coloured mesh per tile (the house material, as <see cref="RailMesh"/>), each tile drawing the stretches whose middle lies in its bounds.
    /// </summary>
    public static class KerbMesh
    {
        /// <summary>Kerb stones are drawn in pieces at most this long (m), so an opening at a mouth is no longer than needed.</summary>
        public const double Step = 1.0;
        /// <summary>The kerb's foot goes this far under the drawn surface, so no gap shows where the ribbon dips.</summary>
        public const float Foot = 0.05f;
        static readonly Color32 Top = new Color32(0x9a, 0x98, 0x93, 255), Face = new Color32(0x84, 0x82, 0x7e, 255);

        /// <summary>Whether a point on the kerb line is open: another drawn surface is there (<paramref name="open"/>: a junction or area polygon, another road's carriageway).</summary>
        public delegate bool OpenFn(double2 p, long way);

        /// <summary>The road graph's openings: a junction or area polygon at the point, or another way's carriageway over it.</summary>
        public static bool OpenAt(IRoadQuery roads, IJunctionSurfaces patches, double2 p, long way)
        {
            var u = new Utm33(p.x, p.y);
            if (patches != null && patches.JunctionSurfaceAt(u, out _, out _)) return true;
            return roads != null && roads.Nearest(u, 20, RoadLayer.Ground, out var hit) && hit.Id != way && hit.Distance < hit.Half + RoadConstants.KerbWidth;
        }

        /// <summary>The tile's kerb mesh (vertices local to <paramref name="origin"/>), null without one; <paramref name="metres"/> of kerb drawn.</summary>
        public static Mesh Build(List<RoadPolyline> lines, Utm33 origin, Bounds25833 own, OpenFn open, out float metres)
        {
            metres = 0;
            if (lines == null) return null;
            var b = new BridgeMesh.Buf();
            var o = new double2(origin.E, origin.N);
            foreach (var line in lines)
            {
                if (!Kerbed(line)) continue;
                var s = line.Samples; float half = line.Lanes.Half, flat = RoadConstants.FlatHalf(half);
                for (int i = 0; i + 1 < s.Count; i++)
                {
                    RoadSample sa = s[i], sc = s[i + 1];
                    if (Skip(sa) || Skip(sc)) continue;
                    double2 t = sc.P - sa.P; double len = math.length(t);
                    if (len < 1e-3) continue;
                    t /= len; var n = new double2(-t.y, t.x);
                    int pieces = (int)math.ceil(len / Step);
                    for (int k = 0; k < pieces; k++)
                    {
                        double f0 = k / (double)pieces, f1 = (k + 1) / (double)pieces;
                        double2 a = math.lerp(sa.P, sc.P, f0), c = math.lerp(sa.P, sc.P, f1);
                        if (!RibbonMesh.Owns(own, (a + c) * 0.5)) continue;
                        float ya = math.lerp(sa.RoadY, sc.RoadY, (float)f0), yc = math.lerp(sa.RoadY, sc.RoadY, (float)f1);
                        float ba = math.lerp(sa.Bank, sc.Bank, (float)f0), bc = math.lerp(sa.Bank, sc.Bank, (float)f1);
                        for (int side = -1; side <= 1; side += 2)
                        {
                            double inner = side * half, outer = side * (half + RoadConstants.KerbWidth);
                            if (open != null && open((a + c) * 0.5 + n * (inner + outer) * 0.5, line.Id)) continue;
                            float Y(float y, float bank, double off) => y + RoadConstants.RoadLift + RoadConstants.BankHeight(bank, (float)off, flat) + RoadConstants.SurfaceLift((float)math.abs(off), half);
                            float yai = Y(ya, ba, inner), yci = Y(yc, bc, inner), yao = Y(ya, ba, outer), yco = Y(yc, bc, outer);
                            float rise = RoadConstants.KerbRise;
                            float topA = yai + rise, topC = yci + rise;
                            double2 la = a - o, lc = c - o;
                            Strip(b, la, lc, n, inner, outer, topA, topC);
                            Wall(b, la, lc, n, inner, yai - Foot, yci - Foot, topA, topC, -side);
                            Wall(b, la, lc, n, outer, yao - Foot, yco - Foot, topA, topC, side);
                            metres += (float)(len / pieces);
                        }
                    }
                }
            }
            metres *= 0.5f;   // both sides counted: metres of street kerbed
            return b.V.Count == 0 ? null : BridgeMesh.ToMesh(b, null, "Kerbs");
        }

        /// <summary>A run drawn with kerbs: a paved town street (<see cref="RoadMarkings.KerbBit"/>).</summary>
        public static bool Kerbed(RoadPolyline line) => line != null && line.Paved && (line.Style & RoadMarkings.KerbBit) != 0 && line.Samples != null && line.Samples.Count >= 2;

        static bool Skip(RoadSample s) => s.Bridge || s.Tunnel || s.Gallery || s.Covered;

        static void Strip(BridgeMesh.Buf b, double2 a, double2 c, double2 n, double from, double to, float ya, float yc)
        {
            float3 P(double2 p, double off, float y) { var q = p + n * off; return new float3((float)q.x, y, (float)q.y); }
            b.Quad(P(a, from, ya), P(c, from, yc), P(c, to, yc), P(a, to, ya), new float3(0, 1, 0), Top);
        }

        static void Wall(BridgeMesh.Buf b, double2 a, double2 c, double2 n, double off, float ya0, float yc0, float ya1, float yc1, int facing)
        {
            var qa = a + n * off; var qc = c + n * off;
            b.Quad(new float3((float)qa.x, ya0, (float)qa.y), new float3((float)qc.x, yc0, (float)qc.y), new float3((float)qc.x, yc1, (float)qc.y),
                new float3((float)qa.x, ya1, (float)qa.y), new float3((float)(n.x * facing), 0, (float)(n.y * facing)), Face);
        }
    }
}
