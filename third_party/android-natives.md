# Android 原生库来源与替换清单

本仓库不再把第三方预编译的图形/音频/运行时 `.so` 当作源码提交。  
`PCL.Launcher.Android/NativeLibs/` 是 **生成目录**（已 gitignore），APK 构建前由脚本生成。

## 当前状态

| 文件 | 当前来源 | 状态 |
|---|---|---|
| `libawt_xawt.so` | 本仓库 `Graphics/Native/xawt_stub.c` | 自研构建 |
| `libwmcl_glfw.so` | 本仓库 `Graphics/Native/wmcl_glfw.c` | 自研构建 |
| `liblwjgl*.so` / `libfreetype.so` | `WMCL-Development/lwjgl3` 的 3.3.3 分支 | 自建 fork |
| `libopenal.so` | `WMCL-Development/OpenAL` | 自建 fork |
| `libGL.so` | `WMCL-Development/MobileGlues-Build` | 自建 fork |
| `libc++_shared.so` | Android NDK 运行时 | 构建时复制 |
| `libeasytier*.so` | 自有 EasyTier fork Release | 自有产物 |

## 已创建的 fork

```text
WMCL-Development/lwjgl3              <- FCL-Team/lwjgl3（LWJGL3 native）
WMCL-Development/lwjgl3-amethyst     <- AngelAuraMC/lwjgl3
WMCL-Development/lwjgl3-fcl          <- FCL-Team/lwjgl3-fcl（Java 侧）
WMCL-Development/OpenAL              <- FCL-Team/OpenAL
WMCL-Development/MobileGlues         <- FCL-Team/MobileGlues
WMCL-Development/MobileGlues-Build   <- FCL-Team/MobileGlues-Build
WMCL-Development/PojavLauncher       <- PojavLauncherTeam/PojavLauncher（参考）
```

`WMCL-Development/LWJGL-Pojav` 是错误上游，已废弃，不再使用。

xawt 不需要 fork：源码已经在本仓库，直接 NDK 编译。  
`WMCL-GLFW`、`WMCL-Android-JDK`、EasyTier 已经是我们自己的。

## LWJGL 策略

不按 Minecraft 原版 LWJGL 版本逐个构建原生库。采用与 FCL 相同的版本过滤方案：

1. 启动前从版本 JSON 中移除所有 org.lwjgl 库（LibFilter）
2. 运行时统一注入我们自带的 LWJGL：
   - 普通 LWJGL3 版本：3.3.3
   - LWJGL >= 3.4.1 的版本（26.2+）：3.4.1
   - LWJGL2 时代（<=1.12.2）：lwjglx 兼容层
3. 原生库路径指向对应版本目录，不再使用游戏自带 LWJGL

| Minecraft | 实际使用的 LWJGL |
|---|---|
| <= 1.12.2 | 3.3.3 + lwjglx |
| 1.13–1.21.11 | 3.3.3（覆盖原版 3.1.6/3.2.x/3.3.1/3.3.2） |
| 26.2 | 3.4.1 |
| 26.3 | 先试 3.4.1；不兼容再补 3.4.3 |

因此只需要维护 3.3.3 和 3.4.1 两套原生库；3.3.6 分支可以忽略。

## xawt

源码：

```text
PCL.Launcher.Android/Graphics/Native/xawt_stub.c
```

构建：

```bash
bash scripts/build-xawt-android.sh
```

## OpenAL

源码来自 `WMCL-Development/OpenAL`，构建：

```bash
bash scripts/build-openal-android.sh \
  --source /path/to/OpenAL \
  --out PCL.Launcher.Android/NativeLibs/arm64-v8a
```

## 后续

1. 用 3.3.3 跑通 1.21.1 主菜单
2. 为 3.3.1 / 3.3.2 / 3.3.6 / 3.4.1 / 3.4.3 补版本目录
3. 用 `scripts/fetch-android-natives.sh` 统一生成 `NativeLibs`
4. CI 只依赖 `WMCL-Development/*` 的 Release
