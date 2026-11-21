#!/usr/bin/env bash
# Rebuilds the two native libraries whose sources live in this repository before
# packaging Android: WMCL's GLFW shim and the AWT xawt stub.
#
# The shim must be rebuilt before every APK that changes its ABI.  Shipping an
# older libwmcl_glfw.so than the managed calls is what produced the
# "Unable to find an entry point wmcl_glfw_post_cursor" crash.
set -euo pipefail

repo=$(cd -- "$(dirname -- "$0")/.." && pwd -P)
out=$repo/PCL.Launcher.Android/NativeLibs/arm64-v8a
ndk=${ANDROID_NDK:-}
if [[ -z "$ndk" ]]; then
    ndk=$(find "${ANDROID_SDK_ROOT:-/root/android-sdk}/ndk" -mindepth 1 -maxdepth 1 -type d 2>/dev/null | sort -V | tail -1 || true)
fi
[[ -n "$ndk" && -d "$ndk" ]] || { echo "Android NDK not found; set ANDROID_NDK" >&2; exit 2; }
headers=${GLFW_HEADERS_DIR:-$repo/.cache/glfw-3.4}
header="$headers/GLFW/glfw3.h"
header_sha=aa370985f6b493bbe0358a36ab49f5780a6397c0209c6d98a62143dea595b73c

if [[ ! -f "$header" ]]; then
    mkdir -p "$headers/GLFW"
    curl -fsSL --connect-timeout 20 --max-time 60 \
        "https://raw.githubusercontent.com/glfw/glfw/3.4/include/GLFW/glfw3.h" \
        -o "$header"
fi
printf '%s  %s\n' "$header_sha" "$header" | sha256sum --check --status ||
    { echo "unexpected GLFW header: $header" >&2; exit 2; }

mkdir -p "$out"
shim_built=0
if [[ -x "$ndk/toolchains/llvm/prebuilt/linux-x86_64/bin/aarch64-linux-android26-clang" ]]; then
    if bash "$repo/scripts/build-wmcl-glfw-android.sh" --out "$out" --ndk "$ndk" --glfw-headers "$headers"; then
        shim_built=1
    else
        echo "NDK clang could not run on this host; using system clang + NDK sysroot" >&2
    fi
fi
if (( ! shim_built )); then
    sysroot="$ndk/toolchains/llvm/prebuilt/linux-x86_64/sysroot"
    crt="$ndk/toolchains/llvm/prebuilt/linux-x86_64/lib/clang/17"
    cc=${CC_OVERRIDE:-$(command -v clang || true)}
    [[ -n "$cc" && -d "$sysroot" && -d "$crt" ]] ||
        { echo "no usable clang/NDK sysroot for libwmcl_glfw.so" >&2; exit 2; }
    "$cc" --target=aarch64-linux-android26 --sysroot="$sysroot" \
        -fuse-ld=lld -rtlib=compiler-rt -resource-dir="$crt" \
        -L"$crt/lib/linux/aarch64" -L"$sysroot/usr/lib/aarch64-linux-android/26" \
        -shared -fPIC -O2 -s -std=c11 \
        -I"$headers" \
        -Wl,-soname,libwmcl_glfw.so -Wl,-z,max-page-size=16384 \
        -o "$out/libwmcl_glfw.so" \
        "$repo/PCL.Launcher.Android/Graphics/Native/wmcl_glfw.c" -llog
fi

# The managed side calls these by name; fail the build rather than an APK launch.
for sym in wmcl_glfw_post_touch wmcl_glfw_post_cursor wmcl_glfw_post_scroll wmcl_glfw_post_pointer wmcl_glfw_post_key wmcl_glfw_post_char; do
    nm -D --defined-only "$out/libwmcl_glfw.so" | grep -q " T $sym$" ||
        { echo "libwmcl_glfw.so is missing $sym" >&2; exit 1; }
done

bash "$repo/scripts/build-xawt-android.sh" --out "$out" --ndk "$ndk"
bash "$repo/scripts/check-android-natives.sh" "$out"
sha256sum "$out/libwmcl_glfw.so" "$out/libawt_xawt.so"
