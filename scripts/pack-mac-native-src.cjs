'use strict';

const fs = require('node:fs');
const path = require('node:path');
const mz = require('./mac-zip.cjs');

const ROOT = path.join(__dirname, '..');
const MACOS_DIR = path.join(ROOT, 'macos');
const APPLE_CORE_DIR = path.join(ROOT, 'apple-core');
const RELEASE_DIR = path.join(ROOT, 'release');
const OUT_ZIP = path.join(RELEASE_DIR, 'QuarkBox-2.1.0-mac-arm64-native-src.zip');

// 1. Copy icon.icns into macos/Resources/
const srcIcon = path.join(ROOT, 'assets', 'icon.icns');
const dstIcon = path.join(MACOS_DIR, 'Resources', 'icon.icns');
if (fs.existsSync(srcIcon)) {
  fs.mkdirSync(path.dirname(dstIcon), { recursive: true });
  fs.copyFileSync(srcIcon, dstIcon);
}

// 2. Ensure Unix LF line endings on all text/script/code files in macos/ & apple-core/
const TEXT_EXTS = new Set(['.swift', '.c', '.h', '.sh', '.command', '.plist', '.md', '.yml', '.yaml', '.json']);
const EXEC_EXTS = new Set(['.sh', '.command']);

function collectEntries(dir, prefix, entries) {
  const items = fs.readdirSync(dir, { withFileTypes: true });
  for (const item of items) {
    if (item.name === '.build' || item.name === 'dist' || item.name === 'build' || item.name === '.DS_Store') continue;
    const full = path.join(dir, item.name);
    const rel = prefix ? `${prefix}/${item.name}` : item.name;
    if (item.isDirectory()) {
      entries.push(mz.dirEntry(`${rel}/`));
      collectEntries(full, rel, entries);
    } else if (item.isFile()) {
      const ext = path.extname(item.name).toLowerCase();
      let buf = fs.readFileSync(full);
      if (TEXT_EXTS.has(ext) || item.name === 'Package.swift') {
        const lf = buf.toString('utf8').replace(/\r\n/g, '\n');
        buf = Buffer.from(lf, 'utf8');
        fs.writeFileSync(full, buf); // Keep workspace copy Unix LF too
      }
      const mode = EXEC_EXTS.has(ext) ? mz.MODE_EXEC : mz.MODE_FILE;
      entries.push(mz.bufferEntry(rel, buf, mode));
    }
  }
}

const entries = [mz.dirEntry('QuarkBox-macOS/')];
collectEntries(MACOS_DIR, 'QuarkBox-macOS', entries);
if (fs.existsSync(APPLE_CORE_DIR)) {
  entries.push(mz.dirEntry('apple-core/'));
  collectEntries(APPLE_CORE_DIR, 'apple-core', entries);
}

fs.mkdirSync(RELEASE_DIR, { recursive: true });
mz.writeZip(OUT_ZIP, entries);
const sizeKb = (fs.statSync(OUT_ZIP).size / 1024).toFixed(1);
console.log(`[pack-mac-native-src] 打包完成：${OUT_ZIP} (${sizeKb} KB, ${entries.length} 个条目)`);
