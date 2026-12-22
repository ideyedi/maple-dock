#!/bin/zsh
# 다른 Mac에 줄 MapleDock.app 을 만들어 dist/MapleDock-mac.zip 으로 묶는다.
set -euo pipefail

root=${0:A:h:h}
build=$(mktemp -d)
trap '/bin/rm -rf "$build"' EXIT

xcodebuild -quiet \
    -project "$root/MapleDock/MapleDock.xcodeproj" \
    -scheme MapleDock \
    -configuration Release \
    -destination 'generic/platform=macOS' \
    -derivedDataPath "$build" \
    build

app="$build/Build/Products/Release/MapleDock.app"

# 디버거가 붙을 수 있게 하는 개발용 권한만 빼고 다시 서명한다. 샌드박스 권한은 그대로 남아야 한다.
entitlements="$build/entitlements.plist"
codesign -d --entitlements "$entitlements" --xml "$app" 2>/dev/null
/usr/libexec/PlistBuddy -c 'Delete :com.apple.security.get-task-allow' "$entitlements"
[[ $(/usr/libexec/PlistBuddy -c 'Print :com.apple.security.app-sandbox' "$entitlements") == true ]]
codesign --force --sign - --entitlements "$entitlements" "$app"
codesign --verify --deep --strict "$app"

mkdir -p "$root/dist"
# zip 명령은 앱 꾸러미의 확장 속성을 잃을 수 있어 ditto 를 쓴다.
ditto -c -k --keepParent "$app" "$root/dist/MapleDock-mac.zip"
echo "$root/dist/MapleDock-mac.zip"
