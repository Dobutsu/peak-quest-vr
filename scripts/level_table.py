#!/usr/bin/env python3
"""Summarize level inventory JSONs into a TSV and print combo statistics.

Usage: python3 scripts/level_table.py <json dir> <out tsv> [--date YYYY-MM-DD]
"""

import argparse
from collections import defaultdict
import datetime
import json
from pathlib import Path
import re
import statistics
import sys

SLOTS = ["Beach", "Tropics", "Alpine", "Caldera", "TheKiln"]
COLLIDERS = ("MeshCollider", "CapsuleCollider", "BoxCollider", "SphereCollider")
START_DATE = datetime.date(2025, 6, 14)
CYCLE = 208
METRICS = ["renderers", "tris_lod0_k", "colliders", "scripts"]


def parse_args():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("json_dir", type=Path, help="Directory containing Level_<N>.json files")
    p.add_argument("out_tsv", type=Path, help="Output TSV path")
    p.add_argument("--date", type=datetime.date.fromisoformat, default=None, help="Reference UTC date (YYYY-MM-DD)")
    return p.parse_args()


def main():
    args = parse_args()
    ref_date = args.date or datetime.datetime.now(datetime.timezone.utc).date()
    d0 = (ref_date - START_DATE).days

    # Collect and sort level files by level index
    files = []
    for path in args.json_dir.glob("*.json"):
        m = re.search(r"Level_(\d+)", path.stem, re.IGNORECASE)
        if m:
            files.append((int(m.group(1)), path))
    files.sort(key=lambda x: x[0])

    tsv_rows, combos = [], defaultdict(list)
    for idx, path in files:
        with open(path) as f:
            data = json.load(f)

        level_id = data.get("level", f"Level_{idx}")
        offset = (idx - d0) % CYCLE
        next_date = ref_date + datetime.timedelta(days=offset)

        # Identify present biome and stats per slot
        biomes, stats = {}, {}
        for s in SLOTS:
            present = [e for e in data.get("segments", []) if e.get("segment") == s and e.get("present")]
            if len(present) != 1:
                sys.stderr.write(f"Warning: {level_id} slot {s} has {len(present)} present entries\n")
                biomes[s], stats[s] = "?", {}
            else:
                biomes[s] = present[0].get("biome") or "?"
                stats[s] = present[0].get("stats") or {}

        combo = f"{biomes['Tropics']}+{biomes['Alpine']}+{biomes['Caldera']}"
        outside = data.get("outside") or {}

        # Build TSV row and slot metric records
        row = [level_id, combo, next_date.isoformat()]
        slot_metrics = {}
        for s in SLOTS:
            st = stats[s]
            r = st.get("renderers", 0)
            t_k = round(st.get("tris_lod0", 0) / 1000)
            c = sum(st.get(k, 0) for k in COLLIDERS)
            sc = st.get("scripts", 0)
            slot_metrics[s] = {"renderers": r, "tris_lod0_k": t_k, "colliders": c, "scripts": sc}
            row.extend([biomes[s], r, t_k, c, sc, st.get("ParticleSystem", 0), round(st.get("drawmesh_tris", 0) / 1000)])

        out_coll = sum(outside.get(k, 0) for k in COLLIDERS)
        row.extend([outside.get("renderers", 0), round(outside.get("tris_lod0", 0) / 1000), out_coll])
        tsv_rows.append(row)

        total_tris = sum(stats[s].get("tris_lod0", 0) for s in SLOTS) + outside.get("tris_lod0", 0)
        combos[combo].append({"id": level_id, "idx": idx, "next_date": next_date, "total_tris": total_tris, "slots": slot_metrics})

    # Write output TSV
    header = ["level", "combo", "next_date"]
    for s in SLOTS:
        header.extend([f"{s}_biome", f"{s}_renderers", f"{s}_tris_lod0_k", f"{s}_colliders",
                       f"{s}_scripts", f"{s}_particles", f"{s}_drawmesh_tris_k"])
    header.extend(["outside_renderers", "outside_tris_lod0_k", "outside_colliders"])

    args.out_tsv.parent.mkdir(parents=True, exist_ok=True)
    with open(args.out_tsv, "w", newline="") as f:
        f.write("\t".join(header) + "\n")
        for r in tsv_rows:
            f.write("\t".join(str(v) for v in r) + "\n")

    # Print summary
    print(f"=== Combinations ({len(combos)}) ===")
    for c, lvls in sorted(combos.items()):
        print(f"  {c}: {len(lvls)} levels")

    for c, lvls in sorted(combos.items()):
        print(f"\n=== Combo: {c} ({len(lvls)} levels) ===")
        earliest = min(lvls, key=lambda x: (x["next_date"], x["idx"]))
        highest = max(lvls, key=lambda x: (x["total_tris"], -x["idx"]))
        print(f"  Earliest next_date     : {earliest['id']} ({earliest['next_date'].isoformat()})")
        print(f"  Highest total tris_lod0: {highest['id']} ({round(highest['total_tris'] / 1000)}k)")

        for s in SLOTS:
            print(f"  Slot: {s}")
            for m in METRICS:
                vals = [x["slots"][s][m] for x in lvls]
                if not vals:
                    continue
                med = statistics.median(vals)
                outliers = [x["id"] for x in lvls if (abs(x["slots"][s][m] - med) > 0.30 * med if med else x["slots"][s][m])]
                out_str = ", ".join(outliers) if outliers else "none"
                print(f"    {m:<12}: min={min(vals):<6} med={med:<8.1f} max={max(vals):<6} outliers: {out_str}")


if __name__ == "__main__":
    main()
