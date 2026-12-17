#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")/../artifacts/macos"
test "$(cat source-commit.txt)" = "$(git rev-parse HEAD)"
shasum -a 256 -c iStart-Mac-*.dmg.sha256
mount=$(mktemp -d "$PWD/volume.XXXXXX")
hdiutil attach -readonly -nobrowse -mountpoint "$mount" iStart-Mac-*.dmg
trap 'hdiutil detach "$mount"' EXIT
app="$mount/iStart.app"
test "$(readlink "$mount/Applications")" = /Applications
test "$(plutil -extract IStartSourceCommit raw "$app/Contents/Info.plist")" = "$(git rev-parse HEAD)"
version=$(plutil -extract CFBundleShortVersionString raw "$app/Contents/Info.plist")
build=$(plutil -extract CFBundleVersion raw "$app/Contents/Info.plist")
test -f "iStart-Mac-$version-preview.$build-universal.dmg"
echo "iStart for Mac $version-preview.$build $(git rev-parse HEAD)"
codesign --verify --strict --verbose=2 "$app"
lipo "$app/Contents/MacOS/iStart" -verify_arch x86_64 arm64
echo "Testing $(uname -m) $(sw_vers -productVersion)"
screens=$(mktemp -d "$PWD/screens.XXXXXX")
cd "$screens"
"$app/Contents/MacOS/iStart" --ui-test
for screen in apps-zh mac-en settings-zh; do test -s "$screen.png"; done
