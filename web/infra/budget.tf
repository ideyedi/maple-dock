# 크레딧이 걸린 결제 계정 전체를 시작일부터 쌓아서 센다.
resource "google_billing_budget" "credit" {
  billing_account = var.billing_account
  display_name    = local.name

  amount {
    specified_amount {
      currency_code = var.budget_currency
      units         = var.budget_amount
    }
  }

  budget_filter {
    # 크레딧을 빼고 세면 크레딧이 남은 동안 쓴 돈이 0 이라 알림이 오지 않는다.
    credit_types_treatment = "EXCLUDE_ALL_CREDITS"

    custom_period {
      start_date {
        year  = 2026
        month = 12
        day   = 1
      }
    }
  }

  dynamic "threshold_rules" {
    for_each = [0.25, 0.5, 1]

    content {
      threshold_percent = threshold_rules.value
    }
  }

  depends_on = [google_project_service.this]
}
