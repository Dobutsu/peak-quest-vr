"""Far versions of the game's foliage meshes for the distance swap in QuestPerformance (E4).

Tropics draws about 9,600 ivy clumps (mesh Cube.006: 644 triangles, 638 vertices), all of them 175-450 m away, where
one covers some 25 pixels: 6.2 million triangles in the frustum. The far version keeps the clump's vertex buffer and
draws a meshoptimizer "sloppy" simplification of its index list (148 triangles, 117 vertices used, about 95% of the
silhouette seen along each axis).

    far_meshes.py <project>              write Assets/PeakQuest/Resources/PeakQuestFar/<name>.asset from the
                                         committed index lists (unity-tools/FarMeshes/<name>.txt); pure Python
    far_meshes.py <project> --generate   compute the index lists again (needs meshoptimizer and numpy)
"""
import argparse
import re
import struct
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
LISTS = ROOT / "unity-tools" / "FarMeshes"
# (far mesh name, source asset in the export, its vertex count, triangles kept)
# None for the triangles kept: the export's mesh as it is, under the far name (the game's own LOD of a mesh the
# level generator places without its LOD group)
MESHES = [("IvyClumpFar", "Assets/Mesh/Cube.006_0.asset", 638, 0.25),
          ("BushIvyLod2", "Assets/Mesh/Plane.003_LOD2.asset", 436, None),
          ("BushIvyLod3", "Assets/Mesh/Plane.003_LOD3.asset", 277, None),
          ("SpikesThin4", "Assets/Mesh/Spikes_0.asset", 22225, "spikes:4"),
          ("SpikesThin8", "Assets/Mesh/Spikes_0.asset", 22225, "spikes:8")]


def source(project: Path, path: str, vertices: int) -> str:
    text = (project / path).read_text()
    n = int(re.search(r"m_VertexCount: (\d+)", text)[1])
    if n != vertices or text.count("m_IndexBuffer:") != 1 or "m_IndexFormat: 0" not in text:
        raise SystemExit(f"{path}: {n} vertices, expected {vertices} with one 16-bit index buffer")
    return text


def generate_spikes(project: Path, name: str, path: str, vertices: int, every: int) -> None:
    text = source(project, path, vertices)
    ib_hex = re.search(r"m_IndexBuffer: ([0-9a-f]*)", text)[1]
    ib = bytes.fromhex(ib_hex)
    indices = struct.unpack(f"<{len(ib) // 2}H", ib)

    parent = list(range(vertices))

    def find(i: int) -> int:
        path_nodes = []
        while parent[i] != i:
            path_nodes.append(i)
            i = parent[i]
        for node in path_nodes:
            parent[node] = i
        return i

    def union(i: int, j: int) -> None:
        ri, rj = find(i), find(j)
        if ri != rj:
            parent[ri] = rj

    for i in range(0, len(indices), 3):
        union(indices[i], indices[i + 1])
        union(indices[i + 1], indices[i + 2])

    components = set(find(indices[i]) for i in range(0, len(indices), 3))
    if len(components) < 4000:
        vb = bytes.fromhex(re.search(r"_typelessdata: ([0-9a-f]*)", text)[1])
        stride = len(vb) // vertices
        pos_map = {}
        for i in range(vertices):
            pos = struct.unpack_from("<3f", vb, i * stride)
            key = (round(pos[0], 4), round(pos[1], 4), round(pos[2], 4))
            if key in pos_map:
                union(i, pos_map[key])
            else:
                pos_map[key] = i

    comp_order = []
    comp_tris = {}
    seen = set()
    for i in range(0, len(indices), 3):
        tri = (indices[i], indices[i + 1], indices[i + 2])
        root = find(tri[0])
        if root not in seen:
            seen.add(root)
            comp_order.append(root)
            comp_tris[root] = []
        comp_tris[root].extend(tri)

    out = []
    for root in comp_order[::every]:
        out.extend(comp_tris[root])

    LISTS.mkdir(parents=True, exist_ok=True)
    (LISTS / f"{name}.txt").write_text(" ".join(map(str, out)) + "\n", newline="\n")
    print(f"{name}: {len(indices) // 3} -> {len(out) // 3} triangles")


def generate(project: Path) -> None:
    for name, path, vertices, keep in MESHES:
        if keep is None:
            continue
        if isinstance(keep, str) and keep.startswith("spikes:"):
            every = int(keep.split(":")[1])
            generate_spikes(project, name, path, vertices, every)
            continue
        import numpy as np
        import meshoptimizer as mo
        text = source(project, path, vertices)
        vb = bytes.fromhex(re.search(r"_typelessdata: ([0-9a-f]*)", text)[1])
        stride = len(vb) // vertices
        positions = np.array([struct.unpack_from("<3f", vb, i * stride) for i in range(vertices)], np.float32)
        ib = bytes.fromhex(re.search(r"m_IndexBuffer: ([0-9a-f]*)", text)[1])
        indices = np.frombuffer(ib, np.uint16).astype(np.uint32)
        out = np.zeros(len(indices), np.uint32)
        count = mo.simplify_sloppy(out, indices, positions, target_index_count=int(len(indices) * keep), target_error=0.5)
        LISTS.mkdir(parents=True, exist_ok=True)
        (LISTS / f"{name}.txt").write_text(" ".join(map(str, out[:count].tolist())) + "\n", newline="\n")
        print(f"{name}: {len(indices) // 3} -> {count // 3} triangles")


def write(project: Path) -> None:
    out_dir = project / "Assets" / "PeakQuest" / "Resources" / "PeakQuestFar"
    out_dir.mkdir(parents=True, exist_ok=True)
    for name, path, vertices, keep in MESHES:
        text = source(project, path, vertices)
        if keep is None:
            text = re.sub(r"m_Name: .*", f"m_Name: {name}", text, count=1)
            (out_dir / f"{name}.asset").write_text(text, newline="\n")
            print(f"{name}: {path} as it is -> {out_dir / (name + '.asset')}")
            continue
        indices = [int(x) for x in (LISTS / f"{name}.txt").read_text().split()]
        if len(indices) % 3 or max(indices) >= vertices:
            raise SystemExit(f"{name}: bad index list")
        ib = struct.pack(f"<{len(indices)}H", *indices).hex()
        text = re.sub(r"m_IndexBuffer: [0-9a-f]*", f"m_IndexBuffer: {ib}", text)
        text = re.sub(r"(m_SubMeshes:\s*\n\s*- serializedVersion: \d+\s*\n\s*firstByte: 0\s*\n\s*indexCount: )\d+",
                      lambda m: m[1] + str(len(indices)), text)
        if f"indexCount: {len(indices)}" not in text:
            raise SystemExit(f"{name}: submesh index count not replaced")
        text = re.sub(r"m_Name: .*", f"m_Name: {name}", text, count=1)
        (out_dir / f"{name}.asset").write_text(text, newline="\n")
        print(f"{name}: {len(indices) // 3} triangles -> {out_dir / (name + '.asset')}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("project", type=Path)
    parser.add_argument("--generate", action="store_true")
    args = parser.parse_args()
    if args.generate:
        generate(args.project)
    write(args.project)
