#!/bin/zsh
# Avalonia 앱을 Mac 용 MapleDock.app 으로 만들어 dist/ 에 묶는다.
# 쓰는 앱의 번들 ID 면 릴리스에 올리는 MapleDock-mac.zip, 다른 ID 면 MapleDock-test-mac.zip 이다.
# com.ideyedi.MapleDock.qa 면 스스로 눌러 보는 코드를 넣어 dist/MapleDock-qa.app 으로 둔다(scripts/qa.sh).
# 쓰는 법: scripts/package-avalonia.sh <번들 ID>
set -euo pipefail

root=${0:A:h:h}
fail() { print -u2 "$1"; exit 1 }

(( $# == 1 )) || fail "번들 ID 를 적어 주세요. 예: scripts/package-avalonia.sh com.ideyedi.MapleDock"
id=$1
[[ $id =~ '^[A-Za-z0-9.-]+$' ]] || fail "번들 ID 에 쓸 수 없는 글자가 있습니다: $id"
[[ -z $(git -C "$root" status --porcelain) ]] || fail "커밋하지 않은 변경이 있습니다."

qa=false
[[ $id != com.ideyedi.MapleDock.qa ]] || qa=true

build=$(mktemp -d)
trap '/bin/rm -rf "$build"' EXIT

dotnet publish "$root/windows/MapleDock.App" \
    -c Release -r osx-arm64 \
    --artifacts-path "$build/artifacts" -o "$build/out" \
    -p:PublishAot=true -p:AppId="$id" -p:Qa=$qa \
    -p:RestoreLockedMode=true \
    -v quiet -nologo

app="$build/MapleDock.app"
code="$app/Contents/MacOS"
mkdir -p "$code" "$app/Contents/Resources"
libraries=(libAvaloniaNative libHarfBuzzSharp libMapleDockWeb libSkiaSharp libe_sqlite3)
# 이름의 차례는 언어 설정에 따라 달라지므로 양쪽을 같은 규칙으로 늘어놓고 견준다.
found=$(cd "$build/out" && print -l *.dylib | LC_ALL=C sort)
[[ $found == "$(print -l ${^libraries}.dylib | LC_ALL=C sort)" ]] || fail "라이브러리 목록이 다릅니다: ${found//$'\n'/ }"
for name in MapleDock ${^libraries}.dylib; do
    # 쓰지 않는 인텔용 코드와 빌드 경로가 든 디버그 심볼은 뺀다. 서명이 깨지므로 서명하기 전에 한다.
    lipo "$build/out/$name" -thin arm64 -output "$code/$name" 2>/dev/null || cp "$build/out/$name" "$code/$name"
    chmod 755 "$code/$name"
    strip -S "$code/$name" 2>/dev/null
done

# 함께 넣은 서체와 선 그림의 이용 조건이라 빠지면 묶지 않는다.
cp "$build/out/THIRD-PARTY-NOTICES.txt" "$app/Contents/Resources/"

icons="$build/AppIcon.iconset"
mkdir "$icons"
source_icons="$root/windows/MapleDock.App/MacIcon"
for size in 16 32 128 256 512; do
    cp "$source_icons/icon-$size.png" "$icons/icon_${size}x$size.png"
    cp "$source_icons/icon-$((size * 2)).png" "$icons/icon_${size}x$size@2x.png"
done
iconutil -c icns "$icons" -o "$app/Contents/Resources/AppIcon.icns"

version=$(dotnet msbuild "$root/windows/MapleDock.App" -getProperty:Version)
cat > "$app/Contents/Info.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>CFBundleDevelopmentRegion</key><string>ko</string>
    <key>CFBundleExecutable</key><string>MapleDock</string>
    <key>CFBundleIconFile</key><string>AppIcon</string>
    <key>CFBundleIdentifier</key><string>$id</string>
    <key>CFBundleInfoDictionaryVersion</key><string>6.0</string>
    <key>CFBundleName</key><string>MapleDock</string>
    <key>CFBundlePackageType</key><string>APPL</string>
    <key>CFBundleShortVersionString</key><string>$version</string>
    <key>CFBundleVersion</key><string>$version</string>
    <key>LSMinimumSystemVersion</key><string>26.0</string>
    <key>NSHighResolutionCapable</key><true/>
</dict>
</plist>
PLIST

# 임시 서명에는 팀 ID 가 없어, 라이브러리 검증을 끄지 않으면 함께 넣은 라이브러리를 싣지 못한다.
expected='{"com.apple.security.app-sandbox":true,"com.apple.security.cs.disable-library-validation":true,"com.apple.security.network.client":true}'
print -r -- "$expected" | plutil -convert xml1 -o "$build/entitlements.plist" -
for library in "$code"/*.dylib; do codesign --force --sign - --options runtime "$library" 2>/dev/null; done
codesign --force --sign - --options runtime --entitlements "$build/entitlements.plist" "$app"

codesign --verify --deep --strict "$app"
signature=$(codesign -dvvv "$app" 2>&1)
[[ $signature == *"flags="*"runtime"* ]] || fail "hardened runtime 이 꺼져 있습니다."

codesign -d --entitlements "$build/signed.plist" --xml "$app" 2>/dev/null
granted=$(plutil -convert json -o - "$build/signed.plist" | /usr/bin/python3 -c 'import json,sys; print(json.dumps(json.load(sys.stdin), sort_keys=True, separators=(",", ":")))')
[[ $granted == "$expected" ]] || fail "권한이 정한 셋이 아닙니다: $granted"

# macOS 에 든 것과 함께 넣은 것 말고 다른 라이브러리에 기대면 다른 Mac 에서 뜨지 않는다.
for file in "$code"/*; do
    own=$(otool -D "$file" | tail -n +2)
    otool -L "$file" | tail -n +2 | awk '{print $1}' | while read -r needed; do
        [[ $needed == "$own" || $needed == /usr/lib/* || $needed == /System/Library/* ]] \
            || fail "${file:t} 이 macOS 밖의 라이브러리에 기댑니다: $needed"
    done
done

leaks=$(LC_ALL=C grep -rlaF -e '/Users/' -e '/opt/homebrew' -e "$root/" -e "$build/" -e "${build:A}/" "$app" || true)
[[ -z $leaks ]] || fail "빌드한 Mac 의 경로가 남아 있습니다: $leaks"

# 앱을 밖에서 조작하는 코드는 QA 용에만 있어야 한다.
driver=$(LC_ALL=C grep -rlaF -e qa_click -e qa_web_shot "$app" || true)
if $qa; then
    [[ -n $driver ]] || fail "QA 코드가 들어가지 않았습니다."
    mkdir -p "$root/dist"
    /bin/rm -rf "$root/dist/MapleDock-qa.app"
    ditto "$app" "$root/dist/MapleDock-qa.app"
    print "QA 앱    $root/dist/MapleDock-qa.app"
    exit 0
fi
[[ -z $driver ]] || fail "QA 코드가 들어 있습니다: $driver"

mkdir -p "$root/dist"
# zip 명령은 앱 꾸러미의 확장 속성을 잃을 수 있어 ditto 를 쓴다.
name=MapleDock-test-mac.zip
[[ $id != com.ideyedi.MapleDock ]] || name=MapleDock-mac.zip
zip="$root/dist/$name"
/bin/rm -f "$zip"
ditto -c -k --keepParent "$app" "$zip"

print "파일     $zip"
print "번들 ID  $id"
print "버전     $version"
print "SHA-256  $(shasum -a 256 "$zip" | cut -d' ' -f1)"
print "CDHash   $(print -r -- "$signature" | sed -n 's/^CDHash=//p')"
print "커밋     $(git -C "$root" rev-parse HEAD)"
