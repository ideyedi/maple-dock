# 기본 키와 앞단의 비밀값을 읽는 권한만 준다(default_key.tf, front_secret.tf). 정하지 않으면 편집자 권한이 있을 수 있는 기본 계정으로 돈다.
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
    # 키 없는 방문자의 한도를 서버의 메모리에서 센다(LookupLimits.cs). 늘리면 한도도 대수만큼 늘어난다.
    # 배포하거나 서버를 갈아 끼우는 동안에는 잠깐 두 대가 될 수 있다.
    min_instance_count = 0
    max_instance_count = 1
  }

  template {
    service_account = google_service_account.web.email
    timeout         = "30s"

    # 메모리가 모자라지 않게 한꺼번에 그리는 조각의 수는 서버가 넷으로 막는다(Fragments.cs 의 DrawingGate). 그것이 없는 옛 이미지에는 4 로 두어야 한다.
    # 나머지 자리는 넥슨의 답을 기다리기만 하는 키 없는 방문자의 요청이 쓴다. 초당 5건이면 줄 5초와 넥슨 8초 동안 많아야 57건쯤이다(LookupLimits.cs, Lookup.cs).
    max_instance_request_concurrency = 80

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

      dynamic "env" {
        for_each = var.default_key_version == null ? {} : {
          DefaultKey__PerSecond = var.default_key_per_second
          DefaultKey__PerDay    = var.default_key_per_day
        }

        content {
          name  = env.key
          value = env.value
        }
      }

      dynamic "env" {
        for_each = var.default_key_version[*]

        content {
          name = "DefaultKey__ApiKey"

          value_source {
            secret_key_ref {
              secret  = google_secret_manager_secret.default_key.secret_id
              version = env.value
            }
          }
        }
      }

      dynamic "env" {
        for_each = var.front_secret_version[*]

        content {
          name = "Front__Secret"

          value_source {
            secret_key_ref {
              secret  = google_secret_manager_secret.front_secret.secret_id
              version = env.value
            }
          }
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

  # 리비전을 만들 때 비밀을 읽을 권한이 있는지 본다.
  depends_on = [
    google_project_service.this,
    google_secret_manager_secret_iam_member.web,
    google_secret_manager_secret_iam_member.front_secret,
  ]
}
