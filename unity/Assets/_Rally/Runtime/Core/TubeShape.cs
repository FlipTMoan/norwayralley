using System;
using Unity.Mathematics;

namespace Rally.Core
{
    /// <summary>
    /// A road tube's inside as Statens vegvesen registers it (NVDB 67 Tunnelløp, Geo/TubeTags; owner 2026-12-23 "For tunnels do 1 2 and 3"):
    /// <see cref="Half"/>, the wall from the centre line (0: not registered, <see cref="RoadConstants.TunnelHalf"/> goes by the road's width as
    /// before), and <see cref="Roof"/>, a box's flat roof over the graded road (0: a rock tube's arch). The default is the unregistered arch.
    /// Two centimetre counts, as every road segment carries one.
    /// </summary>
    public readonly struct TubeShape : IEquatable<TubeShape>
    {
        readonly ushort half, roof;
        public TubeShape(float half, float roof) { this.half = (ushort)math.round(half * 100f); this.roof = (ushort)math.round(roof * 100f); }
        public float Half => half * 0.01f;
        public float Roof => roof * 0.01f;
        /// <summary>A rectangular concrete tube (Rektangulært tverrsnitt, Lokk, Senketunnel, an underpass): vertical walls, a flat roof.</summary>
        public bool Box => roof > 0;

        /// <summary>The drawn carriageway ends this far (m) before the wall. A T8,5 so has its edge lines 3.2 m from the centre and a metre to
        /// the wall, as handbook N500 lays it out, and a car on the carriageway's edge in a bend does not scrape.</summary>
        public const float Edge = 0.4f;
        /// <summary>The same where the tube follows a wider road: room for its walls to close in (RoadGraph.WallFlare) without one's end in the lane.</summary>
        public const float WideEdge = 0.6f;
        /// <summary>
        /// The registered profile is the tube's smallest cross-section (data catalogue, property 1977). A road registered up to this much (m) wider
        /// is drawn as wide as the tube lets it; one wider still has the tube following it there (a lay-by, a third lane).
        /// </summary>
        public const float Slack = 1f;
        /// <summary>A width more than this (m) over the road's is a hall round several roads (a ramp beside its main tube in Bjørvika, 15.5 m; Stabekklokket, 20.5 m over both
        /// carriageways): not the room round this one, which keeps the width its road asks for. Boxes only: a rock tube's profile (T12) is the tube, also where NVDB's road
        /// has one lane's width for a stretch or most of the way (Festningstunnelen; 2026-12-24).</summary>
        public const float Hall = 7f;

        /// <summary>The tube of <paramref name="width"/> (m wall to wall, 0 not registered) round a road <paramref name="paved"/> m wide, which gives way to it (<see cref="Slack"/>).</summary>
        public static TubeShape Round(ref float paved, float width, float roof)
        {
            if (width <= 0f || roof > 0f && width > paved + Hall) return new TubeShape(0f, roof);
            if (paved > width + Slack) return new TubeShape(paved * 0.5f + WideEdge, roof);
            paved = math.min(paved, width - 2f * Edge);
            return new TubeShape(width * 0.5f, roof);
        }

        public bool Equals(TubeShape o) => half == o.half && roof == o.roof;
        public override bool Equals(object o) => o is TubeShape t && Equals(t);
        public override int GetHashCode() => half << 16 | roof;
        public static bool operator ==(TubeShape a, TubeShape b) => a.Equals(b);
        public static bool operator !=(TubeShape a, TubeShape b) => !a.Equals(b);
    }
}
