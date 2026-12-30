locals {
  region = "asia-northeast3"
  name   = "maple-dock"
}

resource "google_project_service" "this" {
  for_each = toset([
    "artifactregistry.googleapis.com",
    "billingbudgets.googleapis.com",
    "iam.googleapis.com",
    "run.googleapis.com",
    "secretmanager.googleapis.com",
  ])

  service            = each.value
  disable_on_destroy = false
}

# 요청 로그에는 방문자의 IP 와, 키 없이 찾은 닉네임과 봉한 ocid 가 든 주소가 남는다. 요청 수·지연·응답 코드는 지표로 보이므로 로그는 저장하지 않는다.
resource "google_logging_project_exclusion" "requests" {
  name   = "${local.name}-requests"
  filter = "resource.type=\"cloud_run_revision\" AND resource.labels.service_name=\"${local.name}\" AND log_id(\"run.googleapis.com/requests\")"
}
