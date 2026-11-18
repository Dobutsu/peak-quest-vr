#!/usr/bin/env bash
# Builds smolv-decode from aras-p/smol-v (public domain / MIT, cloned into work/downloads) with one change: the
# decode loop also stops when the output is full.
#   tools/SmolvDecode/build.sh   -> work/shadertools/smolv-decode
set -euo pipefail

root="$(cd "$(dirname "$0")/../.." && pwd)"
src="$root/work/downloads/smol-v"
out="$root/work/shadertools"
[ -d "$src" ] || git clone -q --depth 1 https://github.com/aras-p/smol-v.git "$src"
mkdir -p "$out"
# Only the first loop after smolv::Decode starts (other functions have the same line)
awk '/^bool smolv::Decode\(/ { inside = 1 }
     inside && $0 == "\twhile (bytes < bytesEnd)" { print "\twhile (bytes < bytesEnd && outSpirv < outSpirvEnd)"; inside = 0; next }
     { print }' "$src/source/smolv.cpp" > "$out/smolv-patched.cpp"
grep -q 'outSpirv < outSpirvEnd)' "$out/smolv-patched.cpp" || { echo "smolv.cpp changed: decode loop not patched" >&2; exit 1; }
clang++ -std=c++14 -O2 -I"$src/source" "$root/tools/SmolvDecode/main.cpp" "$out/smolv-patched.cpp" -o "$out/smolv-decode"
echo "built $out/smolv-decode"
