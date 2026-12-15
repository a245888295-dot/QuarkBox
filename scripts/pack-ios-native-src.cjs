'use strict';

/**
 * 打包 QuarkBox iOS / iPadOS 原生 SwiftUI 客户端纯净源码归档
 * 用法：node scripts/pack-ios-native-src.cjs
 */

const fs = require('node:fs');
const path = require('node:path');
const mz = require('./mac-zip.cjs');

const ROOT = path.join(__dirname, '..');
const IOS_DIR = path.join(ROOT, 'ios');
const APPLE_CORE_DIR = path.join(ROOT, 'apple-core');
const OUT_ROOT = path.join(ROOT, 'release');
const VERSION = '2.1.0';
const TEXT_EXTS = new Set(['.swift', '.c', '.h', '.sh', '.command', '.plist', '.md', '.yml', '.yaml', '.json']);
const EXEC_EXTS = new Set(['.sh', '.command']);

function collectEntries(dir, prefix, entries) {
  for (const e of fs.readdirSync(dir, { withFileTypes: true })) {
    if (e.name === 'build' || e.name === '.build' || e.name.endsWith('.xcodeproj') || e.name === '.DS_Store') continue;
    const full = path.join(dir, e.name);
    const rel = prefix ? `${prefix}/${e.name}` : e.name;
    if (e.isDirectory()) {
      entries.push(mz.dirEntry(`${rel}/`));
      collectEntries(full, rel, entries);
    } else if (e.isFile()) {
      const ext = path.extname(e.name).toLowerCase();
      let buf = fs.readFileSync(full);
      if (TEXT_EXTS.has(ext) || e.name === 'Package.swift') {
        const lf = buf.toString('utf8').replace(/\r\n/g, '\n');
        buf = Buffer.from(lf, 'utf8');
        fs.writeFileSync(full, buf);
      }
      const mode = EXEC_EXTS.has(ext) ? mz.MODE_EXEC : mz.MODE_FILE;
      entries.push(mz.bufferEntry(rel, buf, mode));
    }
  }
}

function main() {
  fs.mkdirSync(OUT_ROOT, { recursive: true });
  const zipPath = path.join(OUT_ROOT, `QuarkBox-${VERSION}-ios-native-src.zip`);
  if (fs.existsSync(zipPath)) fs.unlinkSync(zipPath);

  const iosRootName = `QuarkBox-iOS-${VERSION}`;
  const entries = [mz.dirEntry(`${iosRootName}/`)];
  collectEntries(IOS_DIR, iosRootName, entries);
  if (fs.existsSync(APPLE_CORE_DIR)) {
    entries.push(mz.dirEntry('apple-core/'));
    collectEntries(APPLE_CORE_DIR, 'apple-core', entries);
  }

  mz.writeZip(zipPath, entries);
  const sizeKb = (fs.statSync(zipPath).size / 1024).toFixed(1);
  console.log(`[pack-ios-native-src] 打包完成：${zipPath} (${sizeKb} KB, ${entries.length} 个条目)`);
}

main();
