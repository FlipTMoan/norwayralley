"""Run: ~/rally-bake/venv-s2/bin/python -m pytest bake/s2cal  (or python bake/s2cal/test_s2cal.py)"""
import numpy as np
import s2cal as s


def test_scl_mask_keeps_vegetation_and_snow_drops_clouds_and_shadow():
    scl = np.full((20, 20), 4, np.uint8)
    scl[0, 0] = 11; scl[10, 10] = 9; scl[0, 19] = 2; scl[19, 0] = 5
    ok, snow = s.scl_masks(scl)
    assert snow[0, 0] and not ok[0, 0]
    assert ok[19, 0] and ok[5, 5]
    assert not ok[0, 19]                         # dark/topographic shadow
    assert not ok[10, 10] and not ok[12, 10]     # cloud and its 2 px buffer
    assert ok[13, 10]


def test_reflectance_applies_c1_offset_and_nodata():
    r = s.reflectance(np.array([0, 1000, 3000], np.uint16))
    assert np.isnan(r[0]) and abs(r[1]) < 1e-6 and abs(r[2] - 0.2) < 1e-6


def test_class_map_forest_from_sr16_open_from_osm_and_edges_dropped():
    tree = np.zeros((20, 20), np.uint8); crown = np.zeros((20, 20))
    tree[:, :10] = 1; crown[:, :10] = 0.8
    osm = np.full((20, 20), 5, np.uint8)
    c = s.class_map(tree, crown, osm)
    assert c[10, 3] == 1 and c[10, 15] == 5
    assert c[10, 9] == 0 and c[10, 10] == 0 and c[0, 5] == 0   # within 2 px of an edge


def test_open_fjell_only_where_asked_and_unmapped():
    z = np.zeros((20, 20)); t = np.zeros((20, 20), np.uint8); o = np.zeros((20, 20), np.uint8)
    assert (s.class_map(t, z, o) == 0).all()
    assert s.class_map(t, z, o, fjell=True)[10, 10] == 10


def test_sr16_classes_match_the_game_swatches():
    sp = np.array([[[0x52]], [[0xb0]], [[0x38]], [[255]]], np.uint8)
    de = np.array([[[0x00]], [[0x44]], [[0x1b]], [[255]]], np.uint8)
    t, cr = s.sr16_classes(sp, de)
    assert t[0, 0] == 1 and abs(cr[0, 0] - 0.85) < 1e-6
    sp[3] = 0
    assert s.sr16_classes(sp, de)[0][0, 0] == 0


def test_tonemap_and_colour_maths():
    assert abs(s.srgb_decode(s.srgb_encode(0.2)) - 0.2) < 1e-6
    assert s.aces(0) == 0 and s.aces(100) > 0.99
    assert s.de2000(s.lab(np.array([0.5, 0.5, 0.5])), s.lab(np.array([0.5, 0.5, 0.5]))) == 0
    # Sharma 2005 test pair 1
    assert abs(s.de2000((50, 2.6772, -79.7751), (50, 0, -82.7485)) - 2.0425) < 1e-3


if __name__ == "__main__":
    for k, f in list(globals().items()):
        if k.startswith("test_"): f(); print("ok", k)
