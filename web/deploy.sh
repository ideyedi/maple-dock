#!/bin/bash
# main 을 웹(Cloud Run)과 앞단(Cloudflare Workers, web/edge)에 차례로 배포한다. 올리기 전에 상태를 확인하고, 올린 뒤에는 사이트가 그 코드로 도는지 본다.
# 쓰는 법:
#   web/deploy.sh           확인하고 배포한다
#   web/deploy.sh --check   확인만 한다. 아무것도 올리지 않는다
# 브라우저 시험(e2e.mjs)은 돌리지 않는다. 병합하기 전에 돌린다.
set -euo pipefail
cd "$(dirname "$0")/.."

service=maple-dock region=asia-northeast3
fail() { echo "멈춤: $1" >&2; exit 1; }
run() { web/gcp.sh gcloud run "$@" --region="$region"; }
edge() { (cd web/edge && WRANGLER_SEND_METRICS=false npx --no-install wrangler "$@"); }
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

# 앞단에 올릴 수 있는지는 Cloud Run 을 바꾸기 전에 본다. 입력이 터미널이면 로그인하는 창을 띄우므로 막는다.
npm ci --prefix web/edge --ignore-scripts --silent || fail "wrangler 를 설치하지 못했습니다."
secrets=$(edge secret list < /dev/null) || fail "앞단을 읽지 못했습니다. 로그인하고 비밀값을 넣었는지 보세요(web/infra/README.md 의 '앞단')."
[[ $secrets == *'"FRONT_SECRET"'* ]] || fail "앞단에 비밀값이 없습니다(web/infra/README.md 의 '앞단')."
echo "지금 $revision, 올릴 커밋 $commit"
if [[ $* == --check ]]; then exit; fi

project=$(web/gcp.sh gcloud config get project 2> /dev/null)
image="$region-docker.pkg.dev/$project/maple-dock/web:$commit"
# --pull 은 기본 이미지의 보안 수정을 받는다. --provenance=false 가 없으면 한 번에 버전이 여러 개 생긴다.
docker build -q --pull --platform linux/amd64 --provenance=false -f web/Dockerfile -t "$image" . > /dev/null

# 앞단이 바로 줄 파일을 방금 만든 이미지에서 꺼낸다. 떠 있는 웹은 앞단이 아니면 답하지 않는다. 뜨지 않는 이미지도 올리기 전에 여기서 걸린다.
work=$(mktemp -d)
trap '/bin/rm -rf "$work"' EXIT
container=$(docker run --rm -d --platform linux/amd64 -p 127.0.0.1::8080 "$image")
trap 'docker stop "$container" > /dev/null || true; /bin/rm -rf "$work"' EXIT
local=http://$(docker port "$container" 8080) && curl -fs --retry 30 --retry-delay 1 --retry-all-errors -o /dev/null "$local/" \
    || fail "만든 이미지가 뜨지 않습니다."
docker cp -q "$container:/app" "$work/app"
node web/edge/files.mjs "$work/app" "$local"

web/gcp.sh docker push -q "$image" > /dev/null
run deploy "$service" --image="$image" --quiet 2>&1 | tail -3

# 되돌릴지는 사람이 정한다.
undo="web/gcp.sh gcloud run services update-traffic $service --region=$region --to-revisions=$revision=100"
broken() {
    printf '배포했지만 확인에 실패했습니다: %s\n되돌리려면:\n%s\n' "$1" "$undo" >&2
    exit 1
}
# 청하지 않아도 앞단이 압축해 보낼 때가 있다. macOS 의 curl 8.14.1 은 --retry 만 쓰면 403 과 404, 끊긴 연결도 성공으로 끝낸다.
get() { curl -fsS --compressed --max-time 30 --retry 2 --retry-all-errors "$@"; }
after=$(state) || broken "Cloud Run 의 상태를 읽지 못했습니다."
IFS='|' read -r _ now _ _ <<< "$after"
[[ $now != "$revision" ]] || broken "트래픽이 새 리비전으로 가지 않았습니다."
# 웹이 먼저다. 그사이 옛 앞단은 새 파일을 몰라 웹으로 넘기고, 옛 창이 부르는 파일은 그대로 준다.
WRANGLER_OUTPUT_FILE_PATH=$work/deployed edge deploy --var "ORIGIN:$url" > /dev/null || broken "앞단을 올리지 못했습니다. 옛 앞단으로도 새 웹이 열리므로, 고친 뒤 다시 배포해도 됩니다."
undo+=$'\n(cd web/edge && npx wrangler rollback)'
site=$(sed -n 's/.*"type":"deploy".*"targets":\["\([^"]*\)".*/\1/p' "$work/deployed")
[[ -n $site ]] || broken "앞단은 올렸지만 주소를 읽지 못했습니다."
home=$(get "$site/") || broken "첫 화면이 열리지 않습니다."
[[ $home == *MapleDock* ]] || broken "첫 화면의 내용이 다릅니다."
# 첫 화면은 웹이 그리고 모듈은 앞단이 준다.
[[ $home =~ m/[0-9a-f]{16}/ && -d web/edge/dist/${BASH_REMATCH[0]} ]] || broken "첫 화면이 앞단에 올린 모듈을 부르지 않습니다."
modules=$site/${BASH_REMATCH[0]}
get -o /dev/null -H 'Content-Type: application/json' -d '{"account_list":[]}' "$site/fragments/characters" || broken "화면 조각을 그리지 못합니다."
for file in web/MapleDock.Web/wwwroot/*.js; do
    get "$modules$(basename "$file")" | cmp -s - "$file" || broken "$(basename "$file") 이 이 커밋의 것과 다릅니다."
done
echo "배포했습니다: $now ($commit) $site"
