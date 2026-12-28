# VirtualDesk · 把 Android 平板变成 Windows 的第二块显示屏

**当前版本 2.3.0** · MIT 许可(见 [LICENSE](LICENSE))

把平板当作 Windows 的扩展屏:**桌面真的延伸过去**,鼠标能移过去、窗口能拖过去,
而不是只把主屏镜像一份。两端都不需要浏览器、不用装第三方播放器。

| | |
| --- | --- |
| PC 端 | `virtualdesk.exe` + `virtualdesk-core.exe`,合计约 **48 MiB**(再带 FFmpeg 约 +150 MiB 解压后),免安装、免 .NET 运行时 |
| 平板端 | 自研 App,APK **85.8 KiB**,内嵌在 exe 里,首次运行自动安装 |
| 连接 | USB 数据线 + ADB 端口隧道,**不用配 IP、不用同一 Wi-Fi** |
| 画质 | 1920×1080 @ **120fps**,20 Mbps H.264 硬件编码 |
| 内置组件 | 发布包自带 **FFmpeg(LGPL)** 与 **adb**(platform-tools),无需自己配 PATH |
| 数据目录 | exe 同级的 `virtualdesk-data\`(日志、安装记录、临时文件) |

> 两个 exe 必须放在一起:`virtualdesk.exe` 负责准备可写临时目录,再拉起真正的主体
> `virtualdesk-core.exe`。

---

## 快速开始

### 第 1 步:装虚拟显示驱动(可选,但扩展屏需要)

Windows 必须先有第二块「显示器」才能扩展桌面,这需要虚拟显示驱动。
**没装也能用** —— 程序会自动退回「镜像主屏模式」(见下)。

两种装法:

- 在主面板点 **🧭 虚拟显示向导** → 点「① 安装 Virtual-Display-Driver (winget)」,按向导提示;
- 或者自己装:

```powershell
winget install --id VirtualDrivers.Virtual-Display-Driver -e
```

装完后在「显示设置」里把它设为 **扩展这些显示器**,分辨率建议 1920×1080,刷新率 **120Hz 或更高**。
(向导里有「设为扩展」「设为 1920×1080 @120Hz」按钮,也可以手动改。)

### 第 2 步:打开平板 USB 调试(一次)

```
设置 → 关于平板 → 连点「版本号」7 次 → 开发者选项
  ✓ USB 调试
  ✓ USB 安装          ← 建议打开,否则以后升级 App 时平板会弹确认框
插线 → 弹窗「允许 USB 调试」→ 勾「一律允许」→ 允许
```

### 第 3 步:运行

解压发布包 → 双击 **`启动 VirtualDesk.bat`** → 点 **「▶ 启动副屏」**。
平板会自动打开 App 并显示画面,**平板上不需要任何操作**。

> 直接双击 `virtualdesk.exe` 时 Windows SmartScreen 可能提示「Windows 已保护你的电脑」——
> 这是未签名/自签名程序的例行拦截,点「仍要运行」即可;用 `.bat` 启动不会出现。

---

## 两种模式

| 模式 | 何时使用 | 效果 |
| --- | --- | --- |
| **扩展桌面**(默认) | 检测到虚拟显示器 | 平板是 Windows 的第二块屏,窗口可以拖过去 |
| **镜像主屏**(fallback) | 没有虚拟显示器 | 平板显示主屏的镜像。**不需要装驱动**也能第一次就用上 |

程序会自动判断:有虚拟屏 → 扩展;没有 → 镜像主屏并在主面板提示。
也可以命令行强制指定:`virtualdesk.exe --stream-app --mirror`。

镜像模式下也可以先点「虚拟显示向导」装驱动,装好后自动切回扩展模式。

---

## 界面

主面板按钮:

| 按钮 | 作用 |
| --- | --- |
| ▶ 启动副屏 | 建隧道 → 检查/安装 App → 起推流 → 拉起平板 App → 常亮 |
| ■ 停止 | 停止推流并关闭平板 App |
| 显示:铺满 / 完整 | 铺满裁掉两侧(默认)或完整显示留黑边,运行中也能切 |
| 重装 App | 无视版本号强制重装平板端 App |
| 🩺 诊断 | 打开一键诊断窗口(见下) |
| 🧭 虚拟显示向导 | 安装/检测 Virtual-Display-Driver、设为扩展、设置分辨率 |
| 📂 数据 | 打开 `virtualdesk-data\` |

启动失败时,弹窗会明确告诉你**是哪一步**失败(① 检查运行环境 → ② 连接平板 → ③ 建立端口隧道 →
④ 安装平板端 App → ⑤ 启动推流服务 → ⑥ 启动平板 App → ⑦ 保持屏幕常亮),
而不只是「启动失败」。

---

## 一键诊断

发布包里的 **`诊断.bat`**:双击 → 运行内置检查 → 用记事本打开 `diagnose-report.txt`。

也可以在界面点「🩺 诊断」,或命令行:

```powershell
virtualdesk.exe --diagnose --no-ui     # 只写报告、不弹窗(脚本友好)
virtualdesk.exe --diagnose             # 结果同时弹窗显示
```

检查项:

- **ADB**:adb.exe 是否找到、版本
- **USB 调试授权**:设备是否连接,`device` / `unauthorized`(未授权)/ `offline` 分别给出处理建议
- **平板端 App**:是否已安装、versionCode 是否落后于内置版本
- **FFmpeg**:是否找到(内置 / 环境变量 / 数据目录 / PATH)、版本
- **GPU 编码器**:`h264_nvenc` / `h264_mf` / `libx264` 逐个探测
- **虚拟显示驱动**:是否检测到虚拟显示器(没有则说明可用镜像模式)
- **TCP 端口 5000** 是否空闲、**数据目录**是否可写

报告里每一项都带 `[正常] / [警告] / [失败]` 和可执行的修复建议(`→` 那一行)。
如果缺 FFmpeg,诊断窗口里还有一个「下载 FFmpeg 组件 (LGPL)」按钮可直接获取。

---

## 命令行

```powershell
virtualdesk.exe --stream-app                  # 默认 端口 5000 / 120fps / 20M
virtualdesk.exe --stream-app 5000 60 12M      # 降到 60fps,省 CPU / 带宽
virtualdesk.exe --stream-app --fit            # 完整显示(留黑边),默认是铺满(裁边)
virtualdesk.exe --stream-app --mirror         # 强制镜像主屏
virtualdesk.exe --diagnose --no-ui            # 一键诊断(写 diagnose-report.txt)
virtualdesk.exe --stream 127.0.0.1 5000 30 6M # 旧版 MPEG-TS 推流(给 VLC 等播放器用)
```

**显示方式**:虚拟屏 16:9、平板 1.42:1,比例差约 20%,只能三选二 ——
铺满会裁掉两侧(默认),`--fit` 完整可见但留黑边。想兼得需让虚拟屏分辨率等于平板分辨率。

---

## 工作原理

```
Windows 虚拟显示器(或主屏·镜像模式)
   │  ① DXGI 桌面复制(ddagrab);找不到输出时回退 GDI 截屏
   ▼
ffmpeg:② h264_mf 硬件编码 → ③ 按访问单元切帧
   │  ④ TCP:12 字节头(VDS2 + 宽 + 高),之后每帧 4 字节长度 + 数据
   ▼
virtualdesk.exe ── adb reverse tcp:5000 ── USB ──► 平板 App
                                                    ├ 按长度收帧 → MediaCodec 硬解
                                                    └ 渲染到 SurfaceView(120Hz 面板)
```

几个关键决定的原因:

| 决定 | 原因 |
| --- | --- |
| 捕获用 DXGI 而非 GDI | GDI 是同步 BitBlt,1080p 实测只有 ~70fps 且更吃 CPU;DXGI 在 GPU 侧取帧 |
| 传裸 H.264 而非 MPEG-TS | App 可以直接喂解码器,省掉解封装与缓冲,延迟最低 |
| 自己写 12 字节头 | 否则 App 要解析 SPS 拿分辨率(得实现指数哥伦布解码),代码量翻倍 |
| 每帧带长度前缀 | 裸流只能靠「看到下一帧的 AUD」判断边界,每帧白等 16.7ms |
| 用 `adb reverse` 传流 | 平板连自己的 `127.0.0.1:5000`,不需要 IP、二维码、防火墙放行 |
| 按 versionCode 判断安装 | 用文件哈希会导致「重新构建一次就重装一次」,用户明明装过还被弹框 |
| 切帧器用环形缓冲 + 增量扫描 | 旧版 `List<byte>` 每读一块逐字节 Add、每切一帧 RemoveRange,大帧高帧率下搬移太多;且它是纯函数,有 12 个单测锁住 3/4 字节起始码边界 |

---

## 性能实测

1920×1080,虚拟屏 165Hz、平板 120Hz:

| 推流目标 | PC 发送 | 平板解码 | App 内部延迟 | ffmpeg CPU |
| --- | --- | --- | --- | --- |
| 60fps | 58~60/s | 52~60 fps | 22.9~23.6 ms | 1.36 核 |
| **120fps(默认)** | **119~121/s** | **120.0~120.3 fps** | **19~21 ms** | **0.9~1.5 核** |

延迟的测法:两端各记「累计帧数 + 墙钟」,对齐时钟后同一时刻相减得到在途帧数,
乘以帧间隔即为管道延迟。实测在途积压约 **1.5 帧(25ms)**,其中传输只占约 4ms。

编码器上有三个必须显式设置的点(默认行为都不适合副屏):

- `-pix_fmt nv12`:否则 `h264_mf` 强制硬件会失败并**静默退回软件编码**,白吃 1~2 个核
- `-scenario display_remoting -rate_control ld_vbr`:MF 的低延迟档,否则内部会攒帧
- `-r <fps>`:规整时间基,否则非标准帧率(72/120 等)直接打不开编码器

---

## FFmpeg 内置组件(LGPL)

发布包里的 `ffmpeg\` 目录是**可选的**内置组件 —— 有了它用户不用自己装 ffmpeg、不用配 PATH。
删掉 `ffmpeg\` 目录程序仍然能用:会依次从 `VD_FFMPEG` 环境变量 → 程序目录 → 数据目录 → `PATH` 查找。

- **为什么是 LGPL 版**:含 x264/x265 等 `--enable-gpl` 组件的构建会让整个二进制受 GPL 约束。
  我们用的是 [BtbN/FFmpeg-Builds](https://github.com/BtbN/FFmpeg-Builds) 的 `win64-lgpl-shared` 构建(不含 GPL 组件)。
- 程序只把 `ffmpeg.exe` 当**独立进程**调用(命令行/管道),没有链接它的库。
- 随包附带 `ffmpeg\LICENSE*`、`COPYING*` 以及 `ffmpeg\SOURCE.txt`(下载地址、下载时间、zip 的 SHA-256)。
- FFmpeg 源码:<https://git.ffmpeg.org/ffmpeg.git>;构建脚本:<https://github.com/BtbN/FFmpeg-Builds>。
- 用户可以自由替换 `ffmpeg\` 里的二进制。
- 自己构建时:先 `node tools/fetch-ffmpeg.mjs` 下载到 `shell/vendor/ffmpeg/`,`pack.mjs` 会自动带进发布包。

完整第三方声明见 [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)。

---

## 常见问题

### 双击提示「Windows 已保护你的电脑」

SmartScreen 对未签名/自签名程序的例行拦截,不是病毒告警。**用 `启动 VirtualDesk.bat` 启动**(或 `VirtualDesk.lnk`)
就不会出现 —— 经 `cmd` 启动不经过资源管理器那道检查。也可以关掉
「Windows 安全中心 → 应用和浏览器控制 → 基于信誉的保护设置 → 检查应用和文件」。

### 启动失败,怎么知道卡在哪一步

现在弹窗会直接写「步骤「④ 安装平板端 App」失败:…」。更详细的逐项检查点「🩺 诊断」或运行 `诊断.bat`。

### 没有虚拟显示器 / 没装驱动

主面板会显示「准备就绪 · 镜像主屏模式」,照样能启动(看到的是主屏镜像)。
要变成扩展屏:点「🧭 虚拟显示向导」→ 安装 Virtual-Display-Driver → 设为扩展 → 设 1920×1080@120Hz。

### 面板显示平板未连接 / 未授权

| 提示 | 处理 |
| --- | --- |
| 没检测到设备 | 换数据线(充电线可能没有数据线芯)、确认 USB 调试已开;看「🩺 诊断」的 USB 调试授权项 |
| 已连接但未授权 | 解锁平板,在「允许 USB 调试」弹窗点允许;没弹窗就「撤销 USB 调试授权」后重插 |
| offline | 重插,或 `adb kill-server` 后重试 |

### 平板又弹安装框

平板上的 App 版本低于 exe 内嵌版本,程序判定要升级。按 **versionCode** 比较,
只有版本真变了才装一次。如果**每次都弹**,通常是没开开发者选项里的「USB 安装」。

### 平板黑屏,停在「已连接,正在等待首帧」

看 `adb logcat -s VirtualDesk`。历史上有两个原因:拼访问单元时丢了起始码
(MediaCodec 要求标准 Annex-B),以及 `resources.arsc` 被压缩导致 APK 装得上但跑不起来。现在都已修复。

### 画面变形 / 有黑边

变形是早期版本直接拉伸;现在按比例计算。有黑边说明用了 `--fit`,面板上可随时切换。

### 能不能上 165Hz 甚至更高

**不必,也基本无意义**。平板面板上限 120Hz,只有帧率能整除刷新率时节奏才均匀:

```
120Hz + 120fps → 每帧占 1 个周期,最均匀
120Hz + 60fps  → 每帧占 2 个周期,同样均匀
120Hz + 72fps  → 有的 1 个、有的 2 个 → 节奏不匀,反而更顿
```

采集侧用 ddagrab 实测可跑到约 150fps,编码器 1080p@120 占约 1.5 核,真正上限是平板屏幕。
想省 CPU / 平板不是 120Hz:`virtualdesk.exe --stream-app 5000 60 12M`。

---

## 已知限制

1. **还不能点** —— 平板目前只能看。触控/手写笔回传需要 PC 端 `SendInput` + 坐标映射,ADB 通道已通,属于后续工作。
2. **依赖第三方虚拟显示驱动** —— 自研 IddCx 驱动可以做到「装一个 exe 就有副屏」,但需要 WDK 与驱动签名。
3. **Windows.Graphics.Capture + 进程内 Media Foundation 编码尚未落地** —— 开发机(Windows 11 25H2 build 26200.7623)上 WGC 的 `CreateForMonitor` / `CreateForWindow` 一律返回 `E_ACCESSDENIED`(社区报告的同类问题),无法验证;进程内 MF 编码是比依赖 ffmpeg 更大的改造,暂未做。当前仍用 `ffmpeg.exe` + `ddagrab`。
4. **仅 Windows x64** —— macOS 需 CGVirtualDisplay,Linux 需 evdi,均未支持。
5. **驱动风险自担** —— 虚拟显示驱动是系统级组件,装前建议记住怎么进安全模式。

---

## 构建与发布

需要:.NET SDK 10、MinGW g++、Node.js 20+、Android build-tools 34、JDK 17+。

```powershell
node tools/fetch-android-toolchain.mjs   # 一次性:下载 Android 工具链到 .android-build/
node tools/fetch-ffmpeg.mjs              # 可选:下载 LGPL FFmpeg 到 shell/vendor/ffmpeg/(会打进发布包)
node tools/build-apk.mjs                 # 构建平板 APK
npm run app:test                         # 单元测试(AccessUnitBuffer,12 个用例)
npm run app:build                        # 打包 exe(含自动签名、启动/诊断脚本)
npm run app:run                          # 运行
```

**APK 不使用 Gradle**,直接调官方 build-tools:`aapt2 compile/link` → `javac --release 17` → `d8` →
自写 ZIP 重打包 → `zipalign -p 4` → `apksigner`。其中 `resources.arsc` 必须保持**不压缩**。
改动平板端功能时把 `tools/build-apk.mjs` 里的 `APK_VERSION_CODE` 加一,PC 端才会装新版。

### GitHub Actions

`.github/workflows/release.yml`:**打 `v*` tag 触发**在 `windows-latest` 上从零构建
(下载 Android 工具链 + FFmpeg LGPL + 单测 + 打包),上传
`VirtualDesk-<tag>-win-x64.zip` 与 `VirtualDesk-Viewer-<tag>.apk` 并创建 GitHub Release。
`workflow_dispatch` 可手动跑一遍只上传 artifact(不创建 Release)。

### 产物

```
shell/dist/
  virtualdesk.exe          0.6 MiB   原生启动器(MinGW C++,双击这个)
  virtualdesk-core.exe    47.3 MiB   主程序(.NET 自包含单文件)
  启动 VirtualDesk.bat               绕过 SmartScreen 的启动脚本(推荐入口)
  VirtualDesk.lnk                    带图标的快捷方式(本机路径有效)
  诊断.bat                           一键诊断
  ffmpeg/                            可选内置 FFmpeg(LGPL)+ 许可证(~150 MiB)\n  platform-tools/                    内置 adb(安装 App、建隧道)
  LICENSE, THIRD-PARTY-NOTICES.md
  virtualdesk-data/                  首次运行后生成
```

### 主要源码

```
android/app/src/main/java/com/virtualdesk/viewer/MainActivity.java   平板端(纯 Java)
shell/Program.cs          入口:--stream-app / --stream / --diagnose
shell/MainForm.cs         控制面板(镜像回退、分步失败提示、诊断/向导入口)
shell/AppStreamServer.cs  推流服务(采集/编码/协议)
shell/AccessUnitBuffer.cs 帧切分器(环形缓冲,有单测)
shell/Diagnostics.cs      一键诊断(ADB/FFmpeg/驱动/编码器/授权)
shell/DiagnosticsForm.cs  诊断窗口
shell/SetupWizardForm.cs  虚拟显示向导
shell/DisplayControl.cs   分辨率/扩展模式控制
shell/FfmpegComponent.cs  应用内下载 FFmpeg LGPL 组件
shell/DxgiOutputs.cs      显示器 → DXGI 输出序号映射
shell/AdbController.cs    ADB 编排(设备/隧道/安装/启动)
shell/scripts/pack.mjs    打包 + 签名
tests/VirtualDesk.Tests/  AccessUnitBuffer 单元测试
tools/fetch-ffmpeg.mjs    下载 LGPL FFmpeg 到 shell/vendor/
tools/fetch-android-toolchain.mjs
tools/build-apk.mjs
```

---

## 许可

本项目以 **MIT** 许可发布,见 [LICENSE](LICENSE)。
第三方组件(Virtual-Display-Driver MIT、Vortice.DXGI MIT、.NET MIT、FFmpeg LGPL)见
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)。

仓库:<https://github.com/hujiahang1230/virtualdesk>
