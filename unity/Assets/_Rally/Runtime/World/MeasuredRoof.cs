using System.Collections.Generic;
using System.Globalization;
using Unity.Mathematics;

namespace Rally.World
{
    /// <summary>
    /// A building's eaves, ridge and roof as Kartverket's surface model (DOM − DTM, 1 m) measured them (bake/bake_building_heights.py,
    /// layer <c>osmh</c> of the osm cells, tasks/plan_20261217_building_heights.md). <see cref="Rally.Geo.BundleSource"/> puts it on the
    /// building's tags as <see cref="Tag"/> = "e r s a p c" (the layer's raw values) where the bundle has the layer and
    /// <see cref="Rally.Geo.BundleSource.MeasuredBuildings"/> is on; without the tag nothing changes.
    /// </summary>
    public struct MeasuredRoof
    {
        public const string Tag = Rally.Geo.BundleSource.MeasuredTag;
        public const byte Flat = 0, Gable = 1, Hip = 2, Shed = 3, Complex = 4;
        /// <summary>Eaves and ridge over the ground at the centroid (m), pitch (degrees).</summary>
        public float Eaves, Ridge, Pitch;
        /// <summary>Gable / hip: the ridge's direction from the footprint's long axis (its longest edge), 0–178°; shed: the direction the roof slopes down to, 0–358°, counter-clockwise.</summary>
        public float AngleDeg;
        public byte Shape, Conf;
        /// <summary>Heights trusted (conf ≥ 1).</summary>
        public bool Heights => Conf >= 1;
        /// <summary>The roof's shape, direction and pitch trusted too (conf 2).</summary>
        public bool Roof => Conf >= 2 && Shape != Complex;
        /// <summary>A gable's or hip's ridge runs across the footprint's long axis (45–135° from it).</summary>
        public bool Across => (Shape == Gable || Shape == Hip) && AngleDeg > 45f && AngleDeg < 135f;

        /// <summary>The tag's measurement; default (conf 0, nothing trusted) when the tag is absent or malformed.</summary>
        public static MeasuredRoof Of(Dictionary<string, string> tags)
        {
            if (tags == null || !tags.TryGetValue(Tag, out var s) || s == null) return default;
            var p = s.Split(' ');
            if (p.Length != 6) return default;
            var v = new int[6];
            for (int i = 0; i < 6; i++) if (!int.TryParse(p[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out v[i]) || v[i] < 0) return default;
            if (v[2] > Complex || v[5] > 2) return default;
            return new MeasuredRoof
            {
                Eaves = v[0] * 0.25f, Ridge = v[1] * 0.25f, Shape = (byte)v[2], AngleDeg = v[3] * 2f, Pitch = v[4], Conf = (byte)v[5],
            };
        }

        /// <summary>
        /// The first eave (P0→P1 of the roof part) of a box roof <paramref name="box"/> (4 corners, counter-clockwise; edge
        /// <paramref name="uEdge"/> runs along <paramref name="u"/>, the long axis): a gable's or hip's ridge runs along it; a shed's eave is
        /// the low side, the edge facing the measured downhill direction most.
        /// </summary>
        public static int RidgeEdge(IReadOnlyList<float2> box, int uEdge, in MeasuredRoof m, float2 u)
        {
            if (m.Shape != Shed) return (uEdge + (m.Across ? 1 : 0)) % 4;
            float a = math.radians(m.AngleDeg);
            float2 d = math.cos(a) * u + math.sin(a) * new float2(-u.y, u.x);
            int best = 0; float most = float.NegativeInfinity;
            for (int i = 0; i < 4; i++)
            {
                float2 e = box[(i + 1) % 4] - box[i];
                float f = math.dot(math.normalizesafe(new float2(e.y, -e.x)), d);
                if (f > most) { most = f; best = i; }
            }
            return best;
        }

        /// <summary>
        /// The house's style with the measured roof. Conf 2: the shape (flat, gable, hip, shed = Skillion) and the fitted pitch. Conf 1
        /// (a complex roof, or flat with clutter on it): a flat measurement makes the roof flat; otherwise the style's shape stays (the
        /// current logic) and a pitched one takes its pitch from ridge − eaves over half the footprint's width (10–50°).
        /// </summary>
        public static void Restyle(ref HouseStyle s, in MeasuredRoof m, float halfWidthM)
        {
            if (!m.Heights) return;
            if (m.Roof)
            {
                s.Shape = m.Shape switch { Flat => RoofShape.Flat, Hip => RoofShape.Hipped, Shed => RoofShape.Skillion, _ => RoofShape.Gable };
                s.PitchDeg = m.Shape == Flat ? (byte)2 : (byte)System.Math.Clamp((int)(m.Pitch + 0.5f), 5, 60);
            }
            else if (m.Shape == Flat) { s.Shape = RoofShape.Flat; s.PitchDeg = 2; }
            else if (s.Shape != RoofShape.Flat && m.Ridge - m.Eaves > 0.6f && halfWidthM > 0.5f)
                s.PitchDeg = (byte)System.Math.Clamp((int)(System.Math.Atan((m.Ridge - m.Eaves) / halfWidthM) * 180 / System.Math.PI + 0.5), 10, 50);
            if (s.Shape == RoofShape.Flat) s.Roof = HouseStyles.Membrane;
            else if (s.Roof == HouseStyles.Membrane) s.Roof = HouseStyles.DarkTile;
            if (s.Roof == HouseStyles.Slate && s.PitchDeg < 22) s.Roof = HouseStyles.DarkTile;   // slate needs ≥ 22° (HouseStyles.For)
        }
    }

    /// <summary>
    /// Window rows (owner 2026-12-17): at most one row of windows per 3 m of wall height, storeys = floor(height / 3 m), at least 1,
    /// whether the height was measured or guessed. Rally/House draws a row per storey height (UV2.x) from 0.4 m up while the window
    /// (sill 0.9 m over its floor, 1.2–1.4 m tall, 0.25 m under the ceiling) fits under the eaves, on a gable end under the roof line;
    /// <see cref="StoreyM"/> is the storey height that keeps every face of the house within the rule.
    /// </summary>
    public static class Facades
    {
        public const float RowM = 3f;
        /// <summary>Off (editor before/after renders only, PreviewShots -previewOldWindows): the old fixed 2.7 m storey.</summary>
        public static bool Rule = true;
        /// <summary>House.shader WindowSize(style).y: the shortest window (two-pane and divided, 1.2 m) gives the most rows.</summary>
        public const float MinWindowM = 1.2f;

        /// <summary>The rows the rule allows on a face <paramref name="heightM"/> tall: floor(height / 3 m), at least 1.</summary>
        public static int MaxRows(float heightM) => System.Math.Max(1, (int)System.Math.Floor(heightM / RowM + 1e-4f));

        /// <summary>Rows Rally/House draws on a face whose ceiling (eaves, or a gable's apex) is <paramref name="topM"/> over the ground level.</summary>
        public static int Rows(float topM, float storeyM, float windowM = MinWindowM)
        {
            int n = 0;
            while (n < 200 && 0.4f + n * storeyM + 0.9f + windowM + 0.25f < topM) n++;
            return n;
        }

        /// <summary>
        /// The storey height for a house with walls <paramref name="eavesM"/> tall and gable ends rising <paramref name="riseM"/> more:
        /// the wall height over floor(height / 3 m) storeys (at least 3 m), for the eaves and for the apex, the larger; raised to
        /// 3 + 0.25 / L m where a face between the two would otherwise get an L + 1-th row under 3 (L + 1) m.
        /// </summary>
        public static float StoreyM(float eavesM, float riseM = 0f)
        {
            if (!Rule) return 2.7f;
            float S(float w) => System.Math.Max(RowM, w / MaxRows(w));
            float s = System.Math.Max(S(eavesM), S(eavesM + riseM)), top = eavesM + riseM;
            for (int L = 1; L <= (int)(top / RowM) + 1; L++)
            {
                float lo = 0.4f + 0.9f + MinWindowM + 0.25f + L * s;
                if (lo < RowM * (L + 1) && top > lo && eavesM < RowM * (L + 1)) s = System.Math.Max(s, RowM + 0.25f / L);
            }
            return s;
        }
    }
}
