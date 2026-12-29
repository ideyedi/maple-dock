#!/bin/bash
# key-scan.sh 가 키 형태의 값을 놓치지 않는지 임시 리포에서 본다.
set -euo pipefail

scan="$(cd "$(dirname "$0")" && pwd)/key-scan.sh"
repo=$(mktemp -d)
trap 'rm -rf "$repo"' EXIT
cd "$repo"
git init -q
commit() { git add -A; git -c user.name=t -c user.email=t@example.com commit -qm "$1"; }
expect() { local want=$1 name=$2 got=0; "$scan" > /dev/null || got=$?; [[ $got == "$want" ]] || { echo "실패: $name (종료 코드 $got)"; exit 1; }; }
# 이 파일이 검사에 걸리지 않게 나눠 적는다.
key="live_""0123456789abcdef0123"

echo a > a.txt; commit 처음
export COMMITS="HEAD..HEAD"
expect 0 "키가 없음"

echo "$key" > new.txt
expect 1 "git add 하지 않은 새 파일"
echo new.txt > .gitignore
expect 0 "올라가지 않는 파일"
rm new.txt .gitignore

for content in "$key" "\0$key"; do
    export COMMITS="$(git rev-parse HEAD)..HEAD"
    printf '%b' "$content" > dump; commit 넣음
    expect 1 "커밋한 파일"
    rm dump; commit 지움
    expect 1 "넣었다가 지운 파일"
done
