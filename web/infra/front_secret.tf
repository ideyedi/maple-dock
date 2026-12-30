# 앞단(web/edge)이 요청에 붙이는 비밀값. 자리와 권한만 만들고 값은 gcloud 로 넣는다. 까닭은 default_key.tf 와 같다.
resource "google_secret_manager_secret" "front_secret" {
  secret_id = "${local.name}-front-secret"

  replication {
    auto {}
  }

  depends_on = [google_project_service.this]
}

resource "google_secret_manager_secret_iam_member" "front_secret" {
  secret_id = google_secret_manager_secret.front_secret.id
  role      = "roles/secretmanager.secretAccessor"
  member    = google_service_account.web.member
}
