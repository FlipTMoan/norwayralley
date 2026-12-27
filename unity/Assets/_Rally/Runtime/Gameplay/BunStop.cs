using Rally.World;

namespace Rally.Gameplay
{
    /// <summary>
    /// A bun at Espa (owner 2026-12-27; the place: World/Shops/EspaBolleland): the car stands still by the shop or at the pumps for <see cref="HoldS"/>, and there is one more bun in the count, kept on
    /// this device. One a visit: the next after the car has been <see cref="AwayM"/> away. It costs nothing and repairs nothing. Pure, for the tests.
    /// </summary>
    public sealed class BunStop
    {
        public const string StorageKey = "rally.buns";
        public const float HoldS = 2f, AwayM = EspaBolleland.BunNearM + 25f;

        public int Count { get; private set; }
        float still;
        bool served;

        public BunStop(string stored) { Count = int.TryParse(stored, out int n) && n > 0 ? n : 0; }

        /// <summary>After <paramref name="dt"/> s at this distance from the shop and the pumps (m) and speed (m/s): true when a bun was bought.</summary>
        public bool Step(float dt, float distanceM, float speed)
        {
            if (distanceM > AwayM) served = false;
            still = distanceM <= EspaBolleland.BunNearM && speed < RoadsideRepair.StoppedSpeed ? still + dt : 0f;
            if (served || still < HoldS) return false;
            served = true;
            Count++;
            return true;
        }

        /// <summary>The line, as SIGHT SEEN has it.</summary>
        public string Says => "ESPA BOLLER: BUN NO. " + Count;
    }
}
