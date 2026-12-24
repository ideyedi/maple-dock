# gcloud 사용자의 토큰은 할당량을 셀 프로젝트를 밝혀야 한다. 없으면 예산 API 가 403 을 낸다.
provider "google" {
  project               = var.project_id
  region                = local.region
  billing_project       = var.project_id
  user_project_override = true
}
