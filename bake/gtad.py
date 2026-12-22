#!/usr/bin/env python3
"""
The adaptive ground coding (2026-12-22, owner: "1 or 2 m near all roads and gradually coarser data away from roads, adapting to details in the
landscape"): a square of heights as an error-bounded pyramid. bake_fine.py uses it for the 256 m tiles; the reader is
unity/Assets/_Rally/Runtime/Geo/Bundle/AdaptiveGround.cs, bit for bit the same (all arithmetic is in whole millimetres).

  Pyramid.  n x n samples (n = 2^a + 1), row 0 south. First the samples on multiples of the largest spacing, then level by level the samples halfway
  between: along the rows, along the columns, then the centres. Each is predicted from the levels before (4-point cubic; the
  mean of both directions for a centre) and only the difference is stored, in steps of STEP_MM << class. The baker gives every sample
  the height error it may have (its tolerance): a difference within it is stored as 0, which costs next to nothing, so
  far from the roads only what the landscape needs is there and near them everything is. No sample is ever further off than its tolerance
  (+ SEA_MM just above the sea).
  Edges.  A sample on the square's edge is predicted from that edge alone, and its class and tolerance depend on its place in the world only: two
  neighbouring squares give the same edge, whatever is inside them. No cracks, no stitching.
  Sea.  A height of 0 stays exactly 0; a prediction or a result up to SEA_MM is sea.

  Bytes (one range coder stream, LZMA style, adaptive bits of 16-bit probability):
    the samples of the largest spacing, row by row, in STEP_MM: the first as 16 plain bits, then signed values, the difference from the one
    before; the classes 0-4 of the lattice points every `lattice` samples (row by row, the difference from the one before); then the levels.
  A signed value: "not 0", the sign (a plain bit), "more than 1", "more than 2" ... up to 11, then Exp-Golomb of the rest in plain bits.

Usage:  python3 -I bake/gtad.py --self-test
"""
import sys
import numpy as np
from numba import njit

STEP_MM, SEA_MM, CLASSES = 200, 50, 5
RUN = 12                        # bits of a signed value's unary part
NEAR = 7                        # contexts from the neighbours' differences
CTX = CLASSES * 2 * NEAR + 2    # + the first samples, + the classes
RATE = np.array([1, 2, 2, 3, 3, 3, 4, 4, 4, 4, 4, 4, 5, 5, 5, 5])


# ---- range coder ------------------------------------------------------------------------------------------------------------
# state: low, range, cache, pending, position (encoder) / code, range, position (decoder)

@njit(cache=True)
def _shift(st, out):
    low = st[0]
    if low < 0xFF000000 or low > 0xFFFFFFFF:
        carry, c = low >> 32, st[2]
        while st[3] > 0:
            if st[4] >= 0:
                out[st[4]] = (c + carry) & 255
            st[4] += 1
            c = 255
            st[3] -= 1
        st[2] = (low >> 24) & 255
    st[3] += 1
    st[0] = (low & 0x00FFFFFF) << 8


@njit(cache=True)
def _adapt(p, i, bit):
    n = p[1, i]
    p[0, i] += -(p[0, i] >> RATE[n]) if bit else (65536 - p[0, i]) >> RATE[n]
    if n < 15:
        p[1, i] = n + 1


@njit(cache=True)
def _put_bit(st, out, p, i, bit):
    bound = (st[1] >> 16) * min(max(p[0, i], 256), 65280)
    if bit:
        st[0] += bound
        st[1] -= bound
    else:
        st[1] = bound
    _adapt(p, i, bit)
    while st[1] < 1 << 24:
        st[1] <<= 8
        _shift(st, out)


@njit(cache=True)
def _put_raw(st, out, v, bits):
    for b in range(bits - 1, -1, -1):
        st[1] >>= 1
        if v >> b & 1:
            st[0] += st[1]
        while st[1] < 1 << 24:
            st[1] <<= 8
            _shift(st, out)


@njit(cache=True)
def _put(st, out, p, ctx, v):
    a, i = abs(v), ctx * RUN
    _put_bit(st, out, p, i, a > 0)
    if a == 0:
        return
    _put_raw(st, out, v < 0, 1)
    for k in range(1, RUN):
        _put_bit(st, out, p, i + k, a > k)
        if a == k:
            return
    e, n = a - RUN + 1, 0
    while e >> (n + 1):
        n += 1
    for _ in range(n):
        _put_raw(st, out, 1, 1)
    _put_raw(st, out, 0, 1)
    _put_raw(st, out, e & ((1 << n) - 1), n)


@njit(cache=True)
def _fill_code(st, data):
    while st[1] < 1 << 24:
        st[1] <<= 8
        st[0] = st[0] << 8 | (data[st[2]] if st[2] < len(data) else 0)
        st[2] += 1


@njit(cache=True)
def _get_bit(st, data, p, i):
    bound = (st[1] >> 16) * min(max(p[0, i], 256), 65280)
    bit = st[0] >= bound
    if bit:
        st[0] -= bound
        st[1] -= bound
    else:
        st[1] = bound
    _adapt(p, i, bit)
    _fill_code(st, data)
    return bit


@njit(cache=True)
def _get_raw(st, data, bits):
    v = 0
    for _ in range(bits):
        st[1] >>= 1
        bit = st[0] >= st[1]
        if bit:
            st[0] -= st[1]
        v = v << 1 | bit
        _fill_code(st, data)
    return v


@njit(cache=True)
def _get(st, data, p, ctx):
    i = ctx * RUN
    if not _get_bit(st, data, p, i):
        return 0
    neg, a = _get_raw(st, data, 1), 1
    while a < RUN and _get_bit(st, data, p, i + a):
        a += 1
    if a == RUN:
        n = 0
        while _get_raw(st, data, 1):
            n += 1
            if n > 30:
                return 0
        a = RUN - 1 + (1 << n | _get_raw(st, data, n))
    return -a if neg else a


# ---- the pyramid -----------------------------------------------------------------------------------------------------------

@njit(cache=True)
def _cubic(g, i, step, k, last):
    """The value halfway between g[i - step] and g[i + step] (flat index), k and last: the place along the line, in steps."""
    b, c = g[i - step], g[i + step]
    a = g[i - 3 * step] if k >= 3 else 2 * b - c
    d = g[i + 3 * step] if k + 3 <= last else 2 * c - b
    return (9 * (b + c) - a - d + 8) >> 4


@njit(cache=True)
def _levels(g, n, top, lattice, cls, p, st, data, src, tol):
    """The levels below `top` into g (flat, mm); src None: decode from data, else encode src within tol into data."""
    encode = src.size > 0
    v = np.zeros((2, n + 4), np.int32)   # |difference| of the row before and this one, per level, by column (in spacings)
    points = (n - 1) // lattice + 1
    s = top // 2
    while s >= 1:
        last, fine = (n - 1) // s, 1 if s <= 2 else 0
        for kind in range(3):
            r0, c0 = (0, 1) if kind == 0 else (1, 0) if kind == 1 else (1, 1)
            v[:] = 0
            for r in range(r0, last + 1, 2):
                before, now = v[(r >> 1) & 1], v[1 - ((r >> 1) & 1)]
                now[:] = 0
                row = r * s * n
                for c in range(c0, last + 1, 2):
                    i = row + c * s
                    if kind == 0:
                        h = _cubic(g, i, s, c, last)
                    elif kind == 1:
                        h = _cubic(g, i, s * n, r, last)
                    else:
                        h = (_cubic(g, i, s, c, last) + _cubic(g, i, s * n, r, last) + 1) >> 1
                    if h <= SEA_MM:
                        h = 0
                    k = cls[(r * s + lattice // 2) // lattice * points + (c * s + lattice // 2) // lattice]
                    step = STEP_MM << k
                    m = c >> 1
                    near = 2 * (now[m] + before[m + 1]) + before[m] + before[m + 2]   # (column m is at m + 1)
                    ctx = (k * 2 + fine) * NEAR + (0 if near == 0 else 1 if near <= 1 else 2 if near <= 3 else 3 if near <= 6 else 4 if near <= 12 else 5 if near <= 24 else 6)
                    if encode:
                        want, d = src[i], 0
                        x = want - h
                        if abs(x) > tol[i] or (want == 0 and h > 0):
                            d = (2 * abs(x) + step) // (2 * step)
                            if want == 0 and h - d * step > SEA_MM:
                                d += 1
                            if x < 0:
                                d = -d
                        _put(st, data, p, ctx, d)
                    else:
                        d = _get(st, data, p, ctx)
                    now[m + 1] = min(abs(d), 1000)
                    h += d * step
                    g[i] = h if h > SEA_MM else 0
        s //= 2


@njit(cache=True)
def _encode(src, tol, n, top, lattice, cls, out):
    st = np.array([0, 0xFFFFFFFF, 0, 1, -1], np.int64)   # (the coder's first byte is always 0: not written)
    p = np.zeros((2, CTX * RUN), np.int64)
    p[0] = 32768
    g = np.zeros(n * n, np.int64)
    before = 0
    for r in range(0, n, top):
        for c in range(0, n, top):
            q = (src[r * n + c] + STEP_MM // 2) // STEP_MM
            if q == 0 and src[r * n + c] > SEA_MM:
                q = 1
            if r + c == 0:
                _put_raw(st, out, q, 16)
            else:
                _put(st, out, p, CTX - 2, q - before)
            before = q
            g[r * n + c] = q * STEP_MM
    before = 0
    for k in cls:
        _put(st, out, p, CTX - 1, k - before)
        before = k
    _levels(g, n, top, lattice, cls, p, st, out, src, tol)
    for _ in range(5):
        _shift(st, out)
    return st[4]


@njit(cache=True)
def _decode(data, n, top, lattice):
    st = np.array([0, 0xFFFFFFFF, 4], np.int64)
    for k in range(4):
        st[0] = st[0] << 8 | (data[k] if k < len(data) else 0)
    p = np.zeros((2, CTX * RUN), np.int64)
    p[0] = 32768
    g = np.zeros(n * n, np.int64)
    before = 0
    for r in range(0, n, top):
        for c in range(0, n, top):
            before = _get_raw(st, data, 16) if r + c == 0 else before + _get(st, data, p, CTX - 2)
            g[r * n + c] = before * STEP_MM
    points = (n - 1) // lattice + 1
    cls = np.zeros(points * points, np.int64)
    before = 0
    for k in range(len(cls)):
        before = min(max(before + _get(st, data, p, CTX - 1), 0), CLASSES - 1)
        cls[k] = before
    none = np.zeros(0, np.int64)
    _levels(g, n, top, lattice, cls, p, st, data, none, none)
    return g


def encode(mm, tol, cls, top, lattice):
    """mm, tol: n x n whole millimetres (row 0 south); cls: the lattice points' classes, STEP_MM << class at most twice the least tolerance
    of the samples nearest to the point. The bytes (trailing zeros cut: the reader takes missing bytes as 0)."""
    n = mm.shape[0]
    out = np.zeros(n * n * 4 + 64, np.uint8)
    size = _encode(mm.astype(np.int64).ravel(), tol.astype(np.int64).ravel(), n, top, lattice, cls.astype(np.int64).ravel(), out)
    return out[:size].tobytes().rstrip(b"\0")


def decode(data, n, top, lattice):
    """The heights back, n x n whole millimetres."""
    return _decode(np.frombuffer(data, np.uint8).copy(), n, top, lattice).reshape(n, n)


def double(g):
    """Twice as fine, 4-point cubic: what the game makes of the 2 m samples for its 1 m tiles."""
    def along(x):
        p = np.concatenate([2 * x[:1] - x[1:2], x, 2 * x[-1:] - x[-2:-1]])
        o = np.empty((2 * x.shape[0] - 1, x.shape[1]), np.int64)
        o[::2], o[1::2] = x, (9 * (p[1:-2] + p[2:-1]) - p[:-3] - p[3:] + 8) >> 4
        return np.where(o > SEA_MM, o, 0)
    return along(along(g.T).T)


def self_test():
    rng = np.random.default_rng(3)
    n = 129
    y, x = np.mgrid[0:n, 0:n]
    for name, h in (("hills", 300 + 40 * np.sin(x / 13) * np.cos(y / 17) + rng.normal(0, .3, (n, n))), ("sea", np.zeros((n, n))),
                    ("shore", np.maximum(0, (x - 60) * .4 + 3 * np.sin(y / 5))), ("cliff", 20 + 900.0 * (x > 70)), ("top", np.full((n, n), 2469.0))):
        mm = np.round(h * 1000).astype(np.int64)
        for flat in (100, 1000):
            tol = np.full((n, n), flat)
            cls = np.full(81, 0 if flat == 100 else 2)
            data = encode(mm, tol, cls, 64, 16)
            back = decode(data, n, 64, 16)
            assert np.abs(back - mm).max() <= flat + (SEA_MM if h.min() < 1 else 0), (name, flat, np.abs(back - mm).max())
            assert (back[mm == 0] == 0).all(), (name, "sea")
            print(f"gtad {name} within {flat} mm: {len(data)} bytes")
    print("gtad ok")


if __name__ == "__main__" and "--self-test" in sys.argv:
    self_test()
