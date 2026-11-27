#!/usr/bin/env bash
# Build WMCL's original libawt_xawt.so stub for Android arm64.
#
# The source next to this script only implements the JNI entry points that
# java.desktop looks up when AWT initializes on a headless Android host.  It is
# original code, not the Pojav/FCL/Amethyst prebuilt binary.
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
    ndk=$(find "${ANDROID_SDK_ROOT:-/root/android-sdk}/ndk" -mindepth 1 -maxdepth 1 -type d 2>/dev/null | sort -V | tail -1 || true)
fi
[[ -n "$ndk" && -d "$ndk" ]] || { echo "Android NDK not found; pass --ndk" >&2; exit 2; }

source_c="$repo/PCL.Launcher.Android/Graphics/Native/xawt_stub.c"
[[ -f "$source_c" ]] || { echo "missing $source_c" >&2; exit 2; }
mkdir -p -- "$out"
tmp=$(mktemp -d "$out/.xawt.XXXXXXXX")
trap 'rm -rf -- "$tmp"' EXIT
target="$tmp/libawt_xawt.so"

build() {
    "$cc" "${extra[@]}" \
        -shared -fPIC -O2 -s -std=c11 \
        -Wall -Wextra -Wno-unused-parameter \
        -Wl,-soname,libawt_xawt.so \
        -Wl,-z,max-page-size=16384 \
        -o "$target" "$source_c"
}

if [[ -n "$cc_override" ]]; then
    cc=$cc_override
    extra=()
    build
else
    host_tag=$(uname -s)
    [[ "$host_tag" == Linux ]] && host_tag=linux-x86_64 || host_tag=darwin-x86_64
    cc="$ndk/toolchains/llvm/prebuilt/$host_tag/bin/aarch64-linux-android26-clang"
    extra=()
    if [[ -x "$cc" ]] && ! build; then
        # Some arm64 hosts run the NDK's x86_64 clang through qemu and cannot
        # execute its frontend.  Fall back to the system clang with the NDK
        # sysroot; the output is still a normal Bionic shared object.
        cc=$(command -v clang || true)
        [[ -n "$cc" ]] || { echo "no usable clang" >&2; exit 2; }
        crt="$ndk/toolchains/llvm/prebuilt/$host_tag/lib/clang/17"
        extra=(--target=aarch64-linux-android26
               --sysroot="$ndk/toolchains/llvm/prebuilt/$host_tag/sysroot"
               -fuse-ld=lld -rtlib=compiler-rt
               -resource-dir="$crt"
               -L"$crt/lib/linux/aarch64"
               -L"$ndk/toolchains/llvm/prebuilt/$host_tag/sysroot/usr/lib/aarch64-linux-android/26")
        echo "NDK clang failed; retrying with $cc + NDK sysroot" >&2
        build
    fi
fi

mv -f -- "$target" "$out/libawt_xawt.so"
sha256sum -- "$out/libawt_xawt.so"
