using System;
using Rally.Core;
using Rally.Net;
using UnityEngine;

namespace Rally.Gameplay
{
    /// <summary>
    /// One sky for a room (owner 2026-12-17, Net/RoomSky): the host sends its TIME choice, the scene's moment on its clock, the
    /// WEATHER choice and its MET forecast whenever one of them or the start point changes; every guest draws exactly that (it
    /// asks MET for nothing of its own) and keeps the scene's clock on the host's, through the heartbeat's clock alignment, so the
    /// sun, the weather along the forecast, the snow and the winter road stay the same for the whole stage. A guest's TIME and
    /// WEATHER rows say "set by the host" and do not change anything. A host on an older build sends nothing: the guest keeps its own.
    /// </summary>
    public sealed partial class GameController
    {
        /// <summary>Host: the last sky sent; guest: the host's.</summary>
        RoomSky roomSky;
        /// <summary>Host: what the last sky was made from (a change sends a new one).</summary>
        object roomSkyKey;
        float nextRoomSky;

        /// <summary>A guest whose host sends the sky: TIME and WEATHER are the host's.</summary>
        bool SkyFromHost => session != null && !session.Closed && !session.IsHost && roomSky != null;

        const string SetByHost = "SET BY THE HOST OF THE ROOM";

        /// <summary>A guest's own sky, kept while it follows the host's (Net/GuestSky).</summary>
        readonly GuestSky guestSky = new GuestSky();

        /// <summary>
        /// The room is over for us (LEAVE ROOM, NewSession, the session closed; UpdateRoomSky checks every half second): the room's
        /// sky is forgotten and a guest gets its own back, the TIME choice, WEATHER choice, forecast and forced extras it had when the
        /// host's first sky arrived (2026-12-18: before, only NewSession came here, and after Close SkyFromHost was false, so a guest
        /// kept the host's weather and time).
        /// </summary>
        void LeaveRoomSky()
        {
            roomSky = null; roomSkyKey = null; nextRoomSky = 0f;
            var own = guestSky.Release();
            if (own == null || Sky == null) return;
            weatherMode = own.Weather;
            Sky.WeatherMode = own.Weather;
            windMode = Sky.WindMode = own.Wind;
            Sky.Forecast = own.Forecast;
            forecastStatus = own.Status;
            auroraChoice = Sky.ForceAurora = own.ForceAurora; Sky.PrecipForced = own.Precip; Sky.MistForced = own.Mist; groundFogForced = own.GroundFog;
            Sky.Choose(own.Choice);   // our own TIME choice, resolved now (NOW is now again)
            forecastUrl = null;
            EnsureForecast();          // a fresh forecast for our own choice and place
            nextWinter = 0f;
            ShowTime();
            RallyLog.Info($"room: own time and weather back: {WeatherChoice.Name(own.Weather)}, {Describe()}");
        }

        /// <summary>Our sky now, before the host's first one replaces it.</summary>
        RoomSky OwnSky() => new RoomSky
        {
            Choice = Sky.Choice, SceneUtc = Sky.Utc, Weather = weatherMode, Wind = windMode, Status = forecastStatus, Forecast = Sky.Forecast,
            ForceAurora = Sky.ForceAurora, Precip = Sky.PrecipForced, Mist = Sky.MistForced, GroundFog = groundFogForced,
        };

        void OnRoomSky(RoomSky s)
        {
            bool first = roomSky == null;
            if (Sky != null) guestSky.Follow(OwnSky);
            roomSky = s;
            ApplyRoomSky();
            RallyLog.Info($"room: time and weather from the host: {(s.Choice.Mode == TimeMode.Chosen ? "CHOSEN" : s.Choice.Mode.ToString().ToUpperInvariant())} {OsloTime.ToLocal(s.SceneUtc):yyyy-MM-dd HH:mm}, {WeatherChoice.Name(s.Weather)}{(s.Forecast != null ? $", forecast {s.Forecast.Steps.Count} steps" : "")}");
            if (first) Say("TIME AND WEATHER: " + SetByHost, 3f);
        }

        /// <summary>Guest: the host's sky on ours (on arrival and after a stage load, which places the sun and weather afresh).</summary>
        void ApplyRoomSky()
        {
            if (!SkyFromHost || Sky == null) return;
            var s = roomSky;
            weatherMode = s.Weather;   // not saved: the guest's own choice comes back when it leaves the room
            Sky.WeatherMode = s.Weather;
            windMode = Sky.WindMode = s.Wind;
            Sky.Forecast = s.Forecast;
            forecastStatus = s.Status;
            forecastUrl = null;        // a forecast of our own still on its way is dropped (LoadForecast)
            auroraChoice = Sky.ForceAurora = s.ForceAurora;
            Sky.PrecipForced = s.Precip;
            Sky.MistForced = s.Mist;
            groundFogForced = s.GroundFog;
            Sky.Pin(s.Choice, s.UtcAtLocal(PeerBridge.NowMs, session.Clock));
            nextWinter = 0f;           // snow, leaves and the winter road for the host's date from the next frame
        }

        /// <summary>Every frame (twice a second): the host sends a changed sky and keeps its own clock on it; a guest follows the host's clock.</summary>
        void UpdateRoomSky()
        {
            if (guestSky.Following && GuestSky.Ended(session)) LeaveRoomSky();   // however the room ended
            if (session == null || session.Closed || Sky == null || Time.unscaledTime < nextRoomSky) return;
            nextRoomSky = Time.unscaledTime + 0.5f;
            if (!session.IsHost) { if (roomSky != null) FollowClock(roomSky.Choice, roomSky.UtcAtLocal(PeerBridge.NowMs, session.Clock)); return; }
            if (world == null || (hereFix && !hereSettled)) return;   // the room's stage is not set yet (NewSession / LoadHere send the route)
            var key = (Sky.Choice, Sky.LatitudeDeg, Sky.LongitudeDeg, loadGeneration, weatherMode, windMode, forecastStatus, Sky.Forecast, Sky.ForceAurora, Sky.PrecipForced, Sky.MistForced, groundFogForced);
            if (roomSky != null && key.Equals(roomSkyKey))
            {
                FollowClock(Sky.Choice, roomSky.UtcAtHost(PeerBridge.NowMs));   // the room's clock runs in real time, also while the host pauses
                return;
            }
            roomSkyKey = key;
            roomSky = new RoomSky
            {
                Choice = Sky.Choice, SceneUtc = Sky.Utc, HostAtMs = PeerBridge.NowMs, Weather = weatherMode, Wind = windMode, Status = forecastStatus,
                Forecast = RoomSky.Slice(Sky.Forecast, Sky.Utc), ForceAurora = Sky.ForceAurora, Precip = Sky.PrecipForced, Mist = Sky.MistForced, GroundFog = groundFogForced,
            };
            session.SendSky(roomSky);
        }

        /// <summary>The scene's clock back on the room's when it is off by more than half a second (a pause, the heartbeat's first alignment).</summary>
        void FollowClock(TimeChoice choice, DateTime utc)
        {
            if (Math.Abs((Sky.Utc - utc).TotalSeconds) > 0.5 || !choice.Equals(Sky.Choice)) Sky.Pin(choice, utc);
        }

        /// <summary>ChooseTime / ChooseWeather / the TIME row: a guest cannot change the room's sky.</summary>
        bool RefuseSkyChange()
        {
            if (!SkyFromHost) return false;
            Say("TIME AND WEATHER ARE " + SetByHost, 3f);
            ShowTime();
            return true;
        }
    }
}
