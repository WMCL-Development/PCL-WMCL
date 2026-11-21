#!/usr/bin/env bash
# Build WMCL's original libawt_xawt.so stub for Android arm64.
#
# We do not copy or ship the Pojav/FCL/Amethyst prebuilt binary.  The source
# next to this script only implements the JNI entry points that java.desktop
# looks up when AWT initializes on a headless Android host.
set -euo pipefail

repo=$(cd -- "$(dirname -- "$0")/.." && pwd -P)
out=$repo/PCL.Launcher.Android/NativeLibs/arm64-v8a
ndk=${ANDROID_NDK:-}
cc_override=${CC_OVERRIDE:-}

while (( $# )); do
    case "$1" in
        --out) out=$2; shift 2 ;;
        --ndk) ndk=$2; shift 2 ;;
        --cc) cc_override=$2; shift 2 ;;
        *) echo "Usage: $0 [--out DIR] [--ndk NDK_DIR] [--cc CC]" >&2; exit 2 ;;
    esac
done

if [[ -z "$ndk" ]]; then
    # Local development setup used by the existing Android build.
    ndk=$(find "${ANDROID_SDK_ROOT:-/root/android-sdk}/ndk" -mindepth 1 -maxdepth 1 -type d 2>/dev/null | sort -V | tail -1 || true)
fi
[[ -n "$ndk" && -d "$ndk" ]] || { echo "Android NDK not found; pass --ndk" >&2; exit 2; }

if [[ -n "$cc_override" ]]; then
    cc=$cc_override
    extra=(-nostdlib)
else
    host_tag=$(uname -s)
    [[ "$host_tag" == Linux ]] && host_tag=linux-x86_64 || host_tag=darwin-x86_64
    cc="$ndk/toolchains/llvm/prebuilt/$host_tag/bin/aarch64-linux-android26-clang"
    extra=()
fi
[[ -x "$cc" ]] || { echo "compiler not found: $cc" >&2; exit 2; }

source_c="$repo/PCL.Launcher.Android/Graphics/Native/xawt_stub.c"
[[ -f "$source_c" ]] || { echo "missing $source_c" >&2; exit 2; }
mkdir -p -- "$out"
tmp=$(mktemp -d "$out/.xawt.XXXXXXXX")
trap 'rm -rf -- "$tmp"' EXIT

"$cc" "${extra[@]}" \
    -shared -fPIC -O2 -s -std=c11 \
    -Wall -Wextra \
    -Wl,-soname,libawt_xawt.so \
    -Wl,-z,max-page-size=16384 \
    -o "$tmp/libawt_xawt.so" "$source_c"

mv -f -- "$tmp/libawt_xawt.so" "$out/libawt_xawt.so"
sha256sum -- "$out/libawt_xawt.so"
