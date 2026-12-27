using System;
using System.Collections.Generic;
using Rally.Actors;
using Rally.Core;
using Rally.Geo;
using Rally.UI;
using Rally.Vehicle;
using Rally.World;

namespace Rally.Gameplay
{
    /// <summary>
    /// MY BIRDS (owner 2026-12-25): a click on a bird (GameController.AnimalNames.cs) puts it into <see cref="BirdBook"/>, kept in localStorage; the popup
    /// (UI/BirdListView) opens from SETTINGS or from the bird's name label. All of it happens on a click, nothing per frame, and nothing goes to the room.
    /// </summary>
    public sealed partial class GameController
    {
        BirdBook birdBook;
        /// <summary>The list as it stands in the browser's storage, as far as this page knows.</summary>
        string birdsStored;
        bool birdsUnsaved, birdsUnsavedSaid;

        void WireBirdBook()
        {
            Hud.NameClosed += HideName;
            Hud.BirdNameClicked += () => { int sp = named.Bird; HideName(); Hud.BirdsVisible = true; ShowBird(sp); };
            var view = Hud.Birds;
            if (view == null) return;
            view.Asked += (filter, search) => view.ShowRows(BirdSummary(), BirdWarning(), BirdList().Rows((BirdBook.Filter)filter, search));
            view.Opened += ShowBird;
            view.Ticked += TickBird;
            view.PlaceTyped += (key, text) => { ((BirdSighting)key).Place = BirdBook.CleanPlace(text); SaveBirds(); };
            view.NoteTyped += (key, text) => { ((BirdSighting)key).Note = BirdBook.CleanNote(text); SaveBirds(); };
            view.DeleteClicked += key =>
            {
                var s = (BirdSighting)key;
                Hud.Ask("DELETE THIS SIGHTING?", $"{BirdName(s.Species)}{(s.Place == null ? "" : "\n" + s.Place)}\n{BirdBook.Describe(s)}", "YES", "NO", yes =>
                {
                    if (!yes) return;
                    birdBook.Delete(s); SaveBirds();
                    if (birdBook.Of(s.Species).Count > 0) ShowBird((int)s.Species); else view.ShowList();
                });
            };
            view.DeleteAllClicked += () => Hud.Ask("DELETE ALL YOUR BIRDS?", $"{BirdSummary()}\nThey cannot be brought back.", "YES", "NO", yes =>
            {
                if (!yes) return;
                birdBook.Clear(); SaveBirds();
                RallyLog.Info("birds: MY BIRDS emptied");
                view.ShowList();
            });
            view.MapClicked += key => { var s = (BirdSighting)key; Hud.BirdsVisible = false; OpenMap(s.At, BirdName(s.Species)); };
            view.DriveClicked += async key =>
            {
                // As DRIVE THERE on one of the 50 sights: free drive from the road nearest to the place.
                var s = (BirdSighting)key;
                if (!(s.At is LatLon at)) return;
                Hud.BirdsVisible = false;
                pickedName = "to " + (s.Place ?? BirdName(s.Species)); pickedAt = at;
                await LoadStage(ShareLinks.Drive(at));
            };
        }

        /// <summary>The list, read from the browser's storage at the first need, and again when another tab has changed it.</summary>
        BirdBook BirdList(bool fresh = false)
        {
            if (birdBook != null && !fresh) return birdBook;
            string text = BrowserDom.LocalGet(BirdBook.StorageKey);
            if (birdBook != null && (text == null || text == birdsStored)) return birdBook;
            birdBook = new BirdBook(text);
            birdsStored = text;
            if (birdBook.Unreadable)
            {
                BrowserDom.LocalSet(BirdBook.StorageKey + ".unread", text);   // put aside, not written over
                RallyLog.Warn("birds: the saved list could not be read; a new one is begun");
            }
            return birdBook;
        }

        void SaveBirds()
        {
            if (birdBook.ReadOnly) return;   // a newer game's list: left as it is
            string text = birdBook.Stored();
            BrowserDom.LocalSet(BirdBook.StorageKey, text);
            birdsUnsaved = BrowserDom.LocalGet(BirdBook.StorageKey) != text;   // full or forbidden: the browser says nothing
            if (!birdsUnsaved) birdsStored = text;
            else if (!birdsUnsavedSaid) { birdsUnsavedSaid = true; RallyLog.Warn("birds: the browser's storage is full or off, MY BIRDS lasts for this visit only"); }
            Hud?.Birds?.ShowWarning(BirdWarning());
        }

        string BirdWarning() => BirdList().ReadOnly ? "This list was made by a newer version of the game: changes are not saved here."
            : birdsUnsaved ? "Not saved: this browser's storage is full or switched off. The list lasts until you close the page." : null;

        string BirdSummary()
        {
            var b = BirdList();
            return $"{b.Seen} of {BirdBook.SpeciesTotal} species seen · {(b.All.Count == 1 ? "1 sighting" : b.All.Count + " sightings")}";
        }

        static string BirdName(BirdSpecies sp) { var (no, en) = BirdNames.Of(sp); return AnimalPick.Label(no, en); }

        /// <summary>A clicked bird goes into the list; the second line of its name label.</summary>
        string SeeBird(in AnimalFound f)
        {
            var book = BirdList(true);
            var at = Proj.ToLatLon(FloatingOrigin.ToUtm(f.At));
            string near = PlaceNames.Nearest(at, out double km);
            string place = BirdBook.PlaceText(WildlifeAreas.ReserveName(at.Lat, at.Lon), WildlifeAreas.PlaceName(at.Lat, at.Lon), near, km, at);
            var s = book.See((BirdSpecies)f.Bird, f.Sex, place, at, OsloTime.ToLocal(Sky != null ? Sky.Utc : DateTime.UtcNow), DateTime.Now, car != null ? Garage.Info(car.Kind).Name : null, out bool isNew);
            SaveBirds();
            string note = isNew ? $"NEW, {book.Seen} of {BirdBook.SpeciesTotal}" : s.Count > 1 ? $"counted {s.Count} times here today" : $"sighting no. {book.Of(s.Species).Count}";
            RallyLog.Info($"birds: {s.Species}, {note}");   // never the place: the log is copied into fault reports
            return $"\n<size=80%><color=#FFC440>{note} · MY BIRDS</color></size>";
        }

        void ShowBirds()
        {
            BirdList(true);
            Hud.BirdsVisible = true;
            Hud.Birds?.ShowList();
        }

        void ShowBird(int species)
        {
            var sp = (BirdSpecies)species;
            var rows = new List<BirdListView.Sighting>();
            var list = BirdList().Of(sp);
            bool room = session != null && !session.Closed;
            for (int i = list.Count - 1; i >= 0; i--)   // newest first
                rows.Add(new BirdListView.Sighting { Key = list[i], Place = list[i].Place, Note = list[i].Note, Info = BirdBook.Describe(list[i]), Map = list[i].At != null, Drive = list[i].At != null && !room });
            Hud.Birds?.ShowSpecies(BirdName(sp), list.Count == 0 ? "" : list.Count == 1 ? "1 sighting" : $"{list.Count} sightings, newest first", rows);
        }

        /// <summary>A tick by hand is a sighting without a place; an untick deletes the species' sightings, asked first when a place or a note would go too.</summary>
        void TickBird(int species)
        {
            var sp = (BirdSpecies)species;
            var list = BirdList().Of(sp);
            if (list.Count == 0) { birdBook.Tick(sp, DateTime.Now); SaveBirds(); Hud.Birds.ShowList(); return; }
            void Untick() { birdBook.Untick(sp); SaveBirds(); Hud.Birds.ShowList(); }
            if (list.TrueForAll(s => s.At == null && s.Place == null && s.Note == null)) { Untick(); return; }
            Hud.Ask("UNTICK THIS SPECIES?", $"{BirdName(sp)}\n{(list.Count == 1 ? "Its sighting is" : $"Its {list.Count} sightings are")} deleted.", "YES", "NO", yes => { if (yes) Untick(); });
        }
    }
}
