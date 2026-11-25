using Rally.Core;
using Rally.Geo;
using Rally.World;

namespace Rally.Tests
{
    /// <summary>
    /// Fixture widths for tests about geometry, not about how wide a road is (that is Rally.Roads.RoadWidths, RoadWidthTests): the two
    /// carriageways every road had before 2026-11-25, 10.5 m and 4.5 m, with their cut-throughs and shoulders by the current rules.
    /// </summary>
    public static class TestWidths
    {
        public const float TwoLaneHalf = 5.25f, OneLaneHalf = 2.25f;
        public static readonly LaneSpec Two = new LaneSpec(TwoLaneHalf, RoadConstants.CutOf(TwoLaneHalf));
        public static readonly LaneSpec One = new LaneSpec(OneLaneHalf, RoadConstants.CutOf(OneLaneHalf));

        /// <summary>Tag a test way with the width it had before 2026-11-25 (10.5 m for motorway…tertiary or lanes ≥ 2, else 4.5 m), so a test
        /// about junction geometry keeps its fixture.</summary>
        public static RoadWay Legacy(RoadWay w)
        {
            w.Tags.TryGetValue("highway", out var k);
            int lanes = w.Tags.TryGetValue("lanes", out var ls) && int.TryParse(ls, out var l) ? l : 0;
            bool two = lanes >= 2 || lanes < 1 && (k == "motorway" || k == "trunk" || k == "primary" || k == "secondary" || k == "tertiary");
            w.Tags["width"] = two ? "10.5" : "4.5";
            return w;
        }
    }
}
