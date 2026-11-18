#!/usr/bin/env python3
"""The Airport's flicker in an eye recording (adb screenrecord) of a moving view: with the view moving slowly, a frame
lies close to both its neighbours, so a pixel far outside what the frame before and the frame after hold around it is
a one-frame spike, the drawer's flicker (pieces drawn at other objects' places for a frame). No reference
needed, so it works on the user's own play and on a sweeping pinned view (bench @a~b).
  flicker_spikes.py <video>... [--save]
Prints per video and eye the mean share of spike pixels and the frames above 0.2 %; --save writes <video>-spike.png
(the worst frame between its neighbours, then the spike pixels)."""
import argparse, subprocess
import numpy as np
from PIL import Image

W, H = 516, 276  # half the eye recording: the pieces are large, the window search is costly

def frames(path):
    raw = subprocess.run(["ffmpeg", "-v", "error", "-i", path, "-vf", f"scale={W}:{H}", "-f", "rawvideo",
                          "-pix_fmt", "gray", "-"], capture_output=True, check=True).stdout
    return np.frombuffer(raw, np.uint8).reshape(-1, H, W).astype(np.int16)[5:]

def window(x, r, op):
    """op (np.maximum or np.minimum) over a (2r+1)^2 square around each pixel"""
    out = x.copy()
    for d in range(1, r + 1):
        out = op(op(out, np.roll(x, d, 0)), np.roll(x, -d, 0))
    x = out.copy()
    for d in range(1, r + 1):
        out = op(op(out, np.roll(x, d, 1)), np.roll(x, -d, 1))
    return out

def spikes(f, r=6):
    """Spike pixels of frames 1..n-2: more than 40 outside the range of values within r pixels of it in the frame
    before and in the frame after (so the view moving or juddering by a few pixels is not a spike), in a 3x3 block
    with at least 5 such pixels"""
    lo = [window(x, r, np.minimum) for x in f]
    hi = [window(x, r, np.maximum) for x in f]
    out = np.zeros(f.shape, bool)
    for i in range(1, len(f) - 1):
        b = f[i]
        s = ((b > hi[i - 1] + 40) | (b < lo[i - 1] - 40)) & ((b > hi[i + 1] + 40) | (b < lo[i + 1] - 40))
        n = sum(np.roll(np.roll(s, dy, 0), dx, 1) for dy in (-1, 0, 1) for dx in (-1, 0, 1))
        out[i] = s & (n >= 5)
    return out

def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("videos", nargs="+")
    ap.add_argument("--save", action="store_true")
    a = ap.parse_args()
    for path in a.videos:
        f = frames(path)
        bad = spikes(f)
        left, right = bad[:, :, :W // 2].mean(axis=(1, 2)) * 100, bad[:, :, W // 2:].mean(axis=(1, 2)) * 100
        print(f"{path.split('/')[-1]:18s} frames {len(f)}  left mean {left.mean():.3f}% max {left.max():.3f}% "
              f">0.2%: {(left > 0.2).sum():3d}  right mean {right.mean():.3f}% max {right.max():.3f}% >0.2%: {(right > 0.2).sum():3d}")
        if a.save:
            i = int(np.argmax(np.maximum(left, right)))
            Image.fromarray(np.concatenate([f[i - 1], f[i], f[i + 1], bad[i] * 255], axis=0).astype(np.uint8)).save(
                path.rsplit(".", 1)[0] + "-spike.png")

main()
