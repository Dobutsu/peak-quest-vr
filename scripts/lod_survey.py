#!/usr/bin/env python3
"""The LOD groups of one level in a PC level bundle, by the shader of their LOD0: how many groups, the LODs' transition
heights (screenRelativeHeight) and their triangles. What scripts/transcode_levels.py could rewrite for the Quest
(heights, mesh references) while it converts the bundle. About 100 s to load a 2 GB bundle.

    work/tools/venv/bin/python -I scripts/lod_survey.py work/game/PEAK_Data/StreamingAssets/maps/levels64-95.assetbundle Level_91
"""
import sys, time, collections
import UnityPy
t0 = time.time()
env = UnityPy.load(sys.argv[1])
want = sys.argv[2]
bundle = next(iter(env.files.values()))
names = list(bundle.files.keys())
print(len(names), "files", f"{time.time()-t0:.0f}s", flush=True)
target = None
for name, sf in bundle.files.items():
    if name.lower() == ("buildplayer-" + want).lower() and hasattr(sf, "objects"):
        target = (name, sf)
print([n for n in names if want.lower() in n.lower()], flush=True)
print("scene file:", target and target[0], flush=True)
name, sf = target
by_type = collections.Counter(o.type.name for o in sf.objects.values())
print(by_type.most_common(12), flush=True)
def deref(pptr):
    try:
        return pptr.deref() if pptr.path_id else None
    except Exception:
        return None
mesh_tris = {}
def tris(mesh_pptr):
    o = deref(mesh_pptr)
    if o is None: return 0
    key = (o.assets_file.name, o.path_id)
    if key not in mesh_tris:
        m = o.read_typetree()
        mesh_tris[key] = (sum(s["indexCount"] for s in m["m_SubMeshes"]) // 3, m["m_Name"])
    return mesh_tris[key][0]
shader_name = {}
def shader_of(mat_pptr):
    o = deref(mat_pptr)
    if o is None: return "?"
    key = (o.assets_file.name, o.path_id)
    if key not in shader_name:
        m = o.read_typetree()
        s = deref_tree(o, m["m_Shader"])
        shader_name[key] = s
    return shader_name[key]
def deref_tree(owner, p):
    if not p["m_PathID"]: return "?"
    af = owner.assets_file
    if p["m_FileID"]:
        ext = af.externals[p["m_FileID"] - 1]
        af = env.cabs.get(ext.path.split("/")[-1].lower()) or next((f for n, f in bundle.files.items() if n.lower() == ext.path.split("/")[-1].lower()), None)
    o = af.objects[p["m_PathID"]]
    t = o.read_typetree()
    return t.get("m_ParsedForm", {}).get("m_Name") or t.get("m_Name")
groups = collections.defaultdict(list)
n = 0
for o in sf.objects.values():
    if o.type.name != "LODGroup": continue
    g = o.read()
    lods = []
    shader = "?"
    for i, lod in enumerate(g.m_LODs):
        tr = 0
        for r in lod.renderers:
            ro = deref(r.renderer)
            if ro is None: continue
            rr = ro.read()
            go = rr.m_GameObject.deref().read()
            mf = None
            for c in go.m_Component:
                co = c.component.deref()
                if co.type.name == "MeshFilter":
                    mf = co.read()
            if mf is not None:
                tr += tris(mf.m_Mesh)
            if i == 0 and shader == "?" and rr.m_Materials:
                shader = shader_of(rr.m_Materials[0])
        lods.append((round(lod.screenRelativeHeight, 4), tr))
    groups[shader].append((g.m_Size, lods))
    n += 1
    if n % 2000 == 0: print(n, f"{time.time()-t0:.0f}s", flush=True)
print(n, "LOD groups", f"{time.time()-t0:.0f}s")
for shader, gs in sorted(groups.items(), key=lambda kv: -sum(l[0][1] for _, l in kv[1] if l)):
    total0 = sum(l[0][1] for _, l in gs if l)
    shapes = collections.Counter(tuple(h for h, _ in l) for _, l in gs)
    print(f"\n{shader}: {len(gs)} groups, LOD0 triangles {total0/1000:.0f}k")
    for shape, c in shapes.most_common(4):
        ex = next(l for _, l in gs if tuple(h for h, _ in l) == shape)
        print(f"   {c} x heights {shape}  e.g. tris {[t for _, t in ex]}")
