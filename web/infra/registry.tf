resource "google_artifact_registry_repository" "this" {
  location      = local.region
  repository_id = local.name
  format        = "DOCKER"

  # KEEP 이 DELETE 를 이긴다. 최근 다섯 개만 남고, 되돌릴 수 있는 범위도 여기까지다.
  cleanup_policies {
    id     = "delete-old"
    action = "DELETE"

    condition {
      tag_state = "ANY"
    }
  }

  cleanup_policies {
    id     = "keep-recent"
    action = "KEEP"

    most_recent_versions {
      keep_count = 5
    }
  }

  depends_on = [google_project_service.this]
}
