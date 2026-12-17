# QuarkBox · 纯原生全平台三网盘私人影院（夸克 + 115 + 百度）

<p align="center">
  <strong>零中转服务器 · 零浏览器内核 · 100% 纯原生全平台（Windows / Android &amp; Android TV / macOS / iOS &amp; iPadOS）</strong><br/>
  直连你的夸克网盘、115 网盘与百度网盘，自动跨云同片去重与极速并发刮削，支持「自设计私人影院」拖拽整理文件夹、88VIP 深缓冲多线程原画加速、智能单字幕与自由拖动、实时码率 HUD、跨端片库同步，以及投影仪/电视遥控器大屏全适配。
</p>

<p align="center">
  <img src="https://img.shields.io/badge/Version-v2.2.0-F5B547?style=flat-square" alt="v2.2.0" />
  <img src="https://img.shields.io/badge/Windows-WPF%20%2B%20libmpv-0078D6?style=flat-square&logo=windows" alt="Windows" />
  <img src="https://img.shields.io/badge/macOS-SwiftUI%20%2B%20libmpv%20(arm64)-000000?style=flat-square&logo=apple" alt="macOS" />
  <img src="https://img.shields.io/badge/Android%20%2F%20TV-Compose%20%2B%20Media3-3DDC84?style=flat-square&logo=android" alt="Android / TV" />
  <img src="https://img.shields.io/badge/iOS%20%2F%20iPadOS-SwiftUI%20%2B%20AVPlayer-147EFB?style=flat-square&logo=apple" alt="iOS / iPadOS" />
  <img src="https://img.shields.io/badge/License-MIT-blue?style=flat-square" alt="MIT License" />
</p>

<p align="center">
  <a href="https://github.com/hongyanmo/QuarkBox/releases/tag/v2.2.0">下载 v2.2.0 正式版</a> ·
  <a href="CHANGELOG.md">完整更新日志 (v2.1.0 → v2.2.0)</a>
</p>

---

## v2.2.0 重磅更新亮点（加入百度网盘 / 跨云去重 / 自设计私人影院）

`v2.2.0` 正式将三网盘联动与私人影院自定义排版带入 Windows 与 Android / Android TV 原生端（详见 [CHANGELOG.md](CHANGELOG.md)；macOS / iOS 端仍保持 `v2.1.0`）：

- **新增百度网盘接入（夸克 + 115 + 百度三网盘共墙）**：支持百度网盘扫码/网页/Cookie 登录、目录浏览与扫描根设置、原画直链与转码播放、`LocalStreamProxy` 代理加速、字幕检索及外部播放器直传，且退出单一网盘不会误清其余网盘配置与 Cookie。
- **跨云重复资源同步选择弹窗**：三网盘同片同步时自动识别跨平台重复资源，弹出平台选择弹窗让用户决定保留哪一平台，并持久化选择偏好，片库告别重复海报卡片。
- **「自设计私人影院」自定义文件夹与拖拽整理**：一键进入设计模式，顶部吸顶文件夹拖放坞支持 `+ 新建文件夹`、拖拽归类影片或直接拖入已有 TMDB 系列合集自动转化，文件夹自动继承首部影片封面，并可随时移出/重命名/删除及跨端安全同步。
- **全端视觉与交互细节修复**：重构 Android 窄屏双行筛选栏、修复卡片角标与按钮遮挡、固定选文件夹弹窗底部新建操作栏、优化 Windows 工具栏宽度与底部 Toast 位置及中文输入法回车处理。

## v2.1.0 核心基础能力（已完整继承）

`v2.1.0` 围绕真实高码率观影、客厅大屏遥控器交互与四端一致性奠定了稳定基座（详见 [CHANGELOG.md](CHANGELOG.md)）：

- **88VIP 原画直链深缓冲与防限流**：Android 新增 `288MB`、macOS/Windows 新增 `384MB` 分片磁盘缓冲池 + `96MB~192MB` 动态链式预读；全面支持服务端 `Retry-After`（≥20s 保底冷却与降并发至 2）和严格 HTTP `206` / `Content-Range` 校验，攻克限流下的 15s~30s 断流卡顿与 Android 4K 原盘 OOM。
- **智能单字幕与外挂字幕自由拖动**：四级唯一优先级链路（中文内嵌 → 全目录精准分集字幕 → `HardsubDetector` 硬字幕识别 → 迅雷在线字幕时间轴探针），杜绝切清晰度/切集后的双字幕叠字；**Windows / Android 手机平板 / macOS / iOS** 支持长按自由拖动外挂字幕与双击复位（含 `.ass/.ssa` 原样渲染与零黑底，**Android TV 遥控模式保持关闭**）。
- **海报与元数据极速并发刮削**：拆分 8 并发封面直下与并行搜片（TMDB 8 并发 / 豆瓣+猫眼 4 并发），支持自适应退避限流、4 条 / 800ms 增量原子落盘与 `manualLocked` 手动锁定防覆盖，并新增 TMDB 系列合集自动归拢与影视蓝光 `.iso` 识别。
- **跨设备云同步 & 局域网互通**：支持夸克云盘加密快照与局域网扫码直连同步，按单集 `fid` 独立合并观看进度，先合并后推送保护本地手动锁定条目，导出零 Cookie / 零密钥。
- **原画音频修复、TV 全闭环 & 三级更新防 403**：Android 优先调起 `FFmpegAudioRenderer` 解码 DTS/TrueHD 并全端支持 2.0 立体声下混；新增 `TvFocusComponents.kt` 解决 TV 搜索框/列表/目录 D-pad 焦点问题与全端 IME 锁死；应用内更新升级为“网页重定向 → CDN 清单 → REST API”三级降级策略，彻底解决 GitHub API 403。
- **四端统一规则与 Apple 共享核心**：抽离 `apple-core/QuarkBoxCore`（macOS / iOS 共用）与 `shared/rules.json` 单一规则真源，配套 10 套自动化校验脚本（`tests/`）。

---

## 核心特性总览

### 1. 全平台纯原生架构（Windows / Android & TV 升级至 `v2.2.0`）
彻底告别 Electron、WebView 与后台常驻服务，四端全部采用操作系统原生 UI 与硬件解码管线：

| 平台 | 技术栈 | 视频解码与加速引擎 | 当前版本 |
|---|---|---|---|
| **Windows (x64)** | C# WPF (DirectX) | 原生 `libmpv-2.dll`（`gpu-next`/`libplacebo` + `512MiB` 缓存 + `LocalStreamProxy` `384MB` 磁盘池） | `v2.2.0` |
| **Android / Android TV & 投影仪** | Kotlin + Jetpack Compose | Media3 + `FFmpegAudioRenderer` + `LocalStreamProxy` `288MB` 磁盘池 + `TvFocusComponents` | `v2.2.0` |
| **macOS (Apple Silicon M1–M4)** | SwiftUI + AppKit + `QuarkBoxCore` | 原生 `libmpv.2.dylib`（VideoToolbox 硬解 + `LocalStreamProxy` `384MB` 磁盘池） | `v2.1.0` |
| **iOS / iPadOS (16+)** | SwiftUI + AVKit + `QuarkBoxCore` | Apple VideoToolbox (`AVPlayer`) + `LocalStreamProxy` + Infuse/VidHub/VLC 代理唤起 | `v2.1.0` |

### 2. 夸克 + 115 + 百度三网盘深度联动 & 跨云同片智能去重
- **三云盘同库共存**：Windows 与 Android / TV 全面支持 **夸克网盘**、**115 网盘** 与 **百度网盘**（扫码登录 / 网页登录 / Cookie 登录），可自由勾选多云目录同步入库（macOS / iOS 现阶段支持夸克 + 115 双网盘）。
- **跨云同片自动合并与选择弹窗**：当同一部电影或同一套剧集同时存在于夸克、115 或百度网盘时，同步阶段自动检测冲突并弹出平台选择弹窗，指定主平台后片库合并去重；进入详情页后仍支持自由切换片源或版本。

### 3. 内置 `LocalStreamProxy` 深缓冲多线程分片加速引擎
- **突破单连接与 88VIP 限流**：全平台内置零权限本地多线程分片加速代理，结合 `288MB`–`384MB` 磁盘分片缓冲池、`96MB`–`192MB`（macOS 最高 `224MB`）动态链式预读、首包快速起播、文件尾 Cues 瞬间定位、`Retry-After` 智能冷却降并发，以及严格 HTTP `206`/`Content-Range` 与 4K OOM 防护，让高码率原画 MKV / MP4 告别缓冲转圈。

### 4. 智能单字幕体系、自由拖动与零黑底渲染
- **唯一字幕严格仲裁**：自动判断中文内嵌字幕、网盘全目录分集字幕（突破 10 条上限）、视觉/文件名硬字幕检测（`HardsubDetector`）与迅雷在线字幕时间轴校验（`OnlineSubtitleService`），消除双字幕叠字与切集串轨；支持 `GB18030 / GBK / UTF-16` 乱码修复与原生 ASS/PGS/VobSub 零黑底渲染。
- **外挂字幕自由拖动定位**：Windows、Android 手机/平板、macOS、iOS 支持长按拖动字幕位置（含 `.ass/.ssa` 强制位移开关）与双击复位；Android TV 遥控器大屏模式保持禁用避免误触。

### 5. 影院级丝滑动效、实时码率 HUD 与原画音频修复
- **全新影院交互动效**：海报卡片悬停微放大 + 琥珀流光边框、页面丝滑转场动画、黑曜石琥珀风自定义控件；Windows 端彻底解耦阴影与文字渲染层，消除弹出层文字发虚问题，并解除播放层 IME 锁死。
- **实时视频参数与码率监控 HUD**：播放时实时显示片源通道（区分「原画直链（多线程加速）」与「云端转码」）、真实分辨率与帧率、实时/档位码率（Mbps）、视频编码、色深与色彩空间（SDR / HDR10 / 杜比视界）、音频参数及网络拉流速率（Windows 端按 `I` 键一键开关）。
- **原画无声彻底解决**：Android 优先使用 FFmpeg 音频扩展解码 DTS/TrueHD/E-AC-3，全端内置 2.0 强制立体声下混，Windows/macOS 启用 `reset-on-next-file=aid`。

### 6. Android TV / 投影仪大屏模式 + 外部播放器收敛
- **主流国产投影与电视开箱即用**：自动识别 **极米 / 当贝 / 坚果 / 小米电视 / 索尼 / 当贝盒子 / Nvidia Shield** 等 Android TV / 投影设备（也支持手动切换与触控即时退出大屏模式），提供安全边距、`TvFocusComponents` 高对比双层焦点环、搜索框 D-pad 聚焦与跳出全闭环、目录与合集焦点记忆，以及遥控防弹窗输入体验。
- **外部播放器收敛至详情页**：精简播放控制栏，外部播放器入口统一收归详情页（Android / TV 支持 **Kodi / Nova / MX Player / VLC**；iOS 支持 **Infuse / VidHub / SenPlayer / VLC / nPlayer**；Windows / macOS 支持 **PotPlayer / IINA / VLC / mpv**），并统一经由本机 `LocalStreamProxy` 代理注入鉴权。

### 7. 极速并发刮削、系列合集与本地防和谐锁定
- **4~8 倍并发刮削**：已有封面 8 并发直下，多源搜片 TMDB 8 并发 / 豆瓣+猫眼 4 并发并行运行，支持自适应退避与增量原子落盘，轻松应对千部级片库。
- **文件夹增强、防和谐词与系列合集**：自动沿父级目录识别片名并还原防谐音拆词（如 `黑丨镜` → `黑镜`），识别影视蓝光 `.iso` 并剔除系统镜像；支持 TMDB `belongs_to_collection` 自动合并系列合集；所有手动修改/锁定的条目标记为 `manualLocked`，**绝不修改网盘原始文件**且不被重新刮削或云同步覆盖。

---

## 下载安装（v2.2.0）

请前往 [GitHub Releases v2.2.0](https://github.com/hongyanmo/QuarkBox/releases/tag/v2.2.0) 获取最新版客户端（Apple 端暂保持 [`v2.1.0`](https://github.com/hongyanmo/QuarkBox/releases/tag/v2.1.0)）：

| 平台 | 发布包 / 格式 | 获取方式与说明 |
|---|---|---|
| **Windows (x64)** | `QuarkBox-Windows-x64-Native-v2.2.0.zip` | **v2.2.0 最新版**，解压即用（含 UTF-8 说明文档与 `2.2.0.0` 文件版本元数据） |
| **Android / Android TV** | `QuarkBox-Android-TV-Native-v2.2.0.apk` | **v2.2.0 最新版**，已签名通用 APK（单包同时适配手机 / 平板 / 电视与投影仪） |
| **iOS / iPadOS (16+)** | `QuarkBox-iOS-Native-v2.1.0.ipa` | 暂保持 `v2.1.0`，需在 macOS + Xcode 环境下构建或侧载 |
| **macOS (Apple Silicon)** | `QuarkBox-macOS-arm64-Native-v2.1.0.dmg` | 暂保持 `v2.1.0`，需在 Apple Silicon Mac 上运行 `./build-macos.sh` 构建 |

---

## 目录结构

```text
QuarkBox/
├── native/                     # Windows 原生客户端源码（C# WPF + libmpv + LocalStreamProxy）
├── apple-core/                 # Apple 跨端共享核心 Swift Package（QuarkBoxCore：扫描/代理/同步/刮削）
├── macos/                      # macOS Apple Silicon 原生客户端源码（SwiftUI + libmpv）
│   ├── Package.swift
│   ├── Sources/
│   ├── Resources/
│   ├── build-macos.sh          # 一键编译打包 QuarkBox.app 与 .dmg
│   └── 一键编译打包 QuarkBox.command
├── android-native/             # Android / Android TV & 投影仪原生客户端（Kotlin + Compose + Media3）
│   ├── app/src/main/
│   ├── app/build.gradle.kts
│   └── build-release.bat
├── ios/                        # iOS / iPadOS 16+ 原生客户端（SwiftUI + AVPlayer + QuarkBoxCore）
│   ├── project.yml             # XcodeGen 工程清单
│   ├── Info.plist
│   ├── Sources/
│   └── build-ios.sh            # 一键生成 Xcode 工程 / 编译导出 .ipa
├── shared/
│   └── rules.json              # 四端统一规则真源（硬字幕标签/别名/过滤阈值）
├── tests/                      # 跨平台自动化回归验证脚本（run_all.ps1 / check_apple_swift.py 等 10 套）
├── assets/                     # 跨平台应用图标（.ico / .icns / .png）
├── scripts/
│   ├── build-native.cjs        # Windows 原生编译与纯净分发 zip 打包脚本
│   ├── pack-mac-native-src.cjs # macOS 源码打包脚本（保留 Unix LF 与可执行权限）
│   ├── pack-ios-native-src.cjs # iOS 源码打包脚本（保留 Unix LF 与可执行权限）
│   └── mac-zip.cjs
├── release-manifest.json       # 应用内更新清单（v2.2.0 多端下载源与文件大小索引）
├── CHANGELOG.md                # 完整版本更新日志（含 v2.1.0 → v2.2.0）
└── LICENSE
```

---

## 从源码构建

### Windows（x64）
无需安装 Visual Studio，利用系统内置 `.NET Framework 4.x csc.exe` + Node.js 脚本一键编译：
1. 下载 64 位 `libmpv-2.dll`（可从 [shinchiro/mpv-winbuild-cmake](https://github.com/shinchiro/mpv-winbuild-cmake/releases) 获取）放到 `.cache/libmpv/libmpv-2.dll`。
2. 在项目根目录执行：
   ```bash
   node scripts/build-native.cjs
   ```
3. 构建产物位于 `release/QuarkBox-Native/QuarkBox.exe` 与纯净分发包 `release/QuarkBox-2.2.0-win-x64-native.zip`。

### macOS（Apple Silicon M1–M4）
在 Mac 上安装 Xcode Command Line Tools 与 Homebrew 后，直接双击 `macos/一键编译打包 QuarkBox.command`，或在终端运行：
```bash
cd macos
chmod +x build-macos.sh
./build-macos.sh
```
脚本会自动编译 `arm64` 原生二进制、递归打包 `libmpv.2.dylib` 及依赖库并完成本地 `codesign`，输出 `macos/dist/QuarkBox.app` 与 `macos/dist/QuarkBox-2.1.0-mac-arm64.dmg`。

### Android / Android TV & 投影仪（免 Root）
需要 JDK 17+、Android SDK (API 35) 与 Gradle 8.10+（或直接用 Android Studio 打开 `android-native/`）：
1. （可选）如需正式签名包，在 `android-native/` 下新建 `keystore.properties`（已被 `.gitignore` 忽略，切勿提交），或通过环境变量 `QUARKBOX_KEYSTORE_PATH` / `QUARKBOX_STORE_PASSWORD` / `QUARKBOX_KEY_ALIAS` / `QUARKBOX_KEY_PASSWORD` 注入。
2. 运行构建：
   ```bash
   cd android-native
   gradle assembleRelease --no-daemon
   ```
3. 同一份 APK 同时适配 **手机 / 折叠屏 / 平板 / Android TV / 极米·当贝·坚果·小米投影仪**，自动切换大屏遥控界面。

### iOS / iPadOS（16.0+）
需要 macOS + Xcode 15+（推荐使用 `brew install xcodegen`）：
```bash
cd ios
chmod +x build-ios.sh
./build-ios.sh
```
在打开的 Xcode 工程中选择个人 Apple ID Team 签名即可一键安装到 iPhone / iPad，或通过 AltStore / SideStore / TrollStore 侧载自签 `.ipa`（详见 [ios/README.md](ios/README.md)）。

---

## 常用播放快捷键（Windows / macOS）

| 按键 | 功能 |
|---|---|
| `Space` / `K` | 播放 / 暂停 |
| `←` / `→` | 快退 / 快进 10 秒 |
| `↑` / `↓` / 滚轮 | 调节音量 |
| `M` | 静音切换 |
| `I` | 显示 / 隐藏视频参数与实时码率 HUD |
| `F` / 双击画面 | 进入 / 退出全屏 |
| `Esc` | 关闭弹层 / 退出全屏 / 返回片库 |
| `⌘K` (macOS) | 全局搜索片库 |

---

## 隐私与免责声明

- **零中转服务器**：全部请求由本机客户端直连夸克 / 115 / 百度官方接口，所有 Cookie、片库索引、海报缓存与观看进度均**仅存储在本地设备**；云同步与局域网同步导出亦严格剔除一切鉴权 Cookie 与本地路径。
- 本项目仅供个人学习与管理自有网盘合法影视资料使用，不提供、不存储、不传播任何影视资源内容。请遵守相关法律法规与网盘服务条款。

## License

[MIT License](LICENSE)
