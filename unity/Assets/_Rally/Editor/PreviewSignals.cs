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
                    // beside two different roads (a slip lane by its main road): each street's own light, not a duplicate (2026-12-18)
                    if (world.Roads.Nearest(pa.Position, SignalPlacement.SearchRadius, RoadLayer.Ground, out var ra) && world.Roads.Nearest(pb.Position, SignalPlacement.SearchRadius, RoadLayer.Ground, out var rb) && ra.Id != rb.Id) continue;
                    dups++;
                    sb.Append(FormattableString.Invariant($"near_dup {LL(pa.Position)} {d:0.0} m plants {poles[a].plant.Id}/{poles[b].plant.Id} poles {pa.Id}/{pb.Id}{(pa.Synthesized || pb.Synthesized ? " made-up" : "")}\n"));
                }
            // By approach (owner 2026-12-16, "traffic lights along each incoming street"): every incoming street of a junction plant
            // (SignalPlacement.Approaches) has a vehicle head facing it on its right (or, wide one-way, its left); every vehicle pole
            // stands on an approach; a vehicle pole beside an approach's stop line on its left (not wide) is on the wrong side.
            int apps = 0, underground = 0, onDeck = 0, noRoom = 0, noSignal = 0, offApproach = 0, wrongSide = 0, farSide = 0;
            if (world.Signals != null && world.Roads != null)
                foreach (var plant in world.Signals.AllPlants)
                {
                    if (plant.Kind != PlantKind.Cycle || plant.Use == "Gangfelt") continue;
                    var list = SignalPlacement.Approaches(plant.Centre, world.Roads);
                    if (list.Count < 3) continue;   // a junction: three or more incoming streets (SignalPlacement.PerApproach)
                    foreach (var a in list)
                    {
                        apps++;
                        bool has = false;
                        foreach (var (_, pole) in poles)   // any plant's pole: the cross-plant merge may leave the approach to a neighbour's
                        {
                            var q = new double2(pole.Position.E, pole.Position.N);
                            bool at = SignalPlacement.OnRight(a, q) || a.Wide && math.distance(q, a.Stop) <= SignalPlacement.OnApproach;
                            if (at && pole.Heads.Exists(h => Vehicle(h.Kind) && math.dot(math.normalizesafe(h.Facing), -a.Dir) > 0.94)) { has = true; break; }
                        }
                        // a junction under the ground (a tunnel interchange): no pole can stand at its stop line
                        if (!has && world.TunnelAt(FloatingOrigin.ToWorldXZ(new Utm33(a.Stop.x, a.Stop.y)), out _)) { underground++; continue; }
                        // a stop line on a bridge deck: no pole stands beside it on the ground
                        if (!has && world.Roads.Nearest(new Utm33(a.Stop.x, a.Stop.y), 3, RoadLayer.Deck, out _)) { onDeck++; continue; }
                        // no room: another road's band covers the pole spot (a slip road or the other carriageway right beside it)
                        if (!has && world.Roads.Nearest(new Utm33(a.Pole.x, a.Pole.y), 25, RoadLayer.Ground, out var nr) && nr.Id != a.Way && nr.Distance < RoadConstants.FlatHalf(nr.Half) + SignalPlacement.Clear)
                        { noRoom++; sb.Append(FormattableString.Invariant($"no_room {LL(new Utm33(a.Stop.x, a.Stop.y))} plant {plant.Id} way {a.Way}: pole spot on way {nr.Id}\n")); continue; }
                        if (!has)
                        {
                            noSignal++;
                            string why = world.Roads.Nearest(new Utm33(a.Pole.x, a.Pole.y), 25, RoadLayer.Ground, out var ph) ? FormattableString.Invariant($"pole spot {ph.Distance:0.0} m from way {ph.Id} (half {ph.Half:0.0})") : "no road";
                            sb.Append(FormattableString.Invariant($"no_signal {LL(new Utm33(a.Stop.x, a.Stop.y))} plant {plant.Id} way {a.Way} half {a.Half:0.0} wide {a.Wide}; {why}\n"));
                        }
                    }
                    foreach (var pole in plant.Poles)
                    {
                        if (!pole.Heads.Exists(h => Vehicle(h.Kind))) continue;
                        var q = new double2(pole.Position.E, pole.Position.N);
                        bool on = false, wrong = false;
                        foreach (var a in list)
                        {
                            if (SignalPlacement.OnRight(a, q) || a.Wide && math.distance(q, a.Stop) <= SignalPlacement.OnApproach) on = true;
                            else if (math.distance(q, a.Stop) <= SignalPlacement.OnApproach) wrong = true;
                        }
                        if (on) continue;
                        // NVDB's far-side signal of an approach, across the junction on its right, facing it (owner 2026-12-17)
                        if (list.Exists(a => SignalPlacement.FarSide(a, plant.Centre, q) && pole.Heads.Exists(h => Vehicle(h.Kind) && math.dot(math.normalizesafe(h.Facing), -a.Dir) > 0.94))) { farSide++; continue; }
                        if (wrong) { wrongSide++; sb.Append($"wrong_side {LL(pole.Position)} plant {plant.Id} pole {pole.Id}\n"); }
                        else { offApproach++; sb.Append($"off_approach {LL(pole.Position)} plant {plant.Id} pole {pole.Id}\n"); }
                    }
                }
            perPlant.Sort((x, y) => y.heads.CompareTo(x.heads));
            var top = new StringBuilder();
            for (int i = 0; i < perPlant.Count && i < 10; i++) top.Append(perPlant[i].line).Append('\n');
            string head = $"# signal audit: plants {plants}, poles {poles.Count}, heads {heads}; most vehicle heads on one pole {maxHeads} at {maxAt}; crowded poles (> {MaxPoleHeads} vehicle heads) {crowded}; repeated heads {repeated}; near-duplicate poles (< {DupRadius} m, same side, same approach) {dups}; approaches {apps}, with no signal {noSignal} (+ {underground} with the stop line in a tunnel, {onDeck} on a bridge, {noRoom} without room beside another road); vehicle poles on no approach {offApproach}, on the wrong side {wrongSide}; far-side poles {farSide}\n";
            Debug.Log("PreviewShots signals: " + head.Trim());
            File.WriteAllText(Path.Combine(outDir, "signals.txt"), head + "## most heads\n" + top + "## hits\n" + sb);
        }
    }
}
