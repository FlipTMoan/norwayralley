using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Rally.Core;
using Rally.Geo;
using Rally.Roads;
using Rally.World;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Editor
{
    /// <summary>
    /// Solids on drivable surface (audit 2026-12-14, editor only, measuring; <c>-previewSolids [R]</c>, default 1000 m, or with <c>-previewTunnels</c> / <c>-previewAll</c>): every drawn solid
    /// (pylons, bridge piers / abutments, lamps, signal and sign posts, speed cameras, flagpoles, houses, scenery props) that stands
    /// on a road's flat band (carriageway + shoulder, where TileWorld.CarMayDrive says yes) within R m of the car. A temporary
    /// MeshCollider is put on each drawn mesh of those kinds, a 0.35 m sphere is swept down from 3 m to 0.15 m over the car's ground
    /// at every 1 m × 0.7 m sample of every ground / deck piece; trees from the tree index. Writes DIR/solids.txt (one line per
    /// object hit, worst first) and adds pose shots.
    /// </summary>
    public static partial class PreviewShots
    {
        static readonly string[] SolidKinds = { "Power", "Bridges", "Lamps", "Lights", "Signals", "Signs", "SpeedCamera", "Flagpoles", "Buildings", "StaveChurch", "Garden spruces", "props" };
        static readonly string[] NotSolid = { "Ribbon", "Verge", "Tunnels", "Water", "Light pools", "Splat", "Stain", "Tracks", "wires", "shore", "reeds", "Lakes", "Rivers", "Sea", "Finish", "Road arrow", "Planes", "Stars", "Blood", "TreeColliders", "PropColliders", "Solid" };

        static string KindOf(Transform t)
        {
            for (var x = t; x != null; x = x.parent)
            {
                foreach (var n in NotSolid) if (x.name.Contains(n)) return null;
                foreach (var k in SolidKinds) if (x.name.StartsWith(k) || x.name == k) return k == "Lights" ? "Lamps" : k == "props" ? "Scenery props" : k;
            }
            return null;
        }

        static List<(double score, string spec)> SolidAudit(double R)
        {
            var poses = new List<(double, string)>();
            var car = FloatingOrigin.ToUtm(((float3)UnityEngine.Object.FindAnyObjectByType<Rally.Vehicle.CarController>().transform.position).xz);
            var c2 = new double2(car.E, car.N);
            // Temporary colliders on the drawn meshes of the solid kinds.
            var added = new Dictionary<Collider, string>();
            foreach (var mf in UnityEngine.Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None))
            {
                if (mf.sharedMesh == null || !mf.gameObject.activeInHierarchy) continue;
                var r = mf.GetComponent<MeshRenderer>(); if (r == null || !r.enabled) continue;
                string kind = KindOf(mf.transform);
                if (kind == null) continue;
                var b = r.bounds; var bc = FloatingOrigin.ToUtm(new float2(b.center.x, b.center.z));
                if (math.distance(new double2(bc.E, bc.N), c2) > R + b.extents.magnitude) continue;
                try { var mc = mf.gameObject.AddComponent<MeshCollider>(); mc.sharedMesh = mf.sharedMesh; added[mc] = kind; }
                catch (Exception e) { Debug.Log($"PreviewShots solids: no collider for {mf.name}: {e.Message}"); }
            }
            Physics.SyncTransforms();
            var pieces = new List<NetPiece>();
            foreach (var rk in RegionKey.Touching(car.E - R, car.N - R, car.E + R, car.N + R))
            {
                var net = ((RoadGraph)world.Roads).NetworkOf(rk);
                if (net == null) continue;
                foreach (var pc in net.Pieces) if (pc.Tunnel != TunnelKind.Tube && pc.Heights != null && pc.Max.x >= car.E - R && pc.Min.x <= car.E + R && pc.Max.y >= car.N - R && pc.Min.y <= car.N + R) pieces.Add(pc);
            }
            string Tag(NetPiece pc, string k) => pc.Raw?.Tags != null && pc.Raw.Tags.TryGetValue(k, out var v) ? v : "-";
            // object (collider, 5 m cell) → worst hit
            var hits = new Dictionary<(Collider, long, long), (string kind, double2 p, float up, float lat, float half, NetPiece pc, int i, bool deck, int n)>();
            long samples = 0;
            foreach (var pc in pieces)
            {
                // A town street (owner 2026-12-17): its carriageway and kerb; the pavement beyond is where houses, posts and lights may stand.
                float half = RoadMarkings.IsTownStreet(pc.Raw?.Tags) ? RoadConstants.StreetHalf(pc.Spec.Half) : RoadConstants.FlatHalf(pc.Spec.Half);
                for (int i = 0; i + 1 < pc.Points.Count; i++)
                {
                    double2 a = pc.Points[i], bpt = pc.Points[i + 1];
                    double len = math.distance(a, bpt); if (len < 1e-3) continue;
                    double2 t = (bpt - a) / len, nrm = new double2(-t.y, t.x);
                    for (double s = 0; s < len; s += 1.0)
                    {
                        var c = a + t * s; double h = math.lerp(pc.Heights[i], pc.Heights[i + 1], s / len);
                        if (math.distance(c, c2) > R) continue;
                        for (float l = -half; l <= half + 1e-3f; l += 0.7f)
                        {
                            var p = c + nrm * l;
                            var xz = FloatingOrigin.ToWorldXZ(new Utm33(p.x, p.y));
                            if (!world.CarMayDrive(xz)) continue;
                            world.ReferenceY = (float)h + 0.5f; float y = world.HeightAt(xz); world.ReferenceY = float.NaN;
                            samples++;
                            foreach (var hit in Physics.SphereCastAll(new Vector3(xz.x, y + 3f, xz.y), 0.35f, Vector3.down, 3f - 0.35f - 0.15f))
                            {
                                if (!added.TryGetValue(hit.collider, out var kind)) continue;
                                if (hit.distance == 0 && hit.point == Vector3.zero) continue;   // started inside: counted by its neighbours
                                float up = hit.point.y - y;
                                var key = (hit.collider, (long)math.floor(p.x / 5), (long)math.floor(p.y / 5));
                                if (!hits.TryGetValue(key, out var old)) hits[key] = (kind, p, up, l, half, pc, i, pc.Bridge[i], 1);
                                else hits[key] = (old.kind, old.p, math.min(old.up, up), old.lat, old.half, old.pc, old.i, old.deck, old.n + 1);
                            }
                        }
                    }
                }
            }
            // Trees: a trunk on a road's flat band.
            var trees = new NativeList<TreeHit>(65536, Allocator.Temp);
            world.Trees.Query(FloatingOrigin.ToWorldXZ(car), (float)R, trees);
            var treeRows = new List<string>(); int treeOn = 0;
            foreach (var th in trees)
            {
                var xz = FloatingOrigin.ToWorldXZ(new Utm33(th.Position.x, th.Position.y));
                if (!world.CarMayDrive(xz)) continue;
                treeOn++;
                if (treeRows.Count < 200) treeRows.Add(FormattableString.Invariant($"tree {LL(th.Position)} h {th.Height:0.0} r {th.Radius:0.00}"));
            }
            trees.Dispose();
            // Merge cells of one object within 5 m: count objects, not cells.
            var rows = new List<(string kind, string line, double score, double2 p)>();
            var perKind = new Dictionary<string, int>();
            var done = new List<(Collider c, double2 p)>();
            var list = new List<KeyValuePair<(Collider, long, long), (string kind, double2 p, float up, float lat, float half, NetPiece pc, int i, bool deck, int n)>>(hits);
            list.Sort((x, y) => y.Value.n.CompareTo(x.Value.n));
            foreach (var kv in list)
            {
                var v = kv.Value; var col = kv.Key.Item1;
                bool dup = false;
                foreach (var d in done) if (d.c == col && math.distance(d.p, v.p) < 8) { dup = true; break; }
                if (dup) continue;
                done.Add((col, v.p));
                string kind = v.kind + (v.up > 2.2f ? " (overhead < 2.2 m)" : "");
                perKind[kind] = perKind.TryGetValue(kind, out var k0) ? k0 + 1 : 1;
                double dc = math.distance(v.p, c2);
                rows.Add((kind, FormattableString.Invariant($"{kind,-26} {LL(v.p)} dist {dc:0} way {v.pc.Way} {Tag(v.pc, "highway")} {(v.deck ? "deck" : "ground")} lateral {v.lat:0.0} of ±{v.half:0.0} up {v.up:0.00} samples {v.n} obj {col.gameObject.name}"), v.n * (v.up > 2.2f ? 0.3 : 1), v.p));
            }
            rows.Sort((x, y) => y.score.CompareTo(x.score));
            var sb = new StringBuilder(FormattableString.Invariant($"# solids on drivable surface within {R:0} m of {LL(c2)}: {samples} drivable samples, {added.Count} meshes with temporary colliders, {pieces.Count} pieces\n"));
            foreach (var kv in perKind) sb.Append($"# count {kv.Key}: {kv.Value}\n");
            sb.Append($"# count trees (trunk where CarMayDrive): {treeOn}\n");
            foreach (var r in rows) sb.Append(r.line).Append('\n');
            foreach (var t in treeRows) sb.Append(t).Append('\n');
            File.WriteAllText(Path.Combine(outDir, "solids.txt"), sb.ToString());
            Debug.Log($"PreviewShots solids: {rows.Count} objects on drivable surface, {treeOn} trees, {samples} samples");
            for (int k = 0; k < rows.Count && k < 6; k++)
            {
                var p = rows[k].p; var ll = LL(p);
                if (math.distance(p, c2) < 900) poses.Add((150 - k, $"solid_{k}|{LL(p + new double2(18, 12))},4|{ll},1.5"));
            }
            foreach (var mc in added.Keys) if (mc != null) UnityEngine.Object.DestroyImmediate(mc);
            Physics.SyncTransforms();
            return poses;
        }
    }
}
