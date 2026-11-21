# Android 原生库来源与替换清单

本仓库不再把第三方预编译的图形/运行时 `.so` 当作源码提交。  
`PCL.Launcher.Android/NativeLibs/` 是 **生成目录**（已 gitignore），APK 构建前由脚本生成。

## 当前使用的库

| 文件 | 当前来源 | 目标来源 | 许可证 |
|---|---|---|---|
| `libawt_xawt.so` | Pojav/FCL/Amethyst 的 `xawt_fake.c` 预编译 | **本仓库自研 `Graphics/Native/xawt_stub.c`** | Apache-2.0 |
| `libwmcl_glfw.so` | 本仓库 `Graphics/Native/wmcl_glfw.c` | 同左，脚本构建 | 本仓库 |
| `liblwjgl.so` / `liblwjgl_opengl.so` / `liblwjgl_stb.so` / `liblwjgl_tinyfd.so` | FCL 的 `lwjgl-3.3.3-natives-release.aar` | fork `FCL-Team/lwjgl3-fcl` 自建 | BSD-3-Clause |
| `libopenal.so` | FCL/OpenAL 预编译 | fork `FCL-Team/OpenAL` 自建 | LGPL-2.1 |
| `libGL.so` | MobileGlues/GL4ES 系预编译 | fork `FCL-Team/MobileGlues-Build` 自建 | LGPL-2.1 |
| `libc++_shared.so` | NDK 运行时 | 构建时从 NDK 复制，不提交 | LLVM Apache-2.0 with LLVM exception |
| `libeasytier*.so` | `wenxiangL521/EasyTier` Release | 自有 fork Release，脚本下载 | 随 EasyTier |

## 计划 fork 的仓库

```text
WMCL-Development/lwjgl3-fcl       <- FCL-Team/lwjgl3-fcl
WMCL-Development/OpenAL           <- FCL-Team/OpenAL
WMCL-Development/MobileGlues      <- FCL-Team/MobileGlues
WMCL-Development/MobileGlues-Build <- FCL-Team/MobileGlues-Build
WMCL-Development/NG-GL4ES         <- FCL-Team/NG-GL4ES（可选兜底）
WMCL-Development/angle-gles       <- FCL-Team/angle-gles（可选）
```

xawt 不需要 fork：源码已经在本仓库，直接 NDK 编译。  
`WMCL-GLFW`、`WMCL-Android-JDK`、EasyTier 已经是我们自己的。

## xawt

源码：

```text
PCL.Launcher.Android/Graphics/Native/xawt_stub.c
```

构建：

```bash
# 标准 NDK
bash scripts/build-xawt-android.sh

# 本机 NDK 的 x86_64 clang 需要 qemu 时，可使用现有 native wrapper
bash scripts/build-xawt-android.sh --cc /root/ndk-wrap/cc-native
```

## 删除顺序

1. 先接入 `build-xawt-android.sh`，删掉预编译 xawt
2. fork LWJGL/OpenAL/MobileGlues，产出我们自己的 Release
3. 用 `scripts/fetch-android-natives.sh` 统一下载到 `NativeLibs/`
4. CI 只依赖我们的 fork release，不依赖 FCL AAR
