#!/bin/zsh
# 다른 Mac에 줄 MapleDock.app 을 만들어 dist/MapleDock-mac.zip 으로 묶는다.
set -euo pipefail

root=${0:A:h:h}
build=$(mktemp -d)
trap '/bin/rm -rf "$build"' EXIT

fail() { print -u2 "$1"; exit 1 }

[[ -z $(git -C "$root" status --porcelain) ]] || fail "커밋하지 않은 변경이 있습니다."

xcodebuild -quiet \
    -project "$root/MapleDock/MapleDock.xcodeproj" \
    -scheme MapleDock \
    -configuration Release \
    -destination 'generic/platform=macOS' \
    -derivedDataPath "$build" \
    build

app="$build/Build/Products/Release/MapleDock.app"
binary="$app/Contents/MacOS/MapleDock"
entitlements="$build/entitlements.plist"
codesign -d --entitlements "$entitlements" --xml "$app" 2>/dev/null

# 디버그 심볼에는 빌드한 Mac 의 계정 이름과 폴더 경로가 들어 있다. 서명이 깨지므로 서명하기 전에 지운다.
strip -S "$binary" 2>/dev/null

# 디버거가 붙을 수 있게 하는 개발용 권한만 뺀다.
/usr/libexec/PlistBuddy -c 'Delete :com.apple.security.get-task-allow' "$entitlements"
codesign --force --sign - --options runtime --entitlements "$entitlements" "$app"

codesign --verify --deep --strict "$app"
signature=$(codesign -dvvv "$app" 2>&1)
[[ $signature == *"flags="*"runtime"* ]] || fail "hardened runtime 이 꺼져 있습니다."

codesign -d --entitlements "$build/signed.plist" --xml "$app" 2>/dev/null
granted=$(plutil -convert json -o - "$build/signed.plist")
expected='{"com.apple.security.app-sandbox":true,"com.apple.security.network.client":true}'
[[ $(print -r -- "$granted" | /usr/bin/python3 -c 'import json,sys; print(json.dumps(json.load(sys.stdin), sort_keys=True, separators=(",", ":")))') == "$expected" ]] \
    || fail "권한이 샌드박스와 나가는 네트워크 둘이 아닙니다: $granted"

leaks=$(LC_ALL=C grep -rlaF -e '/Users/' -e "$root/" -e "$build/" "$app" || true)
[[ -z $leaks ]] || fail "빌드한 Mac 의 경로가 남아 있습니다: $leaks"

mkdir -p "$root/dist"
# zip 명령은 앱 꾸러미의 확장 속성을 잃을 수 있어 ditto 를 쓴다.
zip="$root/dist/MapleDock-mac.zip"
ditto -c -k --keepParent "$app" "$zip"

print "파일     $zip"
print "SHA-256  $(shasum -a 256 "$zip" | cut -d' ' -f1)"
print "CDHash   $(print -r -- "$signature" | sed -n 's/^CDHash=//p')"
print "커밋     $(git -C "$root" rev-parse HEAD)"
