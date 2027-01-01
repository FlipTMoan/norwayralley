using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Rally.Core;
using Unity.Mathematics;

namespace Rally.World
{
    /// <summary>
    /// CPU carve, one row per job index: the WebGL 2 fallback for Carve.compute and the reference the
    /// tests run. Same rule as corridor.js carveProfile: every cell within reach of a segment takes the
    /// profile of the *nearest* segment (nearest wins, so crossings do not fight), evaluated from the
    /// untouched base heights so re-carving is idempotent. A road segment (<see cref="RoadBody.Body"/>) carves the road body
    /// (Core/RoadBody: fill and cut faces, ditches); pads and junction kerbs the older smoothstep (RoadProfile.Height).
    /// Mask: 255 on the flat band (road / pad), 128 on the blend / body, 0 untouched — the scatter keeps trees off it.
    /// </summary>
    [BurstCompile(FloatMode = FloatMode.Default, FloatPrecision = FloatPrecision.Standard)]
    public struct CarveJob : IJobParallelFor
    {
        public int N;
        public float CellM;
        [ReadOnly] public NativeArray<float> Base;
        [ReadOnly] public NativeArray<CarveSegment> Segments;
        public int SegmentCount;
        /// <summary>First grid row of this job: index i of the parallel-for is row RowOffset + i (CpuCarver runs bands of rows).</summary>
        public int RowOffset;
        [NativeDisableParallelForRestriction] public NativeArray<float> Heights;
        [NativeDisableParallelForRestriction] public NativeArray<byte> Mask;
        /// <summary>
        /// Optional column bins (CpuCarver): bin b covers columns [b·BinCols, (b+1)·BinCols) and lists, in their order, the
        /// segments whose box can reach one of them (BinItems[BinStart[b] .. BinStart[b + 1])). A cell then tests only those, not
        /// every segment of its rows; the order is kept, so "nearest wins" picks the same one. Not created: every segment.
        /// </summary>
        [ReadOnly, Unity.Collections.LowLevel.Unsafe.NativeDisableContainerSafetyRestriction] public NativeArray<int> BinStart, BinItems;
        public int BinCols;

        public void Execute(int row)
        {
            row += RowOffset;
            float y = row * CellM;
            int rowBase = row * N;
            for (int col = 0; col < N; col++)
            {
                float2 p = new float2(col * CellM, y);
                float ground = Base[rowBase + col];
                float bestD = float.PositiveInfinity, bestH = ground, bestFlat = 0, bestShoulder = 0, bestU = 0, bestReach = 0;
                uint bestFlags = 0; float2 bestOff = 0f;
                bool inStream = false, fringe = false, onBand = false;   // onBand: on a road's, path's or kerb's own band, which no house's level ground takes (low alone may be a mere limit: CarveSegment.Fit)
                float cutLow = float.PositiveInfinity;   // the lowest cut of a road piece by a tunnel's mouth (RoadBody.Mouth)
                float held = float.PositiveInfinity;   // how high the ground may be here without lifting the drawn ground on a path or railway bed beside the cell (CarveSegment.Limit); a tunnel's hill keeps to it too
                float fitH = ground;   // the ground of the nearest line, if that is a CarveSegment.Fit one
                float low = float.PositiveInfinity, wide = float.PositiveInfinity;   // the lowest road whose own band covers the cell (CarveSegment.Keeps), and that only reaches it by CarveSegment.WideOf
                float lane = float.PositiveInfinity;   // as low, without the lines a path or bed only reaches it by (Fit): what the hill over a tunnel beside the road keeps free
                // The nearest layer segment (a bridge span or a tunnel) is tracked apart from the roads on the ground: it
                // takes the cell only when it is nearer than the nearest ground road that claims it and at about its height.
                float layD = float.PositiveInfinity, layH = 0, layFlat = 0;
                uint layFlags = 0;
                bool binned = BinStart.IsCreated;
                int k0 = binned ? BinStart[col / BinCols] : 0, k1 = binned ? BinStart[col / BinCols + 1] : SegmentCount;
                for (int k = k0; k < k1; k++)
                {
                    var seg = Segments[binned ? BinItems[k] : k];
                    float reach = seg.Reach;
                    // Cheap box reject before the projection: most segments are far from most cells.
                    if (p.x < math.min(seg.A.x, seg.B.x) - reach || p.x > math.max(seg.A.x, seg.B.x) + reach
                        || p.y < math.min(seg.A.y, seg.B.y) - reach || p.y > math.max(seg.A.y, seg.B.y) + reach) continue;
                    float2 ab = seg.B - seg.A;
                    float len2 = math.lengthsq(ab);
                    float t = len2 > 1e-12f ? math.saturate(math.dot(p - seg.A, ab) / len2) : 0f;
                    float d = math.distance(p, seg.A + ab * t);
                    if (d > reach) continue;
                    if ((seg.Flags & RoadBody.Stream) != 0) { if (d <= seg.HalfWidth) inStream = true; continue; }   // a drawn stream: no claim
                    if ((seg.Flags & CarveSegment.Layer) != 0)
                    {
                        if (d < layD) { layD = d; layH = math.lerp(seg.Ha, seg.Hb, t); layFlat = seg.HalfWidth; layFlags = seg.Flags; }
                        continue;
                    }
                    if ((seg.Flags & CarveSegment.Path) != 0) held = math.min(held, CarveSegment.Limit(math.lerp(seg.Ha, seg.Hb, t), CarveSegment.Pull(p - seg.A - ab * t, CellM)));   // from the drawn edge itself: its apron round the bed's end reached into the hill
                    if ((seg.Flags & CarveSegment.Fit) != 0)
                    {
                        float y1 = math.lerp(seg.Ha, seg.Hb, t), over = math.max(0f, d - seg.HalfWidth), pull = CarveSegment.Pull(d > 1e-6f ? (p - seg.A - ab * t) / d * over : 0f, CellM);
                        float len = math.sqrt(len2), at = len > 1e-3f ? math.dot(p - seg.A, ab) / len : 0f;
                        if (pull > 0f && at >= -CarveSegment.KeepPast && at <= len + CarveSegment.KeepPast) { low = math.min(low, over <= 0f ? y1 : y1 + CarveSegment.FitLift / pull); onBand |= pull > CarveSegment.FitBand; }
                        if (d >= bestD) continue;
                        bestD = d; bestFlags = seg.Flags; fitH = CarveSegment.FitHeight(y1, ground, d, seg.HalfWidth, seg.Shoulder, pull); bestH = y1; bestFlat = pull > CarveSegment.FitBand ? d : 0f; fringe = pull > CarveSegment.FitFringe;
                        continue;
                    }
                    float keeps = seg.Keeps;
                    if (keeps > 0f && d <= keeps + CarveSegment.WideOf(CellM))
                    {
                        float along = len2 > 1e-6f ? math.dot(p - seg.A, ab) / math.sqrt(len2) : 0f;
                        float past = CarveSegment.KeepPast + CarveSegment.WidePast * math.max(0f, d - keeps);
                        if (along >= -past && along <= math.sqrt(len2) + past) { float y0 = RoadProfile.BankedY(seg, p, t, math.lerp(seg.Ha, seg.Hb, t)); if (d <= keeps) { low = math.min(low, y0); lane = math.min(lane, y0); onBand = true; } else wide = math.min(wide, CarveSegment.WideCap(y0, p - (seg.A + ab * t), keeps, CellM)); }
                    }
                    if ((seg.Flags & RoadBody.Mouth) != 0 && d > seg.HalfWidth)
                    {
                        float top = RoadProfile.BankedY(seg, p, t, math.lerp(seg.Ha, seg.Hb, t)), side = RoadProfile.Lateral(seg, p, t);
                        if (top < ground && RoadBody.Claims(top, ground, d - seg.HalfWidth, seg.Flags, side, reach - seg.HalfWidth)) cutLow = math.min(cutLow, RoadBody.Height(top, ground, d - seg.HalfWidth, seg.Flags, side, reach - seg.HalfWidth));
                    }
                    if (d >= bestD || seg.IsPad && onBand) continue;   // a road's own band is not levelled to a house beside it (the pads come after the roads)
                    // Beyond the flat band a segment only claims cells its body changes (RoadBody.Claims: a fill or a cut there) or,
                    // without a body (pads, junction kerbs), cells its earthwork reaches; else the cell stays free for a farther
                    // segment whose profile does reach it.
                    float h = RoadProfile.BankedY(seg, p, t, math.lerp(seg.Ha, seg.Hb, t));
                    float u = 0f;
                    if ((seg.Flags & RoadBody.Body) != 0)
                    {
                        u = RoadProfile.Lateral(seg, p, t);
                        if (!RoadBody.Claims(h, ground, d - seg.HalfWidth, seg.Flags, u, reach - seg.HalfWidth)) continue;
                    }
                    else
                    {
                        if ((seg.Flags & CarveSegment.House) != 0) h = math.clamp(h, ground - CarveSegment.HouseMost, ground + CarveSegment.HouseMost);
                        if (d > seg.HalfWidth + RoadProfile.EarthworkWidth(h, ground, seg.Shoulder)) continue;
                    }
                    bestD = d; fringe = false;
                    bestH = h;
                    bestFlat = seg.HalfWidth;
                    bestShoulder = seg.Shoulder;
                    bestFlags = seg.Flags; bestU = u; bestReach = reach - seg.HalfWidth; bestOff = p - (seg.A + ab * t);
                }
                int idx = rowBase + col;
                // A bridge span or a tunnel wins its cells like a road, and leaves them as they are (a deck: never above it).
                if (layD < bestD && (bestD == float.PositiveInfinity || math.abs(layH - bestH) < RoadConstants.PassOver))
                {
                    bool deck = (layFlags & CarveSegment.DeckOnly) != 0;
                    float hill = deck ? RoadProfile.UnderDeck(layH, ground, layD, layFlat) : math.min(ground, held);
                    Heights[idx] = CarveSegment.Lowered(hill, deck ? low : lane, wide, deck);   // (a road beside a tube does not dig the hill over it, but its own lanes stay free)
                    bool footprint = layD <= layFlat + (deck ? 0f : CarveSegment.TunnelTreeMargin) && (deck || ground - layH < CarveSegment.TunnelMaskCover);
                    Mask[idx] = !deck && lane < hill - CarveSegment.KeepFrom ? (byte)255 : footprint ? (byte)128 : (byte)0;
                    continue;
                }
                if (bestD == float.PositiveInfinity) { Heights[idx] = ground; Mask[idx] = 0; continue; }
                float carved = (bestFlags & CarveSegment.Fit) != 0 ? fitH : (bestFlags & RoadBody.Body) != 0 ? RoadBody.Height(bestH, ground, bestD - bestFlat, bestFlags, bestU, bestReach)
                    : RoadProfile.Height(bestH, ground, bestD, bestFlat, bestShoulder);
                if ((bestFlags & RoadBody.Body) != 0 && (bestFlags & RoadBody.Rock) != 0 && bestD > bestFlat) carved = RoadBody.Joined(carved, cutLow, RoadBody.Height(bestH, ground, bestD - bestFlat, bestFlags & ~RoadBody.Rock, bestU, bestReach));
                float own = bestFlat - CarveSegment.CoarseWiden; bool held0 = true;   // held0: at the band's height, as the far rings read the mask
                if (CarveSegment.HasCoarseCut(bestFlags) && ground > bestH && bestD > own) { carved = CarveSegment.CoarseCut(carved, bestH, ground, bestD, own, bestOff, bestFlags, bestU, CellM); held0 = carved <= bestH + CarveSegment.CoarseClear; }
                // Over a drawn stream a face or blend never stands above the natural ground (the stream is drawn on it); the flat band stays.
                Heights[idx] = CarveSegment.Lowered(inStream && bestD > bestFlat ? math.min(carved, ground) : carved, low, wide, bestD <= bestFlat || fringe);
                Mask[idx] = bestD <= bestFlat && held0 || onBand && low < carved - CarveSegment.KeepFrom ? (byte)255 : (byte)128;
            }
        }
    }
}
