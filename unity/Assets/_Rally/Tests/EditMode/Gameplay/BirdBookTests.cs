using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using NUnit.Framework;
using Rally.Core;
using Rally.Gameplay;
using Rally.Geo;
using Rally.Tests.Geo;
using Rally.UI;
using Rally.World;
using UnityEditor;
using UnityEngine.UIElements;

namespace Rally.Tests.Edit
{
    /// <summary>MY BIRDS (owner 2026-12-25): what a click on a bird records, the checklist, editing, the save in the browser's storage and the popup in Hud.uxml.</summary>
    public class BirdBookTests
    {
        static readonly LatLon Dombas = new LatLon(62.075, 9.125);
        static readonly DateTime Day = new DateTime(2026, 6, 10, 14, 37, 0), Real = new DateTime(2026, 12, 25, 12, 0, 0);

        static BirdSighting See(BirdBook b, BirdSpecies s, out bool isNew, char sex = ' ', LatLon? at = null, DateTime? game = null, string place = "Dombås")
            => b.See(s, sex, place, at ?? Dombas, game ?? Day, Real, "Porsche 911", out isNew);
        static LatLon North(double m) => new LatLon(Dombas.Lat + m / 111200, Dombas.Lon);

        [Test]
        public void EverySpeciesStandsOnceInTheListWithBothNames()
        {
            var listed = BirdBook.Groups.SelectMany(g => g.Species).ToList();
            var species = ((BirdSpecies[])Enum.GetValues(typeof(BirdSpecies))).Where(s => BirdNames.SpeciesOf(s) == s).ToList();
            Assert.IsEmpty(species.Except(listed), "a new species: put it into its group in BirdBook.Groups");
            CollectionAssert.AreEquivalent(species, listed, "once each, no model of its own for a female or a season");
            Assert.AreEqual(species.Count, BirdBook.SpeciesTotal);
            var rows = new BirdBook(null).Rows(BirdBook.Filter.All, "").Where(r => r.Heading == null).ToList();
            Assert.AreEqual(species.Count, rows.Count);
            Assert.IsTrue(rows.All(r => r.Norwegian.Length > 1 && r.English.Length > 1 && !r.Seen));
            Assert.AreEqual(species.Count, rows.Select(r => r.Norwegian).Distinct().Count());
        }

        [Test]
        public void AClickRecordsSpeciesPlaceTimesAndCar()
        {
            var b = new BirdBook(null);
            var s = See(b, BirdSpecies.Waxwing, out bool isNew);
            Assert.IsTrue(isNew); Assert.AreEqual(1, b.Seen);
            Assert.AreEqual(("Dombås", "2026-06-10 14:00", "2026-12-25", "Porsche 911", 1), (s.Place, s.Game, s.Real, s.Car, s.Count));
            Assert.AreEqual("in the game 2026-06-10 14:00 · clicked 2026-12-25 · Porsche 911", BirdBook.Describe(s));
            See(b, BirdSpecies.Robin, out isNew);
            Assert.IsTrue(isNew); Assert.AreEqual(2, b.Seen);
        }

        [Test]
        public void FemalesAndWinterBirdsAreTheirSpeciesAndTheSexIsKept()
        {
            var b = new BirdBook(null);
            See(b, BirdSpecies.Mallard, out _, 'm');
            var s = See(b, BirdSpecies.MallardHen, out bool isNew, 'f');
            Assert.IsFalse(isNew); Assert.AreEqual(1, b.Seen); Assert.AreEqual(1, b.All.Count);
            Assert.IsTrue(s.Male && s.Female); StringAssert.Contains("male and female", BirdBook.Describe(s));
            See(b, BirdSpecies.PtarmiganWhite, out _);
            Assert.AreEqual(BirdSpecies.Ptarmigan, b.All.Last().Species);
            See(b, BirdSpecies.GreatNorthernDiverSummer, out _);
            Assert.AreEqual(BirdSpecies.GreatNorthernDiver, b.All.Last().Species);
            Assert.IsFalse(b.All.Last().Male || b.All.Last().Female, "not to be told");
        }

        [Test]
        public void TheSamePlaceOnTheSameDayOfTheGameIsCounted()
        {
            var b = new BirdBook(null);
            See(b, BirdSpecies.Crane, out _);
            var s = See(b, BirdSpecies.Crane, out bool isNew, at: North(900), game: Day.AddHours(5), place: "Dovre");
            Assert.IsFalse(isNew); Assert.AreEqual((1, 2, "Dombås"), (b.All.Count, s.Count, s.Place));
            s.Place = "my marsh";
            See(b, BirdSpecies.Crane, out _); Assert.AreEqual((1, 3), (b.All.Count, s.Count), "a place renamed is still the place");
            See(b, BirdSpecies.Crane, out _, at: North(1100)); Assert.AreEqual(2, b.All.Count, "another place");
            See(b, BirdSpecies.Crane, out isNew, game: Day.AddDays(1)); Assert.AreEqual(3, b.All.Count, "another day");
            Assert.IsFalse(isNew);
            StringAssert.StartsWith("3 sightings · first 2026-12-25 · last: Dombås", b.Rows(BirdBook.Filter.Seen, "")[1].Info);
        }

        [Test]
        public void ByHandTickedAndUntickedAndDeleted()
        {
            var b = new BirdBook(null);
            var s = b.Tick(BirdSpecies.Puffin, Real);
            Assert.AreEqual(1, b.Seen); Assert.IsNull(s.Place); Assert.IsNull(s.At); Assert.AreEqual("ticked by hand 2026-12-25", BirdBook.Describe(s));
            See(b, BirdSpecies.Puffin, out bool isNew); Assert.IsFalse(isNew); Assert.AreEqual(2, b.All.Count, "a hand tick has no place to be the same as");
            b.Delete(s); Assert.AreEqual(1, b.All.Count); Assert.AreEqual(1, b.Seen);
            b.Untick(BirdSpecies.Puffin); Assert.AreEqual(0, b.Seen);
            See(b, BirdSpecies.Robin, out _); b.Clear(); Assert.AreEqual(0, b.All.Count);
        }

        [Test]
        public void TypedTextIsShortPlainAndMayBeEmpty()
        {
            Assert.AreEqual(BirdBook.MaxPlace, BirdBook.CleanPlace(new string('x', 500)).Length);
            Assert.AreEqual(BirdBook.MaxNote, BirdBook.CleanNote(new string('x', 500)).Length);
            Assert.AreEqual("b Røst  /b", BirdBook.CleanPlace("<b>Røst\n</b>"));
            Assert.IsNull(BirdBook.CleanNote("  "));
        }

        [Test]
        public void TheSaveGoesRoundAndIsSmall()
        {
            var b = new BirdBook(null);
            var s = See(b, BirdSpecies.Eider, out _, 'f', place: "Fokstumyra naturreservat, near Dombås");
            s.Note = "\"three\" \\ of them, æøå"; s.Count = 7;
            b.Tick(BirdSpecies.Puffin, Real).Place = "Røst";
            var back = new BirdBook(b.Stored());
            Assert.AreEqual(b.Stored(), back.Stored()); Assert.AreEqual(2, back.All.Count);
            var r = back.All[0];
            Assert.AreEqual((s.Species, s.Place, s.Note, s.Game, s.Real, s.Car, 7, false, true), (r.Species, r.Place, r.Note, r.Game, r.Real, r.Car, r.Count, r.Male, r.Female));
            Assert.AreEqual(s.At.Value.Lat, r.At.Value.Lat, 1e-5); Assert.AreEqual(s.At.Value.Lon, r.At.Value.Lon, 1e-5);
            Assert.AreEqual("Røst", back.All[1].Place); Assert.IsNull(back.All[1].At);
            Assert.Less(new BirdBook(b.Stored()).Stored().Length, 450);
        }

        [Test]
        public void ABrokenOrUnknownRecordLosesOnlyItself()
        {
            const string good = "{\"b\":\"Robin\",\"n\":\"Oslo\",\"p\":[59.9,10.7],\"g\":\"2026-06-10 14:00\",\"d\":\"2026-12-25\"}";
            var b = new BirdBook("{\"v\":1,\"s\":[7,null,\"x\"," + good + ",{\"b\":\"Dodo\",\"n\":\"Mauritius\"},{\"b\":\"Wren\",\"p\":[1e9,\"a\"],\"g\":\"yesterday\",\"k\":-3,\"n\":[1]}]}");
            Assert.AreEqual(2, b.All.Count); Assert.AreEqual("Oslo", b.All[0].Place);
            var wren = b.All[1];
            Assert.AreEqual((BirdSpecies.Wren, 1), (wren.Species, wren.Count)); Assert.IsNull(wren.At); Assert.IsNull(wren.Game); Assert.IsNull(wren.Place);
            StringAssert.Contains("\"Dodo\",\"n\":\"Mauritius\"", b.Stored(), "a species of a later version is kept for it");
            StringAssert.Contains("\"b\":\"Robin\"", b.Stored(), "by its name, never its number: the list lives through new species");
            var many = new BirdBook("{\"v\":1,\"s\":[" + string.Join(",", Enumerable.Range(0, 900).Select(i => $"{{\"b\":\"New{i}\"}}")) + "]}");
            many = new BirdBook(many.Stored()); StringAssert.Contains("\"New0\"", many.Stored()); StringAssert.Contains("\"New899\"", many.Stored());
            foreach (var junk in new[] { "no json", "[]", "{\"v\":1}", "{\"v\":1,\"s\":5}" })
            {
                var j = new BirdBook(junk);
                Assert.IsTrue(j.Unreadable, junk); Assert.AreEqual(0, j.All.Count);
            }
            Assert.IsFalse(new BirdBook(null).Unreadable); Assert.IsFalse(new BirdBook("").Unreadable);
            var newer = new BirdBook("{\"v\":2,\"s\":[" + good + "]}");
            Assert.IsTrue(newer.ReadOnly); Assert.AreEqual(1, newer.All.Count);
        }

        [Test]
        public void AFullListDropsTheOldestOfTheMostSeenAndNeverASpecies()
        {
            var b = new BirdBook(null);
            var rare = See(b, BirdSpecies.Gyrfalcon, out _);
            var first = See(b, BirdSpecies.Gull, out _);
            var noted = See(b, BirdSpecies.Gull, out _, game: Day.AddDays(1)); noted.Note = "keep me";
            var plain = See(b, BirdSpecies.Gull, out _, game: Day.AddDays(2));
            for (int i = 3; b.All.Count < BirdBook.MaxSightings; i++) See(b, BirdSpecies.Gull, out _, game: Day.AddDays(i));
            var last = See(b, BirdSpecies.Wren, out bool isNew);
            Assert.IsTrue(isNew); Assert.AreEqual(BirdBook.MaxSightings, b.All.Count);
            CollectionAssert.DoesNotContain(b.All, plain);
            foreach (var s in new[] { rare, first, noted, last }) CollectionAssert.Contains(b.All, s);
            foreach (var s in b.All.Where(x => x.Species == BirdSpecies.Gull)) s.Note = "n";
            last = See(b, BirdSpecies.Robin, out _);
            Assert.AreEqual(BirdBook.MaxSightings, b.All.Count); CollectionAssert.DoesNotContain(b.All, noted, "all with a note: the oldest"); CollectionAssert.Contains(b.All, last);
            foreach (var s in b.All) { s.Note = null; s.Place = new string('å', BirdBook.MaxPlace); }
            Assert.Less(b.Stored().Length, 300_000, "a full list is a small part of the 5 million characters a browser keeps");
        }

        [Test]
        public void TheFilterAndTheSearch()
        {
            var b = new BirdBook(null);
            See(b, BirdSpecies.Waxwing, out _, place: "Lillehammer"); b.Tick(BirdSpecies.Puffin, Real);
            string Names(BirdBook.Filter f, string q) => string.Join(",", b.Rows(f, q).Where(r => r.Heading == null).Select(r => r.English));
            Assert.AreEqual("Puffin,Bohemian waxwing", Names(BirdBook.Filter.Seen, ""));
            Assert.AreEqual(BirdBook.SpeciesTotal - 2, b.Rows(BirdBook.Filter.NotSeen, "").Count(r => r.Heading == null));
            Assert.AreEqual("Bohemian waxwing", Names(BirdBook.Filter.All, " SIDENSV "));
            Assert.AreEqual("Bohemian waxwing", Names(BirdBook.Filter.All, "lilleh"), "a place");
            Assert.AreEqual("", Names(BirdBook.Filter.NotSeen, "sidensvans"));
            Assert.IsEmpty(b.Rows(BirdBook.Filter.All, "zzz"), "no heading without a bird under it");
            Assert.AreEqual($"SEABIRDS, GULLS AND TERNS   1 of {BirdBook.Groups[2].Species.Length}", b.Rows(BirdBook.Filter.Seen, "")[0].Heading);
        }

        [Test]
        public void ThePlaceInWords()
        {
            Assert.AreEqual("Fokstumyra naturreservat, near Dombås", BirdBook.PlaceText("FOKSTUMYRA NATURRESERVAT", null, "Dombås", 8, Dombas));
            Assert.AreEqual("Grünerløkka, Oslo", BirdBook.PlaceText(null, "OSLO", "Grünerløkka", 0.4, Dombas));
            Assert.AreEqual("Oslo", BirdBook.PlaceText(null, "OSLO", "Oslo", 0.4, Dombas));
            Assert.AreEqual("Lillehammer", BirdBook.PlaceText(null, "LILLEHAMMER", "Fåberg", 3, Dombas));
            Assert.AreEqual("Dombås", BirdBook.PlaceText(null, null, "Dombås", 1, Dombas));
            Assert.AreEqual("62.075 N, 9.125 E", BirdBook.PlaceText(null, null, "Dombås", 90, Dombas));
            Assert.AreEqual("62.075 N, 9.125 E", BirdBook.PlaceText(null, null, null, 0, Dombas));
            Assert.AreEqual("Mo i Rana", BirdBook.Words("MO I RANA")); Assert.AreEqual("Børgefjell/Burkijen nasjonalpark", BirdBook.Words("BØRGEFJELL/BURKIJEN NASJONALPARK"));
            var places = PlaceNames.Parse("A\t62.0\t9.0\nB\t62.1\t9.0\n");
            Assert.AreEqual("A", PlaceNames.Nearest(places, new LatLon(62.01, 9.0), out double km)); Assert.AreEqual(1.11, km, 0.01);
        }

        [Test]
        public void ClearCacheKeepsTheBirds()
        {
            BrowserDom.LocalSet(BirdBook.StorageKey, "kept");
            try
            {
                var cache = new GeoCache(new MemoryBackend());
                cache.Fetch("a", () => System.Threading.Tasks.Task.FromResult(new byte[10]), "data").Sync();
                Assert.AreEqual(1, cache.ClearUnpinned().Sync());
                Assert.AreEqual("kept", BrowserDom.LocalGet(BirdBook.StorageKey), "CLEAR CACHE empties the map data's store, not the list");
            }
            finally { BrowserDom.LocalSet(BirdBook.StorageKey, ""); }
            string page = File.ReadAllText("Assets/WebGLTemplates/Rally/index.html");
            StringAssert.DoesNotContain("localStorage.clear", page);
            // The page reads the list (25 BIRD SITES counts the species clicked at each) and never writes or removes it.
            string read = $"JSON.parse(stored('{BirdBook.StorageKey}'))";
            StringAssert.Contains(read, page);
            foreach (string line in page.Replace(read, "").Split('\n'))
                Assert.IsFalse(System.Text.RegularExpressions.Regex.IsMatch(line, "['\"]" + System.Text.RegularExpressions.Regex.Escape(BirdBook.StorageKey) + "['\"]"), line);
        }

        static XElement Doc => XDocument.Load("Assets/_Rally/Runtime/UI/Hud.uxml").Root;
        static string Class(XElement e) => (string)e.Attribute("class") ?? "";

        [Test]
        public void EveryPopupHasTheRedXLastInItsBar()
        {
            var popups = Doc.Descendants().Where(e => Class(e).Split(' ').Contains("helpOverlay") && !Class(e).Contains("finishOverlay")).ToList();
            CollectionAssert.Contains(popups.Select(e => (string)e.Attribute("name")).ToList(), "birdOverlay");
            foreach (var p in popups)
            {
                var bar = p.Descendants().First(e => Class(e) == "helpBar").Elements().ToList();
                StringAssert.Contains("closeX", Class(bar.Last()), (string)p.Attribute("name"));
                Assert.IsTrue(bar.Any(e => Class(e) == "logSpacer"), (string)p.Attribute("name") + ": pushed right by the spacer");
            }
            StringAssert.Contains("birdsBtn", string.Join(" ", Doc.Descendants().First(e => (string)e.Attribute("name") == "settingsOverlay").Descendants().Select(e => (string)e.Attribute("name"))));
        }

        [Test]
        public void ThePopupShowsTheListASpeciesAndTextAsText()
        {
            var overlay = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/_Rally/Runtime/UI/Hud.uxml").CloneTree().Q("birdOverlay");
            var view = new BirdListView(overlay);
            var book = new BirdBook(null);
            See(book, BirdSpecies.Waxwing, out _);
            var asked = new List<(int, string)>();
            view.Asked += (f, q) => { asked.Add((f, q)); view.ShowRows("s", null, book.Rows((BirdBook.Filter)f, q)); };
            view.ShowList();
            Assert.AreEqual((0, ""), asked.Single()); Assert.IsFalse(view.SpeciesOpen);
            var list = overlay.Q<ListView>("birdList");
            int lines = BirdBook.SpeciesTotal + BirdBook.Groups.Length;
            Assert.AreEqual(lines, list.itemsSource.Count, "every species, under a heading for each group");
            var row = list.makeItem();
            for (int i = 0; i < lines; i++) list.bindItem(row, i);
            Assert.AreEqual(BirdNames.Of(BirdBook.Groups.Last().Species.Last()).en.ToLowerInvariant(), row.Q<Label>(className: "birdEn").text.ToLowerInvariant());
            view.ShowSpecies("Sidensvans", "1 sighting", new[] { new BirdListView.Sighting { Key = book.All[0], Place = "a", Note = "<b>b", Info = "<i>", Map = true, Drive = false } });
            Assert.IsTrue(view.SpeciesOpen);
            var card = overlay.Q(className: "birdCard");
            CollectionAssert.AreEqual(new[] { "SHOW ON MAP", "DELETE" }, card.Query<Button>().ToList().Select(x => x.text).ToList(), "no DRIVE THERE in a friends' room");
            CollectionAssert.AreEqual(new[] { "a", "<b>b" }, card.Query<TextField>().ToList().Select(x => x.value).ToList());
            Assert.IsTrue(card.Query<TextField>().ToList().All(x => x.maxLength == BirdBook.MaxPlace || x.maxLength == BirdBook.MaxNote));
            Assert.IsFalse(card.Q<Label>(className: "birdInfo").enableRichText);
            view.ShowList(); Assert.IsFalse(view.SpeciesOpen);
        }
    }
}
