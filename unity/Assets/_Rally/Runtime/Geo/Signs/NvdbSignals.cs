using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Rally.Core;

namespace Rally.Geo
{
    /// <summary>
    /// Traffic signals from NVDB: 89 Signalanlegg (the plant), 90 Signalpunkt (the pole, with its position) and 91 Signalhode
    /// (the heads on it, sharing the pole's position). The plant names its points (relasjoner.barn), each head its point
    /// (relasjoner.foreldre). NVDB has no signal timing: the game simulates it (Rally.World.SignalCycle).
    /// </summary>
    public sealed partial class NvdbSource : ISignalSource
    {
        /// <summary>Signalanlegg: Bruksområde, Navn; Signalpunkt: Oppsettingsutstyr; Signalhode: Type, Antall lamper (datakatalog, checked 2026-11-23).</summary>
        public const int TypeSignalPlant = 89, PropPlantUse = 1273, PropPlantName = 7570;
        public const int TypeSignalPoint = 90, PropPointMount = 1875;
        public const int TypeSignalHead = 91, PropHeadType = 1147, PropHeadLamps = 1958;
        public const string SignalInclude = "geometri,egenskaper,relasjoner";

        /// <summary>
        /// The signal plants, points and heads in the bounds, through the GeoCache like the signs; unreachable NVDB yields null
        /// (asked again later), never an error.
        /// </summary>
        public async Task<SignalSet> FetchSignals(Bounds25833 bounds, CancellationToken ct)
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeoutMs);
            try
            {
                var tally = new BundleSource.Tally();
                var plants = FetchObjects(TypeSignalPlant, bounds, cts.Token, SignalInclude, tally);
                var points = FetchObjects(TypeSignalPoint, bounds, cts.Token, SignalInclude, tally);
                var heads = FetchObjects(TypeSignalHead, bounds, cts.Token, SignalInclude, tally);
                var set = BuildSignals(await plants, await points, await heads);
                tally.Log("signals", bounds);
                return set;
            }
            catch (Exception e) when (!ct.IsCancellationRequested)
            {
                RallyLog.Warn($"overlay: traffic signals unavailable: {e.Message}");
                return null;
            }
        }

        /// <summary>The three object lists → one set: heads onto their points, points onto their plants (either side of the relation).</summary>
        public static SignalSet BuildSignals(List<Dictionary<string, object>> plants, List<Dictionary<string, object>> points, List<Dictionary<string, object>> heads)
        {
            var set = new SignalSet();
            var byId = new Dictionary<long, SignalPoint>(LongKeys.Comparer);
            foreach (var o in points) { var p = ParseSignalPoint(o); if (p != null && !byId.ContainsKey(p.Id)) { byId[p.Id] = p; set.Points.Add(p); } }
            foreach (var o in heads)
            {
                var h = ParseSignalHead(o);
                if (h == null) continue;
                foreach (var pid in Related(o, "foreldre", TypeSignalPoint))
                    if (byId.TryGetValue(pid, out var p)) { p.Heads.Add(h); break; }
            }
            foreach (var o in plants)
            {
                var plant = ParseSignalPlant(o);
                if (plant == null) continue;
                set.Plants.Add(plant);
                foreach (var pid in plant.PointIds) if (byId.TryGetValue(pid, out var p) && p.PlantId == 0) p.PlantId = plant.Id;
            }
            return set;
        }

        /// <summary>The ids of the related objects of <paramref name="typeId"/> under relasjoner.<paramref name="side"/> (barn / foreldre).</summary>
        internal static IEnumerable<long> Related(Dictionary<string, object> obj, string side, int typeId)
        {
            var rels = obj.Obj("relasjoner")?.Arr(side);
            if (rels == null) yield break;
            foreach (var r in rels)
                if (r is Dictionary<string, object> rel && (long)(rel.Obj("type")?.Num("id", -1) ?? -1) == typeId)
                    foreach (var id in rel.Arr("vegobjekter") ?? new List<object>())
                        if (id is double d) yield return (long)d;
        }

        public static SignalPlant ParseSignalPlant(Dictionary<string, object> obj)
        {
            var plant = new SignalPlant { Id = obj.Long("id"), Use = Property(obj, PropPlantUse), Name = Property(obj, PropPlantName) };
            var g = Wkt.Parse(obj.Obj("geometri")?.Str("wkt"));
            if (g != null) plant.Geometry = g.Points;
            plant.PointIds.AddRange(Related(obj, "barn", TypeSignalPoint));
            return plant;
        }

        /// <summary>One Signalpunkt; null without a POINT.</summary>
        public static SignalPoint ParseSignalPoint(Dictionary<string, object> obj)
        {
            var g = Wkt.Parse(obj.Obj("geometri")?.Str("wkt"));
            if (g == null || g.Type != "POINT") return null;
            long plant = 0;
            foreach (var id in Related(obj, "foreldre", TypeSignalPlant)) { plant = id; break; }
            return new SignalPoint { Id = obj.Long("id"), PlantId = plant, Position = g.Points[0], Mount = Property(obj, PropPointMount) };
        }

        public static SignalHead ParseSignalHead(Dictionary<string, object> obj)
        {
            var kind = HeadKind(Property(obj, PropHeadType));
            int lamps = int.TryParse(Property(obj, PropHeadLamps), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var n) && n > 0 ? Math.Min(n, 4) : DefaultLamps(kind);
            return new SignalHead { Id = obj.Long("id"), Kind = kind, Lamps = lamps };
        }

        /// <summary>"Hovedsignal, 3 lys (1080)" → Main, "Pilsignal, 3 lys, venstre (1082.1)" → ArrowLeft, "Rødt stoppblinksignal (1094)" → RedFlash …; Main when absent.</summary>
        public static SignalHeadKind HeadKind(string type)
        {
            if (string.IsNullOrEmpty(type)) return SignalHeadKind.Main;
            int open = type.LastIndexOf('('), close = type.LastIndexOf(')');
            string code = open >= 0 && close > open ? type.Substring(open + 1, close - open - 1).Trim() : "";
            switch (code)
            {
                case "1080": return SignalHeadKind.Main;
                case "1082.1": return SignalHeadKind.ArrowLeft;
                case "1082.2": return SignalHeadKind.ArrowStraight;
                case "1082.3": return SignalHeadKind.ArrowRight;
                case "1084": return SignalHeadKind.Bicycle;
                case "1086": return SignalHeadKind.Pedestrian;
                case "1090": return SignalHeadKind.Lane;
                case "1094": return SignalHeadKind.RedFlash;
                case "1098": return SignalHeadKind.AmberFlash;
            }
            // "Utgår_Pilsignal, 3 lys" and other retired types without a code: a plain 3-light head.
            return type.StartsWith("Utgår_Pilsignal", StringComparison.Ordinal) ? SignalHeadKind.Main : SignalHeadKind.Other;
        }

        public static int DefaultLamps(SignalHeadKind kind)
            => kind == SignalHeadKind.Pedestrian || kind == SignalHeadKind.RedFlash ? 2 : kind == SignalHeadKind.AmberFlash || kind == SignalHeadKind.Lane ? 1 : 3;
    }
}
