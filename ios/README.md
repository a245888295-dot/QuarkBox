# QuarkBox iOS / iPadOS 原生客户端（v2.1.0）

纯原生 **SwiftUI + AVFoundation + Network.framework** 打造的 iPhone & iPad 零服务端私人影院客户端（iOS 16.0+），与 Windows / macOS / Android(TV) 保持 100% 核心能力同步。

## 核心特性

- **夸克网盘 + 115 网盘双云接入**：支持内置 `WKWebView` 网页一键登录、扫码登录与 Cookie 登录，全部凭据仅存于本机应用沙盒。
- **双网盘同片智能合并**：夸克与 115 存在同一部电影/剧集时自动合并为单张海报，详情页可一键切换「自动最优 / 夸克网盘 / 115 网盘」。
- **内置多线程原画直链加速代理（`LocalStreamProxy`）**：基于 Apple `Network.framework` 的零权限本地 2MB 有界分片并行预取代理，将夸克非 SVIP 单连接限速拉升数倍，流畅直连高码率原片。
- **原生 VideoToolbox 硬解播放器 + 外部播放器联动**：
  - 内置 `AVPlayer` 硬解（支持 HDR10 / 杜比视界 P5 & P8 / AirPlay 投屏 / 后台音频 / 手势调亮度与快进 / 实时视频参数与码率 HUD / 外挂 SRT·ASS·VTT 实时渲染）；
  - 针对 MKV Remux / DTS-HD / 杜比视界 P7 等特殊封装，支持在详情页或播放页一键唤起 **Infuse / VidHub / SenPlayer / VLC / nPlayer**（自动经由本地加速代理注入 Cookie 与客户端 UA）。
- **iPhone + iPad 自适应影院界面**：iPhone 底部黑曜石标签栏，iPad 自动切换侧边栏 + 多列海报墙 + 双栏详情页。

## 直接安装 `.ipa`（推荐）

从 [GitHub Releases](https://github.com/hongyanmo/QuarkBox/releases) 下载 `QuarkBox-iOS-Native-v<版本号>.ipa`：

- **巨魔 TrollStore**：空投或保存到「文件」后直接用 TrollStore 永久安装，无需 7 天续签；
- **AltStore / SideStore / Sideloadly / 爱思助手**：在电脑或设备端导入该 `.ipa`，使用个人 Apple ID 自签后安装到 iPhone / iPad。

## 在 macOS + Xcode 上从源码构建与安装

1. 安装依赖（需 macOS + Xcode 15+）：
   ```bash
   brew install xcodegen
   ```
2. **方式 A：直接连数据线签名安装到 iPhone / iPad（免费个人 Apple ID 即可）**
   ```bash
   cd ios
   chmod +x build-ios.sh
   ./build-ios.sh --open
   ```
   在 Xcode 的 `Signing & Capabilities` 中选择你的 Personal Team，连接 iPhone / iPad 点击 Run 即可安装。
3. **方式 B：一键打包未签名 `.ipa`（适用于 TrollStore / AltStore / SideStore / Sideloadly / 爱思助手）**
   ```bash
   cd ios
   ./build-ios.sh
   ```
   产物输出在 `ios/build/QuarkBox-iOS-Native-v2.1.0.ipa`。
