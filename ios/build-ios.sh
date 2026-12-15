#!/usr/bin/env bash
set -euo pipefail

# QuarkBox Native iOS / iPadOS Builder (macOS + Xcode 15+)
# Usage:
#   ./build-ios.sh              # Generate .xcodeproj & build unsigned .ipa (for TrollStore / AltStore / SideStore / Sideloadly)
#   ./build-ios.sh --open       # Generate .xcodeproj and open in Xcode for direct USB iPhone/iPad signing

SCRIPT_DIR="$(cd "$(dirname "$0")" && pwd)"
cd "$SCRIPT_DIR"

RAW_VERSION="${QUARKBOX_VERSION:-}"
if [[ -z "$RAW_VERSION" ]]; then
  RAW_VERSION="$(grep -E '^\s*MARKETING_VERSION:' project.yml | head -n 1 | sed -E 's/.*:\s*"?([^" ]+)"?.*/\1/' || true)"
fi
VERSION="${RAW_VERSION#v}"
VERSION="${VERSION#V}"
if [[ -z "$VERSION" ]]; then
  VERSION="2.1.0"
fi

if [[ -n "${QUARKBOX_BUILD_NUMBER:-}" ]]; then
  BUILD_NUM="$QUARKBOX_BUILD_NUMBER"
else
  IFS='.' read -r V_MAJ V_MIN V_PAT _ <<< "$VERSION"
  V_MAJ="${V_MAJ:-2}"
  V_MIN="${V_MIN:-0}"
  V_PAT="${V_PAT:-0}"
  BUILD_NUM="$((10#${V_MAJ} * 100 + 10#${V_MIN} * 10 + 10#${V_PAT}))"
fi

if ! command -v xcodegen >/dev/null 2>&1; then
  echo "[QuarkBox iOS] 未检测到 xcodegen，正在尝试通过 Homebrew 安装…"
  if command -v brew >/dev/null 2>&1; then
    brew install xcodegen
  else
    echo "请先安装 XcodeGen: brew install xcodegen"
    exit 1
  fi
fi

echo "[QuarkBox iOS] 正在根据 project.yml 生成 QuarkBoxIOS.xcodeproj（v${VERSION} / build ${BUILD_NUM}）…"
xcodegen generate

if [[ "${1:-}" == "--open" ]]; then
  open QuarkBoxIOS.xcodeproj
  exit 0
fi

OUT_DIR="$SCRIPT_DIR/build"
rm -rf "$OUT_DIR"
mkdir -p "$OUT_DIR/Payload"

echo "[QuarkBox iOS] 正在编译 iOS arm64 Release（免开发者证书未签名 .ipa，适配 TrollStore / AltStore / SideStore / Sideloadly）…"
xcodebuild \
  -project QuarkBoxIOS.xcodeproj \
  -scheme QuarkBoxIOS \
  -configuration Release \
  -destination 'generic/platform=iOS' \
  -sdk iphoneos \
  -arch arm64 \
  MARKETING_VERSION="$VERSION" \
  CURRENT_PROJECT_VERSION="$BUILD_NUM" \
  CODE_SIGNING_ALLOWED=NO \
  CODE_SIGNING_REQUIRED=NO \
  CODE_SIGN_IDENTITY="" \
  CODE_SIGN_ENTITLEMENTS="" \
  ENABLE_BITCODE=NO \
  CONFIGURATION_BUILD_DIR="$OUT_DIR/Release-iphoneos" \
  clean build

APP_SRC="$OUT_DIR/Release-iphoneos/QuarkBox.app"
APP_DST="$OUT_DIR/Payload/QuarkBox.app"
if [[ ! -d "$APP_SRC" ]]; then
  echo "[QuarkBox iOS] 错误：未找到编译产物 $APP_SRC"
  exit 1
fi

cp -R "$APP_SRC" "$APP_DST"
rm -rf "$APP_DST/_CodeSignature" "$APP_DST/embedded.mobileprovision"

if [[ ! -f "$APP_DST/QuarkBox" || ! -f "$APP_DST/Info.plist" ]]; then
  echo "[QuarkBox iOS] 错误：QuarkBox.app 缺少主程序二进制或 Info.plist"
  exit 1
fi

IPA_PATH="$OUT_DIR/QuarkBox-iOS-Native-v${VERSION}.ipa"
(cd "$OUT_DIR" && zip -qry "$IPA_PATH" Payload)

echo ""
echo "[QuarkBox iOS] 构建完成：$IPA_PATH"
echo "  - 巨魔 TrollStore：直接空投 / 文件导入 iPhone 或 iPad 永久免签安装"
echo "  - AltStore / SideStore / Sideloadly / 爱思助手：直接导入此 IPA 自签安装"
echo "  - Xcode 直连真机：运行 ./build-ios.sh --open 后在 Signing & Capabilities 选择 Apple ID 即可运行"
