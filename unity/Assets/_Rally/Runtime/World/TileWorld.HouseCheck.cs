using Rally.Core;
using Unity.Mathematics;

namespace Rally.World
{
    /// <summary>What <see cref="TileWorld.CheckHouses"/> found.</summary>
    public struct HouseFaults
    {
        /// <summary>Houses drawn; of them with a foot more than <see cref="TileWorld.HangM"/> over the ground; tiles whose houses do not stand where the tile is.</summary>
        public int Houses, Hanging, MovedTiles;
        /// <summary>The highest foot over the ground (m), and the first faulty tiles in words.</summary>
        public float WorstM;
        public string Where;
        public override string ToString() => System.FormattableString.Invariant($"{Houses} houses, {Hanging} hang more than {TileWorld.HangM:0} m over the ground (worst {WorstM:0.0} m), {MovedTiles} tiles' houses in the wrong place{Where}");
    }

    public sealed partial class TileWorld
    {
        /// <summary>A house's foot (its plinth's lower edge, sunk into the ground) this far over the ground is a fault.</summary>
        public const float HangM = 3f;

        /// <summary>Every drawn house's foot against the ground under the place it is drawn at (<c>&amp;memlog</c> logs it: "houses check"). In Oslo whole blocks hung over another district (2026-12-28).</summary>
        public HouseFaults CheckHouses()
        {
            var r = new HouseFaults { WorstM = float.NegativeInfinity, Where = "" };
            foreach (var t in Tiles.Values)
            {
                if (!(t.UserData is TileView v) || v.Buildings == null || v.BuildingsObject == null) continue;
                var off = (float3)v.BuildingsObject.transform.position - FloatingOrigin.ToWorld(t.Key.Origin, 0);
                bool moved = math.length(off) > 0.5f; int hanging = 0, high = -1; float worst = float.NegativeInfinity;
                for (int i = 0; i < v.Buildings.Plinths.Count; i++)
                {
                    float foot = v.Buildings.Plinths[i];
                    if (float.IsNaN(foot)) continue;
                    var at = v.Buildings.Boxes[i].Centre; var p = new Utm33(at.x + off.x, at.y + off.z);
                    r.Houses++;
                    if (!Tiles.TryGetValue(TileKey.At(TileKind.Coarse, p), out var g) || !g.HasHeights) continue;   // over ground that is not loaded
                    float over = foot + off.y - CarvedHeightAt(p);
                    if (over > worst) { worst = over; high = i; }
                    if (over > HangM) hanging++;
                }
                r.WorstM = math.max(r.WorstM, worst); r.Hanging += hanging; if (moved) r.MovedTiles++;
                if ((moved || hanging > 0) && r.Where.Length < 600)
                {
                    r.Where += System.FormattableString.Invariant($"; {t.Key}: {hanging} of {v.Buildings.Count}, worst {worst:0.0} m, drawn {off.x:0} m east, {off.y:0} m up, {off.z:0} m north of the tile");
                    if (high < 0) continue;
                    // Which house, and whether a road's cut took the ground away: the ground before and after the carve, the road beside it.
                    var c = new Utm33(v.Buildings.Boxes[high].Centre.x + off.x, v.Buildings.Boxes[high].Centre.y + off.z); var at = c.Minus(t.Key.Origin);
                    RoadHit hit = default; bool road = Roads != null && Roads.Nearest(c, 60, RoadLayer.Ground, out hit);
                    r.Where += System.FormattableString.Invariant($"; the worst at {at.x:0}, {at.y:0} m in the tile: foot {v.Buildings.Plinths[high]:0.0}, floor {v.Buildings.Floors[high]:0.0}, ground {CarvedHeightAt(c):0.0}, uncut {BaseHeightAt(c):0.0} (coarse {t.SampleBase(c):0.0}), road {(road ? hit.Distance : -1):0} m off at {(road ? hit.RoadY : 0):0.0}");
                }
            }
            return r;
        }
    }
}
