#!/bin/bash
# 이름을 따로 붙인 gcloud 설정 하나로만 명령을 돌린다. 이 컴퓨터의 기본 gcloud 설정, ADC, docker 로그인은 바꾸지 않는다.
# 쓰는 법:
#   web/gcp.sh gcloud run services list
#   web/gcp.sh terraform -chdir=web/infra plan
#   web/gcp.sh docker push <이미지>
set -euo pipefail

config=maple-dock
registry=asia-northeast3-docker.pkg.dev
fail() { echo "$1" >&2; exit 1; }
(( $# > 0 )) || fail "돌릴 명령을 적어 주세요. 쓰는 법은 이 파일의 위쪽에 있습니다."

# 셸에 있으면 설정에 적힌 계정과 프로젝트를 이긴다.
unset CLOUDSDK_CORE_ACCOUNT CLOUDSDK_CORE_PROJECT CLOUDSDK_AUTH_ACCESS_TOKEN_FILE \
    CLOUDSDK_AUTH_CREDENTIAL_FILE_OVERRIDE CLOUDSDK_AUTH_IMPERSONATE_SERVICE_ACCOUNT GOOGLE_IMPERSONATE_SERVICE_ACCOUNT
export CLOUDSDK_ACTIVE_CONFIG_NAME=$config

# 설정이 없어도 gcloud 는 성공으로 끝나고 빈 값을 준다.
project=$(gcloud config get project 2> /dev/null) || fail "gcloud 를 실행하지 못했습니다."
if [[ -z $project ]]; then
    gcloud config configurations describe "$config" > /dev/null 2>&1 \
        || fail "gcloud 설정 $config 이 없습니다. web/infra/README.md 의 '처음 한 번'을 따라 만들어 주세요."
    fail "gcloud 설정 $config 에 프로젝트가 없습니다. gcloud config set project PROJECT_ID --configuration=$config"
fi
token=$(gcloud auth print-access-token --quiet 2> /dev/null) \
    || fail "토큰을 받지 못했습니다. 로그인하지 않았거나 만료됐으면 gcloud auth login --configuration=$config"

if [[ $1 == docker ]]; then
    # 전역 docker 설정에 자격 증명이 섞이지 않게 쓰고 버리는 설정을 쓴다. 접속할 곳은 전역 설정에서 먼저 읽어 둔다.
    DOCKER_HOST=${DOCKER_HOST:-$(docker context inspect --format '{{.Endpoints.docker.Host}}')}
    DOCKER_CONFIG=$(mktemp -d)
    export DOCKER_HOST DOCKER_CONFIG
    trap '/bin/rm -rf "$DOCKER_CONFIG"' EXIT
    # docker login 은 도우미가 있으면 키체인에 저장하므로 파일에 직접 적는다.
    printf '{"auths":{"%s":{"auth":"%s"}}}' "$registry" \
        "$(printf 'oauth2accesstoken:%s' "$token" | base64 | tr -d '\n')" > "$DOCKER_CONFIG/config.json"
    "$@"
    exit
fi

export GOOGLE_OAUTH_ACCESS_TOKEN=$token TF_VAR_project_id=$project
exec "$@"
