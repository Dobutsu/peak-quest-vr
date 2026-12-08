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

Memory: the bundle is converted one serialized file (scene) at a time. Only that file's blocks are unpacked, and its
copy is serialized and compressed straight into the output, so the peak is about the largest file (a scene's
sharedAssets, ~1 GB) and its objects, not the whole bundle: UnityPy holds every file of it (~5.5 GB unpacked, ~20 M
objects) and builds the output in memory several times over (40+ GB on the Mac, MemoryError on an 8 GB PC). The output
is byte for byte what UnityPy's BundleFile.save(packer="lz4") makes. Out of memory, the script exits with
OUT_OF_MEMORY (3), which the builder explains.

Usage: <venv>/bin/python -I scripts/transcode_levels.py <in.assetbundle> <out.assetbundle> [--jobs N] [--no-textures]
"""

import argparse
import bisect
import io
import ntpath
import struct
import os
import sys
import time
from concurrent.futures import ProcessPoolExecutor
from concurrent.futures.process import BrokenProcessPool
from pathlib import Path

import astc_encoder
import UnityPy
from PIL import Image
from UnityPy.enums import ArchiveFlags, BuildTarget, CompressionFlags, FileType, TextureFormat as TF
from UnityPy.export import Texture2DConverter
from UnityPy.files import SerializedFile
from UnityPy.helpers import CompressionHelper, ImportHelper
from UnityPy.helpers.UnityVersion import UnityVersion
from UnityPy.streams import EndianBinaryReader, EndianBinaryWriter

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
# Exit code when memory ran out (LevelsStep.OutOfMemoryExitCode in the builder)
OUT_OF_MEMORY = 3
# Files of a bundle UnityPy does not parse as serialized files (ImportHelper.parse_file)
NOT_SERIALIZED = (".resS", ".resource", ".config", ".xml", ".dat")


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


class SourceBundle:
    """A UnityFS bundle read one file at a time: a file's blocks are unpacked when it is read"""

    def __init__(self, path: Path):
        self.stream = open(path, "rb")
        reader = EndianBinaryReader(self.stream)
        self.signature = reader.read_string_to_null()
        self.version = reader.read_u_int()
        self.version_player = reader.read_string_to_null()
        self.version_engine = reader.read_string_to_null()
        reader.read_long()  # file size
        info_size, info_unpacked, flags = reader.read_u_int(), reader.read_u_int(), reader.read_u_int()
        # Older versions have other flag meanings (ArchiveFlagsOld); encryption is not handled
        if self.signature != "UnityFS" or UnityVersion.from_str(self.version_engine) < (2022, 1, 1):
            raise ValueError(f"not a Unity 6 UnityFS bundle: {self.signature} {self.version_engine}")
        flags = ArchiveFlags(flags)
        if flags & ArchiveFlags.UsesAssetBundleEncryption:
            raise ValueError("encrypted bundle")
        self.block_alignment = self.version >= 7
        if self.block_alignment:
            reader.align_stream(16)
        start = reader.Position
        if flags & ArchiveFlags.BlocksInfoAtTheEnd:
            reader.Position = reader.Length - info_size
            info_bytes = reader.read_bytes(info_size)
            reader.Position = start
        else:
            info_bytes = reader.read_bytes(info_size)
        info = EndianBinaryReader(unpack(info_bytes, info_unpacked, flags))
        info.read_bytes(16)  # uncompressed data hash
        blocks = [(info.read_u_int(), info.read_u_int(), info.read_u_short()) for _ in range(info.read_int())]
        # (offset, size, flags, path) of each file in the unpacked data
        self.nodes = [(info.read_long(), info.read_long(), info.read_u_int(), info.read_string_to_null())
                      for _ in range(info.read_int())]
        if flags & ArchiveFlags.BlockInfoNeedPaddingAtStart:
            reader.align_stream(16)
        # (unpacked offset, packed position in the file, unpacked size, packed size, flags) of each block
        self.blocks, unpacked, packed = [], 0, reader.Position
        for unpacked_size, packed_size, block_flags in blocks:
            self.blocks.append((unpacked, packed, unpacked_size, packed_size, block_flags))
            unpacked += unpacked_size
            packed += packed_size
        self.starts = [block[0] for block in self.blocks]

    def read(self, offset: int, size: int) -> bytearray:
        """size bytes of the unpacked data from offset"""
        out, done = bytearray(size), 0
        i = bisect.bisect_right(self.starts, offset) - 1
        while done < size:
            start, position, unpacked_size, packed_size, flags = self.blocks[i]
            self.stream.seek(position)
            data = unpack(self.stream.read(packed_size), unpacked_size, flags)
            skip = offset + done - start
            take = min(unpacked_size - skip, size - done)
            out[done:done + take] = memoryview(data)[skip:skip + take]
            done += take
            i += 1
        return out

    def files(self):
        """(path, flags, data, serialized file or None) of each file, in the bundle's order"""
        for offset, size, flags, path in self.nodes:
            data = self.read(offset, size)
            reader = EndianBinaryReader(data, offset=offset)
            sf = None
            if not path.endswith(NOT_SERIALIZED) and ImportHelper.check_file_type(reader)[0] == FileType.AssetsFile:
                reader.Position = 0
                sf = SerializedFile(reader, ENV, name=path)
            yield path, flags, data, sf
            del data, reader, sf  # before the next file is read: one file in memory at a time


def unpack(data: bytes, size: int, flags: int) -> bytes:
    return CompressionHelper.DECOMPRESSION_MAP[CompressionFlags(flags & ArchiveFlags.CompressionTypeMask)](data, size)


# Parent of the serialized files: they look up resource files (streamed texture data) through it
ENV = UnityPy.Environment()


class Counter(io.RawIOBase):
    """A stream that only counts what is written to it"""

    def __init__(self):
        self.size = 0

    def writable(self):
        return True

    def write(self, data):
        self.size += len(data)
        return len(data)

    def tell(self):
        return self.size

    def seek(self, offset, whence=0):
        assert (offset, whence) in ((self.size, 0), (0, 2)), "Counter only appends"
        return self.size


def serialized_file_chunks(sf: SerializedFile):
    """SerializedFile.save() of UnityPy 1.25 (format 22+) as a series of byte strings: the metadata first, then each
    object's data from where it is, instead of the whole file joined in memory three times"""
    header = sf.header
    assert header.version >= 22, f"serialized file format {header.version}"
    meta = EndianBinaryWriter(endian=header.endian)
    data = EndianBinaryWriter(Counter(), endian=header.endian)
    meta.write_string_to_null(sf.unity_version)
    meta.write_int(sf._m_target_platform)
    meta.write_boolean(sf._enable_type_tree)
    meta.write_int(len(sf.types))
    for typ in sf.types:
        typ.write(sf, meta, False)
    objects = sorted(sf.objects.values(), key=lambda x: x.path_id)
    meta.write_int(len(objects))
    for obj in objects:
        obj.write(header, meta, data)  # the object table, with each object's offset in the data
        data.align_stream(8)
    meta.write_int(len(sf.script_types))
    for script_type in sf.script_types:
        script_type.write(header, meta)
    meta.write_int(len(sf.externals))
    for external in sf.externals:
        external.write(header, meta)
    meta.write_int(len(sf.ref_types))
    for ref_type in sf.ref_types:
        ref_type.write(sf, meta, True)
    meta.write_string_to_null(sf.userInformation)

    metadata_size, data_size = meta.Length, data.stream.size
    data_offset = 16 + 4 + 28 + metadata_size
    data_offset += (16 - data_offset % 16) % 16
    head = EndianBinaryWriter()
    for value in (0, 0, header.version, 0):
        head.write_u_int(value)
    head.write_boolean(header.endian == ">")
    head.write_bytes(header.reserved)
    head.write_u_int(metadata_size)
    head.write_long(data_offset + data_size)
    head.write_long(data_offset)
    head.write_long(sf.unknown)
    head.write_bytes(meta.bytes)
    head.align_stream(16)
    yield head.bytes
    position = 0
    for obj in objects:
        chunk = obj.data if obj.data is not None else obj.reader.view[obj.byte_start:obj.byte_start + obj.byte_size]
        yield chunk
        position += len(chunk)
        if position % 8:
            yield bytes(8 - position % 8)
            position += 8 - position % 8
    assert position == data_size


class BundleWriter:
    """BundleFile.save(packer="lz4") of UnityPy 1.25 (UnityFS, LZ4 blocks of 128 KB running across file boundaries,
    block info at the end) written to the file as the files come"""
    DATA_FLAGS, BLOCK_FLAGS = 0xC2, 2  # what save(packer="lz4") passes to save_fs

    def __init__(self, source: SourceBundle, target: Path):
        self.compress = CompressionHelper.COMPRESSION_MAP[self.BLOCK_FLAGS & 0x3F]
        self.chunk_size = CompressionHelper.COMPRESSION_CHUNK_SIZE_MAP[self.BLOCK_FLAGS & 0x3F]
        self.target, self.partial = target, target.with_name(target.name + ".part")
        self.blocks, self.files, self.pending = [], [], bytearray()
        head = EndianBinaryWriter()
        head.write_string_to_null(source.signature)
        head.write_u_int(source.version)
        head.write_string_to_null(source.version_player)
        head.write_string_to_null(source.version_engine)
        self.header_at = head.Position
        head.write_long(0)  # file size, packed and unpacked block info size: filled in at the end
        head.write_u_int(0)
        head.write_u_int(0)
        head.write_u_int(self.DATA_FLAGS)
        if source.block_alignment:
            head.align_stream(16)
        self.out = open(self.partial, "wb")
        self.out.write(head.bytes)

    def add(self, name: str, flags: int, chunks):
        size = 0
        for chunk in chunks:
            view = memoryview(chunk).cast("B")
            size += len(view)
            p = 0
            if self.pending:
                p = min(self.chunk_size - len(self.pending), len(view))
                self.pending += view[:p]
                if len(self.pending) == self.chunk_size:
                    self._block(bytes(self.pending))
                    self.pending = bytearray()
            while len(view) - p >= self.chunk_size:
                self._block(view[p:p + self.chunk_size])
                p += self.chunk_size
            self.pending += view[p:]
        self.files.append((name, flags, size))

    def _block(self, data):
        packed = self.compress(data)
        if len(packed) > len(data):  # stored as is, as CompressionHelper.chunk_based_compress does
            self.out.write(data)
            self.blocks.append((len(data), len(data), self.BLOCK_FLAGS ^ (self.BLOCK_FLAGS & 0x3F)))
        else:
            self.out.write(packed)
            self.blocks.append((len(data), len(packed), self.BLOCK_FLAGS))

    def close(self):
        if self.pending:
            self._block(bytes(self.pending))
            self.pending = bytearray()
        info = EndianBinaryWriter(b"\x00" * 0x10)  # uncompressed data hash
        info.write_int(len(self.blocks))
        for unpacked, packed, flags in self.blocks:
            info.write_u_int(unpacked)
            info.write_u_int(packed)
            info.write_u_short(flags)
        info.write_int(len(self.files))
        offset = 0
        for name, flags, size in self.files:
            info.write_long(offset)
            info.write_long(size)
            offset += size
            info.write_u_int(flags)
            info.write_string_to_null(name)
        unpacked = info.bytes
        packed = CompressionHelper.COMPRESSION_MAP[self.DATA_FLAGS & 0x3F](unpacked)
        self.out.write(packed)
        end = self.out.tell()
        self.out.seek(self.header_at)
        self.out.write(struct.pack(">qIII", end, len(packed), len(unpacked), self.DATA_FLAGS))
        self.out.close()
        os.replace(self.partial, self.target)


def light_volume_scripts(name: str, sf: SerializedFile) -> set:
    """(file name, path id) of the LightVolume MonoScripts in a serialized file"""
    return {(name, obj.path_id) for obj in sf.objects.values()
            if obj.type.name == "MonoScript" and obj.read().m_ClassName == "LightVolume"}


def light_volume_slices(name: str, sf: SerializedFile, scripts: set) -> dict:
    """{rgb slice path id: alpha slice path id, alpha slice path id: None} of every LightVolume in a serialized file"""
    slices = {}
    for obj in sf.objects.values():
        if obj.type.name != "MonoBehaviour":
            continue
        # m_GameObject (PPtr, 12 bytes), m_Enabled (4 with alignment), then m_Script: no need to parse 38k
        # MonoBehaviours a scene to find one
        file_id, path_id = struct.unpack_from("<iq", obj.reader.view, obj.byte_start + 16)
        script_file = name if file_id == 0 else sf.externals[file_id - 1].path.rsplit("/", 1)[-1]
        if (script_file, path_id) not in scripts:
            continue
        data = obj.read_typetree()["lightMapData"]
        for rgb, alpha in zip(data["rgbMapSlices"], data["alphaChannelSlices"]):
            assert rgb["m_FileID"] == 0 and alpha["m_FileID"] == 0, "slices outside their scene"
            slices[rgb["m_PathID"]] = alpha["m_PathID"]
            slices[alpha["m_PathID"]] = None
    return slices


def converted(obj) -> bool:
    """Whether a Texture2D is in a format the Quest cannot sample"""
    tex = obj.read()
    return TF(tex.m_TextureFormat) in BLOCK_COMPRESSED and bool(tex.m_Width)


def image_data(source: SourceBundle, tex) -> bytes:
    """A texture's data; streamed data comes from the bundle's resource file, read once"""
    stream = tex.m_StreamData
    if not tex.image_data and stream is not None and stream.path:
        name = ntpath.basename(stream.path)
        if ENV.get_cab(name) is None:
            node = next(n for n in source.nodes if n[3] == name)
            ENV.register_cab(name, EndianBinaryReader(source.read(node[0], node[1])))
    return bytes(tex.get_image_data())


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("source", type=Path)
    parser.add_argument("target", type=Path)
    parser.add_argument("--jobs", type=int, default=os.cpu_count())
    parser.add_argument("--no-textures", action="store_true")
    args = parser.parse_args()

    start = time.time()
    source = SourceBundle(args.source)
    # First pass: the LightVolume scripts (any file of the bundle may hold them) and the number of textures
    scripts, total = set(), 0
    if not args.no_textures:
        for name, _, data, sf in source.files():
            if sf is not None:
                scripts |= light_volume_scripts(name, sf)
                total += sum(1 for obj in sf.objects.values() if obj.type.name == "Texture2D" and converted(obj))
            del data, sf
    print(f"{len(source.nodes)} files, {total} textures to convert ({time.time() - start:.0f} s)", flush=True)

    args.target.parent.mkdir(parents=True, exist_ok=True)
    out = BundleWriter(source, args.target)
    script_count = textures = references = left = ref_types = slice_count = 0
    batch_size = args.jobs * 8
    with ProcessPoolExecutor(args.jobs) as pool:
        for name, flags, data, sf in source.files():
            if sf is None:
                out.add(name, flags, [data])
                del data
                continue
            sf._m_target_platform = BuildTarget.Android.value
            sf.target_platform = BuildTarget.Android
            # The layouts of SerializeReference types, looked up by class, namespace and assembly
            for ref_type in sf.ref_types or []:
                if ref_type.m_AssemblyName in ASSEMBLIES:
                    ref_type.m_AssemblyName = ASSEMBLIES[ref_type.m_AssemblyName]
                    ref_types += 1
            slices = {} if args.no_textures else light_volume_slices(name, sf, scripts)
            slice_count += len(slices) // 2
            pending = []
            for obj in sf.objects.values():
                if obj.type.name == "MonoScript":
                    tree = obj.read_typetree()
                    if tree["m_AssemblyName"] in ASSEMBLIES:
                        tree["m_AssemblyName"] = ASSEMBLIES[tree["m_AssemblyName"]]
                        obj.save_typetree(tree)
                        script_count += 1
                elif obj.type.name == "MonoBehaviour":
                    raw = obj.get_raw_data()
                    if b"Assembly-CSharp" in raw:
                        for old, new in MANAGED_REFERENCES:
                            references += raw.count(old)
                            raw = raw.replace(old, new)
                        left += raw.count(b"Assembly-CSharp")
                        obj.set_raw_data(raw)
                elif obj.type.name == "Texture2D" and not args.no_textures and converted(obj):
                    if obj.path_id not in slices:
                        pending.append((obj, "texture", None))
                    elif slices[obj.path_id] is None:
                        pending.append((obj, "alpha", None))
                    else:
                        pending.append((obj, "rgb", sf.objects[slices[obj.path_id]]))

            # In batches: decoded images of a whole file would not fit in memory. A texture is read when its batch
            # comes, and let go once serialized (its object keeps the serialized copy until the file is written)
            for i in range(0, len(pending), batch_size):
                batch = [(obj.read(), kind, alpha and alpha.read()) for obj, kind, alpha in pending[i:i + batch_size]]
                jobs = [(kind, b"" if kind == "alpha" else image_data(source, tex), tex.m_Width, tex.m_Height,
                         TF(tex.m_TextureFormat), max(1, tex.m_MipCount or 1), alpha and image_data(source, alpha))
                        for tex, kind, alpha in batch]
                results = list(pool.map(encode, jobs))
                del jobs
                for (tex, kind, _), (data_, fmt, mips) in zip(batch, results):
                    if kind == "alpha":
                        tex.m_Width = tex.m_Height = 1
                    if kind == "alpha":
                        tex.m_IsReadable = False
                    tex.image_data = data_
                    tex.m_CompleteImageSize = len(data_)
                    tex.m_TextureFormat = fmt
                    tex.m_MipCount = mips
                    tex.m_MipMap = mips > 1
                    if tex.m_StreamData is not None:
                        tex.m_StreamData.path, tex.m_StreamData.offset, tex.m_StreamData.size = "", 0, 0
                    tex.save()
                    textures += 1
                del batch, results
                print(f"  {textures}/{total} textures ({time.time() - start:.0f} s)", flush=True)
            del pending
            out.add(name, flags, serialized_file_chunks(sf))
            del data, sf
        out.close()
    print(f"{ref_types} reference type layouts and {references} managed reference assembly names renamed ({left} other mentions left)")
    print(f"{script_count} scripts renamed, {slice_count} light volume slices")
    print(f"{args.target}: {args.target.stat().st_size / 2**30:.2f} GB, {textures} textures converted "
          f"({time.time() - start:.0f} s)")
    return 0


if __name__ == "__main__":
    try:
        sys.exit(main())
    except (MemoryError, BrokenProcessPool) as e:
        # A worker that runs out of memory may also just die (BrokenProcessPool)
        print(f"OUT OF MEMORY ({type(e).__name__}{f': {e}' if str(e) else ''}). Converting a level bundle needs about 4 GB of free memory: "
              f"close other programs, or let Windows manage the page file size (System > About > Advanced system "
              f"settings > Performance > Virtual memory) on a disk with 10+ GB free", file=sys.stderr, flush=True)
        sys.exit(OUT_OF_MEMORY)
