#!/bin/zsh
# 윈도우용 MapleDock 을 만들어 dist/MapleDock-win-x64.zip 으로 묶는다. Mac 에서 돌린다.
# 쓰는 법: scripts/package-windows.sh
set -euo pipefail

root=${0:A:h:h}
fail() { print -u2 "$1"; exit 1 }

(( $# == 0 )) || fail "인자는 받지 않습니다."
[[ -z $(git -C "$root" status --porcelain) ]] || fail "커밋하지 않은 변경이 있습니다."

build=$(mktemp -d)
trap '/bin/rm -rf "$build"' EXIT

# 압축을 어디에 풀어도 파일이 흩어지지 않게 폴더 하나로 묶는다.
app="$build/MapleDock"
# 미리 컴파일하면 zip 이 8MB 쯤 커지는 대신 켜는 시간이 절반으로 준다.
dotnet publish "$root/windows/MapleDock.App" \
    -c Release -r win-x64 --self-contained \
    --artifacts-path "$build/artifacts" -o "$app" \
    -p:PublishReadyToRun=true \
    -p:RestoreLockedMode=true -p:DebugType=none \
    -v quiet -nologo

# 그리기 라이브러리의 디버그 심볼이 100MB 를 넘는다. 실행에는 쓰지 않는다.
find "$app" -name '*.pdb' -delete

# 라이선스 문구는 함께 배포하는 조건이라 빠지면 묶지 않는다.
for name in MapleDock.exe coreclr.dll e_sqlite3.dll libSkiaSharp.dll libHarfBuzzSharp.dll \
    Microsoft.Web.WebView2.Core.dll WebView2Loader.dll THIRD-PARTY-NOTICES.txt WebView2-LICENSE.txt; do
    [[ -s "$app/$name" ]] || fail "묶음에 $name 이 없습니다."
done
extra=$(find "$app" -name '*.dylib' -o -name '*.so')
[[ -z $extra ]] || fail "윈도우용이 아닌 라이브러리가 들었습니다: $extra"

# 함께 넣는 패키지에는 만든 쪽의 경로가 원래 들어 있어, 이 Mac 의 경로만 찾는다.
leaks=$(LC_ALL=C grep -rlaF -e "$HOME/" -e "$root/" -e "$build/" -e "${build:A}/" "$app" || true)
[[ -z $leaks ]] || fail "빌드한 Mac 의 경로가 남아 있습니다: $leaks"

mkdir -p "$root/dist"
zip="$root/dist/MapleDock-win-x64.zip"
/bin/rm -f "$zip"
# ditto 는 윈도우에서 쓰레기 파일로 보이는 "._" 파일을 함께 넣어 zip 을 쓴다.
(cd "$build" && /usr/bin/zip -qrX "$zip" MapleDock)

print "파일     $zip"
print "버전     $(dotnet msbuild "$root/windows/MapleDock.App" -getProperty:Version)"
print "SHA-256  $(shasum -a 256 "$zip" | cut -d' ' -f1)"
print "커밋     $(git -C "$root" rev-parse HEAD)"
