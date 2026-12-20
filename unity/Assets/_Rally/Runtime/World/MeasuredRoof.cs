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
    /// Window rows (owner 2026-12-20, replacing 2026-12-17's "at most one row per 3 m"): a wall <c>h</c> m tall to its eaves gets
    /// <see cref="RowsFor"/> = ceil((h − 1) / 3) rows, at least 1 — up to 4 m one row, 4–7 m two, 7–10 m three — the wall from the
    /// plinth (0.4 m) to 0.3 m under the eaves split into that many equal storeys (<see cref="StoreyM"/>). Rally/House draws a row per
    /// storey (UV2.x) from 0.4 m up while the window fits under the ceiling: sill 0.9 m over its floor, 1.2–1.5 m tall, 0.25 m clear,
    /// all scaled by <see cref="Scale"/> where a storey is under 2.4 m (two rows on a 4–5 m wall have smaller windows). A gable end
    /// adds one window centred under the apex where it fits (owner 2026-12-20).
    /// </summary>
    public static class Facades
    {
        /// <summary>Off (editor before/after renders only, PreviewShots -previewOldWindows): the old fixed 2.7 m storey.</summary>
        public static bool Rule = true;
        /// <summary>House.shader WindowSize(style).y: the shortest window (two-pane and divided, 1.2 m) and the tallest (office ribbon 1.5 m).</summary>
        public const float MinWindowM = 1.2f, MaxWindowM = 1.5f;
        /// <summary>Plinth under the first floor and the band under the eaves no storey uses (m).</summary>
        public const float PlinthM = 0.4f, EavesBandM = 0.3f;
        /// <summary>The storey height under which windows, sills and their clearance shrink in proportion (House.shader).</summary>
        public const float FullStoreyM = 2.4f;

        /// <summary>The rows a wall <paramref name="heightM"/> tall to its eaves gets: ceil((h − 1) / 3), at least 1.</summary>
        public static int RowsFor(float heightM) => System.Math.Max(1, (int)System.Math.Ceiling((heightM - 1f) / 3f - 1e-4f));

        /// <summary>House.shader's window scale for a storey: 1 from <see cref="FullStoreyM"/> up, in proportion under it.</summary>
        public static float Scale(float storeyM) => System.Math.Min(1f, storeyM / FullStoreyM);

        /// <summary>Rows Rally/House draws on a wall whose ceiling is <paramref name="topM"/> over the ground level (the shader's test).</summary>
        public static int Rows(float topM, float storeyM, float windowM = MinWindowM)
        {
            float k = Scale(storeyM);
            int n = 0;
            while (n < 200 && PlinthM + n * storeyM + k * (0.9f + windowM + 0.25f) < topM) n++;
            return n;
        }

        /// <summary>The storey height of a house whose walls are <paramref name="eavesM"/> tall: the wall between the plinth and the band
        /// under the eaves over <see cref="RowsFor"/> rows.</summary>
        public static float StoreyM(float eavesM)
        {
            if (!Rule) return 2.7f;
            return System.Math.Max(0.5f, (eavesM - PlinthM - EavesBandM) / RowsFor(eavesM));
        }
    }
}
