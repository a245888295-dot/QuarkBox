#!/usr/bin/env bash
set -euo pipefail

# Ensure Apple Silicon Homebrew and Xcode CLT are in PATH (even when double-clicked from Finder)
export PATH="/opt/homebrew/bin:/opt/homebrew/sbin:/usr/local/bin:/usr/bin:/bin:/usr/sbin:/sbin:${PATH:-}"

SCRIPT_DIR="$(cd "$(dirname "$0")" && pwd)"
cd "$SCRIPT_DIR"

APP_NAME="QuarkBox"
RAW_VERSION="${QUARKBOX_VERSION:-}"
if [[ -z "$RAW_VERSION" ]] && [[ -x "/usr/libexec/PlistBuddy" ]]; then
  RAW_VERSION="$(/usr/libexec/PlistBuddy -c 'Print :CFBundleShortVersionString' "$SCRIPT_DIR/Resources/Info.plist" 2>/dev/null || true)"
fi
VERSION="${RAW_VERSION#v}"
VERSION="${VERSION#V}"
if [[ -z "$VERSION" ]]; then
  VERSION="2.1.0"
fi
DIST_DIR="$SCRIPT_DIR/dist"
APP_BUNDLE="$DIST_DIR/${APP_NAME}.app"
DMG_PATH="$DIST_DIR/${APP_NAME}-macOS-arm64-Native-v${VERSION}.dmg"

echo "============================================================"
echo "  QuarkBox ${VERSION} · macOS Apple Silicon (M1+) 原生编译打包"
echo "============================================================"
echo ""

ARCH="$(uname -m)"
if [[ "$ARCH" != "arm64" ]]; then
  echo "[提示] 当前架构为 ${ARCH}，本脚本默认构建 arm64 (Apple Silicon)。"
fi

# 1. Check Xcode Command Line Tools / Swift
if ! command -v swift >/dev/null 2>&1; then
  echo "[错误] 未检测到 Swift 编译器（Xcode Command Line Tools）。"
  echo "       正在触发系统安装弹窗，请在安装完成后重新双击本脚本。"
  xcode-select --install 2>/dev/null || true
  exit 1
fi
echo "[1/5] Swift 工具链已就绪：$(swift --version | head -n 1)"

# 2. Ensure libmpv.2.dylib (via Homebrew mpv)
find_libmpv() {
  local cands=(
    "/opt/homebrew/lib/libmpv.2.dylib"
    "/opt/homebrew/opt/mpv/lib/libmpv.2.dylib"
    "/usr/local/lib/libmpv.2.dylib"
    "/usr/local/opt/mpv/lib/libmpv.2.dylib"
  )
  for c in "${cands[@]}"; do
    if [[ -f "$c" ]]; then
      echo "$c"
      return 0
    fi
  done
  if command -v brew >/dev/null 2>&1; then
    local bp
    bp="$(brew --prefix mpv 2>/dev/null || true)"
    if [[ -n "$bp" && -f "$bp/lib/libmpv.2.dylib" ]]; then
      echo "$bp/lib/libmpv.2.dylib"
      return 0
    fi
  fi
  return 1
}

LIBMPV_SRC="$(find_libmpv || true)"
if [[ -z "$LIBMPV_SRC" ]]; then
  echo "[2/5] 未检测到 libmpv，正在检查 Homebrew…"
  if command -v brew >/dev/null 2>&1; then
    echo "      正在执行 brew install mpv（仅首次打包需要，用于提取并内置 libmpv）…"
    brew install mpv
    LIBMPV_SRC="$(find_libmpv || true)"
  else
    echo "[错误] 未检测到 Homebrew 与 libmpv。"
    echo "       请先在终端安装 Homebrew 与 mpv："
    echo '       /bin/bash -c "$(curl -fsSL https://raw.githubusercontent.com/Homebrew/install/HEAD/install.sh)"'
    echo "       brew install mpv"
    echo "       安装完成后重新运行本脚本即可。"
    exit 1
  fi
fi

if [[ -z "$LIBMPV_SRC" ]]; then
  echo "[错误] 安装 mpv 后仍未找到 libmpv.2.dylib，请检查 brew --prefix mpv。"
  exit 1
fi
echo "[2/5] 已定位 libmpv：$LIBMPV_SRC"

# 3. Compile native arm64 SwiftUI + AppKit + CLibMpvBridge binary
echo "[3/5] 正在编译 Apple Silicon (arm64) 原生 Release 二进制…"
swift build -c release --arch arm64
BIN_DIR="$(swift build -c release --arch arm64 --show-bin-path)"
BIN_PATH="$BIN_DIR/$APP_NAME"
if [[ ! -f "$BIN_PATH" ]]; then
  echo "[错误] 编译后未找到可执行文件：$BIN_PATH"
  exit 1
fi
echo "      编译完成：$BIN_PATH"

# 4. Assemble QuarkBox.app and bundle libmpv + all Homebrew transitive dylibs
echo "[4/5] 正在组装 ${APP_NAME}.app 并打包独立内置 libmpv 运行库…"
rm -rf "$APP_BUNDLE" "$DMG_PATH"
mkdir -p "$APP_BUNDLE/Contents/MacOS" \
         "$APP_BUNDLE/Contents/Resources" \
         "$APP_BUNDLE/Contents/Frameworks"

cp "$BIN_PATH" "$APP_BUNDLE/Contents/MacOS/$APP_NAME"
chmod 755 "$APP_BUNDLE/Contents/MacOS/$APP_NAME"
cp "$SCRIPT_DIR/Resources/Info.plist" "$APP_BUNDLE/Contents/Info.plist"
if [[ -x "/usr/libexec/PlistBuddy" ]]; then
  /usr/libexec/PlistBuddy -c "Set :CFBundleShortVersionString ${VERSION}" "$APP_BUNDLE/Contents/Info.plist" 2>/dev/null || true
fi
if [[ -f "$SCRIPT_DIR/Resources/icon.icns" ]]; then
  cp "$SCRIPT_DIR/Resources/icon.icns" "$APP_BUNDLE/Contents/Resources/icon.icns"
fi
for b in "$BIN_DIR"/*.bundle; do
  if [[ -d "$b" ]]; then
    cp -R "$b" "$APP_BUNDLE/Contents/Resources/"
  fi
done

# Recursive self-contained dylib bundler + install_name_tool rewriter
python3 - "$LIBMPV_SRC" "$APP_BUNDLE/Contents/Frameworks" <<'PYEOF'
import os
import shutil
import stat
import subprocess
import sys
from collections import deque

root_mpv = sys.argv[1]
fw_dir = os.path.abspath(sys.argv[2])
os.makedirs(fw_dir, exist_ok=True)

def run(cmd):
    return subprocess.run(cmd, stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True)

def get_rpaths(macho):
    out = run(["otool", "-l", macho]).stdout.splitlines()
    rpaths = []
    for i, line in enumerate(out):
        if "cmd LC_RPATH" in line:
            for j in range(i + 1, min(i + 6, len(out))):
                s = out[j].strip()
                if s.startswith("path "):
                    p = s[5:].split(" (offset")[0].strip()
                    rpaths.append(p)
                    break
    return rpaths

def get_deps(macho):
    out = run(["otool", "-L", macho]).stdout.splitlines()
    deps = []
    for line in out[1:]:
        line = line.strip()
        if not line:
            continue
        dep = line.split(" (compatibility")[0].strip()
        deps.append(dep)
    return deps

def is_system(dep):
    return dep.startswith("/System/") or dep.startswith("/usr/lib/")

def resolve_dep(dep, src_file, rpaths):
    src_dir = os.path.dirname(src_file)
    if dep.startswith("@loader_path/"):
        rel = dep[len("@loader_path/"):]
        cand = os.path.normpath(os.path.join(src_dir, rel))
        if os.path.exists(cand):
            return os.path.realpath(cand)
    elif dep.startswith("@rpath/"):
        rel = dep[len("@rpath/"):]
        search_dirs = []
        for rp in rpaths:
            if rp.startswith("@loader_path"):
                rp = os.path.normpath(rp.replace("@loader_path", src_dir))
            search_dirs.append(rp)
        search_dirs += ["/opt/homebrew/lib", "/usr/local/lib", src_dir]
        for sd in search_dirs:
            cand = os.path.join(sd, rel)
            if os.path.exists(cand):
                return os.path.realpath(cand)
    elif dep.startswith("/"):
        if os.path.exists(dep):
            return os.path.realpath(dep)
    # Fallback search by basename in Homebrew lib
    base = os.path.basename(dep)
    for sd in ["/opt/homebrew/lib", "/usr/local/lib", src_dir]:
        cand = os.path.join(sd, base)
        if os.path.exists(cand):
            return os.path.realpath(cand)
    return None

copied = {}      # dest_name -> original_real_path
queue = deque()

def enqueue_dylib(orig_path, dest_name=None):
    real_p = os.path.realpath(orig_path)
    name = dest_name or os.path.basename(orig_path)
    dest = os.path.join(fw_dir, name)
    if name in copied:
        return dest
    shutil.copy2(real_p, dest)
    os.chmod(dest, stat.S_IRWXU | stat.S_IRGRP | stat.S_IXGRP | stat.S_IROTH | stat.S_IXOTH)
    run(["install_name_tool", "-id", f"@loader_path/{name}", dest])
    copied[name] = real_p
    queue.append((dest, real_p))
    return dest

enqueue_dylib(root_mpv, "libmpv.2.dylib")

while queue:
    cur_dest, cur_orig = queue.popleft()
    rpaths = get_rpaths(cur_orig)
    for dep in get_deps(cur_dest):
        if is_system(dep) or dep.startswith("@executable_path/"):
            continue
        base = os.path.basename(dep)
        if dep == f"@loader_path/{os.path.basename(cur_dest)}":
            continue
        if dep.startswith("@loader_path/") and base in copied:
            continue
        resolved = resolve_dep(dep, cur_orig, rpaths)
        if not resolved:
            continue
        enqueue_dylib(resolved, base)
        if dep != f"@loader_path/{base}":
            run(["install_name_tool", "-change", dep, f"@loader_path/{base}", cur_dest])

print(f"      已打包内置 {len(copied)} 个原生动态库至 Contents/Frameworks")
PYEOF

# 5. Mandatory Apple Silicon ad-hoc codesigning & DMG creation
echo "[5/5] 正在为 Apple Silicon 进行本地签名并生成 .dmg 安装包…"
find "$APP_BUNDLE/Contents/Frameworks" -type f -name "*.dylib" -print0 | while IFS= read -r -d '' dylib; do
  codesign --force --sign - "$dylib" >/dev/null 2>&1
done
codesign --force --deep --sign - "$APP_BUNDLE"
xattr -cr "$APP_BUNDLE" 2>/dev/null || true
codesign --verify --deep --strict "$APP_BUNDLE"

DMG_STAGE="$(mktemp -d)"
trap 'rm -rf "$DMG_STAGE"' EXIT
cp -R "$APP_BUNDLE" "$DMG_STAGE/"
ln -s /Applications "$DMG_STAGE/Applications"
hdiutil create -volname "${APP_NAME} ${VERSION}" -srcfolder "$DMG_STAGE" -ov -format UDZO "$DMG_PATH" >/dev/null

echo ""
echo "============================================================"
echo "  编译打包全部完成！"
echo "  App 路径：$APP_BUNDLE"
echo "  DMG 安装包：$DMG_PATH"
echo "============================================================"
echo ""
echo "可直接双击 QuarkBox.app 运行，或将 QuarkBox.app 拖入「应用程序」文件夹。"
if [[ -t 1 ]]; then
  open "$DIST_DIR" 2>/dev/null || true
fi
