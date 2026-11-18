"""Android copies of PEAK's level bundles, made from the PC ones without Unity.

Since 3.0 the 208 daily levels ship as asset bundles (PEAK_Data/StreamingAssets/maps/levels<A>-<B>.assetbundle,
~2 GB each), loaded by MapBundleService. Each holds 16-32 scenes of ~600k objects plus the meshes, textures and
shaders they use. Re-importing them into Unity is out of reach (disk, hours per scene), and almost everything in
them is platform independent at the same Unity version. What is not, is rewritten here:
  - every serialized file's target platform: StandaloneWindows64 -> Android (the player refuses other targets);
  - MonoScript assembly names: the game's assemblies are renamed in the Quest build (scripts/rename_game_assemblies.py);
  - textures in formats the Quest GPU lacks (BC1-7): ASTC 6x6 with mips;
  - the LightVolume slices (baked volume lighting, a BC6H rgb and a BC4 alpha texture per depth slice): the alpha goes
    into the rgb slice, which becomes RGBA32 (still readable: gameplay samples it), and the alpha slice shrinks to
    1x1. The game's
    Decompress turned them into a Color[] of the whole grid on the CPU (the Quest ran out of memory); the Android
    override copies the slices into the 3D texture on the GPU (tools/PeakVR.Standalone/PlatformOverrides.cs).
Shaders stay as the game built them (their Vulkan programs run on the Quest); replacing them is stage 2 work.

Usage: <venv>/bin/python -I scripts/transcode_levels.py <in.assetbundle> <out.assetbundle> [--jobs N] [--no-textures]
"""

import argparse
import struct
import os
import sys
import time
from concurrent.futures import ProcessPoolExecutor
from pathlib import Path

import astc_encoder
import UnityPy
from PIL import Image
from UnityPy.enums import BuildTarget, TextureFormat as TF
from UnityPy.export import Texture2DConverter

ASSEMBLIES = {"Assembly-CSharp": "PEAK.Game", "Assembly-CSharp-firstpass": "PEAK.Game.FirstPass"}


def aligned_string(text: str) -> bytes:
    """A serialized string as Unity writes it: int32 length, bytes, zero padding to 4"""
    data = struct.pack("<i", len(text)) + text.encode()
    return data + bytes(-len(data) % 4)


# SerializeReference type names ([SerializeReference] fields: class, namespace, assembly)
MANAGED_REFERENCES = [(aligned_string(old), aligned_string(new)) for old, new in
                      sorted(ASSEMBLIES.items(), key=lambda item: -len(item[0]))]
# Formats Adreno 740 cannot sample; everything else in the bundles (RGB24, RGBA32, Alpha8...) stays
BLOCK_COMPRESSED = {TF.DXT1, TF.DXT5, TF.BC4, TF.BC5, TF.BC6H, TF.BC7, TF.DXT1Crunched, TF.DXT5Crunched}
# LightVolume slices: no mips, read back with GetPixels
UNCOMPRESSED = {TF.BC6H: TF.RGBA32, TF.BC4: TF.R8}
VERSION = (6000, 3, 15, 0)
# astcenc quality: 10 fast, 60 medium, 100 exhaustive (UnityPy's own choice, hours per bundle)
ASTC_QUALITY = int(os.environ.get("PEAKQUEST_ASTC_QUALITY", "10"))
_astc = {}


def compress_astc(img: Image.Image) -> bytes:
    """ASTC 6x6 of an RGBA image, rows bottom-up as Unity stores them"""
    if ASTC_QUALITY not in _astc:
        config = astc_encoder.ASTCConfig(astc_encoder.ASTCProfile.LDR, 6, 6, block_z=1, quality=ASTC_QUALITY,
                                         flags=astc_encoder.ASTCConfigFlags.USE_DECODE_UNORM8)
        _astc[ASTC_QUALITY] = astc_encoder.ASTCContext(config)
    flipped = img.transpose(Image.Transpose.FLIP_TOP_BOTTOM)
    image = astc_encoder.ASTCImage(astc_encoder.ASTCType.U8, img.width, img.height, 1, flipped.tobytes())
    return _astc[ASTC_QUALITY].compress(image, astc_encoder.ASTCSwizzle.from_str("RGBA"))


def encode(job: tuple) -> tuple:
    """(kind, compressed data, width, height, format, mip count, alpha slice data) -> (texture data, format, mip
    count); in a worker process"""
    kind, raw, width, height, source, mips, alpha = job
    if kind == "alpha":
        return bytes(1), TF.R8, 1
    img = Texture2DConverter.parse_image_data(raw, width, height, source, VERSION, BuildTarget.StandaloneWindows64)
    img = img.convert("RGBA")
    if kind == "rgb":
        a = Texture2DConverter.parse_image_data(alpha, width, height, TF.BC4, VERSION, BuildTarget.StandaloneWindows64)
        img.putalpha(a.convert("RGBA").getchannel("R"))
        return Texture2DConverter.image_to_texture2d(img, TF.RGBA32)[0], TF.RGBA32, 1
    if source in UNCOMPRESSED:
        data, fmt = Texture2DConverter.image_to_texture2d(img, UNCOMPRESSED[source])
        return data, fmt, 1
    fmt = TF.ASTC_RGB_6x6 if source == TF.DXT1 or img.getchannel("A").getextrema()[0] == 255 else TF.ASTC_RGBA_6x6
    data, count = b"", 0
    while True:
        data += compress_astc(img)
        count += 1
        if count >= mips or (img.width == 1 and img.height == 1):
            break
        img = img.resize((max(1, img.width // 2), max(1, img.height // 2)), Image.Resampling.BOX)
    return data, fmt, count


def light_volume_slices(files: dict) -> dict:
    """{(file name, rgb slice path id): alpha slice path id, (file name, alpha slice path id): None} of every LightVolume"""
    scripts = {(name, obj.path_id) for name, sf in files.items() for obj in sf.objects.values()
               if obj.type.name == "MonoScript" and obj.read().m_ClassName == "LightVolume"}
    slices = {}
    for name, sf in files.items():
        for obj in sf.objects.values():
            if obj.type.name != "MonoBehaviour":
                continue
            # m_GameObject (PPtr, 12 bytes), m_Enabled (4 with alignment), then m_Script: no need to parse 38k
            # MonoBehaviours a scene to find one
            file_id, path_id = struct.unpack_from("<iq", obj.get_raw_data(), 16)
            script_file = name if file_id == 0 else sf.externals[file_id - 1].path.rsplit("/", 1)[-1]
            if (script_file, path_id) not in scripts:
                continue
            data = obj.read_typetree()["lightMapData"]
            for rgb, alpha in zip(data["rgbMapSlices"], data["alphaChannelSlices"]):
                assert rgb["m_FileID"] == 0 and alpha["m_FileID"] == 0, "slices outside their scene"
                slices[(name, rgb["m_PathID"])] = alpha["m_PathID"]
                slices[(name, alpha["m_PathID"])] = None
    return slices


def batches(items: list, size: int):
    for i in range(0, len(items), size):
        yield items[i:i + size]


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("source", type=Path)
    parser.add_argument("target", type=Path)
    parser.add_argument("--jobs", type=int, default=os.cpu_count())
    parser.add_argument("--no-textures", action="store_true")
    args = parser.parse_args()

    start = time.time()
    env = UnityPy.load(str(args.source))
    files = [sf for bundle in env.files.values() for sf in bundle.files.values() if hasattr(sf, "objects")]
    named = {name: sf for bundle in env.files.values() for name, sf in bundle.files.items() if hasattr(sf, "objects")}
    slices = {} if args.no_textures else light_volume_slices(named)
    scripts = textures = references = left = ref_types = 0
    pending = []
    for name, sf in named.items():
        sf._m_target_platform = BuildTarget.Android.value
        sf.target_platform = BuildTarget.Android
        # The layouts of SerializeReference types, looked up by class, namespace and assembly
        for ref_type in sf.ref_types or []:
            if ref_type.m_AssemblyName in ASSEMBLIES:
                ref_type.m_AssemblyName = ASSEMBLIES[ref_type.m_AssemblyName]
                ref_types += 1
        for obj in sf.objects.values():
            if obj.type.name == "MonoScript":
                tree = obj.read_typetree()
                if tree["m_AssemblyName"] in ASSEMBLIES:
                    tree["m_AssemblyName"] = ASSEMBLIES[tree["m_AssemblyName"]]
                    obj.save_typetree(tree)
                    scripts += 1
            elif obj.type.name == "MonoBehaviour":
                raw = obj.get_raw_data()
                if b"Assembly-CSharp" in raw:
                    for old, new in MANAGED_REFERENCES:
                        references += raw.count(old)
                        raw = raw.replace(old, new)
                    left += raw.count(b"Assembly-CSharp")
                    obj.set_raw_data(raw)
            elif obj.type.name == "Texture2D" and not args.no_textures:
                tex = obj.read()
                if TF(tex.m_TextureFormat) in BLOCK_COMPRESSED and tex.m_Width:
                    key = (name, obj.path_id)
                    if key not in slices:
                        pending.append((tex, "texture", None))
                    elif slices[key] is None:
                        pending.append((tex, "alpha", None))
                    else:
                        pending.append((tex, "rgb", sf.objects[slices[key]].read()))
    print(f"{ref_types} reference type layouts and {references} managed reference assembly names renamed ({left} other mentions left)")
    print(f"{len(files)} serialized files, {scripts} scripts renamed, {len(slices) // 2} light volume slices, "
          f"{len(pending)} textures to convert "
          f"({time.time() - start:.0f} s)", flush=True)

    # In batches: decoded images of a whole bundle would not fit in memory
    with ProcessPoolExecutor(args.jobs) as pool:
        for batch in batches(pending, args.jobs * 8):
            jobs = [(kind, b"" if kind == "alpha" else bytes(tex.get_image_data()), tex.m_Width, tex.m_Height,
                     TF(tex.m_TextureFormat), max(1, tex.m_MipCount or 1), alpha and bytes(alpha.get_image_data()))
                    for tex, kind, alpha in batch]
            for (tex, kind, _), (data, fmt, mips) in zip(batch, pool.map(encode, jobs)):
                if kind == "alpha":
                    tex.m_Width = tex.m_Height = 1
                if kind == "alpha":
                    tex.m_IsReadable = False
                tex.image_data = data
                tex.m_CompleteImageSize = len(data)
                tex.m_TextureFormat = fmt
                tex.m_MipCount = mips
                tex.m_MipMap = mips > 1
                if tex.m_StreamData is not None:
                    tex.m_StreamData.path, tex.m_StreamData.offset, tex.m_StreamData.size = "", 0, 0
                tex.save()
                textures += 1
            print(f"  {textures}/{len(pending)} textures ({time.time() - start:.0f} s)", flush=True)

    args.target.parent.mkdir(parents=True, exist_ok=True)
    bundle = next(iter(env.files.values()))
    args.target.write_bytes(bundle.save(packer="lz4"))
    print(f"{args.target}: {args.target.stat().st_size / 2**30:.2f} GB, {textures} textures converted "
          f"({time.time() - start:.0f} s)")
    return 0


if __name__ == "__main__":
    sys.exit(main())
