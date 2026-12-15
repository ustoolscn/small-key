#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")/.."

swift build -c release --product SmallKey
app=".build/小密.app"
mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"
cp src/macOS/Info.plist "$app/Contents/Info.plist"
cp .build/release/SmallKey "$app/Contents/MacOS/SmallKey"
cp src/Shared/Assets/*.png src/Shared/Assets/*.sql "$app/Contents/Resources/"
icons=.build/SmallKey.iconset
mkdir -p "$icons"
for size in 16 32 128 256 512; do
    sips -z "$size" "$size" src/Shared/Assets/Bee.png --out "$icons/icon_${size}x${size}.png" >/dev/null
    sips -z "$((size * 2))" "$((size * 2))" src/Shared/Assets/Bee.png --out "$icons/icon_${size}x${size}@2x.png" >/dev/null
done
iconutil -c icns "$icons" -o "$app/Contents/Resources/SmallKey.icns"
codesign --force --sign - --options runtime --timestamp=none "$app"
codesign --verify --strict "$app"
# Replace the complete signed bundle, including when the previous build is open.
mkdir -p 成品
swift -e '
import Foundation
let source = URL(filePath: CommandLine.arguments[1])
let target = URL(filePath: "成品/小密.app")
let files = FileManager.default
if files.fileExists(atPath: target.path) {
    _ = try files.replaceItemAt(target, withItemAt: source, options: .usingNewMetadataOnly)
} else {
    try files.moveItem(at: source, to: target)
}
' "$app"
printf '已构建 %s/成品/小密.app\n' "$PWD"
