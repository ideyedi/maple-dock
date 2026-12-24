output "registry" {
  description = "이미지를 올리는 곳"
  value       = google_artifact_registry_repository.this.registry_uri
}

output "url" {
  value = google_cloud_run_v2_service.web.uri
}
