// SMOL-V -> SPIR-V for the Vulkan programs in the game's shaders (scripts/shader_spirv.py).
//   smolv-decode <in.smolv> <out.spv>
// Unity packs a program's stages back to back without their encoded length, so the input may run past the end of
// the module; the decoder (patched by build.sh) stops once the size announced in the header has been written.
#include <cstdio>
#include <vector>
#include "smolv.h"

int main(int argc, char** argv)
{
    if (argc != 3)
    {
        std::fprintf(stderr, "usage: smolv-decode <in.smolv> <out.spv>\n");
        return 2;
    }

    std::FILE* in = std::fopen(argv[1], "rb");
    if (!in)
        return 1;
    std::vector<unsigned char> data;
    unsigned char chunk[65536];
    size_t n;
    while ((n = std::fread(chunk, 1, sizeof chunk, in)) > 0)
        data.insert(data.end(), chunk, chunk + n);
    std::fclose(in);

    const size_t size = smolv::GetDecodedBufferSize(data.data(), data.size());
    if (size == 0)
    {
        std::fprintf(stderr, "not SMOL-V\n");
        return 1;
    }

    std::vector<unsigned char> spirv(size);
    if (!smolv::Decode(data.data(), data.size(), spirv.data(), size))
    {
        std::fprintf(stderr, "decode failed\n");
        return 1;
    }

    std::FILE* out = std::fopen(argv[2], "wb");
    if (!out)
        return 1;
    std::fwrite(spirv.data(), 1, size, out);
    std::fclose(out);
    return 0;
}
