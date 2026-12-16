using System;
using System.IO;
using System.Text;
using Rally.Core;
using Rally.Geo;
using Rally.Roads;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Editor
{
    /// <summary>
    /// <c>-previewSnow</c> (snow audit 2026-12-15, editor only, measuring): "car body below drawn snow surface". Every built Snowbanks mesh is
    /// sampled (every drawn triangle's corners, edge midpoints and centre) with the Rally/Roadside vertex lift at its worst
    /// (full cover × fresh snow 1.35 × lumps 1.25); a sample on a drivable surface (a road's flat band, a junction's surface or a car park, a
    /// deck) whose drawn snow stands 5 cm to 2.5 m over the car's ground there counts (higher: another level over a lower road, counted apart). Snow poles standing more than 10 cm inside a drivable surface count too (R610: their foot at the shoulder's edge).
    /// Writes DIR/snow.txt (counts + worst spots).
    /// </summary>
    public static partial class PreviewShots
    {
        static bool snowSurvey, snowShots;
        const float SnowOverhead = 2.5f, PoleEdge = 0.1f, SnowTol = 0.05f, SnowWorstA = 1.35f, SnowWorstLumps = 1.25f, SnowBankSink = 0.06f;

        static void SnowAudit()
        {
            var roads = (RoadGraph)world.Roads;
            bool Drivable(Utm33 at, float inside = 0f)
            {
                if (roads.Nearest(at, 30, RoadLayer.Ground, out var g) && g.Distance < RoadConstants.FlatHalf(g.Half) - inside) return true;
                if (inside <= 0 ? roads.JunctionSurfaceAt(at, out _, out _) : JunctionAround(at, inside)) return true;
                return roads.BridgeSegmentCount > 0 && roads.Nearest(at, 30, RoadLayer.Deck, out var d) && d.Distance < RoadConstants.DeckHalf(d.Half);
            }
            // On a junction's surface by more than r: the points r away all round are on it too (a pole on the fillet's edge, the shoulder line, is not).
            bool JunctionAround(Utm33 at, float r)
            {
                for (int k = 0; k < 8; k++)
                {
                    double a = k * Math.PI / 4;
                    if (!roads.JunctionSurfaceAt(new Utm33(at.E + r * Math.Cos(a), at.N + r * Math.Sin(a)), out _, out _)) return false;
                }
                return true;
            }
            int samples = 0, under = 0, overhead = 0, poles = 0, poleOn = 0, meshes = 0; float worst = 0; string worstLL = "-";
            var sb = new StringBuilder();
            foreach (var mf in UnityEngine.Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None))
            {
                if (mf.sharedMesh == null) continue;
                var nm = mf.gameObject.name;
                var v = mf.sharedMesh.vertices; var uv = mf.sharedMesh.uv;
                if (nm == "Snow poles")
                {
                    for (int k = 0; k + 19 < v.Length; k += 20) { poles++; var w = mf.transform.TransformPoint(v[k]); var pu = FloatingOrigin.ToUtm(new float2(w.x, w.z)); if (Drivable(pu, PoleEdge)) { poleOn++; var pl = Proj.ToLatLon(pu); string pw = roads.Nearest(pu, 30, RoadLayer.Ground, out var ph) ? FormattableString.Invariant($"road {ph.Id} {roads.KindOf(ph.Id)} d {ph.Distance:0.00} flat {RoadConstants.FlatHalf(ph.Half):0.00}") : "no road"; sb.Append(FormattableString.Invariant($"pole {pl.Lat:0.000000},{pl.Lon:0.000000} {pw} junction {roads.JunctionSurfaceAt(pu, out _, out _)}\n")); } }
                    continue;
                }
                if (nm != "Snowbanks") continue;
                meshes++;
                Vector3 Drawn(int k) { var w = mf.transform.TransformPoint(v[k]); w.y += uv[k].x * (SnowBankSink + uv[k].y * SnowWorstA * SnowWorstLumps); return w; }
                void Sample(Vector3 p)
                {
                    samples++;
                    var at = FloatingOrigin.ToUtm(new float2(p.x, p.z));
                    if (!Drivable(at)) return;
                    world.ReferenceY = p.y + 0.5f;   // the surface the car would stand on there (a deck over the valley, not the valley)
                    float g = world.HeightAt(new float2(p.x, p.z));
                    world.ReferenceY = float.NaN;
                    float h = p.y - g;
                    if (float.IsNaN(g) || h <= SnowTol) return;
                    if (h > SnowOverhead) { overhead++; return; }   // a level above (an embankment over a road): not snow on the car's surface
                    under++;
                    var ll = Proj.ToLatLon(at);
                    if (h > worst) { worst = h; worstLL = FormattableString.Invariant($"{ll.Lat:0.000000},{ll.Lon:0.000000}"); }
                    if (under <= 400)
                    {
                        // why it is drivable: the nearest ground road (id, kind, distance / flat half), a junction surface, a deck
                        string why = roads.Nearest(at, 30, RoadLayer.Ground, out var gh) ? FormattableString.Invariant($"road {gh.Id} {roads.KindOf(gh.Id)} d {gh.Distance:0.00} flat {RoadConstants.FlatHalf(gh.Half):0.00}") : "no road";
                        bool jn = roads.JunctionSurfaceAt(at, out _, out _);
                        sb.Append(FormattableString.Invariant($"under {ll.Lat:0.000000},{ll.Lon:0.000000} snow_above_ground {h:0.00} drawn {p.y:0.00} ground {g:0.00} {why} junction {jn}\n"));
                    }
                }
                // Every drawn triangle: its corners, edge midpoints and centre (rows the layer left without a skin are not drawn).
                var tri = mf.sharedMesh.triangles;
                for (int k = 0; k + 2 < tri.Length; k += 3)
                {
                    Vector3 a = Drawn(tri[k]), b2 = Drawn(tri[k + 1]), c = Drawn(tri[k + 2]);
                    Sample(a); Sample(b2); Sample(c);
                    Sample((a + b2) * 0.5f); Sample((b2 + c) * 0.5f); Sample((a + c) * 0.5f); Sample((a + b2 + c) / 3f);
                }
            }
            string head = FormattableString.Invariant($"# snow audit: bank meshes {meshes}, samples {samples}, car_under_drawn_snow {under}, worst {worst:0.00} m at {worstLL}, more than {SnowOverhead:0.0} m over a lower road (another level, counted apart) {overhead}; snow poles {poles}, on a drivable surface {poleOn}\n");
            Debug.Log("PreviewShots snow: " + head.Trim());
            File.WriteAllText(Path.Combine(outDir, "snow.txt"), head + sb);
        }
    }
}
