#!/usr/bin/env python3
"""Grades the level tests (scripts/level-sweep.sh): each level's segments by their worst point, against the norm
(frames a second with SpaceWarp: 36 ideal, 33-34 normal, 31-32 acceptable, below 31 a failure).

    python3 scripts/level_grade.py <prefix> [<prefix> ...] [--views work/views] [--levels docs/levels.tsv] [--out docs/level-status.tsv]

Reads work/views/<prefix>-L<n>/bench.tsv (VrApi's frame rate and GPU time per bench) and the benches' own main
thread time, writes one row per level and segment and prints the table, the failures grouped by biome and what
binds there (gpu: app GPU time from 24 ms; cpu: main thread from 25 ms, SpaceWarp's slot being 27.8 ms).
"""
import argparse, collections, csv, re
from pathlib import Path

SLOT = {"beach": "Beach", "tropics": "Tropics", "alpine": "Alpine", "caldera": "Caldera", "kiln": "TheKiln",
        "scout": "Scoutmaster"}


def grade(fps: float) -> str:
    if fps >= 35: return "ideal"
    if fps >= 33: return "normal"
    if fps >= 31: return "acceptable"
    return "FAIL"


def main():
    p = argparse.ArgumentParser()
    p.add_argument("prefix", nargs="+", help="run prefixes; a level in a later one replaces the earlier run")
    p.add_argument("--views", type=Path, default=Path("work/views"))
    p.add_argument("--levels", type=Path, default=Path("docs/levels.tsv"))
    p.add_argument("--out", type=Path, default=Path("docs/level-status.tsv"))
    args = p.parse_args()
    levels = {r["level"]: r for r in csv.DictReader(open(args.levels), delimiter="\t")}
    rows = []
    hitches = []
    runs = {}
    for prefix in args.prefix:
        for run in args.views.glob(f"{prefix}-L*"):
            if run.is_dir() and (run / "bench.tsv").exists():
                runs[int(run.name.rsplit("L", 1)[1])] = run
    for _, run in sorted(runs.items()):
        level = "Level_" + run.name.rsplit("L", 1)[1]
        info = levels.get(level, {})
        by_slot = collections.defaultdict(list)
        for b in csv.DictReader(open(run / "bench.tsv"), delimiter="\t"):
            key = b["bench"].split("-")[0]
            if key not in SLOT or b["fps"] == "-":
                continue
            main_ms = 0.0
            text = (run / f"{b['bench']}.bench.txt").read_text() if (run / f"{b['bench']}.bench.txt").exists() else ""
            m = re.search(r"^main mean ([\d.]+)", text, re.M)
            if m: main_ms = float(m.group(1))
            if key == "scout" and b["bench"] != "scout-near":
                continue
            by_slot[SLOT[key]].append({"bench": b["bench"], "fps": float(b["fps"]), "gpu": float(b["app_gpu_ms"]),
                                       "main": main_ms, "stale": float(b["stale"]), "temp": float(b["temp_c"])})
        finished = (run / "run.txt").read_text().rstrip().endswith("done") if (run / "run.txt").exists() else False
        for slot in SLOT.values():
            points = by_slot.get(slot)
            if not points:
                rows.append([level, info.get("combo", "?"), slot, info.get(f"{slot}_biome", "-"), 0, "-", "-", "-", "-", "-",
                             "NO DATA", "-", "-"])
                continue
            worst = min(points, key=lambda x: x["fps"])
            bound = "+".join(w for w, on in (("gpu", worst["gpu"] >= 24), ("cpu", worst["main"] >= 25)) if on) or "-"
            biome = info.get(f"{slot}_biome", "Scoutmaster" if slot == "Scoutmaster" else "-")
            rows.append([level, info.get("combo", "?"), slot, biome, len(points), f"{worst['fps']:.1f}",
                         f"{sum(x['fps'] for x in points) / len(points):.1f}", f"{worst['gpu']:.1f}", f"{worst['main']:.1f}",
                         f"{worst['stale']:.0f}", grade(worst["fps"]), bound, worst["bench"]])
        # frames of half a second and more after the first bench began (the level's load is before it): the game's
        # log names them "[hitch] <ms>", with the bench or command they fell into
        log = (run / "logcat.txt").read_text(errors="replace").splitlines() if (run / "logcat.txt").exists() else []
        started, last = False, "?"
        for line in log:
            m = re.search(r"\[PeakViews\] (?:> )?(bench \S+ start|segment \S+|summon \S+)", line)
            if m:
                started = started or "bench" in m.group(1); last = m.group(1).replace(" start", "")
            h = re.search(r"\[hitch\] (\d+) ms", line)
            if h and started and int(h.group(1)) >= 500:
                hitches.append((level, int(h.group(1)), last))
        if not finished:
            print(f"{level}: the run did not reach its end")
    header = ["level", "combo", "segment", "biome", "points", "worst_fps", "mean_fps", "worst_gpu_ms", "worst_main_ms",
              "stale_per_s", "grade", "bound", "worst_point"]
    args.out.write_text("\n".join("\t".join(map(str, r)) for r in [header] + rows) + "\n")
    width = [max(len(str(r[i])) for r in [header] + rows) for i in range(len(header))]
    for r in [header] + rows:
        print("  ".join(str(v).ljust(w) for v, w in zip(r, width)))
    if hitches:
        print("\nfrozen frames (500 ms and more, after the load):")
        for level, ms, where in hitches:
            print(f"  {level}: {ms} ms during '{where}'")
    print("\nby biome (levels' worst points): min / mean fps, grades")
    groups = collections.defaultdict(list)
    for r in rows:
        if r[5] != "-": groups[r[3]].append(r)
    for biome, rs in sorted(groups.items(), key=lambda kv: min(float(r[5]) for r in kv[1])):
        fps = [float(r[5]) for r in rs]
        grades = collections.Counter(r[10] for r in rs)
        bounds = collections.Counter(r[11] for r in rs if r[10] in ("FAIL", "acceptable"))
        print(f"  {biome:12} {min(fps):5.1f} / {sum(fps) / len(fps):5.1f}   {dict(grades)}   bound: {dict(bounds)}")


if __name__ == "__main__":
    main()
