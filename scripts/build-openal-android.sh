#!/usr/bin/env bash
# Build OpenAL Soft for Android arm64 from our fork source.
#
# Source: WMCL-Development/OpenAL (fork of FCL-Team/OpenAL)
# Output: libopenal.so
#
# A normal x86_64 CI host can use the NDK CMake toolchain.  On an arm64 host
# whose NDK x86_64 clang cannot run, pass --toolchain FILE with a system-clang
# toolchain file (see scripts/android-clang-toolchain.cmake).
set -euo pipefail

source_dir= out_dir= ndk=${ANDROID_NDK:-} toolchain=
while (( $# )); do
    case "$1" in
        --source) source_dir=$2; shift 2 ;;
        --out) out_dir=$2; shift 2 ;;
        --ndk) ndk=$2; shift 2 ;;
        --toolchain) toolchain=$2; shift 2 ;;
        *) echo "Usage: $0 --source DIR --out DIR [--ndk NDK_DIR] [--toolchain FILE]" >&2; exit 2 ;;
    esac
done
[[ -n "$source_dir" && -d "$source_dir" ]] || { echo "--source is required" >&2; exit 2; }
[[ -n "$out_dir" ]] || { echo "--out is required" >&2; exit 2; }
if [[ -z "$ndk" ]]; then
    ndk=$(find "${ANDROID_SDK_ROOT:-/root/android-sdk}/ndk" -mindepth 1 -maxdepth 1 -type d 2>/dev/null | sort -V | tail -1 || true)
fi
[[ -n "$ndk" && -d "$ndk" ]] || { echo "Android NDK not found; pass --ndk" >&2; exit 2; }

sysroot="$ndk/toolchains/llvm/prebuilt/linux-x86_64/sysroot"
build_dir=$(mktemp -d "$out_dir/.openal-build.XXXXXXXX")
trap 'rm -rf -- "$build_dir"' EXIT

if [[ -z "$toolchain" ]]; then
    toolchain="$ndk/build/cmake/android.toolchain.cmake"
    android_args=(-DANDROID_ABI=arm64-v8a -DANDROID_PLATFORM=android-26 -DANDROID_STL=c++_shared)
else
    android_args=(-DANDROID=ON)
fi

cmake -S "$source_dir" -B "$build_dir" -G Ninja \
    -DCMAKE_TOOLCHAIN_FILE="$toolchain" \
    "${android_args[@]}" \
    -DOPENSL_INCLUDE_DIR="$sysroot/usr/include" \
    -DOPENSL_ANDROID_INCLUDE_DIR="$sysroot/usr/include" \
    -DOPENSL_LIBRARY="$sysroot/usr/lib/aarch64-linux-android/26/libOpenSLES.so" \
    -DALSOFT_UTILS=OFF -DALSOFT_EXAMPLES=OFF -DALSOFT_TESTS=OFF \
    -DALSOFT_BACKEND_ALSA=OFF -DALSOFT_BACKEND_PULSEAUDIO=OFF \
    -DALSOFT_BACKEND_SNDIO=OFF -DALSOFT_BACKEND_JACK=OFF \
    -DALSOFT_BACKEND_PIPEWIRE=OFF -DALSOFT_BACKEND_WAVE=OFF \
    -DALSOFT_BACKEND_OPENSL=ON

cmake --build "$build_dir" -j"$(nproc)"
mkdir -p -- "$out_dir"
cp -f "$build_dir/libopenal.so.1.22.2" "$out_dir/libopenal.so"
strip --strip-unneeded "$out_dir/libopenal.so" 2>/dev/null || true
sha256sum -- "$out_dir/libopenal.so"
