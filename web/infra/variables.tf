variable "project_id" {
  description = "web/gcp.sh 가 gcloud 설정에서 읽어 넘긴다. terraform.tfvars 에 적으면 그 값이 이기므로 적지 않는다."
  type        = string
}

variable "billing_account" {
  description = "결제 계정 ID"
  type        = string
}

variable "budget_amount" {
  description = "예산 알림의 기준 금액. 25%, 50%, 100% 에서 알린다."
  type        = number
  default     = 200
}

variable "budget_currency" {
  description = "결제 계정의 통화. 다르면 예산을 만들지 못한다."
  type        = string
  default     = "USD"
}

variable "default_key_version" {
  description = "키 없는 방문자의 조회에 쓸 기본 키의 비밀 버전 번호. 없으면 그 조회를 켜지 않는다."
  type        = number
  default     = null
}

variable "default_key_per_second" {
  description = "기본 키로 1초에 부를 수 있는 넥슨 호출 수. 기본값은 개발 단계 키의 한도다."
  type        = number
  default     = 5
}

variable "default_key_per_day" {
  description = "기본 키로 하루에 부를 수 있는 넥슨 호출 수. 기본값은 개발 단계 키의 한도다."
  type        = number
  default     = 1000
}

variable "front_secret_version" {
  description = "앞단의 비밀값의 버전 번호. 있으면 웹이 그 값을 보내는 앞단의 요청만 받는다. 없으면 잠그지 않는다."
  type        = number
  default     = null
}
