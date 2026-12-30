# 키 없는 방문자의 조회에 쓰는 넥슨 키. 자리와 권한만 만든다. 값을 여기에 적으면 상태 파일에 남으므로 gcloud 로 넣는다.
resource "google_secret_manager_secret" "default_key" {
  secret_id = "${local.name}-default-key"

  replication {
    auto {}
  }

  depends_on = [google_project_service.this]
}

resource "google_secret_manager_secret_iam_member" "web" {
  secret_id = google_secret_manager_secret.default_key.id
  role      = "roles/secretmanager.secretAccessor"
  member    = google_service_account.web.member
}
