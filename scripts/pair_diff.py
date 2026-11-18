#!/usr/bin/env python3
# Shot pairs of one run, <view>.png against <view>_<suffix>.png (peak_views.py ab): share of pixels changed, mean
# difference, and a montage (a | b | difference x4) of the n most changed views.
#   scripts/pair_diff.py work/views/<run> <suffix> <n> <out.jpg>
import sys, glob, os
from PIL import Image, ImageChops
import numpy as np
run, suffix, n, out = sys.argv[1], sys.argv[2], int(sys.argv[3]), sys.argv[4]
rows = []
for b in sorted(glob.glob(f"{run}/*_{suffix}.png")):
    a = b.replace(f"_{suffix}.png", ".png")
    if not os.path.exists(a): continue
    A = np.asarray(Image.open(a).convert("RGB")).astype(np.int16)
    B = np.asarray(Image.open(b).convert("RGB")).astype(np.int16)
    d = np.abs(A - B).max(axis=2)
    rows.append((float((d > 12).mean()), float(d.mean()), os.path.basename(a)[:-4], a, b))
rows.sort(reverse=True)
for share, mean, name, *_ in rows:
    print(f"{name:22s} changed {share*100:5.1f}%  mean {mean:5.2f}")
w = 360
tiles = []
for share, mean, name, a, b in rows[:n]:
    A = Image.open(a).convert("RGB").resize((w, w)); B = Image.open(b).convert("RGB").resize((w, w))
    D = ImageChops.difference(A, B).point(lambda v: min(255, v * 4))
    t = Image.new("RGB", (w * 3, w)); t.paste(A, (0, 0)); t.paste(B, (w, 0)); t.paste(D, (2 * w, 0)); tiles.append(t)
if tiles:
    m = Image.new("RGB", (w * 3, w * len(tiles)))
    for i, t in enumerate(tiles): m.paste(t, (0, i * w))
    m.save(out, quality=85)
