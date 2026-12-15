# QuarkBox 更新日志（Changelog）

本文件记录 QuarkBox 全平台纯原生客户端（Windows / macOS / Android & Android TV / iOS & iPadOS）各正式版本的完整演进与对比清单。

---

## [v2.1.0] - 2026-12-15

`QuarkBox v2.1.0` 是面向真实高码率观影场景、客厅大屏遥控体验与跨端稳定性深度打磨的里程碑版本。相比 `v2.0.0`，本次更新全面攻克了社区集中反馈的原画音频丢失、硬/软字幕叠字、Windows 更新 403、输入法锁死、Android TV 遥控器焦点丢失等问题，重构了夸克 88VIP 限流下的深缓冲代理，上线了外挂字幕自由拖动定位（TV 端保持关闭），并将海报与元数据刮削吞吐量提升 4~8 倍（共重构与优化 120 个核心文件）。

### v2.0.0 → v2.1.0 核心能力对比总览

| 模块领域 | v2.0.0 现状 | v2.1.0 全面升级 |
|---|---|---|
| **底层共享架构** | 各端散落拷贝解析规则；macOS 与 iOS 各自维护一份 Core 源码 | 新增 `apple-core/QuarkBoxCore` 与 `shared/rules.json`，四端阈值零漂移，新增 10 套自动化测试 |
| **原画直链缓冲** | Media3 仅缓存 15s~30s；无磁盘落盘；429/503 易雪崩停播 | Android 288MB / macOS & Win 384MB 磁盘池 + 96~192MB 链式预读 + `Retry-After` 退避 + 4K 防 OOM |
| **字幕识别与防重** | 转码易丢字幕；仅搜 1 层目录；纯文本硬编码易遮挡 | 内嵌 → 全目录精准分集 → 视觉硬字幕检测 → 在线时间轴校验，全链路单字幕输出且防异步竞态 |
| **外挂字幕位置** | 固定底部居中不可调整；部分 ASS 带有黑底遮挡 | Windows/手机/macOS/iOS 自由拖动 + 双击复位 + ASS 强制位移 + 原样式零黑底；Android TV 隔离禁用 |
| **海报与刮削速度** | 单线程串行搜索与顺序下载，大库刮削极慢 | 8 并发直下封面、TMDB 8 / 豆瓣+猫眼 4 并发搜索、自适应退避节流、文件夹/BD-ISO 识别 |
| **原画音频与轨道** | DTS/TrueHD/E-AC-3 原画易无声；切集音轨错乱 | Android 优先 `FFmpegAudioRenderer`；全端支持 2.0 强制立体声下混与 `reset-on-next-file=aid` |
| **TV 遥控器与 IME** | 右侧区常无法聚焦；退出子页光标乱跳；输入法关不掉 | 高对比焦点环、防过扫描、目录/合集/搜索 D-pad 全闭环、触控退出 TV 模式、全端防 IME 锁死 |
| **跨端同步与外播** | 无多端片库同步；播放栏外部播按钮直连常 403 失败 | 新增云端 + 局域网同步（按 `fid` 独立进度）；外部播收归详情页并统一走 `LocalStreamProxy` |
| **应用内自动更新** | 直调 GitHub REST API 频繁触发 403 限流；Win10 TLS 兼容报错 | Web 重定向 → CDN 清单 → API 三级降级；Win10 TLS 1.2/1.3 兼容；macOS 原子备份回滚 |

---

### 详细更新内容

#### 1. 架构升级与多端一致性基线
- **Apple 核心模块统一（`apple-core/QuarkBoxCore`）**：将 `AppStore`、`LibraryScanner`、`LocalStreamProxy`、`MediaParser`、`MetadataService`、`QuarkClient`、`Netdisk115Client` 等全部收拢至 `QuarkBoxCore`，macOS 与 iOS 共用同一套核心并采用 `NSRecursiveLock` 线程安全隔离。
- **四端单一规则真源（`shared/rules.json`）**：硬字幕文件标签、中文别名归一化、过滤规则与核心阈值同步打包进 Android assets、Windows 输出目录与 Apple Bundle。
- **自动化质量防线（`tests/`）**：新增 `run_all.ps1` 与 `check_apple_swift.py` 等 10 套测试脚本，覆盖代理续传、云端合并、字幕时间轴、刮削分集、TV 焦点、跨模块 Swift 可见性检查。

#### 2. 夸克 88VIP 原画直链深度缓冲与防限流引擎
针对 88VIP 高峰期瞬时限速导致的“前 15~30 秒缓冲一播完就卡住”，从播放器缓冲策略和本地分片代理两层同时入手彻底重构：
- **多级分片磁盘缓冲池**：Android 新增最大 288MB/流（`qb_stream_cache`）、macOS 与 Windows 新增最大 384MB/流的本地磁盘缓存与 32~96MB 热内存 LRU（可用磁盘空间低于 256MB 时自动降级保护），并在 `UnregisterStream` / 启动时清理过期缓存。
- **96MB~192MB 动态链式预读**：标准流默认预读 96MB，大文件（>2GB）自动扩至 192MB（macOS 达 160~224MB）；分片写完立即异步串联续拉，避免播放器暂停读取期间代理停滞。
- **88VIP 429/503 退避与 HTTP 206 严格校验**：全端解析服务端 `Retry-After`（支持秒数与 HTTP-Date），触发退避时保底 20 秒冷却并将并发收敛至 2；严检 HTTP `206` 与 `Content-Range` 避免 `200 OK` 全文流挤爆内存；重构 `RefreshAuth` 原子刷新直链与 Cookie。
- **播放器大缓冲与防 OOM 调优**：Windows/macOS 将 `libmpv` 参数调优至 `demuxer-max-bytes=512MiB`、`cache-secs=240` 并开启断线自动重连；Android 修复常规设备 `DefaultLoadControl` 在 4K 原盘下无视 160MB 上限导致 OOM 的风险，低内存 TV 盒子严控 88MB 以 byte 优先。

#### 3. 智能单字幕体系与硬字幕隔离
- **四级唯一优先级链路**：播放开场严格按【① 优先中文内嵌软字幕 → ② 网盘同目录与多层 `Subs/字幕/Season` 目录精准分集字幕 → ③ 视觉+文件名硬字幕识别（`HardsubDetector`）→ ④ 迅雷在线字幕时间轴探针校验（`OnlineSubtitleService`）】决策，保证同一时刻只呈现一条时间轴正确的字幕。
- **精准分集与剧集防误挂**：收集全部字幕轨不截断（突破 10 条限制），支持 `[01]`、`【02】`、`第五集`、RARBG 上级目录名等识别；缺少对应集数时宁可留空（保留列表供手选）也不误挂花絮字幕。
- **零黑底原生 ASS/SRT 渲染**：四端均去除外挂/内嵌文字字幕的强制黑色半透明底框，采用纯文本描边+阴影呈现，macOS/Windows 保留 `ASS` 原生排版与字体。
- **硬字幕隔离与异步防串轨**：打通已缓存/检测到的 `detectedHardsub` 状态拦截（不再绕过到内嵌/网盘软字幕造成双字幕叠字），加入 `subtitleRevision`、`loadGeneration` 与 `userManualSubOverride` 校验消除切集/切清晰度时的异步竞态覆盖。

#### 4. 外挂字幕自由拖动与定位持久化（除 Android TV 外全端支持）
- **Windows（`PlayerOverlayWindow.cs`）**：激活外挂字幕后支持直接按住拖动垂直位置与左/中/右对齐、双击复位、菜单 ±5% 微调，并在拖动偏移时动态切换 `sub-ass-override=force` 让 `.ass/.ssa` 字幕也能真实移动；优化命中热区不再遮挡底部控栏唤醒与全屏双击。
- **Android 手机/平板（`PlayerActivity.kt`）**：实现 2D 自由拖动并持久化 `subtitleOffsetXFrac` / `subtitleOffsetYFrac`，支持双击复位与抽屉微调，拖动时暂停 HUD 自动隐藏防跳变，锁屏后仍保持用户偏移位置，且不影响 ASS 顶部 `\an8` 字幕；**Android TV / 遥控器模式（`!effectiveTvMode`）严格保持禁用**。
- **macOS & iOS（`PlayerView.swift` / `PlayerViewIOS.swift`）**：macOS 拖动时锁定水平锚点防跳变并支持 `sub-ass-override` 位移；iOS 支持屏幕相对偏移拖动、双击复位与设置面板微调，同样保护 `\an8` 顶部字幕，切换为内嵌/关闭字幕时自动恢复标准布局。

#### 5. 海报极速并发刮削、目录增强与系列合集
- **4~8 倍并发刮削流水线**：拆分“已有远程封面直下（8 并发）”与“多源搜索匹配（TMDB 8 并发 / 豆瓣+猫眼 4 并发）”；豆瓣 Rexxar、Suggest 与猫眼并行请求并采用 360ms→950ms 自适应退避限流。
- **原子落盘与手动锁定保护**：全端改为每 4 条或每 800ms 增量存盘，避免进度丢失；批处理存盘前先合并用户在界面上的 `manualLocked` 手动修改与删片操作，防止后台刮削覆盖人工成果；Windows 使用 `LibraryLock` + `File.Replace` 彻底解决并发写盘冲突。
- **文件夹增强刮削、系列合集与蓝光 ISO**：支持父目录名识别（如 `/黑丨镜/01.mkv` 防谐音拆词）、基于 TMDB `belongs_to_collection` 自动聚拢系列合集、以及识别影视蓝光 `.iso` 并剔除 OS 安装镜像。

#### 6. 跨设备片库云同步与局域网互通
- **跨设备状态无缝接力**：支持夸克云盘加密目录快照同步与局域网扫码直连同步；播放进度精细到单集 `fid` 独立按时间戳合并（新旧设备互不覆盖），片库同步导入先合并后推送，`manualLocked` 拥有最高合并优先级。
- **隐私与安全防护**：导出同步 JSON 彻底零 Cookie、零密钥、零本地路径；远端拉取或解析异常时直接中止推送防止覆盖云端快照；局域网 PIN 验证连续错 5 次锁定防爆破。

#### 7. 原画音轨无声修复、Android TV 遥控器全闭环与 IME 防卡死
- **原画音频彻底修复**：Android 原画播放优先启用 `EXTENSION_RENDERER_MODE_PREFER` 调起 FFmpeg 解码 DTS/TrueHD，内置 2.0 强制立体声下混；Windows/macOS 启用 `reset-on-next-file=aid` 与立体声下混开关，切文件/清晰度不串轨、不丢声。
- **Android TV 遥控器体系完善**：新增 `TvFocusComponents.kt`（琥珀金-白双层高对比焦点环、安全边距滚动与遥控防弹窗输入框 `TvSafeTextField`）；打通侧边栏到右侧全页面聚焦、文件夹进出焦点记忆、合集进出恢复、以及修复搜索框 D-pad 聚焦/跳出死锁；触摸操作即时退出 TV 模式。
- **全端输入法（IME）防卡死**：Windows 为视频窗口与覆盖层解除 IME 绑定并兼容 `Key.ImeProcessed` 快捷键；Android 播放页配置 `stateAlwaysHidden`、扫码登录销毁 WebView 前先隐输入法。

#### 8. 外部播放器收口、应用内更新防 403 与安装包完善
- **外部播放器架构收敛**：全端移除播放器控制栏冗余的外部播按钮，仅保留详情页“外部播放器”入口；Windows（PotPlayer/VLC/mpv）与 macOS（IINA/VLC/mpv）统一经 `LocalStreamProxy` 本地代理注入鉴权并同步更新 115 Cookie。
- **应用内更新三重防限流与安装包完善**：全端升级为“GitHub 网页重定向 → CDN `release-manifest.json` → REST API”三级策略，Windows 独立兼容 Win10 TLS 1.2/1.3，macOS 更新脚本引入 `.qb_bak` 原子备份校验与失败回滚；Windows 打包脚本补齐 `使用说明.txt` UTF-8 编码与 `2.1.0.0` 文件版本元数据。

---

## [v2.0.0]

- 统一 Windows、macOS、Android / Android TV、iOS / iPadOS 四端为纯原生架构与统一版本号 `v2.0.0`。
- 新增 夸克 + 115 双网盘支持与跨云同片智能合并卡片。
- 初次引入 `LocalStreamProxy` 多线程分片原画加速引擎、实时码率 HUD、黑曜石琥珀影院级 UI 动效，以及 Android TV / 投影仪大屏模式与原生 SwiftUI iOS 客户端。
