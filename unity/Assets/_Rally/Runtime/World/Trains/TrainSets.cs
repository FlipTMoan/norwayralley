using System.Collections.Generic;

namespace Rally.World
{
    /// <summary>How a car's body is shaped (<see cref="TrainMesh"/>): its kind of front, or none for a car inside a set.</summary>
    public enum TrainNose : byte { None, Flirt, Signatur, Flat, Slant, Round, Oaris, Talent, El18, Di4 }

    /// <summary>The paint (tasks/plan_20261226_trains.md: read from photos of 2018 to 2026, no operator's mark drawn).</summary>
    public enum TrainPaint : byte
    {
        VyGreen, NsbRed, Red69, Red70, Silver72, VyCoach, VyLoco, FlamCoach, FlamLoco, Airport71, Airport78,
        SjFlirt, SjBlue73, SjWhite73, SjDiesel, SjCoach, SjLoco, SjDi4, SjDi4Coach, GoSignatur, Go69, Go72, GoCoach, GoLoco,
    }

    /// <summary>One car: length over the couplers, the front and rear pivot (m from its middle; at the joint for cars that share a bogie), its fronts, doors, windows.</summary>
    public struct TrainCar
    {
        public float Length, Front, Rear;
        public TrainNose NoseA, NoseB;
        /// <summary>The bogie under the front / rear pivot is this car's to draw (a shared one belongs to the car behind it).</summary>
        public bool BogieA, BogieB;
        public bool Pantograph, Loco, Powerpack; public byte Doors; public bool Restaurant, Sleeper;
        /// <summary>Metres from the set's front to this car's front end, and the set's length: the paint of a set runs over its cars.</summary>
        public float From, Of; public TrainPaint Paint;
    }

    /// <summary>A train as it runs: its cars from the front.</summary>
    public sealed class TrainConsist
    {
        public int Index; public string Name, ColourSource; public TrainCar[] Cars; public float Length; public bool Electric; public bool Uncertain;
    }

    /// <summary>
    /// The passenger trains of Norway in the winter of 2026-27 and which line runs which (owner 2026-12-26: "make sure trains have right colors"). The types are facts (length,
    /// cars, shape of the front); the paint is read from dated photos (tasks/plan_20261226_trains.md). Old and new paint run side by side where both do. No open list says which
    /// type runs which line today: <see cref="TrainConsist.Uncertain"/> marks the guesses. Pure.
    /// </summary>
    public static class TrainSets
    {
        public const int Vy75 = 0, Vy74 = 1, Vy74Double = 2, Vy75Old = 3, Vy74Old = 4, Vy69Three = 5, Vy69Two = 6, Vy70 = 7, Vy72 = 8, VyBergen = 9, VyFlam = 10, Fly71 = 11, Fly78 = 12,
            Sj76 = 13, Sj73Blue = 14, Sj73White = 15, Sj93 = 16, SjNight = 17, SjNordland = 18, Go73 = 19, GoNight = 20, Go69 = 21, Go72 = 22, Count = 23;

        /// <summary>Old and new paint side by side, as photos show them today (Vy's few red and silver sets, SJ's dark blue and white type 73); false: the newest paint only. The owner has not
        /// answered yet (2026-12-26); this is the one place to change.</summary>
        public const bool OldPaintToo = true;

        static TrainConsist[] all;
        public static TrainConsist[] All => all ??= Make();

        static TrainConsist[] Make()
        {
            var l = new TrainConsist[Count];
            const string flirt = "photos 2024-2026 (Commons: Type 75 in Vy livery, Type 74)";
            l[Vy75] = Joined("Type 75", TrainPaint.VyGreen, TrainNose.Flirt, 23.75f, 19.33f, 3, flirt, doors: 2);
            l[Vy74] = Joined("Type 74", TrainPaint.VyGreen, TrainNose.Flirt, 23.75f, 19.33f, 3, flirt, doors: 1);
            l[Vy74Double] = Twice(l[Vy74], "Type 74, two sets");
            l[Vy75Old] = Joined("Type 75, older paint", TrainPaint.NsbRed, TrainNose.Flirt, 23.75f, 19.33f, 3, "railcolornews.com 2021/08/12: repainting since 2021; how many are left is not known", doors: 2, uncertain: true);
            l[Vy74Old] = Joined("Type 74, older paint", TrainPaint.NsbRed, TrainNose.Flirt, 23.75f, 19.33f, 3, "as type 75, older paint", doors: 1, uncertain: true);
            l[Vy69Three] = Single("Type 69, three cars", TrainPaint.Red69, TrainNose.Flat, 24.85f, 24.0f, 1, "photos 2024-2025 (Commons: NSB type 69 D-H)", doors: 2, uncertain: true);
            l[Vy69Two] = Single("Type 69, two cars", TrainPaint.Red69, TrainNose.Flat, 24.85f, 24.0f, 0, "photos 2024-2025 (Commons: NSB type 69 D-H)", doors: 2, uncertain: true);
            l[Vy70] = Single("Type 70", TrainPaint.Red70, TrainNose.Slant, 26.9f, 26.4f, 2, "photos 2025 (Commons: Type 70)", doors: 1, uncertain: true);
            l[Vy72] = Joined("Type 72", TrainPaint.Silver72, TrainNose.Round, 22.2f, 20.6f, 2, "photos 2016 and 2025 (Commons: Type 72); new paint of the refitted sets not confirmed", doors: 2);
            l[VyBergen] = Pulled("El 18 and coaches, Bergensbanen", TrainPaint.VyLoco, TrainNose.El18, 18.5f, TrainPaint.VyCoach, 7, false, "photos 2018-2019 (Commons: El 18 by livery): none newer found", uncertain: true);
            l[VyFlam] = Pulled("Flåmsbana", TrainPaint.FlamLoco, TrainNose.El18, 18.5f, TrainPaint.FlamCoach, 6, true, "coaches: Commons, B3 coaches in Flåmsbana livery; engine 2018");
            l[Fly71] = Single("Flytoget type 71", TrainPaint.Airport71, TrainNose.Signatur, 27.1f, 26.9f, 2, "photos 2017-2026 (Commons: Flytoget)", doors: 2);
            l[Fly78] = Single("Flytoget type 78", TrainPaint.Airport78, TrainNose.Oaris, 27.1f, 26.9f, 2, "photos 2019-2021 (Commons: Type 78)", doors: 2);
            l[Sj76] = Flirt76();
            l[Sj73Blue] = Single("SJ type 73, dark blue", TrainPaint.SjBlue73, TrainNose.Signatur, 27.3f, 26.9f, 2, "photos 2025 (Commons: Type 73)", doors: 1);
            l[Sj73White] = Single("SJ type 73, white", TrainPaint.SjWhite73, TrainNose.Signatur, 27.3f, 26.9f, 2, "photo June 2026 (Commons: Type 73); how many is not known", doors: 1);
            l[Sj93] = Joined("SJ type 93", TrainPaint.SjDiesel, TrainNose.Talent, 19.1f, 19.1f, 0, "photos 2023-2026 (Commons: Type 93)", doors: 1, electric: false);
            l[SjNight] = Pulled("SJ night train", TrainPaint.SjLoco, TrainNose.El18, 18.5f, TrainPaint.SjCoach, 7, false, "photos 2023-2025 (Commons: SJ Norge El 18)");
            l[SjNordland] = Pulled("Di 4 and coaches, Nordlandsbanen", TrainPaint.SjDi4, TrainNose.Di4, 20.8f, TrainPaint.SjDi4Coach, 5, false, "photo 2022 (Commons: SJ Norge Di 4)", electric: false);
            l[Go73] = Single("Sørtoget type 73", TrainPaint.GoSignatur, TrainNose.Signatur, 27.3f, 26.9f, 2, "photos 2026 (Commons: Go-Ahead Norge rolling stock)", doors: 1);
            l[GoNight] = Pulled("Sørtoget night train", TrainPaint.GoLoco, TrainNose.El18, 18.5f, TrainPaint.GoCoach, 7, false, "photos 2021 (Commons: Go-Ahead Norge El 18)");
            l[Go69] = Single("Arendalsbanen type 69", TrainPaint.Go69, TrainNose.Flat, 24.85f, 24.0f, 0, "photo 2025 (Commons: Togsett.jpg)", doors: 2);
            l[Go72] = Joined("Jærbanen type 72", TrainPaint.Go72, TrainNose.Round, 22.2f, 20.6f, 2, "assumed the operator's blue: no photo found", doors: 2, uncertain: true);
            for (int i = 0; i < l.Length; i++) l[i].Index = i;
            return l;
        }

        static TrainConsist Done(string name, List<TrainCar> cars, string source, bool electric, bool uncertain)
        {
            float at = 0, of = 0; foreach (var c in cars) of += c.Length;
            for (int i = 0; i < cars.Count; i++) { var c = cars[i]; c.From = at; c.Of = of; at += c.Length; cars[i] = c; }
            return new TrainConsist { Name = name, ColourSource = source, Cars = cars.ToArray(), Length = of, Electric = electric, Uncertain = uncertain };
        }

        /// <summary>Cars that share the bogies between them.</summary>
        static TrainConsist Joined(string name, TrainPaint paint, TrainNose nose, float end, float mid, int mids, string source, byte doors, bool electric = true, bool uncertain = false)
        {
            var l = new List<TrainCar>();
            float nosePivot = nose == TrainNose.Talent ? 3.6f : 5.2f;
            l.Add(new TrainCar { Length = end, Front = end * 0.5f - nosePivot, Rear = end * 0.5f, NoseA = nose, BogieA = true, Doors = doors, Paint = paint });
            for (int i = 0; i < mids; i++) l.Add(new TrainCar { Length = mid, Front = mid * 0.5f, Rear = mid * 0.5f, BogieA = true, Doors = doors, Pantograph = electric && i == mids / 2, Paint = paint });
            l.Add(new TrainCar { Length = end, Front = end * 0.5f, Rear = end * 0.5f - nosePivot, NoseB = nose, BogieA = true, BogieB = true, Doors = doors, Pantograph = electric && mids == 0, Paint = paint });
            return Done(name, l, source, electric, uncertain);
        }

        /// <summary>Type 76: a set of the type 75 family with a short engine car in it, on wire and on diesel.</summary>
        static TrainConsist Flirt76()
        {
            var c = new List<TrainCar>(Joined("", TrainPaint.SjFlirt, TrainNose.Flirt, 23.75f, 19.33f, 3, "", 1).Cars);
            c.Insert(3, new TrainCar { Length = 7.1f, Front = 3.55f, Rear = 3.55f, BogieA = true, Powerpack = true, Paint = TrainPaint.SjFlirt });
            return Done("SJ type 76", c, "photos 2026 (Commons: SJ Norge type 76)", true, false);
        }

        /// <summary>Cars with two bogies each.</summary>
        static TrainConsist Single(string name, TrainPaint paint, TrainNose nose, float end, float mid, int mids, string source, byte doors, bool uncertain = false)
        {
            var l = new List<TrainCar> { new TrainCar { Length = end, Front = end * 0.5f - 4.6f, Rear = end * 0.5f - 3.6f, NoseA = nose, BogieA = true, BogieB = true, Doors = doors, Pantograph = mids == 0, Paint = paint } };
            for (int i = 0; i < mids; i++) l.Add(new TrainCar { Length = mid, Front = mid * 0.5f - 3.6f, Rear = mid * 0.5f - 3.6f, BogieA = true, BogieB = true, Doors = doors, Pantograph = i == 0, Restaurant = mids == 2 && i == 1 && doors == 1, Paint = paint });
            l.Add(new TrainCar { Length = end, Front = end * 0.5f - 3.6f, Rear = end * 0.5f - 4.6f, NoseB = nose, BogieA = true, BogieB = true, Doors = doors, Paint = paint });
            return Done(name, l, source, true, uncertain);
        }

        /// <summary>An engine and coaches; Flåmsbana has one engine at each end.</summary>
        static TrainConsist Pulled(string name, TrainPaint engine, TrainNose nose, float engineLength, TrainPaint coach, int coaches, bool bothEnds, string source, bool electric = true, bool uncertain = false)
        {
            var loco = new TrainCar { Length = engineLength, Front = engineLength * 0.29f, Rear = engineLength * 0.29f, NoseA = nose, NoseB = nose, BogieA = true, BogieB = true, Loco = true, Pantograph = electric, Paint = engine };
            var l = new List<TrainCar> { loco };
            for (int i = 0; i < coaches; i++)
                l.Add(new TrainCar { Length = 25.3f, Front = 9f, Rear = 9f, BogieA = true, BogieB = true, Doors = 1, Restaurant = coaches > 6 && i == 3, Paint = coach });
            if (bothEnds) l.Add(loco);
            return Done(name, l, source, electric, uncertain);
        }

        static TrainConsist Twice(TrainConsist one, string name)
        {
            var l = new List<TrainCar>(one.Cars); l.AddRange(one.Cars);
            var c = Done(name, l, one.ColourSource, one.Electric, one.Uncertain);
            for (int i = 0; i < c.Cars.Length; i++) { c.Cars[i].From = one.Cars[i % one.Cars.Length].From; c.Cars[i].Of = one.Length; }   // each set its own paint
            return c;
        }

        const int Old75 = OldPaintToo ? Vy75Old : Vy75, Old74 = OldPaintToo ? Vy74Old : Vy74, Old73 = OldPaintToo ? Sj73Blue : Sj73White;
        static readonly int[] vy75 = { Vy75, Vy75, Vy75, Vy75, Vy75, Old75 }, vy74 = { Vy74, Vy74, Vy74, Vy74, Vy74, Old74 }, busy = { Vy74, Vy74Double, Vy74, Vy74Double, Vy74, Old74 },
            local = { Vy72, Vy69Three, Vy72, Vy75, Vy72, Vy72, Vy69Three, Vy75 }, fly = { Fly71, Fly78 }, dovre = { Old73, Old73, Sj73White };
        static readonly Dictionary<int, int[]> one = new Dictionary<int, int[]>();
        static int[] Only(int c) { if (!one.TryGetValue(c, out var a)) one[c] = a = new[] { c }; return a; }

        /// <summary>
        /// The trains that share a line's work, some of them more often; trains with the same answer may go on from one run to the next. <paramref name="night"/>: a train with
        /// sleeping cars (it runs past two in the morning); <paramref name="far"/>: the whole of a long line, not a part of it.
        /// </summary>
        public static int[] For(string op, string line, bool night, bool far)
        {
            if (op == "flt") return fly;
            if (op == "goa") return line == "L5" ? Only(Go72) : line == "R50" ? Only(Go69) : Only(night ? GoNight : Go73);
            if (op == "sjn")
            {
                if (line == "F6") return night ? Only(SjNight) : dovre;
                if (line == "F7") return Only(far ? SjNordland : Sj93);
                return Only(line == "R65" || line == "R75" ? Sj93 : Sj76);
            }
            switch (line)
            {
                case "F4": return Only(VyBergen);
                case "R45": return Only(VyFlam);
                case "R55": return Only(Vy69Two);
                case "RX11": return Only(Vy70);
                case "L1": case "L2": return local;   // (they share the platforms at Spikkestad: one comes in as the one, goes out as the other)
                case "RE10": case "RE11": return busy;
                case "RE20": case "RX20": case "F1": return vy74;
                default: return vy75;
            }
        }
    }
}
