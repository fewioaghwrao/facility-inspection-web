#!/usr/bin/env bash
# 配布用にビルドする（.NET ランタイム同梱の自己完結形式）。
#   ./scripts/publish.sh win-x64      → artifacts/win-x64/FacilityInspection.Desktop.exe
#   ./scripts/publish.sh linux-x64    → artifacts/linux-x64/FacilityInspection.Desktop
#   ./scripts/publish.sh osx-arm64    → artifacts/osx-arm64/設備点検.app（Apple シリコン）
#   ./scripts/publish.sh osx-x64      → artifacts/osx-x64/設備点検.app（Intel Mac）
set -euo pipefail

RID="${1:?使い方: publish.sh <win-x64|linux-x64|osx-arm64|osx-x64>}"
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
OUT="$ROOT/artifacts/$RID"
PROJECT="$ROOT/src/FacilityInspection.Desktop/FacilityInspection.Desktop.csproj"

rm -rf "$OUT"
dotnet publish "$PROJECT" -c Release -r "$RID" --self-contained true \
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true \
  -o "$OUT/publish"

case "$RID" in
  osx-*)
    # macOS はアプリケーションバンドル（.app）にまとめる。署名・公証は配布方法に合わせて別途行う
    APP="$OUT/設備点検.app"
    mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources"
    cp -R "$OUT/publish/." "$APP/Contents/MacOS/"
    cat > "$APP/Contents/Info.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>CFBundleName</key><string>設備点検</string>
  <key>CFBundleDisplayName</key><string>設備点検</string>
  <key>CFBundleIdentifier</key><string>jp.example.facility-inspection.desktop</string>
  <key>CFBundleVersion</key><string>1.0.0</string>
  <key>CFBundleShortVersionString</key><string>1.0.0</string>
  <key>CFBundlePackageType</key><string>APPL</string>
  <key>CFBundleExecutable</key><string>FacilityInspection.Desktop</string>
  <key>LSMinimumSystemVersion</key><string>12.0</string>
  <key>NSHighResolutionCapable</key><true/>
</dict>
</plist>
PLIST
    chmod +x "$APP/Contents/MacOS/FacilityInspection.Desktop"
    rm -rf "$OUT/publish"
    echo "作成しました：$APP"
    ;;
  *)
    mv "$OUT/publish/"* "$OUT/" && rmdir "$OUT/publish"
    echo "作成しました：$OUT"
    ;;
esac
