namespace Rally.UI
{
    /// <summary>What the HUD shows each frame; the GameController fills it from the car, the route and the flow.</summary>
    public struct HudFrame
    {
        public float SpeedKmh;
        public float HoldKmh;            // the speed held (Vehicle/SpeedHold), 0 when none
        public float Rpm, Redline;
        public float TopSpeed;           // km/h, the car's (CarSpec.TopSpeed): the analogue dial's scale
        public int Gear;                 // 0 = R, 1..n
        public bool Manual;              // manual gearbox: the gear reads "3 M" so a box left in manual is never a mystery
        public float StageTime, PenaltyTime;
        public float DistanceLeft;       // m to the finish (free drive: 0)
        public float NoteArrow;          // the arrow, degrees: ±45 / ±90 / ±120, 0 straight on, negative left (UI/TurnArrow, owner 2026-12-20)
        public string NoteKind;          // "EASY LEFT", "HAIRPIN RIGHT", "CAUTION", "" (PaceNotes)
        public int NoteDistance;         // m in 50 m steps, 0 = now
        public string Surface;           // ASPHALT / GRAVEL / OFF ROAD / WATER
        public string Road;              // winter road and tyres: "PACKED SNOW · WINTER TYRES", "" on a bare road
        public float Damage;             // 0..1 (the health panel shows 1 − Damage)
        public string Parts;             // badly hurt systems: "ENGINE · SUSPENSION", "" when none
        public string SlowReason;        // why the car is held back: "OFF ROAD - MAX 50 KM/H", "" when nothing limits it
        public string Status;            // loading / service messages
        public int RepairWheel, RepairRadiator;   // roadside repair options: 0 hidden, 1 offered, 2 used this stage
        public string RepairInfo;        // the repair under way ("CHANGING WHEEL …"), "" when none
        public float RepairProgress;     // 0..1 through it
    }
}
