#!/bin/zsh
# QA 용으로 묶은 앱을 띄우고 명령을 보낸다. 쓰는 앱과 키·자료가 섞이지 않는다.
# 쓰는 법:
#   scripts/package-avalonia.sh com.ideyedi.MapleDock.qa   # 앱을 묶는다
#   scripts/qa.sh open                                     # 띄운다. 처음이면 설정에서 키를 넣는다
#   scripts/qa.sh "click 스킬" idle "shot skills"          # 차례로 하고 결과를 적는다
# 명령: shot 이름, webshot 이름, tip 이름 칸의말, texts, names, click 이름, jobs, pick 번호, scroll 값, size 폭 높이, idle, sleep 밀리초, quit
# 그림은 자료 폴더에 남는다. 실제 캐릭터가 나오므로 리포에 넣지 않는다.
set -euo pipefail

root=${0:A:h:h}
data="$HOME/Library/Containers/com.ideyedi.MapleDock.qa/Data/qa"
fail() { print -u2 "$1"; exit 1 }
(( $# > 0 )) || fail "명령을 적어 주세요. 쓰는 법은 이 파일의 위쪽에 있습니다."

if [[ $1 == open ]]; then
    app="$root/dist/MapleDock-qa.app"
    [[ -d $app ]] || fail "먼저 scripts/package-avalonia.sh com.ideyedi.MapleDock.qa 로 묶어 주세요."
    # 새 창이 앞으로 나와 하던 일을 가리지 않게 뒤에서 띄운다.
    open -g -n --env MAPLEDOCK_DATA="$data" "$app"
    print "자료 폴더  $data"
    exit 0
fi

[[ -d $data ]] || fail "QA 앱을 띄운 적이 없습니다. scripts/qa.sh open 부터 하세요."
/bin/rm -f "$data/out"
print -l -- "$@" > "$data/cmd.tmp"
/bin/mv -f "$data/cmd.tmp" "$data/cmd"
for _ in {1..${QA_TIMEOUT:-600}}; do
    if [[ -e $data/out ]]; then cat "$data/out"; exit 0; fi
    sleep 0.1
done
fail "앱이 답하지 않습니다. 떠 있는지 확인해 주세요."
