#!/usr/bin/env python3
"""The Airport's flicker in an eye recording (adb screenrecord) of a bench that alternates between two pinned poses
(bench @a/b, scripts/views/flicker-ab.txt): the frames fall into two groups (pose a, pose b); within a group they must
be the same, so the pixels that match neither group's median are the flicker. A still bench (@a) is one group.
  flicker_ab.py <video>... [--groups 1|2] [--save]
Prints per video and eye the mean share of bad pixels and the frames above 0.2 %; --save writes <video>-worst.png
(the worst frame, its group's median, the bad pixels)."""
import argparse, subprocess
import numpy as np
from PIL import Image

W, H = 1032, 552

def frames(path):
    raw = subprocess.run(["ffmpeg", "-v", "error", "-i", path, "-vf", f"scale={W}:{H}", "-f", "rawvideo",
                          "-pix_fmt", "gray", "-"], capture_output=True, check=True).stdout
    return np.frombuffer(raw, np.uint8).reshape(-1, H, W).astype(np.int16)[5:]

def groups(f, k):
    if k == 1:
        return np.zeros(len(f), int)
    small = f[:, ::8, ::8].reshape(len(f), -1).astype(np.float32)
    d0 = np.abs(small - small[0]).mean(axis=1)
    centres = [small[0], small[int(np.argmax(d0))]]
    for _ in range(10):
        label = np.argmin([np.abs(small - c).mean(axis=1) for c in centres], axis=0)
        centres = [small[label == i].mean(axis=0) if (label == i).any() else centres[i] for i in range(2)]
    return label

def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("videos", nargs="+")
    ap.add_argument("--groups", type=int, default=2)
    ap.add_argument("--save", action="store_true")
    a = ap.parse_args()
    for path in a.videos:
        f = frames(path)
        label = groups(f, a.groups)
        meds = {g: np.median(f[label == g], axis=0) for g in np.unique(label)}
        # A pixel is bad when it matches neither group's median: the compositor sometimes scans out an eye made of
        # both poses (a torn frame), which is not the drawer's doing
        bad = np.ones(f.shape, bool)
        for m in meds.values():
            for i in range(0, len(f), 64):
                bad[i:i + 64] &= np.abs(f[i:i + 64] - m) > 40
        left, right = bad[:, :, :W // 2].mean(axis=(1, 2)) * 100, bad[:, :, W // 2:].mean(axis=(1, 2)) * 100
        sizes = "/".join(str((label == g).sum()) for g in np.unique(label))
        print(f"{path.split('/')[-1]:18s} frames {len(f)} ({sizes})  left mean {left.mean():.3f}% max {left.max():.3f}% "
              f">0.2%: {(left > 0.2).sum():3d}  right mean {right.mean():.3f}% max {right.max():.3f}% >0.2%: {(right > 0.2).sum():3d}")
        if a.save:
            i = int(np.argmax(np.maximum(left, right)))
            Image.fromarray(np.concatenate([f[i], meds[label[i]], bad[i] * 255], axis=0).astype(np.uint8)).save(
                path.rsplit(".", 1)[0] + "-worst.png")

main()
