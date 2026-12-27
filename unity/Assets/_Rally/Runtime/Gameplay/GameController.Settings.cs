using System;
using Rally.Core;
using Rally.Geo;
using Rally.Presentation;
using Rally.Vehicle;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Gameplay
{
    /// <summary>
    /// The SETTINGS menu (start screen, the help screen's SETTINGS button, O on a keyboard, Start on a gamepad) and the winter
    /// road under the car. The menu gathers the one-off settings: car and tyres, gearbox, sliding, time of day, camera, speedometer
    /// (DIAL / DIGITAL, localStorage rally.speedo, not in links), debug window, sound and the steering wheel's pedals, and the weather (GameController.Weather.cs); each row is a button of the HUD (Hud.uxml, settingValue) that steps its
    /// value. Saved where they always were (localStorage rally.*; the tyres in rally.tyres) and the tyres also in the link
    /// (<c>&amp;tyres=winter|studded</c>, like <c>&amp;t=</c> for the time).
    /// The winter road (Core/WinterRoads, plan_20261209_seasons_daylight_weather §3.1) is worked out once a second from the
    /// scene's date and where the car is (latitude, height, bioclimatic section O2/O3 = oceanic coast) and handed to the car
    /// with the tyres (Vehicle/TyreGrip); the start screen shows a winter notice (a click opens SETTINGS on TYRES) when the start is wintry.
    /// </summary>
    public sealed partial class GameController
    {
        Tyres tyres;
        bool jumpOn;
        /// <summary>
        /// SETTINGS > BIRDWATCHING (owner 2026-12-26: "a toggle to turn on and off birding features(show birds, but no sounds, listing and names on clicking)"): on by default, kept on the device. Off: the birds are drawn, nothing
        /// else; the list stays stored.
        /// </summary>
        bool birding = true;
        WinterRoad winter;
        float nextWinter, nextSettings;
        double winterLat;
        DateTime winterDate;

        void WireSettings()
        {
            Hud.SettingStep += StepSetting;
            Hud.SettingsOpened += RefreshSettings;
            Hud.SpeedoDial = SpeedDial.ParseDial(BrowserDom.LocalGet("rally.speedo"));   // SPEEDOMETER: DIAL (default) / DIGITAL
            WireTilt();   // GameController.Tilt.cs: STEERING: BUTTONS (default) / TILT on phones
            WireLearner();   // GameController.Learner.cs: the start screen's LEARNER: OFF / ON
            WireWheelForce();   // GameController.WheelForce.cs: WHEEL FORCE (G923 force feedback through WebHID)
            WireTopTen();   // GameController.TopTen.cs: NAME, TOP 10 LISTS and the finish screen's list
            WireBirdBook();   // GameController.BirdBook.cs: MY BIRDS
            WireRace();   // GameController.Opponents.cs: the start screen's MODE / OPPONENTS / SKILL
        }

        /// <summary>A settings row was clicked (+1) or stepped with LEFT / RIGHT (−1 / +1).</summary>
        void StepSetting(string name, int dir)
        {
            switch (name)
            {
                case "carBtn": ChooseCar(carIndex + dir); break;
                case "tyresBtn": ChooseTyres((Tyres)(((int)tyres + dir + 3) % 3)); break;
                case "gearboxBtn": ToggleGearbox(); break;
                case "slideBtn": CycleSliding(dir); break;
                case "timeBtn": if (!RefuseSkyChange()) Hud.ShowTimePicker(); break;   // a room guest: the host's (GameController.RoomSky.cs)   // the date and time popup (GameController.Time.cs)
                case "weatherBtn": ChooseWeather(WeatherChoice.Next(weatherMode, dir)); break;
                case "windBtn": ChooseWind(WindChoice.Next(windMode, dir)); break;
                case "auroraBtn": ChooseAurora(Aurora.FromIndex((Aurora.Index(auroraChoice) + dir + 3) % 3)); break;
                case "cameraBtn": if (Rig != null) Rig.CurrentMode = (CameraRig.Mode)((((int)Rig.CurrentMode - 1 + dir) % 3 + 3) % 3 + 1); SettingChosen("cam"); break;
                case "speedoBtn": Hud.SpeedoDial = !Hud.SpeedoDial; BrowserDom.LocalSet("rally.speedo", SpeedDial.ToStored(Hud.SpeedoDial)); break;   // a device preference: not in links
                case "jumpBtn": jumpOn = !jumpOn; if (car != null) car.JumpOn = jumpOn; BrowserDom.LocalSet("rally.jump", jumpOn ? "1" : "0"); break;   // a device preference: not in links
                case "birdingBtn": birding = !birding; if (!birding && named.Bird >= 0) HideName(); BrowserDom.LocalSet("rally.birding", birding ? "1" : "0"); break;   // a device preference: not in links
                case "steerBtn": StepSteer(); break;   // GameController.Tilt.cs
                case "debugBtn": Hud.DebugVisible = !Hud.DebugVisible; break;
                case "qualityBtn": StepQuality(dir); break;   // GameController.Quality.cs
                case "detailBtn": StepDetail(); break;   // GameController.PhoneBudget.cs: DETAIL RANGE
                case "trafficBtn": StepTraffic(dir); break;   // GameController.Traffic.cs
                case "soundBtn": ToggleMute(); break;
                case "wheelBtn": wheel.Relearn(); RallyLog.Info("wheel: learn the pedals again (settings)"); break;
                case "wheelForceBtn": StepWheelForce(dir); break;   // GameController.WheelForce.cs
                case "wheelConnectBtn": ConnectWheelForce(); break;
                case "cacheClearBtn": CacheClearPressed(name); break;   // GameController.Cache.cs: press twice
                case "top10Btn": case "top10ClearBtn": StepTopTen(name); break;   // GameController.TopTen.cs
                case "birdsBtn": Hud.SettingsVisible = false; ShowBirds(); break;   // GameController.BirdBook.cs
                case "raceModeBtn": case "raceOppBtn": case "raceSkillBtn": StepRace(name, dir); break;   // GameController.Opponents.cs
            }
            RefreshSettings();
        }

        bool OnStartScreen => flow.Phase == Phase.Loading || flow.Phase == Phase.Intro;

        /// <summary>The tyres: kept in localStorage and the link; changed on the start screen only (like the car).</summary>
        void ChooseTyres(Tyres t)
        {
            if (!OnStartScreen) { Say("ESC or MENU: back to the start screen to change the tyres", 2.5f); return; }
            tyres = t;
            BrowserDom.LocalSet("rally.tyres", WinterRoads.ToQuery(t));   // the address bar follows (UpdateAddress, GameController.Share.cs)
            SettingChosen("tyres");
            if (car != null) car.Tyres = t;
            RallyLog.Info($"tyres: {WinterRoads.Name(t)} (road {WinterRoads.Name(winter)})");
            ShowStartSettings();
        }

        /// <summary>Once a second: the winter road at the car (before it exists, at the start point) for the scene's date.</summary>
        void UpdateWinter()
        {
            EaseSnowSeason();        // GameController.Snow.cs
            if (Sky != null) Sky.SnowOnGround = SnowCover.CoverFromParams(snowSeason, winterHeight);
            UpdateVegetationFrame(); // GameController.Vegetation.cs: the wind's gusts, the car's capsule for the verge plants
            UpdateGroundFog();       // GameController.GroundFog.cs: fog over lakes, bogs and valley floors when the weather allows
            if (Sky != null) Sky.Sheltered = world != null && world.CameraInTube;   // tunnels: no cloud shadows or slope mist (SkyAndTime)
            if (Time.unscaledTime < nextWinter) return;
            nextWinter = Time.unscaledTime + 1f;
            float3 p = float3.zero;
            if (car != null) p = car.State.Pos;
            else if (world != null && world.IsLoaded(float2.zero)) p.y = world.HeightAt(float2.zero);
            var utm = FloatingOrigin.ToUtm(p);
            var ll = Proj.ToLatLon(utm);
            Bioclimate.At(utm, out _, out var section);
            bool coast = section == BioSection.O2 || section == BioSection.O3;
            if (Sky != null) Sky.WindPlace = PlaceWind(utm, ll, p.y, coast);   // GameController.Weather.cs
            winterDate = OsloTime.ToLocal(Sky != null ? Sky.Utc : DateTime.UtcNow).Date;
            winterLat = ll.Lat; winterHeight = p.y; winterCoast = coast;   // the TIME picker's snow word (GameController.Time.cs)
            var w = WinterRoads.At(winterDate, ll.Lat, p.y, coast, WinterClassAt(p, ll.Lat));   // the road's maintenance class (GameController.RoadsideWinter)
            SetSnowSeason(winterDate, ll.Lat, coast);
            verges?.SetDay(winterDate.DayOfYear);   // the flowering windows (VergeRules.Flowering)
            if (w != winter)
                RallyLog.Info(FormattableString.Invariant($"winter road: {WinterRoads.Name(w)} ({winterDate:yyyy-MM-dd} at {ll.Lat:0.00},{ll.Lon:0.00}, {p.y:0} m, {(coast ? "oceanic coast" : "inland")}, cover {WinterRoads.SnowCover(winterDate, ll.Lat, p.y, coast):0.00}), {WinterRoads.Name(tyres)} tyres"));
            winter = w;
            if (car != null) { car.Winter = w; car.Tyres = tyres; }
        }

        float brakeFromKmh = -1f, brakeFromDistance;
        string lastStop = "";

        /// <summary>
        /// Every frame on a stage: a full stop on the brakes from 30 km/h or more is measured (speed at the first press, metres to
        /// the stop) for the debug window and the log, to compare tyres and roads in the browser.
        /// </summary>
        void TrackBraking(in CarState s, in CarInput input)
        {
            TrackLakeIce(s);   // GameController.LakeIce.cs
            bool braking = input.Brake > 0.5f && input.Throttle == 0f && s.VF > 0.5f;
            if (braking && brakeFromKmh < 0f && s.SpeedKmh >= 30f) { brakeFromKmh = s.SpeedKmh; brakeFromDistance = s.Distance; }
            else if (!braking && brakeFromKmh >= 0f)
            {
                if (s.Speed < 0.6f)
                {
                    lastStop = FormattableString.Invariant($"{brakeFromKmh:0}-0 km/h in {s.Distance - brakeFromDistance:0.0} m ({(CarSim.IsLakeIce(s.SurfaceKind) ? SurfaceName(s, true) : WinterRoads.Name(winter))}, {WinterRoads.Name(tyres)} tyres)");
                    RallyLog.Info("brakes: " + lastStop);
                }
                brakeFromKmh = -1f;
            }
        }

        /// <summary>The HUD hint while the road is wintry: "PACKED SNOW · WINTER TYRES", summer tyres flagged.</summary>
        string WinterDebug() => $"road {WinterRoads.Name(winter)}   tyres {WinterRoads.Name(tyres)}   last stop {(lastStop.Length > 0 ? lastStop : "-")}\n";

        string RoadHint()
        {
            bool lake = car != null && CarSim.IsLakeIce(car.State.SurfaceKind);   // on a frozen lake: the ice, not the road's winter state
            return winter == WinterRoad.Bare && !lake ? ""
                : $"{(lake ? SurfaceName(car.State, true) : WinterRoads.Name(winter))} · {WinterRoads.Name(tyres)} TYRES{(tyres == Tyres.Summer ? " - SLIPPERY" : "")}";
        }

        /// <summary>Start screen: the tyre offer when the start is wintry, and the one-line summary under SETTINGS.</summary>
        void ShowStartSettings()
        {
            if (Hud == null) return;
            string note = WinterRoads.StudNote(tyres, winterDate, winterLat);
            Hud.SetTyrePrompt(winter == WinterRoad.Bare ? null : $"WINTER ROAD AT THE START: {WinterRoads.Name(winter)} · {WinterRoads.Name(tyres)} TYRES{(tyres == Tyres.Summer ? " - SLIPPERY" : "")}{(note.Length > 0 ? " · " + note : "")} · CHANGE IN SETTINGS",
                tyres == Tyres.Summer);
            string time = Sky != null ? $"{(Sky.Choice.Mode == TimeMode.Chosen ? "CHOSEN" : Sky.Choice.Mode.ToString().ToUpperInvariant())} {OsloTime.ToLocal(Sky.Utc):yyyy-MM-dd HH:mm}" : "NOW";
            Hud.SetSettingsSummary($"{(learner ? "LEARNER ON · " : "")}{WinterRoads.Name(tyres)} TYRES · {(autoShift || learner ? "AUTOMATIC" : "MANUAL")} · SLIDING {(learner ? 0 : sliding)} · TIME {time} · WEATHER {WeatherChoice.Name(weatherMode)} · QUALITY {QualityLadder.Name(qualityLevel)} · SOUND {(muted ? "OFF" : "ON")}");
        }

        /// <summary>Every row of the settings menu from the game's state (opened, changed, and once a second while open).</summary>
        void RefreshSettings()
        {
            if (Hud == null) return;
            RefreshTopTenSettings();   // GameController.TopTen.cs
            Hud.SetSetting("birdingBtn", $"BIRDWATCHING: {(birding ? "ON" : "OFF")}", birding ? "songs with the engine off, names on a click, MY BIRDS" : "birds are only seen: no songs, names or list");
            Hud.ShowSettingRow("birdsRow", birding);
            Hud.SetSetting("birdsBtn", null, $"{BirdList().Seen} of {BirdBook.SpeciesTotal} species seen");
            bool start = OnStartScreen;
            Hud.SetSetting("carBtn", $"CAR: {Garage.Info(ChosenCar).Name}", start ? Garage.Stats(CarSpec.For(ChosenCar)) : "change on the start screen (Esc)");
            string tyreNote = winter == WinterRoad.Bare
                ? "the road is bare here and now: tyres only matter on a winter road or a frozen lake" + (tyres == Tyres.Studded ? " (studs grip a little less on dry asphalt)" : "")
                : $"winter road here: {WinterRoads.Name(winter)}" + (tyres == Tyres.Summer ? " - summer tyres slide and stop much longer" : "");
            string stud = WinterRoads.StudNote(tyres, winterDate, winterLat);
            if (stud.Length > 0) tyreNote += " · " + stud;
            if (!start) tyreNote = "change on the start screen (Esc) · " + tyreNote;
            Hud.SetSetting("tyresBtn", $"TYRES: {WinterRoads.Name(tyres)}", tyreNote);
            Hud.SetGearbox(autoShift);
            Hud.SetSliding(sliding, GripMode.SlideLevels[sliding]);
            Hud.SetSetting("gearboxBtn", null, LearnerNote("the car shifts by itself") ?? "G");   // GameController.Learner.cs
            Hud.SetSetting("slideBtn", null, LearnerNote("sliding 0") ?? "how easily the tail steps out, 0-3");
            ShowTime();
            Hud.SetSetting("timeBtn", null, SkyFromHost ? "set by the host of the room: everyone in it has the same date and time" : "opens the date and time picker: season, month, day and hour");
            Hud.SetSetting("weatherBtn", "WEATHER: " + (Sky != null ? WeatherChoice.Summary(weatherMode, forecastStatus, Sky.WeatherTarget) : WeatherChoice.Name(weatherMode)), WeatherNote());
            Hud.SetSetting("windBtn", "WIND: " + WindChoice.Name(windMode), WindNote());
            Hud.SetSetting("auroraBtn", "NORTHERN LIGHTS: " + Aurora.Names[Aurora.Index(auroraChoice)], auroraChoice == null ? "as in nature: some dark, clear winter nights north of Trondheim"
                : auroraChoice.Value ? "every dark, clear night, everywhere in Norway" : "never");
            Hud.SetSetting("roadInfo", null, FormattableString.Invariant($"Road: {(winter == WinterRoad.Bare ? "BARE" : "WINTER ROAD, " + WinterRoads.Name(winter))} on {winterDate:yyyy-MM-dd} at {winterLat:0.0}° N (from the date, latitude, height and coast; the ground's snow and bare birches follow the same model)"));
            Hud.SetSetting("cameraBtn", $"CAMERA: {(Rig != null ? Rig.CurrentMode.ToString().ToUpperInvariant() : "CHASE")}", "C cycles, 1 overhead, 2 chase, 3 seat");
            Hud.SetSetting("speedoBtn", $"SPEEDOMETER: {SpeedDial.Name(Hud.SpeedoDial)}", Hud.SpeedoDial ? "round dial: needle, engine speed as the inner arc, km/h and gear inside" : "the number, the gear and an rpm bar");
            ShowSteerSetting();   // GameController.Tilt.cs
            Hud.SetSetting("jumpBtn", $"JUMP: {(jumpOn ? "ON" : "OFF")}", jumpOn ? "Space, gamepad A or triangle on a wheel makes the car jump" : "the car does not jump on Space");
            Hud.SetSetting("debugBtn", $"DEBUG WINDOW: {(Hud.DebugVisible ? "ON" : "OFF")}", "F10 or F3");
            Hud.SetSetting("qualityBtn", $"QUALITY: {QualityLadder.Name(qualityLevel)}", QualityNote());
            Hud.SetSetting("detailBtn", nearDetail ? "DETAIL RANGE: NEAR (1 KM)" : "DETAIL RANGE: FULL", DetailNote());
            Hud.SetSetting("trafficBtn", $"TRAFFIC: {trafficLevel.ToString().ToUpperInvariant()}", trafficLevel == TrafficLevel.Off ? "no other cars, cyclists or pedestrians on the roads" : $"up to {TrafficCap(trafficLevel)} cars and vans round you, and the odd cyclist and pedestrian; the cars are your own, not shared in a room" + (raceOn ? "; none during a RACE" : ""));
            Hud.SetSetting("soundBtn", $"SOUND: {(muted ? "OFF" : "ON")}", "M");
            Hud.SetSetting("wheelBtn", "STEERING WHEEL: LEARN PEDALS", wheel.Learnt != null ? "pedals learnt; press to learn them again (P)" : "press GAS, then BRAKE when the status line asks (P)");
            ShowWheelForceSetting();   // GameController.WheelForce.cs
            ShowCacheButtons();   // GameController.Cache.cs
            ShowRaceChoice();   // GameController.Opponents.cs
            ShowStartSettings();
        }

        /// <summary>Update: the settings rows once a second while the menu is open (the clock, the road under the car).</summary>
        void UpdateSettingsMenu()
        {
            if (Hud == null || !Hud.SettingsVisible || Time.unscaledTime < nextSettings) return;
            nextSettings = Time.unscaledTime + 1f;
            RefreshSettings();
        }
    }
}
