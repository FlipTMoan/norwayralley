#!/usr/bin/env python3
"""birdsong.py CUTS.tsv SRC OUT [PREVIEW.mp3]: the birds' voices of the game (Assets/_Rally/Runtime/World/Resources/Birdsong/*.bytes), from recordings in SRC.
CUTS.tsv, tab separated: name (Chaffinch_song), start of the file's name in SRC, start s, length s, rate (22 or 11 kHz), filters ("hp 2000 lp 5000 stop 1600 3800", Hz),
gap s (a line with the name of the line before is joined to it after this pause), note. "loop S" among the filters makes a sound that
is played round and round (a reeling warbler): its S seconds after the end are laid over its beginning and the
length is moved by up to a twelfth of a second to where the pulses meet, so the seam is not heard. "keep": a steady sound, its own noise is not taken out (it would go with it). Each cut is made mono, filtered, freed of the recording's steady noise, faded in and out,
levelled, and packed as World/Birds/BirdSong.Decode reads it: a byte with the rate, then blocks of 64 samples (a byte with the step and the predictor, 32 bytes with 4 bits a
sample). The preview: all sounds in the order of the list, times and notes in PREVIEW.txt. The recordings are untrusted files: only ffmpeg reads them; run with python3 -I."""
import csv, os, subprocess, sys
import numpy as np, scipy.signal as S

A1 = np.array([0, 60, 122, 120, 115, 108, 98, 86, 72, 56, 38, 19, 0, -19, -47, -72]); A2 = np.array([0, 0] + [-60] * 14)
F, H = [a.ravel() for a in np.meshgrid(np.arange(16), np.arange(13), indexing='ij')]   # every predictor with every step
N = 64

def encode(x, khz):
    x = np.round(np.clip(x, -1, 1) * 32767).astype(np.int64); x = np.pad(x, (0, -len(x) % N)); out = bytearray([khz]); p1 = p2 = 0
    for b in range(0, len(x), N):
        x1 = np.full(len(F), p1); x2 = np.full(len(F), p2); miss = np.zeros(len(F)); q = np.empty((N, len(F)), np.int64)
        for i in range(N):
            g = (A1[F] * x1 + A2[F] * x2) >> 6
            q[i] = np.clip(np.round((x[b + i] - g) / (1 << H)), -8, 7); v = np.clip((q[i] << H) + g, -32768, 32767)
            miss += (x[b + i] - v) ** 2.0; x2, x1 = x1, v
        k = int(miss.argmin()); p1, p2 = int(x1[k]), int(x2[k]); n = q[:, k] & 15
        out.append(int(H[k]) << 4 | int(F[k])); out += bytes((n[0::2] | n[1::2] << 4).astype(np.uint8))
    return bytes(out)

def decode(d):
    y = []; x1 = x2 = 0
    for p in range(1, len(d), 1 + N // 2):
        h, f = d[p] >> 4, d[p] & 15
        for c in d[p + 1:p + 1 + N // 2]:
            for n in (c & 15, c >> 4):
                v = max(-32768, min(32767, ((n - 16 if n > 7 else n) << h) + ((int(A1[f]) * x1 + int(A2[f]) * x2) >> 6))); x2, x1 = x1, v; y.append(v)
    return np.array(y) / 32768, 11025 if d[0] == 11 else 22050

def load(path, start, length, rate):
    raw = subprocess.run(['ffmpeg', '-v', 'error', '-nostdin', '-protocol_whitelist', 'file', '-ss', str(start), '-t', str(length), '-i', path, '-map', '0:a:0', '-vn', '-ac', '1', '-ar', str(rate), '-f', 'f32le', '-'], check=True, stdout=subprocess.PIPE).stdout
    return np.frombuffer(raw, '<f4').astype(float)

def filtered(x, rate, spec):
    w = spec.split(); i = 0
    while i < len(w):
        if w[i] in ('loop', 'keep'): i += 2 if w[i] == 'loop' else 1; continue
        band = {'hp': 'high', 'lp': 'low', 'stop': 'bandstop'}[w[i]]; n = 2 if band == 'bandstop' else 1; f = [float(v) for v in w[i + 1:i + 1 + n]]; i += 1 + n
        if f[0] < rate * .49: x = S.sosfiltfilt(S.butter(5, f if n == 2 else f[0], band, fs=rate, output='sos'), x)
    return x

def cut(path, start, length, rate, spec):
    w = spec.split(); over = int(float(w[w.index('loop') + 1]) * rate) if 'loop' in w else 0; want = length; length += over / rate + .1 * (over > 0)
    a = max(0., start - 4); x = filtered(load(path, a, start - a + length + 4, rate), rate, spec); w = 512 if rate > 12000 else 256   # the seconds round it tell the steady noise
    F, T, Z = S.stft(x, rate, nperseg=w, noverlap=w * 3 // 4); M = np.abs(Z); noise = np.percentile(M, 25, axis=1, keepdims=True) * 1.35
    if 'keep' in spec.split(): noise = noise * 0
    G = np.clip(1 - (2.2 * noise / np.maximum(M, 1e-9)) ** 2, .1, 1); G = S.convolve2d(G, np.ones((3, 5)) / 15, 'same', 'symm')   # 20 dB down between the notes, smooth, so nothing tinkles
    x = S.istft(Z * G, rate, nperseg=w, noverlap=w * 3 // 4)[1]; i = int((start - a) * rate); x = x[i:i + int(length * rate)].copy()
    if over:   # whole blocks (no padding), where the pulses after the end lie best on those of the beginning
        e = np.abs(S.hilbert(x)); d = lambda n: np.corrcoef(e[:over], e[n:n + over])[0, 1]; m = int(want * rate) // N * N; k = int(.08 * rate) // N * N; n = max(range(m - k, m + k + 1, N), key=d); print(f'loop {n / rate:.3f} s, pulses match {d(n):.2f}')
        t = np.sin(np.linspace(0, np.pi / 2, over)); x[:over] = x[:over] * t + x[n:n + over] * np.cos(np.linspace(0, np.pi / 2, over)); x = x[:n].copy()
    else: n = int(.03 * rate); m = int(min(.25, length / 5) * rate); x[:n] *= np.linspace(0, 1, n); x[-m:] *= np.linspace(1, 0, m) ** 2
    e = np.sqrt(S.fftconvolve(x * x, np.ones(int(.05 * rate)) / int(.05 * rate), 'same').clip(0)); loud = np.sqrt(np.mean(e[e > .25 * e.max()] ** 2))   # the level of the voice itself, not of the pauses
    return x * min(.16 / loud, .85 / np.abs(x).max())

def main(cuts, src, out, preview=None):
    os.makedirs(out, exist_ok=True); total = 0; at = 0; heard = []; lines = []; sounds = []
    for name, file, start, length, khz, spec, gap, note in (r for r in csv.reader(open(cuts), delimiter='\t') if r and not r[0].startswith('#')):
        rate = 11025 if khz == '11' else 22050; path, = [os.path.join(src, f) for f in os.listdir(src) if f.startswith(file)]; x = cut(path, float(start), float(length), rate, spec)
        if sounds and sounds[-1][0] == name: sounds[-1][1] = np.concatenate([sounds[-1][1], np.zeros(int(float(gap) * rate)), x]); sounds[-1][4] += ' + ' + note
        else: sounds.append([name, x, rate, int(khz), note])
    for name, x, rate, khz, note in sounds:
        d = encode(x, khz); open(os.path.join(out, name + '.bytes'), 'wb').write(d); y, _ = decode(d); y = y[:len(x)]; total += len(d)
        print(f'{name}: {len(x) / rate:.1f} s, {len(d) // 1024} KB, peak {np.abs(x).max():.2f}, noise of the packing {10 * np.log10(np.sum(x * x) / np.sum((x - y) ** 2)):.0f} dB below')
        y = S.resample_poly(y, 44100 // rate, 1); lines.append(f'{int(at // 60)}:{at % 60:04.1f}  {name}  {note}'); heard += [y, np.zeros(44100)]; at += len(y) / 44100 + 1
    print(f'{len(sounds)} sounds, {total / 1048576:.2f} MB')
    if preview:
        subprocess.run(['ffmpeg', '-v', 'error', '-y', '-f', 'f32le', '-ar', '44100', '-ac', '1', '-i', '-', '-b:a', '160k', preview], input=np.concatenate(heard).astype('<f4').tobytes(), check=True)
        open(os.path.splitext(preview)[0] + '.txt', 'w').write('\n'.join(lines) + '\n')

if __name__ == '__main__': main(*sys.argv[1:])
