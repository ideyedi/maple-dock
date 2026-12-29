#!/bin/bash
# 넥슨 API 키 형태의 값이 리포에 있으면 실패한다. 찾은 값은 출력하지 않고 위치만 알린다.
set -euo pipefail

pattern='(live|test)_[0-9a-f]{16,}'
found=0

# 아직 git add 하지 않은 새 파일도 본다. 올린 뒤에 잡으면 늦다.
files=$(git grep --untracked -naEo -e "$pattern" | cut -d: -f1,2 | sort -u || true)
if [[ -n $files ]]; then
    echo "키 형태의 값이 있는 파일과 줄:"
    echo "$files"
    found=1
fi

# 넣었다가 지운 값도 공개된 이력에 남는다. 시작 커밋을 알 수 없는 push 에서는 파일만 본다.
if [[ -n ${COMMITS:-} ]] && git rev-parse -q --verify "${COMMITS%%..*}^{commit}" > /dev/null; then
    commits=$(git log --text --format=%h -G"$pattern" "$COMMITS" --)
    if [[ -n $commits ]]; then
        echo "키 형태의 값을 넣거나 지운 커밋:"
        echo "$commits"
        found=1
    fi
fi

exit $found
