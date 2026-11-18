#!/usr/bin/env python3
"""What every level of a level bundle holds, per segment: which biome it is (the level's MapHandler lists the
segments and their variants; the one with a parent object is the one the level was baked with), and what could cost
frame time there: mesh renderers, triangles (LOD0 and renderers without a LOD group), colliders, scripts known to be
heavy, particle systems, the wildflower pools. Also the campfires' and spawn points' positions, for routes.

    work/tools/venv/bin/python -I scripts/level_inventory.py <bundle> <out dir> [Level_NN ...]

Writes <out dir>/<Level_NN>.json per level (skips the levels already there) . scripts/level_table.py joins them.
About a minute to load a 2 GB bundle, then a minute or two a level.
"""
import sys, time, json, struct, collections
from pathlib import Path
import UnityPy

BIOMES = {0: "Shore", 1: "Tropics", 2: "Alpine", 3: "Volcano", 5: "Peak", 6: "Mesa", 7: "Roots", 8: "Swamp",
          9: "Temple", 10: "Grasslands", 11: "Ocean", 12: "Skyblock", 13: "Hell", 14: "Heaven", 15: "Mars",
          16: "Wisconsin", 17: "Void"}
SEGMENTS = ["Beach", "Tropics", "Alpine", "Caldera", "TheKiln", "Peak"]
COLLIDERS = ("MeshCollider", "CapsuleCollider", "BoxCollider", "SphereCollider")
# scripts counted per segment: the ones with an Update, a trigger or drawing of their own
SCRIPTS = ("JungleVine", "BerryBush", "BerryVine", "StickyCactus", "GrassRenderer", "GrassChunk", "SimpleDrawMesh",
           "TickTrigger", "StatusTrigger", "StatusEmitter", "BakedVolumeLight", "Luggage", "SlipperyJellyfish",
           "LavaRiver", "MushroomZombieSpawner", "ScoutmasterSpawner", "BreakableBridge", "ClimbHandle", "Rotate",
           "WobbleSpinBounce", "Campfire", "PhotonView", "CollisionModifier", "DecorSpawner", "Geyser", "Tornado",
           "Beehive", "Spider", "Scorpion", "Antlion", "Mob", "Tumbleweed", "FlashlightBeam", "Lantern", "Dynamite")

t0 = time.time()
def log(*a): print(f"[{time.time() - t0:5.0f}s]", *a, flush=True)

def q_mul(a, b):
    ax, ay, az, aw = a; bx, by, bz, bw = b
    return (aw * bx + ax * bw + ay * bz - az * by, aw * by - ax * bz + ay * bw + az * bx,
            aw * bz + ax * by - ay * bx + az * bw, aw * bw - ax * bx - ay * by - az * bz)

def q_rot(q, v):
    x, y, z, w = q; vx, vy, vz = v
    tx, ty, tz = 2 * (y * vz - z * vy), 2 * (z * vx - x * vz), 2 * (x * vy - y * vx)
    return (vx + w * tx + y * tz - z * ty, vy + w * ty + z * tx - x * tz, vz + w * tz + x * ty - y * tx)

def main():
    source, out = Path(sys.argv[1]), Path(sys.argv[2])
    only = set(a.lower() for a in sys.argv[3:])
    out.mkdir(parents=True, exist_ok=True)
    env = UnityPy.load(str(source))
    bundle = next(iter(env.files.values()))
    files = {n.lower(): f for n, f in bundle.files.items()}
    log("loaded", source.name, len(files), "files")
    mesh_tris = {}

    def other_file(sf, file_id):
        if not file_id: return sf
        return files.get(sf.externals[file_id - 1].path.rsplit("/", 1)[-1].lower())

    def triangles(sf, pptr):
        if not pptr["m_PathID"]: return 0
        af = other_file(sf, pptr["m_FileID"])
        if af is None: return 0
        key = (af.name, pptr["m_PathID"])
        if key not in mesh_tris:
            o = af.objects.get(pptr["m_PathID"])
            try:
                mesh_tris[key] = sum(s["indexCount"] for s in o.read_typetree()["m_SubMeshes"]) // 3 if o else 0
            except Exception:
                mesh_tris[key] = 0
        return mesh_tris[key]

    for name in sorted(files, key=lambda n: (len(n), n)):
        if not name.startswith("buildplayer-level_") or name.endswith(".sharedassets"): continue
        level = "Level_" + name.rsplit("_", 1)[1]
        target = out / f"{level}.json"
        if (only and level.lower() not in only) or target.exists(): continue
        sf = files[name]
        objs = sf.objects
        kinds = collections.defaultdict(list)
        for pid, o in objs.items(): kinds[o.type.name].append(pid)

        # game objects: name, active, components by type
        go = {}
        for pid in kinds["GameObject"]:
            t = objs[pid].read_typetree()
            comps = [c["component"]["m_PathID"] for c in t["m_Component"]]
            go[pid] = (t["m_Name"], t["m_IsActive"], comps)
        # transforms: parent, local TRS
        tr = {}
        tr_of_go = {}
        for kind in ("Transform", "RectTransform"):
            for pid in kinds[kind]:
                t = objs[pid].read_typetree()
                p, r, s = t["m_LocalPosition"], t["m_LocalRotation"], t["m_LocalScale"]
                tr[pid] = (t["m_Father"]["m_PathID"], t["m_GameObject"]["m_PathID"], (p["x"], p["y"], p["z"]),
                           (r["x"], r["y"], r["z"], r["w"]), (s["x"], s["y"], s["z"]))
                tr_of_go[t["m_GameObject"]["m_PathID"]] = pid
        world = {}
        def world_of(pid):
            """(position, rotation, active in hierarchy, root transform) of a transform"""
            chain = []
            while pid and pid not in world:
                chain.append(pid); pid = tr[pid][0] if pid in tr else 0
            for c in reversed(chain):
                father, g, p, r, s = tr[c]
                active = bool(go[g][1]) if g in go else True
                if father in world:
                    fp, fr, fs, fa, froot = world[father]
                    sp = (p[0] * fs[0], p[1] * fs[1], p[2] * fs[2])
                    rp = q_rot(fr, sp)
                    world[c] = ((fp[0] + rp[0], fp[1] + rp[1], fp[2] + rp[2]), q_mul(fr, r),
                                (fs[0] * s[0], fs[1] * s[1], fs[2] * s[2]), fa and active, froot)
                else:
                    world[c] = (p, r, s, active, c)
            return world[chain[0]] if chain else world.get(pid)
        for pid in tr: world_of(pid)
        log(level, len(go), "objects", len(tr), "transforms")

        # scripts by class name, from the header only (m_GameObject, m_Enabled, m_Script)
        script_name = {}
        scripts = collections.defaultdict(list)   # class -> [(behaviour path id, game object path id)]
        for pid in kinds["MonoBehaviour"]:
            o = objs[pid]
            raw = o.get_raw_data()
            g_file, g_path, enabled, s_file, s_path = struct.unpack_from("<iqIiq", raw, 0)
            key = (s_file, s_path)
            if key not in script_name:
                af = other_file(sf, s_file)
                so = af.objects.get(s_path) if af else None
                script_name[key] = so.read_typetree()["m_ClassName"] if so else "?"
            scripts[script_name[key]].append((pid, g_path))

        handler = objs[scripts["MapHandler"][0][0]].read_typetree() if scripts.get("MapHandler") else None
        if handler is None:
            log(level, "no MapHandler"); continue
        # which segment a transform belongs to: the segment parents' subtrees
        owners = {}
        segs = []
        def add(seg, index, variant):
            parent = seg["_segmentParent"]["m_PathID"]
            fire = seg["_segmentCampfire"]["m_PathID"]
            entry = {"segment": SEGMENTS[index] if index is not None and index < len(SEGMENTS) else None,
                     "biome": BIOMES.get(seg["_biome"], str(seg["_biome"])), "variant": variant,
                     "present": bool(parent), "parent": go[parent][0] if parent in go else None,
                     "campfire": None, "spawn": None}
            if fire in tr_of_go: entry["campfire"] = [round(v, 1) for v in world[tr_of_go[fire]][0]]
            spawn = seg["reconnectSpawnPos"]["m_PathID"]
            if spawn in world: entry["spawn"] = [round(v, 1) for v in world[spawn][0]]
            if parent in tr_of_go: owners[tr_of_go[parent]] = len(segs)
            segs.append(entry)
        for i, seg in enumerate(handler["segments"]): add(seg, i, False)
        for seg in handler["variantSegments"]: add(seg, None, True)
        # a variant stands in the segment whose variantBiomeIndex points at it
        for i, seg in enumerate(handler["segments"]):
            if seg["hasVariant"] and seg["variantBiomeIndex"] < len(handler["variantSegments"]):
                v = segs[len(handler["segments"]) + seg["variantBiomeIndex"]]
                if v["segment"] is None: v["segment"] = segs[i]["segment"]
        seg_of_tr = {}
        def segment_of(pid):
            chain = []
            p = pid
            while p and p not in seg_of_tr and p not in owners:
                chain.append(p); p = tr[p][0] if p in tr else 0
            found = owners.get(p, seg_of_tr.get(p, -1)) if p else -1
            for c in chain: seg_of_tr[c] = found
            return found if not chain else seg_of_tr[chain[0]]
        def where(g):
            t = tr_of_go.get(g)
            if t is None: return -1, False
            return segment_of(t), world[t][3]

        # LOD levels above 0: their renderers do not count as LOD0 triangles
        far_renderers = set()
        lod_groups = collections.Counter()
        for pid in kinds["LODGroup"]:
            t = objs[pid].read_typetree()
            s, active = where(t["m_GameObject"]["m_PathID"])
            if active: lod_groups[s] += 1
            for lod in t["m_LODs"][1:]:
                for r in lod["renderers"]: far_renderers.add(r["renderer"]["m_PathID"])

        stats = collections.defaultdict(collections.Counter)
        kind_of = {pid: o.type.name for pid, o in objs.items()}
        mesh_of_go = {}
        for pid in kinds["MeshFilter"]:
            t = objs[pid].read_typetree()
            mesh_of_go[t["m_GameObject"]["m_PathID"]] = t["m_Mesh"]
        for g, (gname, _, comps) in go.items():
            s, active = where(g)
            if not active:
                stats[s]["inactive_objects"] += 1; continue
            c = stats[s]
            c["objects"] += 1
            for comp in comps:
                k = kind_of.get(comp)
                if k == "MeshRenderer":
                    c["renderers"] += 1
                    if comp in far_renderers:
                        c["far_lod_renderers"] += 1
                    elif g in mesh_of_go:
                        c["tris_lod0"] += triangles(sf, mesh_of_go[g])
                elif k in COLLIDERS: c[k] += 1
                elif k in ("Rigidbody", "ParticleSystem", "Light", "SkinnedMeshRenderer", "Animator", "AudioSource",
                           "TrailRenderer", "LineRenderer"): c[k] += 1
        for cls, items in scripts.items():
            for pid, g in items:
                s, active = where(g)
                if active:
                    stats[s]["scripts"] += 1
                    if cls in SCRIPTS: stats[s]["s_" + cls] += 1
        # the wildflowers: SimpleDrawMesh pools draw one mesh per child transform of a parent, every frame
        children = collections.Counter(father for father, *_ in tr.values())
        for pid, g in scripts.get("SimpleDrawMesh", []):
            s, active = where(g)
            if not active: continue
            t = objs[pid].read_typetree()
            for pool in t["drawPools"]:
                n = children[pool["transformsParent"]["m_PathID"]]
                stats[s]["drawmesh_instances"] += n
                stats[s]["drawmesh_tris"] += n * triangles(sf, pool["mesh"])
        fires = []
        for pid, g in scripts.get("Campfire", []):
            t = objs[pid].read_typetree()
            s, active = where(g)
            if g in tr_of_go:
                fires.append({"to": t["advanceToSegment"], "segment": s, "active": active, "name": go[g][0],
                              "pos": [round(v, 1) for v in world[tr_of_go[g]][0]]})
        spawns = []
        for pid, g in scripts.get("SpawnPoint", []):
            s, active = where(g)
            if g in tr_of_go: spawns.append({"segment": s, "active": active, "pos": [round(v, 1) for v in world[tr_of_go[g]][0]]})
        for i, entry in enumerate(segs): entry["stats"] = dict(stats.get(i, {}))
        result = {"level": level, "bundle": source.name, "segments": segs, "outside": dict(stats.get(-1, {})),
                  "campfires": fires, "spawns": spawns,
                  "script_classes": {k: len(v) for k, v in sorted(scripts.items(), key=lambda kv: -len(kv[1]))[:60]}}
        target.write_text(json.dumps(result, indent=1))
        log(level, " ".join(f"{e['biome']}{'' if e['present'] else '-'}" for e in segs))

if __name__ == "__main__":
    main()
