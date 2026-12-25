using System;
using System.Collections.Generic;
using Unity.Mathematics;

namespace Rally.World
{
    /// <summary>
    /// Where in Norway and through which winters the birds live (owner 2026-12-25: "Make sure other species are distributed approximately correctly according to season"):
    /// the parts of the country the rates and shares of BirdRules.cs ask for, and the migrants of which some stay the winter on the coast. Set from the species' share of
    /// all bird records by month and region (GBIF.org, mostly Artsobservasjoner; BirdRangeTests holds the rules against them) and the texts of Store norske leksikon.
    /// A site without a longitude (0: some tests) is in no part of the country.
    /// </summary>
    public static partial class BirdRules
    {
        /// <summary>The outer west coast from Karmøy to Stad with its islands and fjord mouths: little forest game, no bogs with cranes.</summary>
        static bool OuterWest(in BirdSite s) => s.Lon > 4 && s.Lon < 6.4 && s.Lat >= 59.0 && s.Lat < 62.2;
        /// <summary>The far north's inland (Karasjok, Pasvik, inner Troms): birch and pine, few of the coast's farm birds.</summary>
        static bool InnerNorth(in BirdSite s) => s.Lat > 66 && s.SeaM >= FarSea;
        /// <summary>The coast of East Finnmark: treeless heath.</summary>
        static bool Varanger(in BirdSite s) => s.Lat > 69.8 && s.Lon > 23 && s.SeaM < FarSea;

        /// <summary>The coast from Lindesnes to Østfold: colder winters than the west's, few waders stay.</summary>
        static bool Skagerrak(in BirdSite s) => s.Lon > 7.2 && s.Lat < 60.2;

        /// <summary>How mild the winter is for a bird that stays (0..1): all along the coast from Jæren to Stad, less on the Skagerrak, by the Oslofjord and to the north; 0 inland and uphill.</summary>
        static float Mild(in BirdSite s)
        {
            if (s.Lon < 4 || s.SeaM >= FarSea || s.GroundM > 200f) return 0f;
            if (s.Lon < 7.2 && s.Lat < 62.6) return 1f;
            if (s.Lon > 7 && s.Lat < 61) return s.Lat < 59.2 ? 0.8f : 0.5f;
            return math.lerp(0.6f, 0.15f, Ramp((float)s.Lat, 65f, 70f));
        }

        /// <summary>
        /// Migrants of which a part stays the winter: that part of the summer's numbers where it is mildest (<see cref="Mild"/>), and between which latitudes the winterers
        /// thin out. The small birds, the pigeon and the shore's in winter share the groups of the tits, crows and gulls instead (Share): their summer hosts are gone.
        /// </summary>
        static readonly Dictionary<BirdSpecies, (float part, float full, float none)> Winterers = new Dictionary<BirdSpecies, (float, float, float)>
        {
            { BirdSpecies.Fieldfare, (0.12f, 70f, 72f) }, { BirdSpecies.Redwing, (0.06f, 63f, 66f) }, { BirdSpecies.Chaffinch, (0.1f, 66f, 70f) }, { BirdSpecies.Starling, (0.12f, 66f, 70f) },
            { BirdSpecies.GreylagGoose, (0.2f, 60.5f, 63f) }, { BirdSpecies.CanadaGoose, (0.4f, 64f, 65.5f) }, { BirdSpecies.Lapwing, (0.12f, 59.2f, 60f) }, { BirdSpecies.Curlew, (0.25f, 69.5f, 70f) },
            { BirdSpecies.TuftedDuck, (0.6f, 64f, 66f) }, { BirdSpecies.Wigeon, (0.5f, 63.5f, 65f) }, { BirdSpecies.Teal, (0.3f, 63.5f, 66f) }, { BirdSpecies.BlackHeadedGull, (0.12f, 64f, 68f) },
            { BirdSpecies.Coot, (0.7f, 61.5f, 63f) }, { BirdSpecies.Moorhen, (0.5f, 62.5f, 64f) }, { BirdSpecies.GreatCrestedGrebe, (0.5f, 60f, 61f) },
            { BirdSpecies.CommonBuzzard, (0.4f, 60.2f, 61f) }, { BirdSpecies.HenHarrier, (0.6f, 59f, 59.2f) }, { BirdSpecies.Woodcock, (0.3f, 63.5f, 66f) }, { BirdSpecies.GreyWagtail, (0.3f, 61f, 63f) },
        };
        static readonly (float part, float full, float none)[] WinterersOf = WintererTable();
        static (float, float, float)[] WintererTable() { var t = new (float, float, float)[SpeciesCount]; foreach (var kv in Winterers) t[(int)kv.Key] = kv.Value; return t; }

        /// <summary>Share of a species' full numbers at a place and date (0..1; residents 1): its arrival and departure there, and the few that stay the winter.</summary>
        public static float Season(BirdSpecies sp, in BirdSite s, DateTime local)
        {
            float r = Travels(sp, s, local);
            var w = WinterersOf[(int)sp];
            if (w.part > 0f) return math.max(r, sp == BirdSpecies.Curlew && Skagerrak(s) ? 0f : w.part * Mild(s) * South(s, w.full, w.none));
            if (sp == BirdSpecies.Kittiwake) return math.max(r, s.SeaShare > 0f && s.Lat > 62 ? 0.08f : 0f);   // most are out on the ocean in winter
            if (sp == BirdSpecies.Waxwing && Taiga(s) && local.Month >= 5 && local.Month <= 9) return math.max(r, 0.3f);
            return r;
        }

        /// <summary>Pasvik's and inner Finnmark's woods: the waxwing breeds there.</summary>
        static bool Taiga(in BirdSite s) => s.Lat > 68.5 && s.Lon > 22 && s.SeaM >= FarSea;
    }
}
