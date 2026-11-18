#!/usr/bin/env bash
# The shader tools scripts/port_shader.py runs, for the players' builder: smolv-decode (aras-p/smol-v, MIT, with
# tools/SmolvDecode's one-line change) and spirv-cross (KhronosGroup/SPIRV-Cross, Apache-2.0), at the commits below,
# for Apple Silicon Macs (clang) and 64-bit Windows (mingw-w64: brew install mingw-w64, statically linked).
#   tools/ShaderTools/build.sh   -> work/shadertools/{osx-arm64,win-x64}/   (scripts/make-kit.sh puts them in the kit)
# Our own builds use work/shadertools/ itself (tools/SmolvDecode/build.sh and docs/feasibility.md).
set -euo pipefail

root="$(cd "$(dirname "$0")/../.." && pwd)"
downloads="$root/work/downloads"
out="$root/work/shadertools"
smolv_commit=55000efe742f56d8b51223b9ea7775a8f0501881
spirv_commit=300681bbcb8365a8d1eacdacdbdd0249bbf1d6b1

fetch() {  # <repo url> <dir> <commit>
    [ -d "$2/.git" ] || git clone -q "$1" "$2"
    git -C "$2" cat-file -e "$3^{commit}" 2>/dev/null || git -C "$2" fetch -q origin
    git -C "$2" -c advice.detachedHead=false checkout -q "$3"
}
fetch https://github.com/aras-p/smol-v.git "$downloads/smol-v" "$smolv_commit"
fetch https://github.com/KhronosGroup/SPIRV-Cross.git "$downloads/SPIRV-Cross" "$spirv_commit"

# smol-v's decode loop also stops when the output is full (tools/SmolvDecode/build.sh)
smolv="$out/smolv-patched.cpp"
mkdir -p "$out"
awk '/^bool smolv::Decode\(/ { inside = 1 }
     inside && $0 == "\twhile (bytes < bytesEnd)" { print "\twhile (bytes < bytesEnd && outSpirv < outSpirvEnd)"; inside = 0; next }
     { print }' "$downloads/smol-v/source/smolv.cpp" > "$smolv"
grep -q 'outSpirv < outSpirvEnd)' "$smolv" || { echo "smolv.cpp changed: decode loop not patched" >&2; exit 1; }

spirv="$downloads/SPIRV-Cross"
spirv_sources=("$spirv"/spirv_{cfg,cpp,cross,cross_c,cross_parsed_ir,cross_util,glsl,hlsl,msl,parser,reflect}.cpp "$spirv/main.cpp")
build() {  # <rid> <c++ compiler> <exe suffix> <extra flags...>
    local rid="$1" cxx="$2" exe="$3"; shift 3
    # No path of this Mac in the binaries (assertions name their source files)
    set -- "$@" -ffile-prefix-map="$root/"= -ffile-prefix-map="$downloads/"=
    mkdir -p "$out/$rid"
    "$cxx" -std=c++14 -O2 -I"$downloads/smol-v/source" "$root/tools/SmolvDecode/main.cpp" "$smolv" \
        -o "$out/$rid/smolv-decode$exe" "$@"
    "$cxx" -std=c++11 -O2 -DSPIRV_CROSS_C_API_GLSL -DSPIRV_CROSS_C_API_HLSL -DSPIRV_CROSS_C_API_MSL \
        -DSPIRV_CROSS_C_API_CPP -DSPIRV_CROSS_C_API_REFLECT -I"$spirv" "${spirv_sources[@]}" \
        -o "$out/$rid/spirv-cross$exe" "$@"
    echo "built $out/$rid"
}
build osx-arm64 clang++ "" -arch arm64 -mmacosx-version-min=12.0
build win-x64 x86_64-w64-mingw32-g++ .exe -static -static-libgcc -static-libstdc++ -s
