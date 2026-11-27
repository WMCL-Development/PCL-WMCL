#!/usr/bin/env bash
# Verifies the prebuilt WMCL GLFW shim and rebuilds the AWT xawt stub.
#
# libwmcl_glfw.so is published by WMCL-Development/WMCL-GLFW and consumed as a
# native artifact here. Do not rebuild it from a local source copy: the shared
# artifact is the ABI contract used by both launchers.
set -euo pipefail

repo=$(cd -- "$(dirname -- "$0")/.." && pwd -P)
out=$repo/PCL.Launcher.Android/NativeLibs/arm64-v8a
ndk=${ANDROID_NDK:-}
if [[ -z "$ndk" ]]; then
    ndk=$(find "${ANDROID_SDK_ROOT:-/root/android-sdk}/ndk" -mindepth 1 -maxdepth 1 -type d 2>/dev/null | sort -V | tail -1 || true)
fi
[[ -n "$ndk" && -d "$ndk" ]] || { echo "Android NDK not found; set ANDROID_NDK" >&2; exit 2; }

mkdir -p "$out"
[[ -f "$out/libwmcl_glfw.so" ]] || {
    echo "missing $out/libwmcl_glfw.so; install the WMCL-GLFW artifact first" >&2
    exit 2
}

# The managed side calls these by name; fail the build rather than an APK launch.
for sym in wmcl_glfw_post_touch wmcl_glfw_post_cursor wmcl_glfw_post_scroll wmcl_glfw_post_pointer wmcl_glfw_post_key wmcl_glfw_post_char wmcl_glfw_get_cursor_mode; do
    nm -D --defined-only "$out/libwmcl_glfw.so" | grep -q " T $sym$" ||
        { echo "libwmcl_glfw.so is missing $sym" >&2; exit 1; }
done

bash "$repo/scripts/build-xawt-android.sh" --out "$out" --ndk "$ndk"
bash "$repo/scripts/check-android-natives.sh" "$out"
sha256sum "$out/libwmcl_glfw.so" "$out/libawt_xawt.so"
