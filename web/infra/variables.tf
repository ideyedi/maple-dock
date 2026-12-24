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
