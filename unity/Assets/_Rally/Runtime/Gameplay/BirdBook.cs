using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Rally.Core;
using Rally.Geo;
using Rally.UI;
using Rally.World;

namespace Rally.Gameplay
{
    /// <summary>One sighting in MY BIRDS. Without a position it was ticked by hand.</summary>
    public sealed class BirdSighting
    {
        public BirdSpecies Species;
        public bool Male, Female;
        /// <summary>The place in words, null for a hand tick until one is typed; the player's own note.</summary>
        public string Place, Note;
        public LatLon? At;
        /// <summary>The game's date and hour there ("2026-06-10 14:00", null for a hand tick); the real date ("2026-12-25"); the car.</summary>
        public string Game, Real, Car;
        public int Count = 1;
    }

    /// <summary>
    /// MY BIRDS (owner 2026-12-25: "Add a checklist of birds seen and clicked which is stored locally. List should be editable, contain places where species was
    /// seen etc."): the sightings, oldest first, and the checklist made of them. Kept in this browser only (localStorage <see cref="StorageKey"/>,
    /// <c>{"v":1,"s":[sighting, …]}</c>, about 150 characters each); nothing of it is sent to friends or anywhere else. Pure (BirdBookTests);
    /// GameController.BirdBook.cs fills, saves and shows it.
    /// </summary>
    public sealed class BirdBook
    {
        public const string StorageKey = "rally.birds";
        /// <summary>At most so many sightings; over it <see cref="Drop"/> picks the one that goes.</summary>
        public const int MaxSightings = 1000;
        public const int MaxPlace = 60, MaxNote = 200;
        /// <summary>The same species within this of an earlier sighting on the same day of the game is that sighting again.</summary>
        public const double SamePlaceM = 1000;
        /// <summary>A place this near names the spot; farther off, up to <see cref="NearKm"/>, it is "near" it.</summary>
        public const double AtKm = 2, NearKm = 30;
        const int Version = 1;

        public readonly List<BirdSighting> All = new List<BirdSighting>();
        /// <summary>Entries of a later version of the game (a species this one does not know): not shown, written back as they were.</summary>
        readonly List<object> others = new List<object>();
        /// <summary>The save is a newer game's: shown, but not written over.</summary>
        public bool ReadOnly { get; private set; }
        /// <summary>The save could not be read at all.</summary>
        public bool Unreadable { get; private set; }

        /// <summary>The species grouped as in the owner's review figures. A new species of BirdSpecies goes into one of them; BirdBookTests names the ones left out.</summary>
        public static readonly (string Title, BirdSpecies[] Species)[] Groups =
        {
            ("BIRDS OF PREY, OWLS, GROUSE, CRANE AND HERON", new[]
            {
                BirdSpecies.GoldenEagle, BirdSpecies.WhiteTailedEagle, BirdSpecies.Osprey, BirdSpecies.Goshawk, BirdSpecies.Sparrowhawk, BirdSpecies.CommonBuzzard, BirdSpecies.RoughLeggedBuzzard,
                BirdSpecies.HenHarrier, BirdSpecies.Gyrfalcon, BirdSpecies.Peregrine, BirdSpecies.Merlin, BirdSpecies.Hobby, BirdSpecies.Kestrel, BirdSpecies.GreatGreyOwl, BirdSpecies.TawnyOwl,
                BirdSpecies.HawkOwl, BirdSpecies.ShortEaredOwl, BirdSpecies.PygmyOwl, BirdSpecies.EagleOwl, BirdSpecies.UralOwl, BirdSpecies.TengmalmsOwl, BirdSpecies.LongEaredOwl, BirdSpecies.SnowyOwl, BirdSpecies.Capercaillie, BirdSpecies.BlackGrouse, BirdSpecies.HazelGrouse, BirdSpecies.Ptarmigan,
                BirdSpecies.RockPtarmigan, BirdSpecies.Crane, BirdSpecies.GreyHeron,
            }),
            ("SWANS, GEESE, DUCKS AND DIVERS", new[]
            {
                BirdSpecies.WhooperSwan, BirdSpecies.MuteSwan, BirdSpecies.GreylagGoose, BirdSpecies.PinkFootedGoose, BirdSpecies.BarnacleGoose, BirdSpecies.BrentGoose, BirdSpecies.CanadaGoose,
                BirdSpecies.Shelduck, BirdSpecies.Mallard, BirdSpecies.Teal, BirdSpecies.Wigeon, BirdSpecies.TuftedDuck, BirdSpecies.Goldeneye, BirdSpecies.LongTailedDuck, BirdSpecies.CommonScoter,
                BirdSpecies.VelvetScoter, BirdSpecies.Eider, BirdSpecies.KingEider, BirdSpecies.Goosander, BirdSpecies.Merganser, BirdSpecies.BlackThroatedDiver, BirdSpecies.RedThroatedDiver,
                BirdSpecies.GreatNorthernDiver, BirdSpecies.GreatCrestedGrebe, BirdSpecies.SlavonianGrebe, BirdSpecies.Coot, BirdSpecies.Moorhen,
            }),
            ("SEABIRDS, GULLS AND TERNS", new[]
            {
                BirdSpecies.Cormorant, BirdSpecies.Shag, BirdSpecies.Gannet, BirdSpecies.Fulmar, BirdSpecies.Puffin, BirdSpecies.Guillemot, BirdSpecies.BlackGuillemot, BirdSpecies.Razorbill,
                BirdSpecies.LittleAuk, BirdSpecies.Gull, BirdSpecies.CommonGull, BirdSpecies.BlackHeadedGull, BirdSpecies.GreatBlackBackedGull, BirdSpecies.LesserBlackBackedGull,
                BirdSpecies.GlaucousGull, BirdSpecies.Kittiwake, BirdSpecies.ArcticTern, BirdSpecies.CommonTern, BirdSpecies.ArcticSkua, BirdSpecies.LongTailedSkua,
            }),
            ("WADERS, PIGEONS, WOODPECKERS AND CROWS", new[]
            {
                BirdSpecies.Oystercatcher, BirdSpecies.Lapwing, BirdSpecies.GoldenPlover, BirdSpecies.Dotterel, BirdSpecies.RingedPlover, BirdSpecies.Curlew, BirdSpecies.Whimbrel,
                BirdSpecies.Redshank, BirdSpecies.Greenshank, BirdSpecies.CommonSandpiper, BirdSpecies.Dunlin, BirdSpecies.PurpleSandpiper, BirdSpecies.Turnstone, BirdSpecies.RedNeckedPhalarope,
                BirdSpecies.Snipe, BirdSpecies.Woodcock, BirdSpecies.Pigeon, BirdSpecies.WoodPigeon, BirdSpecies.CollaredDove, BirdSpecies.Cuckoo, BirdSpecies.BlackWoodpecker,
                BirdSpecies.GreenWoodpecker, BirdSpecies.SpottedWoodpecker, BirdSpecies.HoodedCrow, BirdSpecies.Raven, BirdSpecies.Rook, BirdSpecies.Jackdaw, BirdSpecies.Magpie, BirdSpecies.Jay,
                BirdSpecies.SiberianJay, BirdSpecies.Nutcracker,
            }),
            ("SONGBIRDS: TITS, THRUSHES, WARBLERS, FLYCATCHERS", new[]
            {
                BirdSpecies.Tit, BirdSpecies.BlueTit, BirdSpecies.WillowTit, BirdSpecies.CrestedTit, BirdSpecies.LongTailedTit, BirdSpecies.Nuthatch, BirdSpecies.Treecreeper, BirdSpecies.Goldcrest,
                BirdSpecies.Wren, BirdSpecies.Blackbird, BirdSpecies.RingOuzel, BirdSpecies.Fieldfare, BirdSpecies.Redwing, BirdSpecies.SongThrush, BirdSpecies.Starling, BirdSpecies.Waxwing,
                BirdSpecies.Dipper, BirdSpecies.Robin, BirdSpecies.Bluethroat, BirdSpecies.Redstart, BirdSpecies.Wheatear, BirdSpecies.Whinchat, BirdSpecies.PiedFlycatcher,
                BirdSpecies.SpottedFlycatcher, BirdSpecies.WillowWarbler, BirdSpecies.Blackcap, BirdSpecies.Dunnock,
            }),
            ("SONGBIRDS: FINCHES, SPARROWS, WAGTAILS, SWALLOWS", new[]
            {
                BirdSpecies.Sparrow, BirdSpecies.TreeSparrow, BirdSpecies.Chaffinch, BirdSpecies.Brambling, BirdSpecies.Bullfinch, BirdSpecies.Greenfinch, BirdSpecies.Goldfinch, BirdSpecies.Siskin,
                BirdSpecies.Linnet, BirdSpecies.Redpoll, BirdSpecies.Crossbill, BirdSpecies.Yellowhammer, BirdSpecies.ReedBunting, BirdSpecies.SnowBunting, BirdSpecies.LaplandBunting,
                BirdSpecies.Skylark, BirdSpecies.MeadowPipit, BirdSpecies.RockPipit, BirdSpecies.Wagtail, BirdSpecies.GreyWagtail, BirdSpecies.YellowWagtail, BirdSpecies.GreatGreyShrike,
                BirdSpecies.Swallow, BirdSpecies.HouseMartin, BirdSpecies.SandMartin, BirdSpecies.Swift,
            }),
        };

        /// <summary>How many species there are to see.</summary>
        public static readonly int SpeciesTotal = Total();
        static int Total() { int n = 0; foreach (var g in Groups) n += g.Species.Length; return n; }

        /// <param name="stored">what <see cref="Stored"/> gave before; null: an empty list</param>
        public BirdBook(string stored)
        {
            if (string.IsNullOrEmpty(stored)) return;
            List<object> list;
            try
            {
                var o = Json.ParseObject(stored);
                ReadOnly = o.Num("v", Version) > Version;
                list = o.Arr("s");
            }
            catch (Exception) { list = null; }
            if (list == null) { Unreadable = !ReadOnly; return; }
            foreach (var e in list)
            {
                if (!(e is Dictionary<string, object> d)) continue;   // no sighting
                if (All.Count < MaxSightings && Read(d) is BirdSighting s) All.Add(s);
                else if (others.Count < MaxSightings) others.Add(d);
            }
        }

        static BirdSighting Read(Dictionary<string, object> d)
        {
            string id = d.Str("b");
            if (id == null || !ByName.TryGetValue(id, out var sp)) return null;
            string x = d.Str("x") ?? "";
            double n = d.Num("k", 1);
            var s = new BirdSighting
            {
                Species = BirdNames.SpeciesOf(sp), Male = x.IndexOf('m') >= 0, Female = x.IndexOf('f') >= 0,
                Place = PlainText.Clean(d.Str("n"), MaxPlace, true), Note = PlainText.Clean(d.Str("t"), MaxNote, true), Car = PlainText.Clean(d.Str("c"), 40, true),
                Game = Date(d.Str("g"), "yyyy-MM-dd HH:mm"), Real = Date(d.Str("d"), "yyyy-MM-dd"), Count = n >= 1 && n <= 9999 ? (int)n : 1,
            };
            var p = d.Arr("p");
            if (p != null && p.Count == 2 && p[0] is double lat && p[1] is double lon && Math.Abs(lat) <= 90 && Math.Abs(lon) <= 180) s.At = new LatLon(lat, lon);
            return s;
        }

        static string Date(string s, string format) => DateTime.TryParseExact(s, format, CultureInfo.InvariantCulture, DateTimeStyles.None, out _) ? s : null;

        static readonly Dictionary<string, BirdSpecies> ByName = Names();
        static Dictionary<string, BirdSpecies> Names()
        {
            var t = new Dictionary<string, BirdSpecies>(StringComparer.Ordinal);
            for (int k = 0; k < BirdRules.SpeciesCount; k++) t[((BirdSpecies)k).ToString()] = (BirdSpecies)k;
            return t;
        }

        public string Stored()
        {
            var list = new List<object>(All.Count + others.Count);
            foreach (var s in All)
            {
                var d = new Dictionary<string, object> { { "b", s.Species.ToString() } };
                if (s.Place != null) d["n"] = s.Place;
                if (s.At is LatLon p) d["p"] = new List<object> { Math.Round(p.Lat, 5), Math.Round(p.Lon, 5) };
                if (s.Game != null) d["g"] = s.Game;
                if (s.Real != null) d["d"] = s.Real;
                if (s.Male || s.Female) d["x"] = (s.Male ? "m" : "") + (s.Female ? "f" : "");
                if (s.Car != null) d["c"] = s.Car;
                if (s.Count > 1) d["k"] = s.Count;
                if (s.Note != null) d["t"] = s.Note;
                list.Add(d);
            }
            list.AddRange(others);
            return Json.Stringify(new Dictionary<string, object> { { "v", Version }, { "s", list } });
        }

        // ---- recording ----

        /// <summary>
        /// A bird clicked in the game: a new sighting, or one more on the sighting of the same species at the same place on the same day of the game.
        /// </summary>
        /// <param name="sex">'m', 'f' or ' ' (not to be told)</param>
        /// <param name="game">the game's date and time there</param>
        /// <param name="isNew">true: the first of its species</param>
        public BirdSighting See(BirdSpecies species, char sex, string place, LatLon at, DateTime game, DateTime real, string car, out bool isNew)
        {
            species = BirdNames.SpeciesOf(species);
            string day = game.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            isNew = true;
            BirdSighting s = null;
            foreach (var o in All)
            {
                if (o.Species != species) continue;
                isNew = false;
                if (o.At is LatLon p && o.Game != null && o.Game.StartsWith(day, StringComparison.Ordinal) && OsrmRouter.Haversine(p, at) <= SamePlaceM) s = o;
            }
            if (s != null) s.Count = Math.Min(s.Count + 1, 9999);
            else
            {
                s = new BirdSighting
                {
                    Species = species, Place = PlainText.Clean(place, MaxPlace, true), At = at, Game = day + game.ToString(" HH:00", CultureInfo.InvariantCulture),
                    Real = real.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), Car = car,
                };
                Add(s);
            }
            s.Male |= sex == 'm'; s.Female |= sex == 'f';
            return s;
        }

        /// <summary>A species ticked by hand: a sighting of today without a place.</summary>
        public BirdSighting Tick(BirdSpecies species, DateTime real)
        {
            var s = new BirdSighting { Species = BirdNames.SpeciesOf(species), Real = real.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) };
            Add(s);
            return s;
        }

        void Add(BirdSighting s)
        {
            All.Add(s);
            while (All.Count > MaxSightings) All.RemoveAt(Drop());
        }

        /// <summary>
        /// The one that goes when the list is full: of the species with the most sightings the oldest but its first, those with a note last. So a species is
        /// never lost, nor where it was first seen; and never the one just made.
        /// </summary>
        int Drop()
        {
            var n = new int[BirdRules.SpeciesCount];
            foreach (var s in All) n[(int)s.Species]++;
            int most = 0;
            for (int k = 1; k < n.Length; k++) if (n[k] > n[most]) most = k;
            int noted = -1; bool first = true;
            for (int i = 0; i < All.Count - 1; i++)
            {
                if ((int)All[i].Species != most) continue;
                if (first) { first = false; continue; }
                if (All[i].Note == null) return i;
                if (noted < 0) noted = i;
            }
            return noted;
        }

        // ---- editing ----

        /// <summary>What the player typed as the place; empty: no place.</summary>
        public static string CleanPlace(string typed) => PlainText.Clean(typed, MaxPlace, true);
        public static string CleanNote(string typed) => PlainText.Clean(typed, MaxNote, true);
        public void Delete(BirdSighting s) => All.Remove(s);
        /// <summary>Every sighting of a species goes: it is unticked.</summary>
        public void Untick(BirdSpecies species) => All.RemoveAll(s => s.Species == species);
        /// <summary>Everything goes, a newer game's entries too: this game's format from now on.</summary>
        public void Clear() { All.Clear(); others.Clear(); ReadOnly = false; Unreadable = false; }

        // ---- the checklist ----

        /// <summary>A species' sightings, oldest first.</summary>
        public List<BirdSighting> Of(BirdSpecies species) => All.FindAll(s => s.Species == species);

        /// <summary>How many species are seen.</summary>
        public int Seen
        {
            get
            {
                var seen = new HashSet<BirdSpecies>();
                foreach (var s in All) seen.Add(s.Species);
                return seen.Count;
            }
        }

        public enum Filter { All, Seen, NotSeen }

        /// <summary>
        /// The checklist's rows: a heading for each group ("SEABIRDS, GULLS AND TERNS   3 of 20") and its species, those the filter and the search let through; a
        /// search finds the Norwegian name, the English one and the places.
        /// </summary>
        public List<BirdListView.Row> Rows(Filter filter, string search)
        {
            search = (search ?? "").Trim();
            var of = new Dictionary<BirdSpecies, List<BirdSighting>>();
            foreach (var s in All) { if (!of.TryGetValue(s.Species, out var l)) of[s.Species] = l = new List<BirdSighting>(); l.Add(s); }
            var rows = new List<BirdListView.Row>();
            foreach (var (title, species) in Groups)
            {
                int head = rows.Count, seen = 0;
                rows.Add(default);
                foreach (var sp in species)
                {
                    of.TryGetValue(sp, out var list);
                    if (list != null) seen++;
                    if (filter != Filter.All && list != null != (filter == Filter.Seen)) continue;
                    var (no, en) = BirdNames.Of(sp);
                    if (search.Length > 0 && !Has(no, search) && !Has(en, search) && (list == null || !list.Exists(s => Has(s.Place, search)))) continue;
                    rows.Add(new BirdListView.Row { Species = (int)sp, Norwegian = Big(no), English = Big(en), Seen = list != null, Info = Info(list) });
                }
                if (rows.Count == head + 1) rows.RemoveAt(head);
                else rows[head] = new BirdListView.Row { Species = -1, Heading = $"{title}   {seen} of {species.Length}" };
            }
            return rows;
        }

        static bool Has(string text, string part) => text != null && text.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0;
        static string Big(string s) => char.ToUpperInvariant(s[0]) + s.Substring(1);

        /// <summary>"3 sightings · first 2026-12-25 · last at Dombås"</summary>
        static string Info(List<BirdSighting> list)
        {
            if (list == null) return "";
            var sb = new StringBuilder(list.Count == 1 ? "1 sighting" : list.Count + " sightings");
            string first = list.Find(s => s.Real != null)?.Real, last = list.FindLast(s => s.Place != null)?.Place;
            if (first != null) sb.Append(" · first ").Append(first);
            if (last != null) sb.Append(" · last: ").Append(last);
            return sb.ToString();
        }

        /// <summary>"In the game 2026-06-10 14:00 · male and female · counted 3 times · seen 2026-12-25 · Porsche 911"</summary>
        public static string Describe(BirdSighting s)
        {
            var parts = new List<string>();
            if (s.Game != null) parts.Add("in the game " + s.Game);
            if (s.Male || s.Female) parts.Add(s.Male && s.Female ? "male and female" : s.Male ? "male" : "female");
            if (s.Count > 1) parts.Add($"counted {s.Count} times");
            if (s.Real != null) parts.Add((s.At == null ? "ticked by hand " : "clicked ") + s.Real);
            if (s.Car != null) parts.Add(s.Car);
            return string.Join(" · ", parts);
        }

        // ---- the place in words ----

        /// <summary>
        /// Where a bird was seen: the protected area, then the village, town or city district and the town round it ("Fokstumyra naturreservat, near Dombås",
        /// "Grünerløkka, Oslo"); far from every name the coordinates.
        /// </summary>
        /// <param name="reserve">the protected area's status-line name (capitals), null outside one</param>
        /// <param name="town">the town's status-line name (capitals), null outside one</param>
        /// <param name="nearest">the nearest place and how far off it is</param>
        public static string PlaceText(string reserve, string town, string nearest, double km, LatLon at)
        {
            string where = nearest == null || km > NearKm ? null : km <= AtKm ? nearest : "near " + nearest;
            if (town != null && (where == null || km > AtKm)) where = Words(town);
            else if (town != null && !Has(nearest, town) && !Has(town, nearest)) where += ", " + Words(town);
            if (reserve != null) where = Words(reserve) + (where == null ? "" : ", " + where);
            return where ?? string.Format(CultureInfo.InvariantCulture, "{0:0.000} N, {1:0.000} E", at.Lat, at.Lon);
        }

        static readonly HashSet<string> Small = new HashSet<string>(StringComparer.Ordinal)
        {
            "naturreservat", "nasjonalpark", "landskapsvernområde", "dyrefredningsområde", "biotopvernområde", "dyrelivsfredning", "plante-", "og", "i", "på", "ved", "med",
        };

        /// <summary>A name in capitals as it is written: "MO I RANA" → "Mo i Rana", "FOKSTUMYRA NATURRESERVAT" → "Fokstumyra naturreservat".</summary>
        public static string Words(string capitals)
        {
            var words = capitals.ToLowerInvariant().Split(' ');
            for (int i = 0; i < words.Length; i++)
            {
                if (i > 0 && Small.Contains(words[i])) continue;
                var c = words[i].ToCharArray();
                for (int k = 0; k < c.Length; k++) if (k == 0 || c[k - 1] == '-' || c[k - 1] == '/' || c[k - 1] == '(') c[k] = char.ToUpperInvariant(c[k]);
                words[i] = new string(c);
            }
            return string.Join(" ", words);
        }
    }
}
