# 第三方组件声明

VirtualDesk 的 PC 端与 Android 端代码以 **MIT** 许可发布(见 [LICENSE](LICENSE))。
下面是发行包中包含、或运行时使用的第三方组件。

---

## FFmpeg(可选内置组件,LGPL 构建)

- **位置**:`ffmpeg\ffmpeg.exe` 与 `ffmpeg\av*.dll` 等(发布包里的 `ffmpeg\` 目录;如果删掉它,程序会改从 `VD_FFMPEG`、程序目录、数据目录、`PATH` 查找)
- **来源**:[BtbN/FFmpeg-Builds](https://github.com/BtbN/FFmpeg-Builds) 的 `win64-lgpl-shared` 构建;上游 [ffmpeg.org](https://ffmpeg.org/)
- **许可**:GNU Lesser General Public License v2.1 或更高版本(LGPL)。具体版本以 `ffmpeg\LICENSE` 文件为准。
- **说明**:
  - 我们只使用 **LGPL 构建**(不含 x264/x265 等 `--enable-gpl` 组件),因此不会把本项目拖入 GPL 约束。
  - 程序把 `ffmpeg.exe` 当作**独立进程**调用(通过命令行/管道),没有链接它的库。
  - 随包附带 FFmpeg 的许可证文件(`ffmpeg\LICENSE*` / `COPYING*`)与 `ffmpeg\SOURCE.txt`(下载地址、时间、zip SHA-256)。
  - FFmpeg 源码:<https://git.ffmpeg.org/ffmpeg.git>;构建脚本:<https://github.com/BtbN/FFmpeg-Builds>。
  - 用户可以自由替换 `ffmpeg\` 目录里的二进制。
- **重新获取**:`node tools/fetch-ffmpeg.mjs`(下载 LGPL shared 构建并只保留 `ffmpeg.exe`、`*.dll` 与许可证)

## Vortice.DXGI

- 用途:DXGI 输出枚举(把显示器映射到 `ddagrab` 的 output_idx)
- 主页:<https://github.com/amerkoleci/Vortice.Windows>
- 许可:MIT
- 通过 NuGet 引入(`Vortice.DXGI` 3.8.3),随单文件 exe 一起发布。

## Microsoft .NET 运行时 / Windows Forms

- 随自包含单文件发布打包(.NET 10,`win-x64`)
- 许可:MIT
- <https://github.com/dotnet/runtime>

## Android platform-tools(adb,随发布包内置)

- **位置**:`platform-tools\adb.exe`、`AdbWinApi.dll`、`AdbWinUsbApi.dll`(发布包内置)
- **来源**:Google Android SDK platform-tools 34.0.5(通过 `tools/fetch-android-toolchain.mjs` 下载)
- **许可**:Android SDK 的 platform-tools 以 Apache License 2.0 发布(附带 `platform-tools\NOTICE.txt`)
- 用途:安装 APK(`adb install`)、建立 `adb reverse` 隧道、拉起平板 App。

## Virtual-Display-Driver(不随包分发,由用户安装)

- 用途:创建 Windows 虚拟显示器,让桌面可以扩展
- 主页:<https://github.com/VirtualDrivers/Virtual-Display-Driver>
- 许可:MIT
- 「虚拟显示向导」只是调用 `winget install --id VirtualDrivers.Virtual-Display-Driver -e`
  或打开它的 GitHub 下载页;驱动二进制**不**包含在本项目中。

## Android 端

纯 Java 实现,不依赖任何第三方库(只使用 Android SDK 的 `MediaCodec` / `SurfaceView`)。
