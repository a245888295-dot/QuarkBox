# QuarkBox 2.3 · macOS Apple Silicon (M1 / M2 / M3 / M4) 原生版

纯原生 **SwiftUI + AppKit + OpenGL/VideoToolbox + libmpv** 桌面应用，零浏览器、零 Electron、零 Node.js。

## 核心特性
- **M1+ VideoToolbox 硬件解码**：直接硬解夸克网盘 4K HDR / 10-bit HEVC / HLS（`.m3u8`）视频流，CPU 占用极低。
- **精准分辨率无缝切换**：支持 4K / 2K / 超清 / 高清 / 流畅自由切换，精确保持当前播放进度与外挂字幕。
- **原生 `libass` 字幕渲染**：自动识别并转码 GB18030 / GBK / UTF-16 / UTF-8（含双编码乱码自动修复），支持云端外挂字幕、内嵌字幕轨、本地字幕选取与拖放、实时字号与同步延迟微调。
- **Obsidian Cinema 商业影院 UI**：原生深色标题栏、夸克 App 扫码登录（CoreImage 原生二维码）与 Cookie 登录、精选轮播、继续观看、片库筛选、豆瓣/WMDB 自动刮削、断点续播、`⌘K` 全局搜索。
- **跨平台数据互通**：数据保存在 `~/Library/Application Support/QuarkBox`，与 Windows 原生版 `userdata/data` 中的 `config.json`、`library.json`、`progress.json` 完全兼容。

## 一键编译打包为独立 `QuarkBox.app` 和 `.dmg`

将本 `macos` 文件夹复制到你的 M1 Mac 后：

### 方式一：双击一键打包（最简单）
直接双击 **`一键编译打包 QuarkBox.command`**。

> 如首次双击提示“无法打开，因为来自身份不明的开发者”，右键该文件 → 点击 **打开**，或在终端执行：
> ```bash
> chmod +x build-macos.sh "一键编译打包 QuarkBox.command"
> ./build-macos.sh
> ```

### 方式二：终端执行
```bash
cd macos
./build-macos.sh
```

脚本会自动完成以下全部步骤：
1. 检查 Swift / Xcode Command Line Tools；
2. 检查并按需通过 Homebrew 安装 `mpv`（仅首次打包需要）；
3. 编译 Apple Silicon `arm64` 原生 Release 二进制（无需 SwiftPM 联网下载依赖，约 10–20 秒）；
4. 递归打包 `libmpv.2.dylib` 及所有依赖动态库进 `QuarkBox.app/Contents/Frameworks`，并完成 Apple Silicon 必需的 `codesign` 本地签名；
5. 输出独立可分发的 **`dist/QuarkBox.app`** 与 **`dist/QuarkBox-2.1.0-mac-arm64.dmg`**（拖入「应用程序」后即可脱离 Homebrew 在任意 M1/M2/M3/M4 Mac 上独立运行）。

## 常用快捷键
- `Space`：播放 / 暂停
- `←` / `→`：快退 / 快进 10 秒
- `↑` / `↓`：调节音量
- `M`：静音切换
- `F` 或双击画面：进入 / 退出全屏
- `Esc`：关闭菜单 / 退出全屏 / 返回片库
- `⌘K`：全局搜索片库
- `⌘R`：立即同步扫描夸克网盘
