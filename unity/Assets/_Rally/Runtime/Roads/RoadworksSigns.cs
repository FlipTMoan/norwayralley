using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;
using Rally.World;
using Unity.Mathematics;

namespace Rally.Roads
{
    /// <summary>
    /// The signs of a roadworks site as posts of the game's own sign layer, after N301 plan 2.03: for each way 110 "Vegarbeid" over 132
    /// "Trafikklyssignal" with the distance, the lowered 362 on both sides, 560 "Ved rødt lys stopp her" by the stop line, and past the other
    /// stop line the end: 364 where the general 80 or 50 goes on, else the road's own 362. No 106: the plan with lights has none.
    /// </summary>
    public static class RoadworksSigns
    {
        /// <summary>The posts by 256 m map square (the sign layer's tile keys; its real signs come by coarse tile, so the keys never meet).</summary>
        public static Dictionary<TileKey, List<SignPost>> Posts(RoadworksSite s, IRoadQuery roads)
        {
            var all = new Dictionary<TileKey, List<SignPost>>();
            long id = -(s.Id & 0xFFFFFFFFFFL) * 32;
            float verge = s.OuterEdge + (float)SignPlacement.PostSetback;
            SignPlate P(string code) => new SignPlate { Id = --id, Number = code, Code = code };
            PostPlate Yellow(string code, string text = null) { var p = P(code); p.Text = text; return new PostPlate { Plate = p, Design = SignCatalog.Temporary(SignCatalog.For(p)) }; }
            void Post(float at, float lat, int way, params PostPlate[] plates)
            {
                if (!Spot(s, roads, ref at, lat, out var p)) return;
                var t = s.Tangent(at);
                var post = new SignPost { Id = --id, Position = new Utm33(p.x, p.y), RoadTangent = t, Level = s.RoadY(at) };
                foreach (var plate in plates) { var q = plate; q.Face = -t * way; q.Plate.Position = post.Position; post.Plates.Add(q); }
                var key = TileKey.At(TileKind.Fine, post.Position);
                if (!all.TryGetValue(key, out var list)) all[key] = list = new List<SignPost>();
                list.Add(post);
            }
            for (int way = 1; way >= -1; way -= 2)
            {
                float zero = way > 0 ? 0f : s.Length, limit = way > 0 ? RoadworksSite.LimitAtA : RoadworksSite.LimitAtB;
                float On(float m) => zero - way * m;   // m before the works for this way
                Post(On(RoadworksSite.WarnAt), way * verge, way, Yellow("110"), Yellow("132"), Yellow("802", "200 m"));
                var kmh = "362." + s.Kmh;
                Post(On(limit), way * verge, way, Yellow(kmh));
                Post(On(limit), -way * verge, way, Yellow(kmh));
                Post((way > 0 ? s.LineA : s.LineB) - way * 2f, way * (verge + 0.8f), way, new PostPlate { Plate = P("560.615"), Design = SignCatalog.StopHere() });
                var end = P(s.PostedKmh == 80 || s.PostedKmh == 50 ? "364." + s.Kmh : "362." + s.PostedKmh);
                Post(way > 0 ? s.EndA : s.EndB, way * verge, way, new PostPlate { Plate = end, Design = SignCatalog.For(end) });
            }
            return all;
        }

        /// <summary>A place on the verge near <paramref name="at"/> that is on no road and beside no bridge or tunnel; false when there is none.</summary>
        static bool Spot(RoadworksSite s, IRoadQuery roads, ref float at, float lat, out double2 p)
        {
            foreach (float d in new[] { 0f, 6f, -6f, 12f, -12f, 20f, -20f })
            {
                float x = at + d;
                p = s.At(x, lat);
                if (x < s.From || x > s.To) continue;
                if (roads != null)
                {
                    var c = s.At(x, 0f);
                    if (!roads.Nearest(new Utm33(c.x, c.y), 6, RoadLayer.Any, out var on) || on.Bridge || on.Tunnel) continue;
                    if (on.Flat > s.OuterEdge) p = s.At(x, lat + math.sign(lat) * (on.Flat - s.OuterEdge));   // the road is wider up here
                    if (roads.Nearest(new Utm33(p.x, p.y), 15, RoadLayer.Any, out var near) && near.Distance < near.Flat + 0.3) continue;
                }
                at = x;
                return true;
            }
            p = default;
            return false;
        }
    }
}
