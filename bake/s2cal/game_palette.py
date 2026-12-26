"""The game's ground colours as linear albedo (plan §1), measured from the repo, not copied by hand.

Near layers: mean of each frame of unity/Assets/_Rally/Settings/Terrain/GroundAlbedo.png (the GroundTextures.cs texture
array, sRGB -> linear), with the heath olive shift that TerrainClipmap.shader applies to layer 5. Far terrain: the
constants of Resources/Far/TerrainFar.shader (linear). Position-dependent modulations (macro noise, crop tints, verge
bands, crown darkening) average to ~1 and are left out.
"""
import os
import warnings
import numpy as np
warnings.filterwarnings("ignore", message="Dataset has no geotransform")
from s2cal import srgb_decode

ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..")
PNG = os.path.join(ROOT, "unity/Assets/_Rally/Settings/Terrain/GroundAlbedo.png")
LAYERS = ["grass", "conifer_floor", "birch_floor", "field", "rock", "heath", "bog", "snow", "gravel"]

FAR = {   # TerrainFar.shader, Sentinel-2 calibrated 2026-12-14 (report §4); before: conifer 0.035,0.060,0.030, birch
          # 0.085,0.115,0.045, heath mid 0.185,0.185,0.1275, rock 0.19,0.19,0.18
    "far_conifer": (0.034, 0.044, 0.019),   # hue 2026-12-26: the bands converted to sRGB (tasks/report_20261226_natural_colours.md)
    "far_birch": (0.060, 0.077, 0.026),
    "far_heath": (0.111, 0.118, 0.0775),   # mid of lerp((0.090,0.098,0.056),(0.132,0.138,0.099), n2)
    "far_rock": (0.134, 0.130, 0.109),
    "far_ice": (0.72, 0.80, 0.87),
    "far_snow": (0.80, 0.82, 0.86),
}

# S-2 class -> game colours it calibrates (plan §6; forest pixels are canopy from above -> far canopy constants).
TARGETS = {
    "conifer": ["far_conifer"], "deciduous": ["far_birch"], "field": ["field"], "grass": ["grass"],
    "heath": ["heath", "far_heath"], "bog": ["bog"], "rock": ["rock", "far_rock"], "glacier": ["far_ice"],
    "snow": ["snow", "far_snow"], "open_fjell": ["heath", "far_heath"],
}


def near_layers(png=PNG):
    import rasterio
    with rasterio.open(png) as s:
        a = s.read()[:3].astype(float) / 255   # PNG rows top-down: frame s at column s%3, row s//3
    n = a.shape[1] // 3
    out = {}
    for s, name in enumerate(LAYERS):
        f = a[:, (s // 3) * n:(s // 3 + 1) * n, (s % 3) * n:(s % 3 + 1) * n]
        lin = srgb_decode(f).reshape(3, -1).mean(1)
        if name == "heath":   # TerrainClipmap.shader L==5 olive shift (applied per texel in sRGB-decoded space; mean is close)
            luma = lin @ np.array([0.3, 0.59, 0.11])
            lin = lin + (luma * np.array([1.02, 1.10, 0.66]) - lin) * 0.85
        out[name] = tuple(round(float(v), 4) for v in lin)
    return out


def palette():
    p = near_layers(); p.update(FAR); return p


if __name__ == "__main__":
    for k, v in palette().items(): print(f"{k:14s} {v}")
