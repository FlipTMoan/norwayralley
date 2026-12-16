using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Rally.Core;
using Rally.Geo;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Editor
{
    /// <summary>
    /// <c>-previewSignals</c> (owner report 2026-12-16, Smestad, Oslo: "the traffic lights have 9 copies next to each other"; editor
    /// only, measuring): every traffic-signal plant of the loaded tiles once the overlays are in. Counts plants, poles and heads;
    /// poles with more than <see cref="MaxPoleHeads"/> vehicle heads (crowded); a head repeated on its pole (same
    /// kind and facing); and near-duplicate poles: two poles of any plants within <see cref="DupRadius"/> m on the same side of the
    /// road with a vehicle head facing the same approach. Real pairs (either side of a road, a pedestrian pole) do not count.
    /// Writes DIR/signals.txt (counts, the plants with most heads, every hit).
    /// </summary>
    public static partial class PreviewShots
    {
        static bool signalSurvey;
        const double DupRadius = 8;
        const int MaxPoleHeads = 4;   // SignalPlacement.MaxPoleHeads (a local copy so the survey also builds on the code before it)

        static bool Vehicle(SignalHeadKind k) => k == SignalHeadKind.Main || k >= SignalHeadKind.ArrowLeft && k <= SignalHeadKind.ArrowRight;

        static string LL(Utm33 p) { var ll = Proj.ToLatLon(p); return FormattableString.Invariant($"{ll.Lat:0.00000},{ll.Lon:0.00000}"); }

        static void SignalAudit()
        {
            var sb = new StringBuilder();
            var poles = new List<(TrafficPlant plant, SignalPole pole)>();
            int plants = 0, heads = 0, crowded = 0, repeated = 0, maxHeads = 0, dups = 0; string maxAt = "-";
            var perPlant = new List<(int heads, string line)>();
            if (world.Signals != null)
                foreach (var plant in world.Signals.AllPlants)
                {
                    plants++;
                    int ph = 0;
                    foreach (var pole in plant.Poles)
                    {
                        poles.Add((plant, pole));
                        int v = 0;
                        for (int i = 0; i < pole.Heads.Count; i++)
                        {
                            var h = pole.Heads[i];
                            heads++; ph++;
                            if (Vehicle(h.Kind)) v++;
                            for (int j = 0; j < i; j++)
                                if (pole.Heads[j].Kind == h.Kind && math.dot(math.normalizesafe(pole.Heads[j].Facing), math.normalizesafe(h.Facing)) > 0.99)
                                { repeated++; sb.Append($"repeated {LL(pole.Position)} plant {plant.Id} pole {pole.Id} {h.Kind}\n"); break; }
                        }
                        if (v > maxHeads) { maxHeads = v; maxAt = LL(pole.Position); }
                        if (v > MaxPoleHeads) { crowded++; sb.Append($"crowded {LL(pole.Position)} plant {plant.Id} pole {pole.Id} vehicle heads {v}\n"); }
                    }
                    perPlant.Add((ph, $"plant {plant.Id} {plant.Use ?? "-"} at {LL(new Utm33(plant.Centre.x, plant.Centre.y))}: {plant.Poles.Count} poles, {ph} heads"));
                }
            for (int a = 0; a < poles.Count; a++)
                for (int b = a + 1; b < poles.Count; b++)
                {
                    var pa = poles[a].pole; var pb = poles[b].pole;
                    double d = math.distance(new double2(pa.Position.E, pa.Position.N), new double2(pb.Position.E, pb.Position.N));
                    if (d > DupRadius || math.dot(pa.ToRoad, pb.ToRoad) <= 0) continue;   // either side of a road: a real pair
                    bool same = false;
                    foreach (var ha in pa.Heads) if (Vehicle(ha.Kind)) foreach (var hb in pb.Heads)
                        if (Vehicle(hb.Kind) && math.dot(math.normalizesafe(ha.Facing), math.normalizesafe(hb.Facing)) > 0.94) same = true;
                    if (!same) continue;
                    dups++;
                    sb.Append(FormattableString.Invariant($"near_dup {LL(pa.Position)} {d:0.0} m plants {poles[a].plant.Id}/{poles[b].plant.Id} poles {pa.Id}/{pb.Id}{(pa.Synthesized || pb.Synthesized ? " made-up" : "")}\n"));
                }
            perPlant.Sort((x, y) => y.heads.CompareTo(x.heads));
            var top = new StringBuilder();
            for (int i = 0; i < perPlant.Count && i < 10; i++) top.Append(perPlant[i].line).Append('\n');
            string head = $"# signal audit: plants {plants}, poles {poles.Count}, heads {heads}; most vehicle heads on one pole {maxHeads} at {maxAt}; crowded poles (> {MaxPoleHeads} vehicle heads) {crowded}; repeated heads {repeated}; near-duplicate poles (< {DupRadius} m, same side, same approach) {dups}\n";
            Debug.Log("PreviewShots signals: " + head.Trim());
            File.WriteAllText(Path.Combine(outDir, "signals.txt"), head + "## most heads\n" + top + "## hits\n" + sb);
        }
    }
}
