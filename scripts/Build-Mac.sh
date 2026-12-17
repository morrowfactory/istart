#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")/.."
src=src/IStart.Mac
out="$PWD/artifacts/macos"
mkdir -p "$out"
work=$(mktemp -d "$out/build.XXXXXX")
trap 'rm -rf "$work"' EXIT
bundle="$work/image/iStart.app/Contents"
mkdir -p "$bundle/MacOS" "$bundle/Resources"
cp "$src/Info.plist" "$bundle/"
sha=$(git rev-parse HEAD)
plutil -insert IStartSourceCommit -string "$sha" "$bundle/Info.plist"
version=$(plutil -extract CFBundleShortVersionString raw "$bundle/Info.plist")-preview.$(plutil -extract CFBundleVersion raw "$bundle/Info.plist")
target=$(plutil -extract LSMinimumSystemVersion raw "$bundle/Info.plist")
name="iStart-Mac-$version-universal.dmg"

brand=src/IStart.App/Assets/Brand/istart.png
cp "$brand" "$bundle/Resources/istart.png"
icons="$work/iStart.iconset"
mkdir "$icons"
for size in 16 32 128 256 512; do
    sips -z "$size" "$size" "$brand" --out "$icons/icon_""$size""x$size.png" >/dev/null
    sips -z "$((size*2))" "$((size*2))" "$brand" --out "$icons/icon_""$size""x$size@2x.png" >/dev/null
done
iconutil -c icns "$icons" -o "$bundle/Resources/iStart.icns"
for arch in arm64 x86_64; do
    xcrun swiftc -swift-version 5 -O -target "$arch-apple-macos$target" "$src"/*.swift -o "$work/iStart-$arch"
done
binary="$bundle/MacOS/iStart"
lipo -create "$work/iStart-arm64" "$work/iStart-x86_64" -output "$binary"
lipo "$binary" -verify_arch arm64 x86_64
codesign --force --sign - --timestamp=none "$work/image/iStart.app"
codesign --verify --strict --verbose=2 "$work/image/iStart.app"

xcrun swiftc -swift-version 5 "$src/Library.swift" "$src/LocalSources.swift" tests/Mac/Checks.swift -o "$work/checks"
"$work/checks"
ln -s /Applications "$work/image/Applications"
hdiutil create -quiet -srcfolder "$work/image" -volname iStart -fs HFS+ -format UDZO "$work/$name"
hdiutil verify "$work/$name"
mv "$work/$name" "$out/$name"
cd "$out"
shasum -a 256 "$name" > "$name.sha256"
echo "$sha" > source-commit.txt
cat "$name.sha256"
