# 권한을 주지 않는다. 정하지 않으면 편집자 권한이 있을 수 있는 기본 계정으로 돈다.
resource "google_service_account" "web" {
  account_id   = "${local.name}-web"
  display_name = "MapleDock 웹 실행용"

  depends_on = [google_project_service.this]
}

resource "google_cloud_run_v2_service" "web" {
  name                 = local.name
  location             = local.region
  invoker_iam_disabled = true
  deletion_protection  = false

  scaling {
    min_instance_count = 0
    max_instance_count = 1
  }

  template {
    service_account = google_service_account.web.email
    timeout         = "30s"

    # 본문 1MiB(기록은 2MiB)가 HTML 5MB 까지 불어난다. 한꺼번에 많이 그리다 메모리가 모자라지 않게 한다.
    max_instance_request_concurrency = 4

    containers {
      # 처음 만들 때만 쓰는 예제다. 그 뒤의 이미지는 gcloud run deploy 가 바꾼다.
      image = "us-docker.pkg.dev/cloudrun/container/hello"

      resources {
        # 요청을 처리할 때만 CPU 값을 낸다.
        cpu_idle = true
        # 꺼져 있다 켜질 때만 CPU 를 더 받아 첫 화면이 빨리 뜬다.
        startup_cpu_boost = true

        limits = {
          cpu    = "1"
          memory = "512Mi"
        }
      }
    }
  }

  lifecycle {
    # gcloud run deploy 가 바꾸는 값. labels 에는 배포마다 새 nonce 가 들어간다.
    ignore_changes = [
      client,
      client_version,
      template[0].containers[0].image,
      template[0].labels,
    ]
  }

  depends_on = [google_project_service.this]
}
