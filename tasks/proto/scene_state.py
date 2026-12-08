"""Prototype (no Unity): sun position + MET forecast -> "scene state" for Grand Tour Norway.

Usage: python3 -I scene_state.py NAME LAT LON ALT_M LOCAL_ISO [forecast.json] [nowcast.json]
  LOCAL_ISO: Europe/Oslo wall-clock time, e.g. 2026-06-21T00:45, or "now".
Forecast files are MET Locationforecast 2.0 (compact or complete) / Nowcast 2.0 answers, read as untrusted data.
Standard library only. All numbers are a design proposal, not tuned in the game.
"""
import json
import math
import sys
from datetime import datetime, timedelta, timezone
from zoneinfo import ZoneInfo

OSLO = ZoneInfo("Europe/Oslo")


# ---------- 1. Sun position: NOAA solar calculator (Meeus-based, ~0.01 deg 1800-2100) ----------
def sun_position(lat, lon, t_utc):
    """Geometric elevation and azimuth (deg, azimuth clockwise from north) plus refraction-corrected elevation."""
    jd = t_utc.timestamp() / 86400.0 + 2440587.5
    T = (jd - 2451545.0) / 36525.0
    L0 = (280.46646 + T * (36000.76983 + 0.0003032 * T)) % 360
    M = 357.52911 + T * (35999.05029 - 0.0001537 * T)
    e = 0.016708634 - T * (0.000042037 + 0.0000001267 * T)
    Mr = math.radians(M)
    C = (math.sin(Mr) * (1.914602 - T * (0.004817 + 0.000014 * T)) + math.sin(2 * Mr) * (0.019993 - 0.000101 * T)
         + math.sin(3 * Mr) * 0.000289)
    true_long = L0 + C
    omega = 125.04 - 1934.136 * T
    app_long = true_long - 0.00569 - 0.00478 * math.sin(math.radians(omega))
    eps0 = 23 + (26 + (21.448 - T * (46.815 + T * (0.00059 - T * 0.001813))) / 60) / 60
    eps = eps0 + 0.00256 * math.cos(math.radians(omega))
    decl = math.degrees(math.asin(math.sin(math.radians(eps)) * math.sin(math.radians(app_long))))
    y = math.tan(math.radians(eps / 2)) ** 2
    L0r = math.radians(L0)
    eot = 4 * math.degrees(y * math.sin(2 * L0r) - 2 * e * math.sin(Mr) + 4 * e * y * math.sin(Mr) * math.cos(2 * L0r)
                           - 0.5 * y * y * math.sin(4 * L0r) - 1.25 * e * e * math.sin(2 * Mr))  # minutes
    minutes = t_utc.hour * 60 + t_utc.minute + t_utc.second / 60
    tst = (minutes + eot + 4 * lon) % 1440
    ha = tst / 4 - 180
    latr, dr, har = math.radians(lat), math.radians(decl), math.radians(ha)
    cosz = math.sin(latr) * math.sin(dr) + math.cos(latr) * math.cos(dr) * math.cos(har)
    zen = math.degrees(math.acos(max(-1, min(1, cosz))))
    el = 90 - zen
    az = (math.degrees(math.atan2(math.sin(har), math.cos(har) * math.sin(latr) - math.tan(dr) * math.cos(latr))) + 180) % 360
    # Atmospheric refraction (NOAA approximation) - what the eye sees; MET's sunrise API reports geometric centre.
    if el > 85: refr = 0
    elif el > 5: te = math.tan(math.radians(el)); refr = (58.1 / te - 0.07 / te ** 3 + 0.000086 / te ** 5) / 3600
    elif el > -0.575: refr = (1735 + el * (-518.2 + el * (103.4 + el * (-12.79 + el * 0.711)))) / 3600
    else: refr = (-20.772 / math.tan(math.radians(el))) / 3600
    return {"elevation": round(el, 2), "elevation_apparent": round(el + refr, 2), "azimuth": round(az, 1), "declination": round(decl, 2)}


def phase(el):
    if el >= 6: return "day"
    if el >= -0.833: return "golden"          # sun disc above the horizon, low
    if el >= -6: return "civil_twilight"
    if el >= -12: return "nautical_twilight"
    if el >= -18: return "astronomical_twilight"
    return "night"


def smooth(a, b, x):
    t = max(0.0, min(1.0, (x - a) / (b - a)))
    return t * t * (3 - 2 * t)


def lerp(a, b, t): return a + (b - a) * t


def lerp3(a, b, t): return [round(lerp(x, y, t), 3) for x, y in zip(a, b)]


# ---------- 2. Clear-sky light from elevation ----------
def clear_light(el):
    """Sun colour from a Rayleigh+aerosol transmittance over the Kasten-Young air mass, intensities in Unity units."""
    if el > -0.833:
        z = 90 - max(el, -0.5)
        am = 1 / (math.cos(math.radians(z)) + 0.50572 * (96.07995 - z) ** -1.6364)
        tau = (0.30, 0.13, 0.06)                  # extinction per air mass for R,G,B (blue scatters most)
        col = [math.exp(-k * am) for k in tau]
        m = max(col); col = [c / m for c in col]
        sun_int = 2.2 * smooth(-0.833, 12, el) * math.exp(-0.09 * am) / math.exp(-0.09)
    else:
        col, sun_int = [1.0, 0.6, 0.4], 0.0
    d = smooth(-12, 8, el)                        # sky light: civil twilight is still bright, nautical is blue, then night
    zenith = lerp3([0.015, 0.02, 0.045], [0.25, 0.45, 0.85], d)
    tw = smooth(-8, 0, el) * (1 - smooth(2, 15, el))   # the warm band on the horizon around sunrise/sunset
    horizon = lerp3(lerp3([0.03, 0.035, 0.06], [0.70, 0.80, 0.92], d), [0.95, 0.55, 0.30], 0.7 * tw)
    ambient = round(lerp(0.03, 1.0, smooth(-10, 20, el)), 3)
    # Auto-exposure target (EV100-ish): noon ~ 14, civil dusk ~ 8, nautical ~ 4, night ~ -1 (moon/stars, clamped for play)
    ev = round(lerp(-1.0, 14.0, smooth(-14, 12, el)), 1)
    return {"sun_color": [round(c, 3) for c in col], "sun_intensity": round(sun_int, 3), "sky_zenith": zenith,
            "sky_horizon": horizon, "ambient_scale": ambient, "exposure_ev": ev}


# ---------- 3. Forecast -> weather ----------
def pick(ts, t_utc):
    """The time step nearest t (within 3 h); None when the forecast does not cover t."""
    best, bd = None, None
    for step in ts:
        st = datetime.fromisoformat(step["time"].replace("Z", "+00:00"))
        d = abs((st - t_utc).total_seconds())
        if bd is None or d < bd: best, bd = step, d
    return best if bd is not None and bd <= 3 * 3600 else None


def weather_from(forecast, nowcast, t_utc):
    src = "none"
    step = None
    if nowcast:
        step = pick(nowcast["properties"]["timeseries"], t_utc)
        if step and abs((datetime.fromisoformat(step["time"].replace("Z", "+00:00")) - t_utc).total_seconds()) <= 600:
            src = "nowcast"
        else:
            step = None
    fstep = pick(forecast["properties"]["timeseries"], t_utc) if forecast else None
    if step is None and fstep is None:
        return None
    if step is None: step, src = fstep, "locationforecast"
    inst = step["data"]["instant"]["details"]
    finst = fstep["data"]["instant"]["details"] if fstep else inst
    n1 = step["data"].get("next_1_hours") or (fstep or {}).get("data", {}).get("next_1_hours") or {}
    n6 = (fstep or step)["data"].get("next_6_hours") or {}
    if n1: precip_h, symbol = n1["details"].get("precipitation_amount", 0.0), n1["summary"]["symbol_code"]
    elif n6: precip_h, symbol = n6["details"].get("precipitation_amount", 0.0) / 6, n6["summary"]["symbol_code"]
    else: precip_h, symbol = 0.0, "unknown"
    if "precipitation_rate" in inst: precip_h = inst["precipitation_rate"]   # nowcast: radar rate now
    w = {
        "source": src, "step": step["time"], "symbol_code": symbol,
        "air_temperature": inst.get("air_temperature", finst.get("air_temperature")),
        "relative_humidity": inst.get("relative_humidity", finst.get("relative_humidity")),
        "dew_point": finst.get("dew_point_temperature"),
        "cloud": finst.get("cloud_area_fraction", 0) / 100,
        "cloud_low": finst.get("cloud_area_fraction_low", -100) / 100,
        "fog_fraction": finst.get("fog_area_fraction"),
        "wind_speed": inst.get("wind_speed", finst.get("wind_speed", 0.0)), "wind_from": inst.get("wind_from_direction", finst.get("wind_from_direction", 0.0)),
        "gust": inst.get("wind_speed_of_gust", finst.get("wind_speed_of_gust")),
        "precip_mm_h": precip_h,
    }
    return w


def precip_type(temp_c, symbol):
    if "sleet" in symbol: return "sleet"
    if "snow" in symbol: return "snow"
    if "rain" in symbol: return "rain" if temp_c is None or temp_c > 1.0 else ("sleet" if temp_c > -0.5 else "snow")
    if temp_c is None: return "rain"
    return "snow" if temp_c <= 0.5 else ("sleet" if temp_c <= 2.0 else "rain")


# ---------- 4. Season / snow cover (climatological fallback, no real snow depth in the browser) ----------
def snow_climate(lat, alt, date, coastal):
    """0..1 chance of snow on the ground from a smooth season window. Tunable; checked later against NVE seNorge."""
    doy = date.timetuple().tm_yday
    # Season centre ~ mid-February; half-length grows with latitude and height, shrinks on the oceanic coast.
    half = 70 + 3.2 * (lat - 59) + 0.09 * alt - (35 if coastal else 0)    # days
    d = min(abs(doy - 46), 365 - abs(doy - 46))
    return round(1 - smooth(half - 15, half + 15, d), 2)


def leaf_state(lat, alt, date):
    """Birch/rowan colour: 0 bare, 1 green; autumn tint peaks late Sep in the south, early Sep up north and high."""
    doy = date.timetuple().tm_yday
    shift = 3.0 * (lat - 60) + 0.02 * alt      # days earlier in autumn / later in spring
    leaf_out = 135 + shift                     # ~15 May in the south lowlands
    autumn = 268 - shift                       # ~25 Sep
    if doy < leaf_out - 10 or doy > autumn + 25: return {"foliage": "bare", "autumn_tint": 0.0}
    if doy < leaf_out + 10: return {"foliage": "budding", "autumn_tint": 0.0}
    if doy < autumn - 15: return {"foliage": "green", "autumn_tint": 0.0}
    return {"foliage": "autumn", "autumn_tint": round(smooth(autumn - 15, autumn + 5, doy), 2)}


# ---------- 5. Road state and grip (multipliers on CarSim SurfaceModel.Mu, winter tyres assumed) ----------
GRIP = {  # game values (real friction: dry 0.8-1.0, wet 0.5-0.7, slush 0.3-0.4, packed snow 0.2-0.3, ice 0.05-0.15)
    "dry": 1.00, "damp": 0.95, "wet": 0.85, "standing_water": 0.75, "slush": 0.70, "packed_snow": 0.62,
    "loose_snow": 0.58, "ice": 0.45, "black_ice": 0.40,
}


def road_state(w, snow_ground, temp):
    if w is None:
        return ("packed_snow" if snow_ground > 0.6 else "dry")
    p, ty = w["precip_mm_h"], precip_type(temp, w["symbol_code"])
    if temp is not None and temp <= 0 and snow_ground > 0.5:
        if p > 0.3 and ty == "snow": return "loose_snow"
        return "packed_snow"                  # main roads: "bar veg" salted -> override to wet/dry per road class
    if temp is not None and -2 <= temp <= 1 and (w.get("relative_humidity") or 0) > 90 and p < 0.1:
        return "black_ice"
    if ty in ("sleet", "snow") and p > 0.2: return "slush"
    if p > 2.0: return "standing_water"
    if p > 0.1: return "wet"
    if (w.get("relative_humidity") or 0) > 95: return "damp"
    return "dry"


# ---------- 6. Scene state ----------
def scene(name, lat, lon, alt, local, forecast=None, nowcast=None, coastal=False):
    t_utc = local.astimezone(timezone.utc)
    sun = sun_position(lat, lon, t_utc)
    light = clear_light(sun["elevation_apparent"])
    w = weather_from(forecast, nowcast, t_utc)
    temp = w["air_temperature"] if w else None
    cloud = w["cloud"] if w else 0.3
    # Overcast: direct sun drops to ~15 %, the sky greys and darkens, exposure a stop or two down.
    direct = 1 - 0.85 * cloud ** 1.5
    light["sun_intensity"] = round(light["sun_intensity"] * direct, 3)
    grey = lerp(0.0, 0.75, cloud)
    light["sky_zenith"] = lerp3(light["sky_zenith"], [0.55 * light["ambient_scale"]] * 3, grey)
    light["exposure_ev"] = round(light["exposure_ev"] - 1.5 * cloud, 1)
    light["shadow_strength"] = round(direct, 2)
    # Fog: MET fog_area_fraction (complete) else dew-point spread; visibility -> URP exp2 density = sqrt(ln 50) / vis
    if w and w["fog_fraction"] is not None: fogf = w["fog_fraction"] / 100
    elif w and w["dew_point"] is not None and temp is not None: fogf = 1 - smooth(0.5, 3.0, temp - w["dew_point"])
    elif w: fogf = smooth(94, 100, w["relative_humidity"] or 0)
    else: fogf = 0.0
    p = w["precip_mm_h"] if w else 0.0
    ptype = precip_type(temp, w["symbol_code"]) if w else "none"
    vis = 25000 * (1 - 0.97 * fogf)            # m; 25 km clear (the game horizon caps it at ~5.6 km)
    if p > 0: vis = min(vis, (6000 if ptype == "rain" else 1500) / (1 + p))   # snow cuts visibility hardest
    vis = max(vis, 120)
    fog_density = round(math.sqrt(math.log(50)) / vis, 6)
    fog_color = lerp3(light["sky_horizon"], [0.6 * light["ambient_scale"]] * 3, 0.5 * cloud)
    snow_clim = snow_climate(lat, alt, local.date(), coastal)
    snow_ground = snow_clim
    if temp is not None:   # the forecast nudges the climate: a mild spell thins the cover, a cold one keeps it
        snow_ground = round(max(0.0, min(1.0, snow_clim - 0.08 * max(0, temp - 2) + (0.15 if ptype == "snow" and p > 0 else 0))), 2)
    road = road_state(w, snow_ground, temp)
    dark = light["exposure_ev"] < 9
    hour = local.hour + local.minute / 60
    awake = 0.25 if 1 <= hour < 6 else (0.6 if 6 <= hour < 15 else 1.0)   # share of homes up at this hour
    return {
        "place": name, "lat": lat, "lon": lon, "alt": alt,
        "local": local.isoformat(timespec="minutes"), "utc": t_utc.isoformat(timespec="minutes"),
        "sun": sun, "phase": phase(sun["elevation_apparent"]),
        "light": light,
        "fog": {"visibility_m": round(vis), "urp_exp2_density": fog_density, "color": fog_color, "valley_fog": round(fogf, 2)},
        "precipitation": {"type": ptype if p > 0.05 else "none", "mm_h": p,
                          "particles_per_m3": round(min(p, 8) * (60 if ptype == "snow" else 120)),
                          "lens_drops": round(min(1.0, p / 3), 2) if ptype in ("rain", "sleet") else 0.0},
        "wind": {"speed": w["wind_speed"] if w else 2.0, "from_deg": w["wind_from"] if w else 225,
                 "tree_sway": round(min(1.0, (w["wind_speed"] if w else 2.0) / 15), 2), "gust": w["gust"] if w else None},
        "season": {"snow_cover_climate": snow_clim, "snow_cover": snow_ground, **leaf_state(lat, alt, local.date())},
        "road": {"state": road, "grip_mul": GRIP[road], "wetness": round(min(1, p / 1.5) if ptype == "rain" else (0.6 if road in ("slush", "damp") else 0.0), 2)},
        "lights": {"dipped_always": True, "beams_visible": dark, "high_beam_allowed": dark, "street_lights_on": sun["elevation_apparent"] < -0.5 or light["exposure_ev"] < 8,
                   "windows_lit_fraction": round(0.65 * awake * (1 - smooth(-6, 4, sun["elevation_apparent"]) * (1 - 0.5 * cloud)), 2)},
        "weather": w,
    }


def load(path):
    if not path or path == "-": return None
    with open(path) as f: return json.load(f)


if __name__ == "__main__":
    name, lat, lon, alt, when = sys.argv[1], float(sys.argv[2]), float(sys.argv[3]), float(sys.argv[4]), sys.argv[5]
    fc = load(sys.argv[6]) if len(sys.argv) > 6 else None
    nc = load(sys.argv[7]) if len(sys.argv) > 7 else None
    coastal = "--coastal" in sys.argv
    local = datetime.now(OSLO).replace(second=0, microsecond=0) if when == "now" else datetime.fromisoformat(when).replace(tzinfo=OSLO)
    print(json.dumps(scene(name, lat, lon, alt, local, fc, nc, coastal), indent=1))
