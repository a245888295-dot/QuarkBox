'use strict';

/**
 * 构建 QuarkBox 2.0 原生 Windows 桌面客户端（纯原生 WPF + libmpv-2.dll）
 *
 * 特点：
 *   - 零浏览器内核（不依赖 Chrome / Edge / WebView2 / Electron / Qt）
 *   - 零 Node.js（无需打包 89MB node.exe 与后台本地端口服务）
 *   - 原生 DirectX WPF 界面 + 原生 libmpv 硬件解码（D3D11）与 libass 字幕渲染
 *
 * 用法：
 *   node scripts/build-native.cjs
 */

const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const { spawnSync } = require('node:child_process');

const ROOT = path.join(__dirname, '..');
const NATIVE_DIR = path.join(ROOT, 'native');
const OUT_ROOT = path.join(ROOT, 'release');
const STAGE = path.join(OUT_ROOT, 'QuarkBox-Native');
const STAGE_NAME = 'QuarkBox-Native';
const VERSION = '2.2.0';

const FW_DIR = path.join(
  process.env.SystemRoot || 'C:\\Windows',
  'Microsoft.NET',
  'Framework64',
  'v4.0.30319'
);
const CSC = path.join(FW_DIR, 'csc.exe');
const WPF_DIR = path.join(FW_DIR, 'WPF');
const LIBMPV_CACHE = path.join(ROOT, '.cache', 'libmpv', 'libmpv-2.dll');

function log(msg) {
  console.log(`[native-build] ${msg}`);
}

function copyTree(from, to) {
  if (!fs.existsSync(from)) return;
  fs.mkdirSync(to, { recursive: true });
  for (const e of fs.readdirSync(from, { withFileTypes: true })) {
    const s = path.join(from, e.name);
    const d = path.join(to, e.name);
    if (e.isDirectory()) copyTree(s, d);
    else fs.copyFileSync(s, d);
  }
}

function main() {
  const t0 = Date.now();
  log(`构建 QuarkBox Native ${VERSION}（纯原生 Windows WPF + libmpv）`);

  if (!fs.existsSync(CSC)) {
    throw new Error(`找不到 C# 编译器：${CSC}`);
  }
  if (!fs.existsSync(LIBMPV_CACHE)) {
    throw new Error(`找不到 libmpv-2.dll：${LIBMPV_CACHE}`);
  }

  // 备份本地已有登录数据（优先取 QuarkBox-Native，其次从旧版 release/QuarkBox 继承）
  const localDataDir = path.join(STAGE, 'userdata', 'data');
  const legacyDataDir = path.join(OUT_ROOT, 'QuarkBox', 'userdata', 'data');
  const dataBackup = path.join(ROOT, '.tmp', 'native-data-bak-' + Date.now());
  let backedUp = false;
  if (fs.existsSync(localDataDir)) {
    copyTree(localDataDir, dataBackup);
    backedUp = true;
    log('已临时备份本地 userdata/data');
  } else if (fs.existsSync(legacyDataDir)) {
    copyTree(legacyDataDir, dataBackup);
    backedUp = true;
    log('已从旧版 release/QuarkBox 继承登录态与片库数据');
  }

  fs.rmSync(STAGE, { recursive: true, force: true });
  fs.mkdirSync(STAGE, { recursive: true });

  const sources = fs
    .readdirSync(NATIVE_DIR)
    .filter((f) => f.endsWith('.cs'))
    .sort()
    .map((f) => path.join(NATIVE_DIR, f));

  const outExe = path.join(STAGE, 'QuarkBox.exe');
  const assemblyInfoPath = path.join(os.tmpdir(), 'QuarkBox.AssemblyInfo.' + process.pid + '.cs');
  const assemblyInfo = [
    'using System.Reflection;',
    '[assembly: AssemblyVersion("2.2.0.0")]',
    '[assembly: AssemblyFileVersion("2.2.0.0")]',
    '[assembly: AssemblyInformationalVersion("2.2.0")]'
  ].join('\r\n') + '\r\n';
  fs.writeFileSync(assemblyInfoPath, assemblyInfo, 'utf8');
  const args = [
    '/nologo',
    '/target:winexe',
    '/platform:x64',
    '/optimize+',
    '/utf8output',
    `/out:${outExe}`,
    `/lib:${FW_DIR}`,
    `/lib:${WPF_DIR}`,
    '/reference:PresentationFramework.dll',
    '/reference:PresentationCore.dll',
    '/reference:WindowsBase.dll',
    '/reference:System.Xaml.dll',
    '/reference:System.Net.Http.dll',
    '/reference:System.Numerics.dll',
    '/reference:System.Web.Extensions.dll',
    '/reference:System.IO.Compression.dll',
    '/reference:System.IO.Compression.FileSystem.dll',
    `/win32icon:${path.join(ROOT, 'assets', 'icon.ico')}`,
    assemblyInfoPath,
    ...sources
  ];

  log(`编译 ${sources.length} 个 C# 源文件…`);
  let res;
  try {
    res = spawnSync(CSC, args, { encoding: 'utf8' });
  } finally {
    try { fs.rmSync(assemblyInfoPath, { force: true }); } catch {}
  }
  if (res.stdout && res.stdout.trim()) console.log(res.stdout.trim());
  if (res.stderr && res.stderr.trim()) console.error(res.stderr.trim());
  if (res.error) throw res.error;
  if (res.status !== 0) {
    throw new Error(`编译失败（退出码 ${res.status}）`);
  }
  log(`  QuarkBox.exe  ${(fs.statSync(outExe).size / 1024).toFixed(0)} KB`);

  // 复制 libmpv-2.dll 原生视频引擎与共享规则 rules.json
  const destDll = path.join(STAGE, 'libmpv-2.dll');
  fs.copyFileSync(LIBMPV_CACHE, destDll);
  log(`  libmpv-2.dll  ${(fs.statSync(destDll).size / 1024 / 1024).toFixed(1)} MB`);

  const srcRules = path.join(ROOT, 'shared', 'rules.json');
  if (fs.existsSync(srcRules)) {
    fs.copyFileSync(srcRules, path.join(STAGE, 'rules.json'));
  }

  // 写入简洁说明
  const readme = `QuarkBox ${VERSION} · 纯原生三网盘私人影院（Windows x64）

架构与 v2.2.0 核心特性
----------------------
- 100% 原生 Windows 应用（WPF DirectX 界面 + libmpv 硬件解码引擎），零浏览器内核、零 Node.js
- 夸克网盘 + 115 网盘 + 百度网盘三云深度联动，支持同片跨云去重与同步选择弹窗、详情页一键切换片源
- 「自设计私人影院」自定义文件夹与拖拽整理模式：自由新建文件夹、拖拽/点选归类影片与系列合集，封面自动继承
- 内置 LocalStreamProxy 多线程有界分片加速引擎，攻克原画直链限速瓶颈，流畅直出 4K HDR / 杜比视界
- 实时视频参数与码率监控 HUD（按 I 键开关）+ 亮度/对比度/饱和度/伽马与画面比例调节
- 原生 libass + PGS/VobSub 全能字幕渲染（外挂字幕自由拖动 + MKV/MP4 内嵌无缝切换）
- 支持文件夹名增强刮削 + 本地防和谐手动改名与永久锁定

使用方式
--------
1. 解压压缩包到任意文件夹（例如 D:\\QuarkBox）
2. 双击 QuarkBox.exe
3. 手机夸克 / 115 / 百度网盘 App 扫码或 Cookie 登录即可自动构建私人海报墙

快捷键（播放时）
----------------
  空格 / K      播放 / 暂停
  ← / →        后退 / 快进 10 秒
  ↑ / ↓ / 滚轮  调节音量
  M             静音
  I             显示 / 隐藏视频参数与实时码率 HUD
  F / 双击画面  全屏 / 退出全屏
  Esc           关闭菜单 / 退出全屏 / 返回片库
`;
  fs.writeFileSync(path.join(STAGE, '使用说明.txt'), readme, 'utf8');

  // 压缩纯净分发包（不含个人 userdata）
  const zipPath = path.join(OUT_ROOT, `QuarkBox-${VERSION}-win-x64-native.zip`);
  fs.rmSync(zipPath, { force: true });
  log('正在压缩分发包…');
  const psScript = [
    'Add-Type -AssemblyName System.IO.Compression.FileSystem',
    '$stage = $env:QB_ZIP_STAGE',
    '$zip = $env:QB_ZIP_PATH',
    '[System.IO.Compression.ZipFile]::CreateFromDirectory($stage, $zip, [System.IO.Compression.CompressionLevel]::Optimal, $true, [System.Text.Encoding]::UTF8)'
  ].join('; ');
  const z = spawnSync(
    'powershell.exe',
    ['-NoProfile', '-NonInteractive', '-Command', psScript],
    {
      encoding: 'utf8',
      env: Object.assign({}, process.env, { QB_ZIP_STAGE: STAGE, QB_ZIP_PATH: zipPath })
    }
  );
  if (z.status !== 0) {
    log('警告：压缩失败：' + (z.stderr || z.stdout || z.error));
  } else {
    log(`  ${path.basename(zipPath)}  ${(fs.statSync(zipPath).size / 1024 / 1024).toFixed(1)} MB`);
  }

  // 还原本地 userdata/data，用户直接双击即可保留登录态与片库
  if (backedUp) {
    copyTree(dataBackup, localDataDir);
    fs.rmSync(dataBackup, { recursive: true, force: true });
    log('已还原本地 userdata/data（压缩包内保持纯净不含个人数据）');
  }

  log(`全部完成，耗时 ${((Date.now() - t0) / 1000).toFixed(1)} 秒`);
  log(`可执行目录：${STAGE}`);
  log(`纯净压缩包：${zipPath}`);
}

try {
  main();
} catch (err) {
  console.error('[native-build] 失败:', err.message);
  process.exit(1);
}
