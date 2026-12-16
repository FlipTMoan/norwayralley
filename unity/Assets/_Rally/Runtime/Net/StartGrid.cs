using Rally.Core;
using Unity.Mathematics;

namespace Rally.Net
{
    /// <summary>
    /// The starting grid of a friends room (owner 2026-12-15: "make sure the cars are not on top of each other at start"). The slot is
    /// the host's join order (host 0, then guests as they joined; a rejoin keeps its slot, Session), so every client agrees. On a
    /// two-lane road the grid is two wide and staggered: even slots in the right-hand lane (Norway drives on the right), odd slots in
    /// the left lane half a row further back; on a one-lane road single file on the centre. Offsets are metres back along the road
    /// from the start pose and metres to its right of the road's centre line, always inside the lanes for a car up to
    /// <see cref="MaxCarWidth"/> wide.
    /// </summary>
    public static class StartGrid
    {
        /// <summary>Metres between two cars one behind the other (the longest car is 5.4 m).</summary>
        public const float Gap = 7f;
        /// <summary>The widest car (the buggy, 2.3 m).</summary>
        public const float MaxCarWidth = 2.3f;
        /// <summary>Slots the tests cover (a room has 8 paints; slots are not reused while a leaver may come back).</summary>
        public const int MaxSlots = 16;

        /// <summary>Slot → (metres back along the road, metres right of the centre line) on a road of half width <paramref name="half"/>.</summary>
        public static (float back, float side) Offset(int slot, float half)
        {
            if (slot < 0) slot = 0;
            if (!RoadConstants.IsTwoLane(half)) return (slot * Gap, 0f);
            int row = slot / 2, col = slot % 2;
            float lane = math.max(0f, math.min(half * 0.5f, half - MaxCarWidth * 0.5f - 0.1f));
            return (row * 2f * Gap + col * Gap, col == 0 ? lane : -lane);
        }
    }
}
