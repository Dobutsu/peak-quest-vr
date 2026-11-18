#!/usr/bin/env python3
"""Fixed views of PEAK on the PC and on the Quest, and their comparison (docs/roadmap.md, stage A).

The same PeakViews script (unity-tools/Runtime/PeakViews.cs: solo, level, segment, time, around, pose...) runs in the
PC game (CrossOver, BepInEx plugin tools/PeakViews.Pc) and on the headset (QuestDiagnostics). The PC frames are the
reference for the port's look.

  setup-pc                  makes the CrossOver test copy C:\\PEAK-mirror: links to work/game, BepInEx, the plugin
  pc <script> [--launch]    runs a script in the PC game -> work/views/<name> (Steam must be logged in in the bottle)
  poses <script> <run>      the script with each 'around' replaced by the absolute poses that run shot
                            (so the Quest shoots exactly the PC's views) -> stdout
  ab <script> --on --off --suffix   every block of shots and benches twice, the second between the --on and --off
                            commands (e.g. QuestPerformance knobs) -> stdout; split <run> <suffix> takes the run apart
  quest <script>            runs a script on the headset (the game running, awake) -> work/views/<name>
  compare <a> <b>           -> work/views/report-<a>-<b>/index.html, summary.tsv
  stereo <run> [--apk <apk>]  the shaders each Quest view draws that have no single pass (stereo) variant in that APK
                            (default: the newest work/build/*.stereo.tsv, scripts/apk_stereo.py)
  foliage <run> [--angle a,b --cap c,d]  per view, the foliage vertices within the far plane that a DetailCull rule
                            (QuestPerformance: hidden when radius < angle x distance, never at radius >= cap) keeps,
                            from the views' <view>.foliage.tsv (renderers forced off in that view count as drawn)

Everything lands in work/: the pictures are the game's.
"""

import argparse
import html
import os
import re
import shutil
import subprocess
import sys
import time
import zipfile
from pathlib import Path

sys.path.insert(0, str(Path(__file__).parent / "lib"))
from paths import GAME, ROOT, UNITY_EDITOR, WORK  # noqa: E402

VIEWS = WORK / "views"
BOTTLE = Path.home() / "Library/Application Support/CrossOver/Bottles" / os.environ.get("BOTTLE", "Steam")
MIRROR = BOTTLE / "drive_c" / "PEAK-mirror"
WINE = Path("/Applications/CrossOver.app/Contents/SharedSupport/CrossOver/bin/wine")
DOTNET = Path.home() / ".dotnet" / "dotnet"
BEPINEX_PACK = WORK / "downloads" / "BepInExPack_PEAK" / "pack.zip"
PLUGIN_PROJECT = ROOT / "tools" / "PeakViews.Pc"
ADB = UNITY_EDITOR / "PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb"
if not ADB.exists():
    ADB = Path.home() / "Library/Android/sdk/platform-tools/adb"
QUEST_FILES = "/sdcard/Android/data/io.peakvr.quest/files"
PEAK_APP_ID = "3527290"


def wait_for(check, what: str, timeout_min: float, every: float = 10):
    deadline = time.time() + timeout_min * 60
    while not check():
        if time.time() > deadline:
            sys.exit(f"timed out waiting for {what}")
        time.sleep(every)


def finished(run_txt: Path) -> bool:
    return run_txt.exists() and any(line.endswith(" done") for line in run_txt.read_text().splitlines())


def collect(source: Path, name: str) -> Path:
    dest = VIEWS / name
    if dest.exists():
        shutil.rmtree(dest)
    shutil.copytree(source, dest)
    shots = sorted(p.stem for p in dest.glob("*.png"))
    failed = [line for line in (dest / "run.txt").read_text().splitlines() if "failed:" in line]
    print(f"{dest}: {len(shots)} shots" + (f", {len(failed)} failed steps:" if failed else ""))
    for line in failed:
        print("  " + line.strip())
    return dest


# ---- PC ----

def cmd_setup_pc(args):
    if not (GAME / "PEAK_Data").is_dir():
        sys.exit(f"no PEAK at {GAME}")
    MIRROR.mkdir(parents=True, exist_ok=True)
    # The game's files are links into work/game (15 GB, not copied); BepInEx writes its config, cache and logs, so
    # it is a real folder
    for entry in GAME.iterdir():
        link = MIRROR / entry.name
        if not link.exists() and not link.is_symlink():
            link.symlink_to(entry)
    with zipfile.ZipFile(BEPINEX_PACK) as pack:
        for member in pack.infolist():
            name = member.filename.split("/", 1)[1] if "/" in member.filename else ""
            if not name or member.is_dir():
                continue
            target = MIRROR / name
            if not target.exists():
                target.parent.mkdir(parents=True, exist_ok=True)
                target.write_bytes(pack.read(member))
    (MIRROR / "steam_appid.txt").write_text(PEAK_APP_ID, newline="\n")
    # Doorstop (BepInEx's loader) is the winhttp.dll next to the game: Wine must prefer it to its own, per program
    subprocess.run([WINE, "--bottle", BOTTLE.name, "reg", "add", r"HKCU\Software\Wine\AppDefaults\PEAK.exe\DllOverrides",
                    "/v", "winhttp", "/d", "native,builtin", "/f"], check=True, capture_output=True)
    print(f"{MIRROR}: PEAK {(GAME / 'version.txt').read_text().split()[0]} with BepInEx "
          f"({(MIRROR / '.doorstop_version').read_text().strip() if (MIRROR / '.doorstop_version').exists() else '?'})")


def install_plugin():
    subprocess.run([DOTNET, "build", "-c", "Release", "-nologo", "-v", "quiet", PLUGIN_PROJECT], check=True,
                   capture_output=True)
    plugin = MIRROR / "BepInEx" / "plugins" / "PeakQuestViews"
    plugin.mkdir(parents=True, exist_ok=True)
    shutil.copy2(PLUGIN_PROJECT / "bin/Release/netstandard2.1/PeakQuest.Views.dll", plugin)


def cmd_pc(args):
    if not (MIRROR / "BepInEx").is_dir():
        sys.exit(f"no test copy at {MIRROR}: run 'setup-pc' first")
    install_plugin()
    out = MIRROR / "peak-views"
    out.mkdir(exist_ok=True)
    if (out / "out").exists():
        shutil.rmtree(out / "out")
    script = args.script.read_text()
    if args.quit and "quit" not in script.split():
        script += "\nquit\n"
    (out / "request.tmp").write_text(script, newline="\n")
    (out / "request.tmp").rename(out / "request.txt")  # the plugin must never see half a script
    if args.launch:
        if subprocess.run(["pgrep", "-f", "steam.exe"], capture_output=True).returncode != 0:
            sys.exit("Steam is not running in the bottle: start it, wait until it is logged in, then run again")
        # Windowed: full screen (5120x2880 on this Mac) hangs the game at the first level once its window is covered,
        # one core busy, no more frames (D3DMetal waiting for a drawable, it seems)
        subprocess.Popen([WINE, "--bottle", BOTTLE.name, "--workdir", "C:\\PEAK-mirror", "C:\\PEAK-mirror\\PEAK.exe",
                          "-screen-fullscreen", "0", "-screen-width", "1280", "-screen-height", "720"],
                         stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
        print("game started")
    else:
        print(f"script written; start C:\\PEAK-mirror\\PEAK.exe in the {BOTTLE.name} bottle")
    wait_for(lambda: finished(out / "out" / "run.txt"), "the PC run", args.timeout)
    collect(out / "out", args.name or "pc")


# ---- poses ----

def read_poses(run: Path) -> dict[str, str]:
    poses = {}
    for txt in run.glob("*.txt"):
        for line in txt.read_text().splitlines():
            if line.startswith("pose "):
                poses[line.split()[1]] = line
    return poses


def cmd_poses(args):
    poses = read_poses(VIEWS / args.run)
    out = []
    for raw in args.script.read_text().splitlines():
        words = raw.split("#")[0].split()
        if words and words[0] == "around":
            name = words[1]
            # <name>-<yaw> only: 'beach' must not take 'beach-down-000'
            shot = sorted(n for n in poses if re.fullmatch(re.escape(name) + r"-\d{3}", n))
            if not shot:
                sys.exit(f"{args.run} has no shots of '{name}'")
            out += [poses[n] for n in shot]
        else:
            out.append(raw)
    print("\n".join(out))


def cmd_ab(args):
    """Each block of shots and benches twice: as it is, then between the --on and --off commands, the second copy's
    names ending in _<suffix>. One run measures both settings at the same poses and times (split takes it apart)."""
    on = [c.strip() for c in args.on.split(";") if c.strip()] + ["wait 2"]
    off = [c.strip() for c in args.off.split(";") if c.strip()] + ["wait 2"]
    out = [f"# A/B ({args.suffix}): {args.on} / {args.off}"]
    block = []

    def flush():
        if block:
            out.extend(block)
            out.extend(on)
            for line in block:
                words = line.split()
                words[1] += f"_{args.suffix}"
                out.append(" ".join(words))
            out.extend(off)
            block.clear()

    for raw in args.script.read_text().splitlines():
        line = raw.split("#")[0].strip()
        if line.split()[:1] and line.split()[0] in ("pose", "bench"):
            block.append(line)
        else:
            flush()
            out.append(raw)
    flush()
    print("\n".join(out))


def cmd_split(args):
    """An ab run -> <run>-base and <run>-<suffix> with the same view names (for compare)"""
    run = VIEWS / args.run
    tag = f"_{args.suffix}"
    for dest_name in (f"{args.run}-base", f"{args.run}-{args.suffix}"):
        dest = VIEWS / dest_name
        if dest.exists():
            shutil.rmtree(dest)
        dest.mkdir()
    for f in run.iterdir():
        if not f.is_file():
            continue
        stem, dot, ext = f.name.partition(".")
        if stem.endswith(tag):
            shutil.copy2(f, VIEWS / f"{args.run}-{args.suffix}" / (stem[:-len(tag)] + dot + ext))
        else:
            shutil.copy2(f, VIEWS / f"{args.run}-base" / f.name)
    bench = run / "bench.tsv"
    if bench.exists():
        rows = bench.read_text().splitlines()
        for dest_name, keep in ((f"{args.run}-base", lambda n: not n.endswith(tag)), (f"{args.run}-{args.suffix}", lambda n: n.endswith(tag))):
            kept = [rows[0]] + [r.replace(tag, "", 1) for r in rows[1:] if keep(r.split("\t")[0])]
            (VIEWS / dest_name / "bench.tsv").write_text("\n".join(kept) + "\n")
    print(f"-> {VIEWS / (args.run + '-base')}, {VIEWS / (args.run + '-' + args.suffix)}")


# ---- Quest ----

def adb(*args: str, check=True, stdin=None) -> subprocess.CompletedProcess:
    return subprocess.run([str(ADB), *args], check=check, capture_output=True, text=True, stdin=stdin)


def cmd_quest(args):
    # The game's log for the run goes next to the shots (the headset's logcat buffer is short)
    adb("logcat", "-c", check=False)
    log_path = VIEWS / "quest-logcat.txt"
    log_path.parent.mkdir(parents=True, exist_ok=True)
    log_file = open(log_path, "w")
    # adb logcat can die mid-run (2026-11-01: during a burst of exceptions, the rest of the run had no VrApi lines):
    # started again from the newest line while the run lasts
    import threading
    stop = threading.Event()
    current = {}

    def keep_logcat():
        first = True
        while not stop.is_set():
            extra = [] if first else ["-T", "1"]
            current["p"] = subprocess.Popen([str(ADB), "logcat", *extra, "-s", "Unity:V", "VrApi:V"],
                                            stdout=log_file, stderr=subprocess.DEVNULL)
            first = False
            while current["p"].poll() is None and not stop.is_set():
                time.sleep(1)

    keeper = threading.Thread(target=keep_logcat, daemon=True)
    keeper.start()
    try:
        run_quest(args)
    finally:
        stop.set()
        time.sleep(1)
        if current.get("p") and current["p"].poll() is None:
            current["p"].terminate()
        keeper.join(timeout=5)
        log_file.close()
    dest = VIEWS / (args.name or "quest")
    if dest.exists():
        shutil.move(str(log_path), dest / "logcat.txt")
        add_vrapi(dest)


LOG_TIME = re.compile(r"^(\d\d-\d\d \d\d:\d\d:\d\d\.\d+)")
VRAPI = {key: re.compile(pattern) for key, pattern in {
    "fps": r"FPS=(\d+)/", "hz": r"FPS=\d+/(\d+)", "app_gpu_ms": r"App=([\d.]+)ms", "cpu_gpu_ms": r"CPU&GPU=([\d.]+)ms",
    "gpu_util": r"GPU%=([\d.]+)", "cpu_util": r"CPU%=([\d.]+)", "stale": r"Stale=(\d+)",
    # the headset's temperature (a hot one gives useless benches) and the display refreshes a frame is shown for
    # (VSnc: 1, and 2 under Application SpaceWarp; VrApi's SP= field is not SpaceWarp's state)
    "temp_c": r"Temp=([\d.]+)C", "vsync": r"VSnc=(\d+)",
}.items()}


def vrapi_values(line: str) -> dict:
    return {k: float(r.search(line).group(1)) for k, r in VRAPI.items() if r.search(line)}
# PeakVR's VRFrameTiming (once a second while toggled on): main thread, draw calls, triangles (thousands)
TIMING = {key: re.compile(pattern) for key, pattern in {
    "main_ms": r"main=([\d.]+)ms", "draws": r"draws=(\d+)", "tris_k": r"tris=(\d+)k",
}.items()}


def add_vrapi(run: Path):
    """VrApi's once-a-second line (FPS, App= GPU time...) and PeakVR's VRFrameTiming line (main thread, draw calls,
    triangles) averaged over each 'bench' window of the run's logcat: appended to <name>.bench.txt and gathered in
    bench.tsv"""
    windows, open_ = {}, {}
    samples = []
    for line in (run / "logcat.txt").read_text(errors="replace").splitlines():
        m = LOG_TIME.match(line)
        if not m:
            continue
        stamp = m.group(1)
        b = re.search(r"\[PeakViews\] bench (\S+) (start|end)", line)
        if b:
            if b.group(2) == "start":
                open_[b.group(1)] = stamp
            elif b.group(1) in open_:
                windows[b.group(1)] = (open_.pop(b.group(1)), stamp)
        elif " VrApi " in line and "FPS=" in line:
            samples.append((stamp, vrapi_values(line)))
        elif "[Timing] fps=" in line:
            values = {k: float(r.search(line).group(1)) for k, r in TIMING.items() if r.search(line)}
            samples.append((stamp, values))
    rows = []
    for name, (start, end) in windows.items():
        inside = [v for t, v in samples if start < t <= end]
        if not any("fps" in v for v in inside):
            continue
        keys = [*VRAPI, *TIMING]
        mean = {}
        for k in keys:
            values = [v[k] for v in inside if k in v]
            mean[k] = f"{sum(values) / len(values):.2f}" if values else "-"
        text = " ".join(f"{k} {mean[k]}" for k in keys)
        bench = run / f"{name}.bench.txt"
        if bench.exists():
            bench.write_text(bench.read_text() + f"vrapi {text} ({sum('fps' in v for v in inside)} s)\n")
        rows.append([name] + [mean[k] for k in keys])
    if rows:
        keys = [*VRAPI, *TIMING]
        (run / "bench.tsv").write_text("\n".join("\t".join(r) for r in [["bench", *keys]] + rows) + "\n")
        for r in rows:
            print("  bench " + "  ".join(f"{k} {v}" for k, v in zip(["", *keys], r)).strip())


def run_quest(args):
    # A finished run's run.txt would end the wait at once
    adb("shell", f"rm -rf {QUEST_FILES}/views/out")
    with open(args.script) as f:
        adb("shell", f"cat > {QUEST_FILES}/views-request.tmp", stdin=f)
    adb("shell", f"mv {QUEST_FILES}/views-request.tmp {QUEST_FILES}/views-request")
    print("script pushed; the game must be running on the headset and awake "
          "(adb shell am broadcast -a com.oculus.vrpowermanager.prox_close)")
    remote = f"{QUEST_FILES}/views/out/run.txt"
    wait_for(lambda: adb("shell", f"grep -q ' done$' {remote}", check=False).returncode == 0,
             "the headset run", args.timeout, every=5)
    pulled = VIEWS / "quest-pull"
    if pulled.exists():
        shutil.rmtree(pulled)
    pulled.mkdir(parents=True)
    adb("pull", f"{QUEST_FILES}/views/out", str(pulled))
    # PeakVR's own settings shape the picture too (its VR Settings menu: foliage distance, LOD bias, far plane)
    adb("pull", f"{QUEST_FILES}/PeakVR/config/com.andrey04o.PeakVR.cfg", str(pulled / "out" / "peakvr.cfg"), check=False)
    collect(pulled / "out", args.name or "quest")
    shutil.rmtree(pulled)


# ---- compare ----

def load(path: Path):
    import numpy as np
    from PIL import Image
    image = np.asarray(Image.open(path).convert("RGB"), dtype=np.float32)
    h, w, _ = image.shape  # 2x2 box filter: edges rasterised a pixel apart do not count as differences
    return image[:h // 2 * 2, :w // 2 * 2].reshape(h // 2, 2, w // 2, 2, 3).mean(axis=(1, 3))


def sharpness(image) -> float:
    """Mean gradient of the luminance: drops when a picture is blurred (render scale, filtering)"""
    import numpy as np
    y = image @ np.array([0.2126, 0.7152, 0.0722], dtype=np.float32)
    return float(np.abs(np.diff(y, axis=0)).mean() + np.abs(np.diff(y, axis=1)).mean())


def lab(image):
    """sRGB 0-255 -> CIE Lab (D65)"""
    import numpy as np
    c = image / 255.0
    c = np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)
    xyz = c @ np.array([[0.4124, 0.2126, 0.0193], [0.3576, 0.7152, 0.1192], [0.1805, 0.0722, 0.9505]], dtype=np.float32)
    xyz /= np.array([0.95047, 1.0, 1.08883], dtype=np.float32)
    f = np.where(xyz > 0.008856, np.cbrt(xyz), 7.787 * xyz + 16 / 116)
    return np.stack([116 * f[..., 1] - 16, 500 * (f[..., 0] - f[..., 1]), 200 * (f[..., 1] - f[..., 2])], axis=-1)


def box(x, r: int):
    """Mean over a (2r+1)^2 window, edges clamped"""
    import numpy as np
    p = np.pad(x, r, mode="edge")
    c = p.cumsum(0).cumsum(1)
    c = np.pad(c, ((1, 0), (1, 0)))
    k = 2 * r + 1
    return (c[k:, k:] - c[:-k, k:] - c[k:, :-k] + c[:-k, :-k]) / (k * k)


def ssim(a, b) -> float:
    """Structural similarity of the luminance (8x8-ish box windows): 1 = same structure; insensitive to a uniform tint"""
    import numpy as np
    weights = np.array([0.2126, 0.7152, 0.0722], dtype=np.float32)
    x, y = a @ weights, b @ weights
    mx, my = box(x, 4), box(y, 4)
    vx, vy, cxy = box(x * x, 4) - mx * mx, box(y * y, 4) - my * my, box(x * y, 4) - mx * my
    c1, c2 = (0.01 * 255) ** 2, (0.03 * 255) ** 2
    return float((((2 * mx * my + c1) * (2 * cxy + c2)) / ((mx * mx + my * my + c1) * (vx + vy + c2))).mean())


def measure(a, b) -> dict:
    """Mean |difference| (0-255), the share of pixels off by more than 32, the worst cell of a 4x4 grid, the mean
    signed colour shift of b against a, b's sharpness relative to a's, mean ΔE (Lab, 76) and SSIM of the luminance"""
    import numpy as np
    diff = np.abs(a - b)
    h, w = diff.shape[:2]
    cells = [diff[i * h // 4:(i + 1) * h // 4, j * w // 4:(j + 1) * w // 4].mean() for i in range(4) for j in range(4)]
    return {"score": float(diff.mean()), "bad": float((diff.max(axis=2) > 32).mean() * 100),
            "worst_cell": float(max(cells)), "shift": tuple(float(s) for s in (b - a).reshape(-1, 3).mean(axis=0)),
            "sharpness": sharpness(b) / max(sharpness(a), 1e-6),
            "delta_e": float(np.linalg.norm(lab(a) - lab(b), axis=-1).mean()), "ssim": ssim(a, b),
            # 64x64: tone, colour and big shapes; leaves swaying in the wind and edges a pixel apart average out
            "coarse_e": float(np.linalg.norm(lab(coarse(a)) - lab(coarse(b)), axis=-1).mean())}


def coarse(image, size: int = 64):
    h, w = image.shape[:2]
    return image[:h // size * size, :w // size * size].reshape(size, h // size, size, w // size, 3).mean(axis=(1, 3))


def diff_image(a, b, path: Path):
    import numpy as np
    from PIL import Image
    d = np.clip(np.abs(a - b).max(axis=2) * 4, 0, 255).astype(np.uint8)
    heat = np.stack([d, np.clip(d.astype(int) * 2 - 255, 0, 255).astype(np.uint8), np.zeros_like(d)], axis=2)
    Image.fromarray(heat).save(path)


def read_census(path: Path) -> dict:
    """<view>.census.txt: renderers in the shot's frustum by shader"""
    if not path.exists():
        return {}
    counts = {}
    for line in path.read_text().splitlines():
        if line.startswith("#") or "\t" not in line:
            continue
        count, shader = line.split("\t")[:2]
        counts[shader] = int(count)
    return counts


def census_gaps(a: dict, b: dict) -> tuple[list, list]:
    """Shaders a draws and b lacks (or has on less than half as many renderers); shaders only b draws"""
    missing = [f"{shader} {n}→{b.get(shader, 0)}" for shader, n in sorted(a.items(), key=lambda kv: -kv[1])
               if b.get(shader, 0) == 0 or (n >= 4 and b.get(shader, 0) < n / 2)]
    extra = [f"{shader} {n}" for shader, n in sorted(b.items(), key=lambda kv: -kv[1]) if shader not in a]
    return missing, extra


def cmd_compare(args):
    a_dir, b_dir = VIEWS / args.a, VIEWS / args.b
    out = args.out or VIEWS / f"report-{args.a}-{args.b}"
    (out / "diff").mkdir(parents=True, exist_ok=True)
    names = sorted({p.stem for p in a_dir.glob("*.png")} & {p.stem for p in b_dir.glob("*.png")})
    only = sorted({p.stem for p in a_dir.glob("*.png")} ^ {p.stem for p in b_dir.glob("*.png")})
    rows = []
    for name in names:
        a, b = load(a_dir / f"{name}.png"), load(b_dir / f"{name}.png")
        diff_image(a, b, out / "diff" / f"{name}.png")
        missing, extra = ([], [])
        if (a_dir / f"{name}.census.txt").exists() and (b_dir / f"{name}.census.txt").exists():
            missing, extra = census_gaps(read_census(a_dir / f"{name}.census.txt"), read_census(b_dir / f"{name}.census.txt"))
        rows.append({"name": name, **measure(a, b), "missing": missing, "extra": extra})
    with open(out / "summary.tsv", "w", newline="\n") as f:
        f.write("view\tscore\tbad%\tworst_cell\tsharpness\tdelta_e\tcoarse_e\tssim\tshift_r\tshift_g\tshift_b\tmissing\textra\n")
        for r in rows:
            f.write(f"{r['name']}\t{r['score']:.1f}\t{r['bad']:.1f}\t{r['worst_cell']:.1f}\t{r['sharpness']:.2f}\t"
                    f"{r['delta_e']:.1f}\t{r['coarse_e']:.1f}\t{r['ssim']:.3f}\t"
                    + "\t".join(f"{s:+.0f}" for s in r["shift"]) + f"\t{'; '.join(r['missing'])}\t{'; '.join(r['extra'])}\n")
    write_report(out, args, rows, only, a_dir, b_dir)
    print(f"{len(rows)} views compared, {len(only)} on one side only -> {out / 'index.html'}")
    if rows:
        mean = lambda k: sum(r[k] for r in rows) / len(rows)
        print(f"mean: score {mean('score'):.1f}  ΔE {mean('delta_e'):.1f}  coarse ΔE {mean('coarse_e'):.1f}  SSIM {mean('ssim'):.3f}  sharpness {mean('sharpness'):.2f}")
    for r in sorted(rows, key=lambda r: -r["score"])[:args.top]:
        print(f"  {r['score']:5.1f}  ΔE {r['delta_e']:4.1f}  SSIM {r['ssim']:.2f}  sharp {r['sharpness']:.2f}  {r['name']}"
              + (f"  missing: {'; '.join(r['missing'][:4])}" if r["missing"] else ""))
    # Shaders missing in many views: the likeliest whole-class causes
    tally = {}
    for r in rows:
        for m in r["missing"]:
            shader = m.rsplit(" ", 1)[0]
            tally[shader] = tally.get(shader, 0) + 1
    if tally:
        print("missing on the second side, by number of views:")
        for shader, n in sorted(tally.items(), key=lambda kv: -kv[1])[:12]:
            print(f"  {n:3d}  {shader}")


def write_report(out: Path, args, rows, only, a_dir: Path, b_dir: Path):
    e = html.escape

    def rel(p: Path) -> str:
        return e(os.path.relpath(p, out))

    def info(d: Path, name: str) -> str:
        txt = d / f"{name}.txt"
        return e(txt.read_text()) if txt.exists() else ""

    parts = [f"""<!doctype html><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
<title>Views: {e(args.a)} vs {e(args.b)}</title>
<style>
:root {{ --bg: #f6f6f4; --fg: #1d1d1f; --muted: #6b6b70; --line: #deded8; --bad: #b3261e; }}
@media (prefers-color-scheme: dark) {{ :root {{ --bg: #19191b; --fg: #ececee; --muted: #9a9aa2; --line: #333338; --bad: #ff8a80; }} }}
body {{ background: var(--bg); color: var(--fg); font: 14px/1.4 system-ui, sans-serif; margin: 0; padding: 16px; }}
h1 {{ font-size: 20px; margin: 0 0 4px; }} .muted {{ color: var(--muted); }} table {{ border-collapse: collapse; }}
td, th {{ border-bottom: 1px solid var(--line); padding: 4px 8px; text-align: left; vertical-align: top; }}
td.n {{ text-align: right; font-variant-numeric: tabular-nums; }} .hot {{ color: var(--bad); font-weight: 600; }}
.wrap {{ overflow-x: auto; }} .pics {{ display: flex; gap: 4px; }} .pics figure {{ margin: 0; }}
img {{ width: 320px; height: 320px; display: block; }} figcaption {{ font-size: 11px; color: var(--muted); }}
pre {{ font-size: 11px; color: var(--muted); white-space: pre-wrap; margin: 4px 0 0; max-width: 300px; }}
</style>
<h1>Views: {e(args.a)} vs {e(args.b)}</h1>
<p class="muted">Score: mean |difference| in 0–255 (2×2 averaged). Bad: % of pixels off by more than 32. Worst cell:
the worst of a 4×4 grid. Sharpness: {e(args.b)}'s mean luminance gradient over {e(args.a)}'s (below 1: blurrier).
Shift: mean colour of {e(args.b)} minus {e(args.a)}. ΔE: mean CIE76 colour difference in Lab (above ~10: clearly another
colour). Coarse ΔE: the same at 64×64 (tone and colour; swaying leaves average out). SSIM: structural similarity of the luminance (1: the same edges and shapes, a uniform tint barely counts).{' On one side only: ' + e(', '.join(only)) if only else ''}</p>
<div class="wrap"><table><tr><th>view</th><th>score</th><th>bad</th><th>worst cell</th><th>sharpness</th><th>ΔE</th><th>coarse ΔE</th><th>SSIM</th><th>shift</th><th>pictures</th><th>census</th></tr>"""]
    for r in rows:
        pics = "".join(f'<figure><img loading="lazy" src="{src}" alt=""><figcaption>{e(cap)}</figcaption></figure>'
                       for src, cap in ((rel(a_dir / f"{r['name']}.png"), args.a), (rel(b_dir / f"{r['name']}.png"), args.b),
                                        (rel(out / "diff" / f"{r['name']}.png"), "difference ×4")))
        shift = " ".join(f"{c}{v:+.0f}" for c, v in zip("RGB", r["shift"]))
        parts.append(f'<tr><td>{e(r["name"])}<pre>{info(b_dir, r["name"])}</pre></td>'
                     f'<td class="n{" hot" if r["score"] > 20 else ""}">{r["score"]:.1f}</td><td class="n">{r["bad"]:.0f}%</td>'
                     f'<td class="n">{r["worst_cell"]:.1f}</td><td class="n{" hot" if r["sharpness"] < 0.8 else ""}">{r["sharpness"]:.2f}</td>'
                     f'<td class="n{" hot" if r["delta_e"] > 10 else ""}">{r["delta_e"]:.1f}</td><td class="n{" hot" if r["coarse_e"] > 8 else ""}">{r["coarse_e"]:.1f}</td><td class="n{" hot" if r["ssim"] < 0.5 else ""}">{r["ssim"]:.2f}</td>'
                     f'<td>{shift}</td><td><div class="pics">{pics}</div></td>'
                     f'<td><pre>{e(chr(10).join(["missing:"] + r["missing"] + ["only " + args.b + ":"] + r["extra"]) if r["missing"] or r["extra"] else "")}</pre></td></tr>')
    parts.append("</table></div>")
    (out / "index.html").write_text("\n".join(parts), newline="\n")


def cmd_stereo(args):
    """Single pass check of a Quest run: per view, the shaders its census draws that cannot draw in single pass.
    A shader the APK has with stereo variants is fine (the level bundles' copies of the rewritten, TMP and URP shaders
    are moved to the APK's at load, QuestPerformance); one the APK has without them is the game's own program; one the
    APK lacks is a level bundle's copy (the game's program too). Both stand elsewhere in the right eye."""
    if args.apk:
        tsv = args.apk.with_suffix(".stereo.tsv")
        if not tsv.exists():
            tsv.write_text(subprocess.run([str(WORK / "tools/venv/bin/python"), "-I", str(ROOT / "scripts/apk_stereo.py"),
                                           str(args.apk)], check=True, capture_output=True, text=True).stdout)
    else:
        tsvs = sorted((WORK / "build").glob("*.stereo.tsv"), key=lambda p: p.stat().st_mtime)
        if not tsvs:
            sys.exit("no work/build/*.stereo.tsv: --apk <apk>")
        tsv = tsvs[-1]
    stereo = {}
    for line in tsv.read_text().splitlines():
        parts = line.split("\t")  # stereo [dots] total name
        stereo[parts[-1]] = int(parts[0]) > 0
    run = VIEWS / args.run
    tally: dict[str, list] = {}
    for census in sorted(run.glob("*.census.txt")):
        view = census.name[:-len(".census.txt")]
        bad = []
        for shader, count in read_census(census).items():
            if shader.startswith("(") or stereo.get(shader, False):
                continue
            why = "game program" if shader in stereo else "bundle only"
            bad.append(f"{shader} ({count}, {why})")
            tally.setdefault(f"{shader} ({why})", []).append(view)
        print(f"{view}: {'; '.join(bad) if bad else 'all stereo'}")
    print(f"\n{tsv.name}: shaders without stereo over {args.run}")
    for shader, views in sorted(tally.items(), key=lambda kv: -len(kv[1])):
        print(f"  {len(views):3} views  {shader}")


def cmd_foliage(args):
    """What QuestPerformance.DetailCull would keep: per view and rule, thousand vertices of foliage within the far
    plane and their share of the view's foliage"""
    run = VIEWS / args.run
    angles = [float(a) for a in args.angle.split(",")]
    caps = [float(c) for c in args.cap.split(",")]
    rules = [(a, c) for a in angles for c in caps]
    shaders = set(args.shaders.split(",")) if args.shaders else None
    print("view\tfar m\tall kv\t" + "\t".join(f"a{a:g} c{c:g}" for a, c in rules))
    for tsv in sorted(run.glob("*.foliage.tsv")):
        view = tsv.name[:-len(".foliage.tsv")]
        census = run / f"{view}.census.txt"
        match = re.search(r"far plane \((\d+) m\)", census.read_text()) if census.exists() else None
        far = float(match.group(1)) if match else 1e9
        rows = []
        for line in tsv.read_text().splitlines()[1:]:
            shader, radius, distance, vertices = line.split("\t")[:4]  # forced off, triangles (from sp8) follow
            if shaders and shader not in shaders:
                continue
            radius, distance = float(radius), float(distance)
            if distance - radius <= far:
                rows.append((shader, radius, distance, int(vertices)))
        total = sum(r[3] for r in rows)
        kept = []
        for a, c in rules:
            k = sum(v for _, radius, distance, v in rows if not ((c <= 0 or radius < c) and radius < a * distance))
            kept.append(f"{k / 1000:.0f} ({100 * k / max(total, 1):.0f}%)")
        print(f"{view}\t{far:g}\t{total / 1000:.0f}\t" + "\t".join(kept))


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    sub = parser.add_subparsers(dest="command", required=True)
    sub.add_parser("setup-pc")
    p = sub.add_parser("pc")
    p.add_argument("script", type=Path)
    p.add_argument("--name", help="output folder under work/views (default: pc)")
    p.add_argument("--launch", action="store_true", help="start the game (Steam must be logged in in the bottle)")
    p.add_argument("--quit", action="store_true", help="close the game when the script is done")
    p.add_argument("--timeout", type=float, default=30, help="minutes")
    p = sub.add_parser("poses")
    p.add_argument("script", type=Path)
    p.add_argument("run")
    p = sub.add_parser("ab")
    p.add_argument("script", type=Path)
    p.add_argument("--on", required=True, help="commands before the second copy, ';'-separated")
    p.add_argument("--off", required=True, help="commands after it")
    p.add_argument("--suffix", required=True)
    p = sub.add_parser("split")
    p.add_argument("run")
    p.add_argument("suffix")
    p = sub.add_parser("quest")
    p.add_argument("script", type=Path)
    p.add_argument("--name", help="output folder under work/views (default: quest)")
    p.add_argument("--timeout", type=float, default=30, help="minutes")
    p = sub.add_parser("compare")
    p.add_argument("a")
    p.add_argument("b")
    p.add_argument("--out", type=Path)
    p.add_argument("--top", type=int, default=15, help="views to print")
    p = sub.add_parser("stereo")
    p.add_argument("run")
    p.add_argument("--apk", type=Path, help="the APK the run used (its .stereo.tsv is made if missing)")
    p = sub.add_parser("foliage")
    p.add_argument("run")
    p.add_argument("--angle", default="0.02,0.04,0.08", help="radians, comma separated")
    p.add_argument("--cap", default="0,2,3,5", help="m, comma separated (0: no cap)")
    p.add_argument("--shaders", help="only these shaders, comma separated (default: every foliage shader)")
    args = parser.parse_args()
    {"setup-pc": cmd_setup_pc, "pc": cmd_pc, "poses": cmd_poses, "ab": cmd_ab, "split": cmd_split, "quest": cmd_quest,
     "compare": cmd_compare, "stereo": cmd_stereo,
     "foliage": cmd_foliage}[args.command](args)


if __name__ == "__main__":
    main()
