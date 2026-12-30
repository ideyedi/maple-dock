# 웹 인프라

Google Cloud 서울 리전의 Cloud Run 하나로 돈다. 리소스는 Terraform 이, 이미지 배포는 gcloud 가 맡는다. 서버의 비밀값은 키 없는 방문자의 조회에 쓰는 [기본 키](#기본-키) 하나이고, Secret Manager 에 둔다.

명령은 리포 루트에서 돌리고, 원격에 닿는 것은 `web/gcp.sh` 를 앞에 붙인다. `maple-dock` 이라는 gcloud 설정의 계정과 프로젝트로만 돌고, 컴퓨터의 기본 gcloud 설정과 ADC, docker 로그인은 바꾸지 않는다.

## 처음 한 번

`PROJECT_ID` 와 `BILLING_ACCOUNT` 는 자기 값으로 바꾼다.

gcloud 설정을 따로 만들고 로그인한다. 프로젝트가 이미 있으면 `projects create` 는 건너뛴다.

```sh
PROJECT_ID=my-project-id
gcloud config configurations create maple-dock --no-activate
gcloud auth login --configuration=maple-dock
gcloud projects create "$PROJECT_ID" --configuration=maple-dock
gcloud config set project "$PROJECT_ID" --configuration=maple-dock
```

결제 계정을 확인해 연결한다. API 를 켤지 물으면 켠다.

```sh
web/gcp.sh gcloud billing accounts list --format="table(name.basename(), currencyCode, open)"
BILLING_ACCOUNT=000000-000000-000000
web/gcp.sh gcloud billing projects link "$PROJECT_ID" --billing-account="$BILLING_ACCOUNT"
```

Terraform 이 쓸 API 와 상태를 둘 버킷을 만든다.

```sh
web/gcp.sh gcloud services enable cloudresourcemanager.googleapis.com
web/gcp.sh gcloud storage buckets create "gs://$PROJECT_ID-tfstate" --location=asia-northeast3 --uniform-bucket-level-access --public-access-prevention
web/gcp.sh gcloud storage buckets update "gs://$PROJECT_ID-tfstate" --versioning
```

`web/infra/terraform.tfvars` 를 만든다. 통화는 위 목록에 나온 결제 계정의 통화이고, 금액은 그 통화로 적는다. 금액의 25%, 50%, 100% 에서 결제 계정 관리자에게 메일이 간다.

```hcl
billing_account = "000000-000000-000000"
budget_amount   = 200
budget_currency = "USD"
```

계획을 확인하고 만든다. 이때 서비스에는 예제 이미지가 뜬다.

```sh
web/gcp.sh terraform -chdir=web/infra init -backend-config="bucket=$PROJECT_ID-tfstate"
web/gcp.sh terraform -chdir=web/infra plan
web/gcp.sh terraform -chdir=web/infra apply
```

## 배포

병합한 `main` 에서 돌린다. `--check` 를 붙이면 확인만 하고 올리지 않는다.

```sh
web/deploy.sh
```

- 깨끗한 `main` 이고 GitHub 와 같은지, 그 커밋과 `main` 의 가장 최근 웹 시험에 실패가 없는지, 사이트가 멈춰 있거나 되돌린 리비전에 머물러 있지 않은지 본 뒤 올린다. GitHub 의 시험이 도는 중이면 기다리지 않으므로, 브라우저 시험(`e2e.mjs`)은 병합하기 전에 돌린다
- 올린 뒤에는 첫 화면과 화면 조각이 열리는지, 모듈이 그 커밋의 것과 같은지 본다. 다르면 되돌리는 명령을 보이고 멈춘다. 저절로 되돌리지는 않는다
- `--provenance=false` 를 빼면 한 번 올릴 때 버전이 여러 개 생겨 남는 이미지가 줄어든다.
- 배포할 때 `--tag` 와 `--revision-suffix` 는 쓰지 않는다. 리비전 이름이 고정되어 Terraform 의 다음 변경이 충돌한다.

## 기본 키

키 없이 온 방문자가 닉네임으로 캐릭터를 볼 때 서버가 쓰는 넥슨 키다. 켜지 않으면 캐릭터를 보려는 방문자는 자기 키를 넣어야 한다.

Terraform 은 비밀의 자리와 읽을 권한만 만든다. 값은 상태 파일에 남지 않게 따로 넣는다.

### 켜기

1. 이 조회가 든 코드를 [배포](#배포)하고, 번호를 적지 않은 채 `plan` 과 `apply` 를 돌려 비밀의 자리를 만든다. 이때 한꺼번에 받는 요청의 수도 4 에서 80 으로 는다. 옛 이미지는 그리는 수를 스스로 막지 않아 메모리가 모자랄 수 있으므로 배포가 먼저다.
2. 터미널에서 직접 키를 넣는다. 붙여 넣은 키는 화면, 셸 기록, 명령의 인자에 남지 않는다. 끝나면 버전 번호가 나온다.

   ```sh
   (printf '기본 키: '; read -rs KEY; echo; [ -n "$KEY" ] && printf %s "$KEY" | web/gcp.sh gcloud secrets versions add maple-dock-default-key --data-file=-)
   ```

3. `web/infra/terraform.tfvars` 에 그 번호와 키의 한도를 적고 `plan` 과 `apply` 를 다시 돌린다. 한도를 적지 않으면 개발 단계 키의 것(초당 5건, 하루 1,000건)이다.

   ```hcl
   default_key_version    = 1
   default_key_per_second = 5
   default_key_per_day    = 1000
   ```

값이 없는 번호를 적으면 서버가 뜨지 못하므로 2 를 먼저 한다. 켜졌으면 아래가 1 을 낸다. 0 이면 넣은 키의 형식이 틀렸거나 새 리비전으로 넘어가지 않은 것이다.

```sh
curl -s "$(web/gcp.sh terraform -chdir=web/infra output -raw url)" | grep -c data-lookup
```

### 바꾸기

새 키를 2 처럼 넣고 `default_key_version` 을 새 번호로 고쳐 `apply` 한다. 비밀은 [서버가 뜰 때 한 번 읽으므로](https://docs.cloud.google.com/run/docs/configuring/services/secrets) 값을 넣기만 해서는 바뀌지 않고, `apply` 가 만든 새 리비전부터 쓴다. 키 없는 방문자가 추가해 둔 캐릭터는 다음에 열 때 닉네임으로 한 번씩 다시 찾는다. 새 키로 열리는지 본 뒤 옛 번호를 지운다. 지운 값은 되살릴 수 없고, 그 번호를 쓰던 리비전으로는 되돌릴 수 없다. 1 자리에 옛 번호를 적는다.

```sh
web/gcp.sh gcloud secrets versions destroy 1 --secret=maple-dock-default-key
```

### 끄기

`terraform.tfvars` 에서 `default_key_version` 을 지우고 `apply` 한다. 키까지 없애려면 그 뒤에 위 명령으로 번호를 지운다. 켜 둔 채 지우면 새로 뜨는 서버가 키를 읽지 못해 사이트 전체가 열리지 않는다.

되돌린 리비전에 머물러 있으면 켜기, 바꾸기, 끄기가 모두 적용되지 않는다. 먼저 최신으로 돌린다.

## 되돌리기

```sh
web/gcp.sh gcloud run revisions list --service=maple-dock --region=asia-northeast3
web/gcp.sh gcloud run services update-traffic maple-dock --region=asia-northeast3 --to-revisions=REVISION=100
```

없어진 조각이나 모듈을 부르는 열린 창은 페이지를 새로고침해야 한다. 되돌린 뒤에는 새로 배포해도 그 리비전에 머문다. 새 배포를 내보낼 때 최신으로 돌린다.

```sh
web/gcp.sh gcloud run services update-traffic maple-dock --region=asia-northeast3 --to-latest
```

## 멈추고 다시 열기

바깥 접속만 막는다. 주소, 설정, 이미지는 그대로 남는다.

```sh
web/gcp.sh gcloud run services update maple-dock --region=asia-northeast3 --ingress=internal
```

다시 열 때는 `all` 로 돌린다.

```sh
web/gcp.sh gcloud run services update maple-dock --region=asia-northeast3 --ingress=all
```

- `run.tf` 에 `ingress` 를 적지 않아 Terraform 은 이 값을 차이로 보지 않는다. `apply` 로 다시 열리지 않으니 위 명령으로 연다.
- `--scaling=0` 으로도 멈추지만 `run.tf` 의 `scaling` 과 어긋나 쓰지 않는다.
- 멈춘 동안에는 배포하지 않는다. `gcloud run deploy` 의 `--ingress` 기본값이 `all` 이다.

## 전부 지우기

이미지와 기본 키, 상태까지 지워지고 되살릴 수 없다. 켜 둔 API 는 그대로 남는다.

```sh
PROJECT_ID=my-project-id
web/gcp.sh terraform -chdir=web/infra destroy
web/gcp.sh gcloud storage rm --recursive "gs://$PROJECT_ID-tfstate"
gcloud config configurations delete maple-dock
```
