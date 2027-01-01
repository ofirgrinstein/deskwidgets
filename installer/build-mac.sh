#!/bin/bash
# Builds dist/DeskWidgets.dmg. Needs a Mac with Xcode, .NET 10 and "dotnet workload install macos".
# Usage: installer/build-mac.sh [version]
set -euo pipefail
cd "$(dirname "$0")/.."
version="${1:-$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' src/DeskWidgets.Mac/DeskWidgets.Mac.csproj)}"
app=dist/mac/DeskWidgets.app
rm -rf dist/mac dist/parts dist/DeskWidgets.dmg; mkdir -p dist/mac

# One app for both kinds of processor, each translated to its own language: a tenth of the size and a fifth of the
# memory of the ordinary build.
for kind in arm64 x64; do
  dotnet publish src/DeskWidgets.Mac -c Release -r osx-$kind -p:PublishAot=true -p:Version="$version" -p:ApplicationDisplayVersion="$version" -v quiet --nologo
  mkdir -p dist/parts/$kind
  cp -R src/DeskWidgets.Mac/bin/Release/net10.0-macos26.0/osx-$kind/DeskWidgets.app dist/parts/$kind/
done
cp -R dist/parts/arm64/DeskWidgets.app "$app"
(cd dist/parts/arm64/DeskWidgets.app && find . -type f \( -name '*.dylib' -o -path './Contents/MacOS/*' \)) | while read -r file; do
  lipo -create "dist/parts/arm64/DeskWidgets.app/$file" "dist/parts/x64/DeskWidgets.app/$file" -output "$app/$file"
done

# Signed without a name: macOS runs it, but asks the user to confirm the first time.
codesign --force --deep --timestamp=none --sign - "$app"
codesign --verify --deep --strict "$app"

mkdir dist/parts/disk; cp -R "$app" dist/parts/disk/; ln -s /Applications dist/parts/disk/Applications
hdiutil create -quiet -volname DeskWidgets -srcfolder dist/parts/disk -format UDZO -ov dist/DeskWidgets.dmg
rm -rf dist/parts
lipo -archs "$app/Contents/MacOS/DeskWidgets"; du -sh "$app" dist/DeskWidgets.dmg
