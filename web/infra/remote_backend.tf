terraform {
  # 버킷 이름은 프로젝트마다 달라 init 때 넘긴다.
  backend "gcs" {
    prefix = "web"
  }
}
