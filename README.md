# QuarkBox · 纯原生全平台双网盘私人影院（夸克 + 115）

<p align="center">
  <strong>零中转服务器 · 零浏览器内核 · 100% 纯原生全平台（Windows / macOS / Android &amp; Android TV / iOS &amp; iPadOS）</strong><br/>
  直连你的夸克网盘与 115 网盘，自动跨云同片合并与豆瓣/猫眼智能刮削，内置多线程原画直链加速引擎、实时码率 HUD、影院级丝滑动效，以及投影仪/电视遥控器大屏适配。
</p>

<p align="center">
  <img src="https://img.shields.io/badge/Version-v2.1.0-F5B547?style=flat-square" alt="v2.1.0" />
  <img src="https://img.shields.io/badge/Windows-WPF%20%2B%20libmpv-0078D6?style=flat-square&logo=windows" alt="Windows" />
  <img src="https://img.shields.io/badge/macOS-SwiftUI%20%2B%20libmpv%20(arm64)-000000?style=flat-square&logo=apple" alt="macOS" />
  <img src="https://img.shields.io/badge/Android%20%2F%20TV-Compose%20%2B%20Media3-3DDC84?style=flat-square&logo=android" alt="Android / TV" />
  <img src="https://img.shields.io/badge/iOS%20%2F%20iPadOS-SwiftUI%20%2B%20AVPlayer-147EFB?style=flat-square&logo=apple" alt="iOS / iPadOS" />
  <img src="https://img.shields.io/badge/License-MIT-blue?style=flat-square" alt="MIT License" />
</p>

---

## v2.1.0 核心优势

### 1. 全平台纯原生架构（统一版本号 `v2.1.0`）
彻底告别 Electron、WebView 与后台常驻服务，四端全部采用操作系统原生 UI 与硬件解码管线：

| 平台 | 技术栈 | 视频解码与加速引擎 | 统一版本 |
|---|---|---|---|
| **Windows (x64)** | C# WPF (DirectX) | 原生 `libmpv-2.dll`（`gpu-next`/`libplacebo` + D3D11 硬解 + `LocalStreamProxy`） | `v2.1.0` |
| **macOS (Apple Silicon M1–M4)** | SwiftUI + AppKit + C Bridge | 原生 `libmpv.2.dylib`（VideoToolbox 硬解 + `LocalStreamProxy`） | `v2.1.0` |
| **Android / Android TV & 投影仪** | Kotlin + Jetpack Compose | Media3 (ExoPlayer) + `LocalStreamProxy` + 遥控焦点导航 + 外部播放器联动 | `v2.1.0` |
| **iOS / iPadOS (16+)** | SwiftUI + AVKit + Network | Apple VideoToolbox (`AVPlayer`) + `LocalStreamProxy` + Infuse/VidHub/VLC 一键唤起 | `v2.1.0` |

### 2. 夸克 + 115 双网盘深度联动 & 跨云同片智能合并
- **双云盘同库共存**：四端全面支持 **夸克网盘** 与 **115 网盘**（扫码登录 / 网页登录 / Cookie 登录），可自由勾选双云目录同步入库。
- **跨云同片自动合并（拒绝重复卡片）**：当同一部电影或同一套剧集同时存在于夸克网盘与 115 网盘时，QuarkBox 自动将其合并为**唯一一张海报卡片**，打上「夸克 · 115」双源徽标；进入详情页后可按「全部 / 夸克 / 115」自由切换播放通道，多季剧集同集自动择优去重。

### 3. 内置 `LocalStreamProxy` 多线程有界分片加速（攻克原画直链卡顿）
- **突破 `23018` 与单连接限速**：全平台采用 PC 客户端协议请求原画直链并内置零权限本地多线程分片加速代理（6–8 并发有界 2MB Range 预取 + 首包 256KB 快速起播 + 文件尾 Cues 瞬间定位 + 严格内存上限），让 4K 原画 MKV / MP4 彻底告别单连接限速转圈，流畅满速播放并完整保留内嵌字幕与 HDR / 杜比视界原画质。

### 4. 影院级丝滑动效、高清锐利 HUD 与画面微调
- **全新影院交互动效**：海报卡片悬停微放大 + 琥珀流光边框、页面丝滑转场动画、黑曜石琥珀风自定义控件；Windows 端彻底解耦阴影与文字渲染层，彻底消除弹出层文字发虚问题。
- **实时视频参数与码率监控 HUD**：播放时实时显示片源通道（清晰区分「原画直链（多线程加速）」与「云端转码」）、真实分辨率与帧率、实时/档位码率（Mbps）、视频编码、色深与色彩空间（SDR / HDR10 / 杜比视界）、音频参数及网络拉流速率（Windows 端按 `I` 键一键开关）。
- **画面参数调节**：支持亮度、对比度、饱和度、伽马与画面比例（自动 / 铺满 / 16:9 / 21:9 / 4:3）实时调节与一键重置。

### 5. Android TV / 投影仪大屏模式 + 外部播放器生态
- **主流国产投影与电视开箱即用**：自动识别 **极米 / 当贝 / 坚果 / 小米电视 / 索尼 / 当贝盒子 / Nvidia Shield** 等 Android TV / 投影设备（也支持在设置中手动切换大屏模式），提供 38dp 过扫描安全边距、大屏左侧导航与遥控器焦点高亮环、大屏默认扫码登录。
- **完整遥控器快捷键**：方向键、确认键、菜单键（呼出画质/选集/信息面板）、信息键（实时码率 HUD）、返回键、媒体播放/暂停与快进/快退键全适配。
- **外部播放器无缝联动**：Android / TV 支持一键唤起 **Kodi / Nova Video Player / MX Player / VLC**；iOS / iPadOS 支持一键唤起 **Infuse / VidHub / SenPlayer / VLC / nPlayer**，并自动经由本机 `LocalStreamProxy` 代理注入鉴权头与多线程加速，硬解真蓝光原盘与杜比视界 P7 无压力。

### 6. 文件夹名增强刮削 + 本地防和谐改名锁定
- **文件夹名自动回退识别**：针对片名写在文件夹上、文件只叫 `01.mkv` / `EP01.mp4` 等常见网盘结构，自动沿父级目录智能识别片名并跳过 `4K修复` / `全弹幕版` / `内嵌双语字幕` 等技术修饰文件夹。
- **本地改名与永久锁定（防和谐）**：针对含乱码防伪或拼音缩写的极端片名，可点击「编辑片名 / 手动识别」直接修改本地片名或重新匹配豆瓣/猫眼海报；所有修改仅保存在本机并打上 `ManualLocked`，**绝不修改网盘原始文件名**，重新扫描片库也不会被覆盖。
- **全能字幕与杜比视界**：自动关联云盘外挂字幕并修复 `GB18030 / GBK / UTF-16` 乱码；完整支持 MKV/MP4 内嵌多语字幕与 PGS/VobSub 位图字幕；Windows 端启用 `vo=gpu-next`（`libplacebo`）支持杜比视界 P5 / P8 / P7 色调映射不偏色。

---

## 目录结构

```text
QuarkBox/
├── native/                     # Windows 原生客户端源码（C# WPF + libmpv + LocalStreamProxy）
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
├── ios/                        # iOS / iPadOS 16+ 原生客户端（SwiftUI + AVPlayer + LocalStreamProxy）
│   ├── project.yml             # XcodeGen 工程清单
│   ├── Info.plist
│   ├── Sources/
│   └── build-ios.sh            # 一键生成 Xcode 工程 / 编译导出
├── assets/                     # 跨平台应用图标（.ico / .icns / .png）
├── scripts/
│   ├── build-native.cjs        # Windows 原生编译与纯净分发 zip 打包脚本
│   ├── pack-mac-native-src.cjs # macOS 源码打包脚本（保留 Unix LF 与可执行权限）
│   ├── pack-ios-native-src.cjs # iOS 源码打包脚本（保留 Unix LF 与可执行权限）
│   └── mac-zip.cjs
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
3. 构建产物位于 `release/QuarkBox-Native/QuarkBox.exe` 与纯净分发包 `release/QuarkBox-2.1.0-win-x64-native.zip`。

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

- **零中转服务器**：全部请求由本机客户端直连夸克 / 115 官方接口，所有 Cookie、片库索引、海报缓存与观看进度均**仅存储在本地设备**。
- 本项目仅供个人学习与管理自有网盘合法影视资料使用，不提供、不存储、不传播任何影视资源内容。请遵守相关法律法规与网盘服务条款。

## License

[MIT License](LICENSE)
