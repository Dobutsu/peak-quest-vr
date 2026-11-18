#!/usr/bin/env python3
"""Frame to frame motion and judder in an eye recording (adb shell screenrecord) of a moving view, e.g. a sweeping
pinned view (bench @a~b). Written to see Application SpaceWarp's synthesized frames, which it cannot: the recorder
gets the game's frames only (09.11: SpaceWarp on, VrApi ASW=72, a 60 a second recording holds 36-39 distinct
frames a second). What it does measure: the game's own frame pacing as the panels show it.
Per clip: repeated frames dropped, blocks of the left eye's centre matched frame to frame (phase correlation), then
  speed    the median block motion, pixels of a panel frame (13.9 ms)
  judder   |velocity - mean of its two neighbours'| / speed, per block, median over blocks: ~0 for smooth motion
  spread   how differently the blocks move (a wrong depth or motion vector moves some and not others)
  spacewarp_judder.py <video>... [--steps] [--crop 900] [--grid 6] [--scale 2]
  (a recording made with rec-benches.sh --size 1376x736: --crop 400 --scale 1)"""
import argparse, json, subprocess
import numpy as np

def frames(path, crop, scale=2):
    probe = json.loads(subprocess.run(["ffprobe", "-v", "error", "-select_streams", "v:0", "-show_entries",
                                       "stream=width,height", "-of", "json", path],
                                      capture_output=True, check=True).stdout)["streams"][0]
    w, h = probe["width"], probe["height"]
    # left eye = left half; its centre (the lens centre sits a little towards the nose: middle is close enough)
    cx, cy = w // 4, h // 2
    c = min(crop, w // 2, h)
    vf = f"crop={c}:{c}:{cx - c // 2}:{cy - c // 2},scale={c // scale}:{c // scale}"
    raw = subprocess.run(["ffmpeg", "-v", "error", "-i", path, "-vf", vf, "-fps_mode", "passthrough", "-f", "rawvideo",
                          "-pix_fmt", "gray", "-"], capture_output=True, check=True).stdout
    n = c // scale
    pts = subprocess.run(["ffprobe", "-v", "error", "-select_streams", "v:0", "-show_entries", "frame=pts_time",
                          "-of", "csv=p=0", path], capture_output=True, check=True).stdout.split()
    f = np.frombuffer(raw, np.uint8).reshape(-1, n, n).astype(np.float32)
    t = np.array([float(x) for x in pts[:len(f)]])
    return f, t

def shift(a, b):
    """subpixel translation of b against a (phase correlation), pixels; and the peak's strength"""
    wa = np.hanning(a.shape[0])[:, None] * np.hanning(a.shape[1])[None, :]
    fa, fb = np.fft.fft2((a - a.mean()) * wa), np.fft.fft2((b - b.mean()) * wa)
    r = fa.conj() * fb
    r /= np.abs(r) + 1e-6
    c = np.fft.ifft2(r).real
    y, x = np.unravel_index(np.argmax(c), c.shape)
    def sub(i, n, line):
        l, m, r_ = line[(i - 1) % n], line[i], line[(i + 1) % n]
        d = l - 2 * m + r_
        return i + (0.5 * (l - r_) / d if d != 0 else 0.0)
    sy, sx = sub(y, c.shape[0], c[:, x]), sub(x, c.shape[1], c[y, :])
    if sy > c.shape[0] / 2: sy -= c.shape[0]
    if sx > c.shape[1] / 2: sx -= c.shape[1]
    return sx, sy, c.max()

def analyse(path, crop, grid, show_steps, scale=2):
    f, t = frames(path, crop, scale)
    # the recorder repeats a frame when the panel has nothing new for it: those carry no information
    keep = [0] + [i for i in range(1, len(f)) if np.abs(f[i] - f[i - 1]).mean() > 0.4]
    f, t = f[keep], t[keep]
    n = f.shape[1]
    b = n // grid
    steps = np.full((len(f) - 1, grid * grid, 2), np.nan)
    for i in range(len(f) - 1):
        for gy in range(grid):
            for gx in range(grid):
                a = f[i, gy * b:(gy + 1) * b, gx * b:(gx + 1) * b]
                c = f[i + 1, gy * b:(gy + 1) * b, gx * b:(gx + 1) * b]
                if a.std() < 3 or c.std() < 3:
                    continue  # flat sky: nothing to match
                sx, sy, peak = shift(a, c)
                if peak > 0.08:
                    steps[i, gy * grid + gx] = (sx, sy)
    dt = np.maximum(np.diff(t), 1e-3)
    vel = steps / dt[:, None, None] / 1000.0                 # px per ms, per block
    speed = np.nanmedian(np.linalg.norm(vel, axis=2), axis=1)
    mag = np.linalg.norm(steps, axis=2)
    spread = np.nanpercentile(mag, 90, axis=1) - np.nanpercentile(mag, 10, axis=1)
    # judder: a step's velocity against the mean of its neighbours', per block, relative to the speed
    zig = np.linalg.norm(vel[1:-1] - 0.5 * (vel[:-2] + vel[2:]), axis=2)
    zig_rel = np.nanmedian(zig, axis=1) / np.maximum(speed[1:-1], 1e-6)
    moving = speed[1:-1] > 0.03                              # 0.4 px a panel frame and more
    name = path.rsplit("/", 1)[-1]
    span = t[-1] - t[0]
    print(f"{name}: {len(f)} distinct frames in {span:.1f} s, {len(f) / span:.1f} a second")
    if moving.any():
        print(f"  moving steps {int(moving.sum())}: speed median {np.nanmedian(speed[1:-1][moving]) * 13.9:.2f} px a panel "
              f"frame, judder (velocity off its neighbours' mean / speed) median {np.nanmedian(zig_rel[moving]):.2f}, "
              f"p90 {np.nanpercentile(zig_rel[moving], 90):.2f}; block spread median {np.nanmedian(spread[1:-1][moving]):.2f} px")
    if show_steps:
        for i in range(len(steps)):
            z = zig_rel[i - 1] if 0 < i < len(steps) - 1 else float('nan')
            sx, sy = np.nanmedian(steps[i, :, 0]), np.nanmedian(steps[i, :, 1])
            print(f"  {i:4d} t {t[i + 1]:6.3f} dt {dt[i] * 1000:5.1f} ms  step {sx:+6.2f} {sy:+6.2f}  "
                  f"speed {speed[i] * 13.9:5.2f} px/frame  spread {spread[i]:5.2f}  judder {z:5.2f}")

def main():
    p = argparse.ArgumentParser()
    p.add_argument("videos", nargs="+")
    p.add_argument("--steps", action="store_true")
    p.add_argument("--crop", type=int, default=900)
    p.add_argument("--grid", type=int, default=6)
    p.add_argument("--scale", type=int, default=2, help="downscale of the crop (1 for a --size recording)")
    a = p.parse_args()
    for v in a.videos:
        analyse(v, a.crop, a.grid, a.steps, a.scale)

if __name__ == "__main__":
    main()
