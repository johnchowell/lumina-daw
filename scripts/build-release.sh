#!/usr/bin/env bash
set -euo pipefail

VERSION="${1:-1.0.0}"
ROOT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
PROJECT="$ROOT_DIR/src/LuminaDaw.Desktop/LuminaDaw.Desktop.csproj"
OUT_ROOT="$ROOT_DIR/releases/v$VERSION"
STAGE_ROOT="$OUT_ROOT/_stage"

rm -rf "$OUT_ROOT"
mkdir -p "$OUT_ROOT" "$STAGE_ROOT"

publish_single_file() {
    local rid="$1"
    local stage_dir="$STAGE_ROOT/LuminaDAW-$VERSION-$rid"
    echo "==> Publishing $rid (self-contained single-file)..."
    dotnet publish "$PROJECT" \
        -c Release \
        -r "$rid" \
        --self-contained true \
        -p:Version="$VERSION" \
        -p:PublishSingleFile=true \
        -p:IncludeNativeLibrariesForSelfExtract=true \
        -p:EnableCompressionInSingleFile=true \
        -p:DebugType=none \
        -p:DebugSymbols=false \
        -o "$stage_dir"

    cp "$ROOT_DIR/LICENSE" "$ROOT_DIR/README.md" "$stage_dir/"
}

publish_macos_app() {
    local rid="$1"
    local stage_dir="$STAGE_ROOT/LuminaDAW-$VERSION-$rid"
    local app_dir="$stage_dir/LuminaDAW.app"
    local macos_dir="$app_dir/Contents/MacOS"
    local res_dir="$app_dir/Contents/Resources"

    echo "==> Publishing $rid (macOS .app bundle)..."
    mkdir -p "$macos_dir" "$res_dir"

    dotnet publish "$PROJECT" \
        -c Release \
        -r "$rid" \
        --self-contained true \
        -p:Version="$VERSION" \
        -p:PublishSingleFile=false \
        -p:DebugType=none \
        -p:DebugSymbols=false \
        -o "$macos_dir"

    chmod +x "$macos_dir/LuminaDaw.Desktop"

    cat > "$app_dir/Contents/Info.plist" <<EOF
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>CFBundleName</key>
    <string>LuminaDAW</string>
    <key>CFBundleDisplayName</key>
    <string>LuminaDAW</string>
    <key>CFBundleIdentifier</key>
    <string>org.luminadaw.desktop</string>
    <key>CFBundleVersion</key>
    <string>$VERSION</string>
    <key>CFBundleShortVersionString</key>
    <string>$VERSION</string>
    <key>CFBundlePackageType</key>
    <string>APPL</string>
    <key>CFBundleExecutable</key>
    <string>LuminaDaw.Desktop</string>
    <key>LSMinimumSystemVersion</key>
    <string>12.0</string>
    <key>NSHighResolutionCapable</key>
    <true/>
    <key>NSMicrophoneUsageDescription</key>
    <string>LuminaDAW requires audio input access for recording tracks.</string>
</dict>
</plist>
EOF

    cp "$ROOT_DIR/LICENSE" "$ROOT_DIR/README.md" "$stage_dir/"
}

# 1. Linux (x64 + arm64)
for rid in linux-x64 linux-arm64; do
    publish_single_file "$rid"
    chmod +x "$STAGE_ROOT/LuminaDAW-$VERSION-$rid/LuminaDaw.Desktop"
    (cd "$STAGE_ROOT" && tar -czf "$OUT_ROOT/LuminaDAW-$VERSION-$rid.tar.gz" "LuminaDAW-$VERSION-$rid")
done

# 2. Windows (x64 + arm64)
for rid in win-x64 win-arm64; do
    publish_single_file "$rid"
    (cd "$STAGE_ROOT" && zip -rq "$OUT_ROOT/LuminaDAW-$VERSION-$rid.zip" "LuminaDAW-$VERSION-$rid")
done

# 3. macOS (arm64 Apple Silicon + x64 Intel)
for rid in osx-arm64 osx-x64; do
    publish_macos_app "$rid"
    (cd "$STAGE_ROOT" && tar -czf "$OUT_ROOT/LuminaDAW-$VERSION-$rid.tar.gz" "LuminaDAW-$VERSION-$rid")
done

# 4. Generate SHA-256 checksums
(cd "$OUT_ROOT" && sha256sum LuminaDAW-"$VERSION"-* > SHA256SUMS.txt)

echo ""
echo "==> Release artifacts created in $OUT_ROOT:"
ls -lh "$OUT_ROOT"/LuminaDAW-* "$OUT_ROOT"/SHA256SUMS.txt
