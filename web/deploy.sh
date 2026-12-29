#!/bin/bash
# main 을 웹에 배포한다. 올리기 전에 상태를 확인하고, 올린 뒤에는 사이트가 그 코드로 도는지 본다.
# 쓰는 법:
#   web/deploy.sh           확인하고 배포한다
#   web/deploy.sh --check   확인만 한다. 아무것도 올리지 않는다
# 브라우저 시험(e2e.mjs)은 돌리지 않는다. 병합하기 전에 돌린다.
set -euo pipefail
cd "$(dirname "$0")/.."

service=maple-dock region=asia-northeast3
fail() { echo "멈춤: $1" >&2; exit 1; }
run() { web/gcp.sh gcloud run "$@" --region="$region"; }
# 앞의 것은 트래픽이 최신 리비전을 따라가는지, 다음은 받는 리비전, 바깥 접속, 주소다.
state() { run services describe "$service" --format='value[separator="|"](status.traffic[0].latestRevision,status.traffic[0].revisionName,metadata.annotations."run.googleapis.com/ingress",status.url)'; }

[[ $# == 0 || $* == --check ]] || fail "쓰는 법은 이 파일의 위쪽에 있습니다."

git fetch -q origin main
[[ $(git branch --show-current) == main ]] || fail "main 이 아닙니다."
[[ -z $(git status --porcelain) ]] || fail "커밋하지 않은 변경이 있습니다."
[[ $(git rev-parse HEAD) == $(git rev-parse origin/main) ]] || fail "GitHub 의 main 과 다릅니다. git pull --ff-only 로 맞추세요."
commit=$(git rev-parse --short HEAD)

# 도는 중이거나 돌지 않은 것은 기다리지 않는다. 실패한 것만 막는다.
failed=$(gh run list --commit "$(git rev-parse HEAD)" --json name,conclusion --jq '[.[] | select(.conclusion == "failure") | .name] | join(", ")') \
    || fail "GitHub 의 시험 결과를 읽지 못했습니다."
[[ -z $failed ]] || fail "이 커밋에서 실패한 시험이 있습니다: $failed"
# 웹 시험은 웹이 바뀐 커밋에서만 돈다. 그 뒤에 문서만 병합했으면 위에서는 보이지 않는다.
web=$(gh run list --workflow web --branch main --event push --json conclusion,headSha --jq 'map(select(.conclusion != "cancelled"))[0] | select(.conclusion == "failure") | .headSha[:7]') \
    || fail "GitHub 의 웹 시험 결과를 읽지 못했습니다."
[[ -z $web ]] || fail "main 에서 마지막으로 돈 웹 시험이 실패했습니다: $web"

before=$(state) || fail "Cloud Run 의 상태를 읽지 못했습니다."
IFS='|' read -r follows revision ingress url <<< "$before"
[[ $ingress == all ]] || fail "사이트가 멈춰 있습니다. 배포하면 다시 열리므로 먼저 여세요(web/infra/README.md)."
[[ $follows == True ]] || fail "되돌린 리비전 $revision 에 머물러 있습니다. --to-latest 로 돌린 뒤 배포하세요(web/infra/README.md)."
echo "지금 $revision, 올릴 커밋 $commit"
if [[ $* == --check ]]; then exit; fi

project=$(web/gcp.sh gcloud config get project 2> /dev/null)
image="$region-docker.pkg.dev/$project/maple-dock/web:$commit"
# --pull 은 기본 이미지의 보안 수정을 받는다. --provenance=false 가 없으면 한 번에 버전이 여러 개 생긴다.
docker build -q --pull --platform linux/amd64 --provenance=false -f web/Dockerfile -t "$image" . > /dev/null
web/gcp.sh docker push -q "$image" > /dev/null
run deploy "$service" --image="$image" --quiet 2>&1 | tail -3

# 되돌릴지는 사람이 정한다.
broken() {
    echo "배포했지만 확인에 실패했습니다: $1" >&2
    echo "되돌리려면: web/gcp.sh gcloud run services update-traffic $service --region=$region --to-revisions=$revision=100" >&2
    exit 1
}
get() { curl -fsS --max-time 30 --retry 2 "$@"; }
IFS='|' read -r _ now _ _ <<< "$(state)"
[[ $now != "$revision" ]] || broken "트래픽이 새 리비전으로 가지 않았습니다."
home=$(get "$url/") || broken "첫 화면이 열리지 않습니다."
[[ $home == *MapleDock* ]] || broken "첫 화면의 내용이 다릅니다."
get -o /dev/null -H 'Content-Type: application/json' -d '{"account_list":[]}' "$url/fragments/characters" || broken "화면 조각을 그리지 못합니다."
for file in web/MapleDock.Web/wwwroot/*.js; do
    get "$url/$(basename "$file")" | cmp -s - "$file" || broken "$(basename "$file") 이 이 커밋의 것과 다릅니다."
done
echo "배포했습니다: $now ($commit) $url"
