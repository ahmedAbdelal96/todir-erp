locals {
  project = var.staging_project_name
}

resource "docker_volume" "data_protection" {
  name = "${local.project}-data-protection"
}

resource "docker_volume" "object_storage" {
  name = "${local.project}-object-storage"
}

resource "docker_volume" "clamav_database" {
  name = "${local.project}-clamav-database"
}

resource "docker_network" "private" {
  name = "${local.project}-private"
  ipam_config {
    subnet = var.private_network_subnet
  }
}

resource "docker_container" "postgres" {
  name  = "${local.project}-postgres"
  image = "postgres:18@sha256:74935e72241653ca55e0414067e6d8763aceb8a810eb51b452253ec3dcfc4336"
  env = [
    "POSTGRES_USER=postgres",
    "POSTGRES_PASSWORD=${var.database_admin_password}",
    "POSTGRES_DB=${var.database_name}",
  ]
  healthcheck {
    test     = ["CMD-SHELL", "pg_isready -U postgres -d ${var.database_name}"]
    interval = "5s"
    timeout  = "5s"
    retries  = 12
  }
  wait         = true
  wait_timeout = 120
  networks_advanced {
    name = docker_network.private.name
  }
}

resource "docker_container" "rabbitmq" {
  name  = "${local.project}-rabbitmq"
  image = "rabbitmq:4.1-management@sha256:19c5ee40801d36eaa46020c9e2ff802c4ef7e74839a00b0f8bd43f935f845778"
  # The image entrypoint drops to the rabbitmq account after fixing ownership
  # of the mounted TLS material; the container never runs the broker as root.
  user = "0"
  env = [
    "RABBITMQ_DEFAULT_USER=todir",
    "RABBITMQ_DEFAULT_PASS=${var.rabbit_password}",
    "RABBITMQ_DEFAULT_VHOST=/erp-staging",
  ]
  healthcheck {
    test     = ["CMD-SHELL", "rabbitmq-diagnostics -q ping"]
    interval = "5s"
    timeout  = "5s"
    retries  = 12
  }
  wait         = true
  wait_timeout = 120
  volumes {
    host_path      = var.rabbit_tls_directory
    container_path = "/etc/rabbitmq/tls"
    read_only      = true
  }
  volumes {
    host_path      = abspath("${path.root}/../containers/rabbitmq.conf")
    container_path = "/etc/rabbitmq/rabbitmq.conf"
    read_only      = true
  }
  networks_advanced {
    name    = docker_network.private.name
    aliases = ["rabbitmq"]
  }
}

resource "docker_container" "minio" {
  name = "${local.project}-minio"
  # The upstream community image is no longer pullable from Docker Hub or Quay.
  # This public mirror preserves the exact release and is pinned by digest.
  image   = "jumpserver/minio:RELEASE.2024-06-13T22-53-53Z@sha256:fea940414bd63fc721a8f5a1103d00b58312ecb9cdb89557b1164f32f23777f8"
  command = ["server", "/data", "--console-address", ":9001"]
  env = [
    "MINIO_ROOT_USER=minio-admin",
    "MINIO_ROOT_PASSWORD=${var.object_storage_root_password}",
  ]
  volumes {
    volume_name    = docker_volume.object_storage.name
    container_path = "/data"
  }
  networks_advanced {
    name    = docker_network.private.name
    aliases = ["minio"]
  }
}

resource "docker_container" "minio_init" {
  name       = "${local.project}-minio-init"
  image      = "jumpserver/minio:RELEASE.2024-06-13T22-53-53Z@sha256:fea940414bd63fc721a8f5a1103d00b58312ecb9cdb89557b1164f32f23777f8"
  entrypoint = ["sh", "/opt/bootstrap/minio-bootstrap.sh"]
  env = [
    "MINIO_ROOT_ENDPOINT=http://${docker_container.minio.name}:9000",
    "MINIO_ROOT_USER=minio-admin",
    "MINIO_ROOT_PASSWORD=${var.object_storage_root_password}",
    "MINIO_APP_ACCESS_KEY=${var.object_storage_access_key}",
    "MINIO_APP_PASSWORD=${var.object_storage_password}",
  ]
  networks_advanced {
    name = docker_network.private.name
  }
  depends_on = [docker_container.minio]
  volumes {
    host_path      = abspath("${path.root}/../containers/minio-private-files-policy.json")
    container_path = "/tmp/private-files-policy.json"
    read_only      = true
  }
  volumes {
    host_path      = abspath("${path.root}/../containers/minio-bootstrap.sh")
    container_path = "/opt/bootstrap/minio-bootstrap.sh"
    read_only      = true
  }
  volumes {
    host_path      = abspath("${path.root}/../containers/minio-private-files-cors.xml")
    container_path = "/tmp/private-files-cors.xml"
    read_only      = true
  }
  must_run = false
  attach   = true
}

resource "docker_container" "clamav" {
  name    = "${local.project}-clamav"
  image   = "clamav/clamav:1.5.4_base-debian13-slim@sha256:c811c2c86ab39282ce0a2edadbe935b837c6792a76f745b08a2bb2246ac03baf"
  restart = "unless-stopped"
  healthcheck {
    test         = ["CMD-SHELL", "clamdscan --ping 2"]
    interval     = "30s"
    timeout      = "10s"
    retries      = 5
    start_period = "3m"
  }
  wait         = true
  wait_timeout = 600
  volumes {
    volume_name    = docker_volume.clamav_database.name
    container_path = "/var/lib/clamav"
  }
  networks_advanced {
    name    = docker_network.private.name
    aliases = ["clamav"]
  }
}

resource "docker_container" "migrator" {
  name     = "${local.project}-migrator"
  image    = var.migrator_image
  must_run = false
  attach   = true
  env = [
    "TODIR_MIGRATOR_CONNECTION=Host=${docker_container.postgres.name};Database=${var.database_name};Username=postgres;Password=${var.database_admin_password}",
    "TODIR_RUNTIME_PASSWORD=${var.database_runtime_password}",
    "TODIR_REPOSITORY_ROOT=/app",
  ]
  networks_advanced {
    name = docker_network.private.name
  }
  depends_on = [docker_container.postgres]
}

resource "docker_container" "api" {
  name     = "${local.project}-api"
  image    = var.api_image
  restart  = "on-failure"
  must_run = false
  env = [
    "ASPNETCORE_ENVIRONMENT=${var.environment_name}",
    "TODIR_DATA_PROTECTION_KEYS=/app/keys",
    "TODIR_DATA_PROTECTION_CERTIFICATE_BASE64=${var.data_protection_certificate_base64}",
    "TODIR_DATA_PROTECTION_CERTIFICATE_PASSWORD=${var.data_protection_certificate_password}",
    "TODIR_OAUTH_SIGNING_CERTIFICATE_BASE64=${var.oauth_signing_certificate_base64}",
    "TODIR_OAUTH_SIGNING_CERTIFICATE_PASSWORD=${var.oauth_signing_certificate_password}",
    "TODIR_OAUTH_ENCRYPTION_CERTIFICATE_BASE64=${var.oauth_encryption_certificate_base64}",
    "TODIR_OAUTH_ENCRYPTION_CERTIFICATE_PASSWORD=${var.oauth_encryption_certificate_password}",
    "SSL_CERT_FILE=/etc/ssl/certs/staging-web-ca.crt",
    "SSL_CERT_DIR=/etc/ssl/certs",
    "TODIR_DB_COMMAND_TIMEOUT_SECONDS=15",
    "TODIR_DB_MAX_POOL_SIZE=20",
    "TODIR_ENTITLEMENT_HMAC_KEY=${var.entitlement_hmac_key}",
    "TODIR_DATABASE_CONNECTION=Host=${docker_container.postgres.name};Database=${var.database_name};Username=erp_app;Password=${var.database_runtime_password}",
    "TODIR_REDIS_ENABLED=false",
    "TODIR_FILES_BUCKET=private-files",
    "TODIR_FILES_PUBLIC_ENDPOINT=https://files.localhost:${var.web_port}",
    "TODIR_FILES_REGION=us-east-1",
    "TODIR_FILES_ACCESS_KEY=${var.object_storage_access_key}",
    "TODIR_FILES_SECRET_KEY=${var.object_storage_password}",
    "TODIR_FILES_SCANNER_HOST=clamav",
    "TODIR_FILES_SCANNER_PORT=3310",
    "TODIR_FILES_SCANNER_TIMEOUT_SECONDS=30",
    "TODIR_RABBITMQ_HOST=${docker_container.rabbitmq.name}",
    "TODIR_RABBITMQ_PORT=5671",
    "TODIR_RABBITMQ_VHOST=/erp-staging",
    "TODIR_RABBITMQ_USER=todir",
    "TODIR_RABBITMQ_PASSWORD=${var.rabbit_password}",
    "TODIR_RABBITMQ_TLS=true",
    "TODIR_RABBITMQ_TLS_SERVER_NAME=rabbitmq",
    "TODIR_RABBITMQ_CA_CERTIFICATE_PATH=/etc/rabbitmq/tls/ca.crt",
    "TODIR_CORS_ORIGINS=https://127.0.0.1:${var.web_port}",
    "TODIR_TRUSTED_PROXY_ADDRESSES=${var.reverse_proxy_ip}",
    "TODIR_STAGING_VERIFICATION=${var.staging_replay_token != "" ? "true" : "false"}",
    "TODIR_STAGING_REPLAY_TOKEN=${var.staging_replay_token}",
  ]
  volumes {
    volume_name    = docker_volume.data_protection.name
    container_path = "/app/keys"
  }
  volumes {
    host_path      = abspath("${var.rabbit_tls_directory}/ca.crt")
    container_path = "/etc/rabbitmq/tls/ca.crt"
    read_only      = true
  }
  volumes {
    host_path      = abspath("${var.web_tls_directory}/ca.crt")
    container_path = "/etc/ssl/certs/staging-web-ca.crt"
    read_only      = true
  }
  networks_advanced {
    name    = docker_network.private.name
    aliases = ["api"]
  }
  depends_on = [docker_container.migrator, docker_container.rabbitmq, docker_container.minio_init, docker_container.clamav]
}

resource "docker_container" "worker" {
  name     = "${local.project}-worker"
  image    = var.worker_image
  restart  = "on-failure"
  must_run = false
  env = [
    "TODIR_DB_COMMAND_TIMEOUT_SECONDS=15",
    "TODIR_DB_MAX_POOL_SIZE=20",
    "TODIR_DATABASE_CONNECTION=Host=${docker_container.postgres.name};Database=${var.database_name};Username=erp_app;Password=${var.database_runtime_password}",
    "TODIR_REDIS_ENABLED=false",
    "TODIR_RABBITMQ_HOST=${docker_container.rabbitmq.name}",
    "TODIR_RABBITMQ_PORT=5671",
    "TODIR_RABBITMQ_VHOST=/erp-staging",
    "TODIR_RABBITMQ_USER=todir",
    "TODIR_RABBITMQ_PASSWORD=${var.rabbit_password}",
    "TODIR_RABBITMQ_TLS=true",
    "TODIR_RABBITMQ_TLS_SERVER_NAME=rabbitmq",
    "TODIR_RABBITMQ_CA_CERTIFICATE_PATH=/etc/rabbitmq/tls/ca.crt",
    "TODIR_RABBITMQ_CONSUMER=true",
    "TODIR_MAINTENANCE_INTERVAL_SECONDS=2",
    "TODIR_FAILURE_INJECTION=${var.failure_injection}",
    "TODIR_FAILURE_INJECTION_MARKER=/tmp/crash-after-inbox-commit",
    "TODIR_FAILURE_INJECTION_POISON_MARKER=/tmp/poison-message",
  ]
  volumes {
    host_path      = abspath("${var.rabbit_tls_directory}/ca.crt")
    container_path = "/etc/rabbitmq/tls/ca.crt"
    read_only      = true
  }
  networks_advanced {
    name = docker_network.private.name
  }
  depends_on = [docker_container.migrator, docker_container.rabbitmq]
}

resource "docker_container" "worker_secondary" {
  name     = "${local.project}-worker-secondary"
  image    = var.worker_image
  restart  = "on-failure"
  must_run = false
  env = [
    "TODIR_DB_COMMAND_TIMEOUT_SECONDS=15",
    "TODIR_DB_MAX_POOL_SIZE=20",
    "TODIR_DATABASE_CONNECTION=Host=${docker_container.postgres.name};Database=${var.database_name};Username=erp_app;Password=${var.database_runtime_password}",
    "TODIR_REDIS_ENABLED=false",
    "TODIR_RABBITMQ_HOST=${docker_container.rabbitmq.name}",
    "TODIR_RABBITMQ_PORT=5671",
    "TODIR_RABBITMQ_VHOST=/erp-staging",
    "TODIR_RABBITMQ_USER=todir",
    "TODIR_RABBITMQ_PASSWORD=${var.rabbit_password}",
    "TODIR_RABBITMQ_TLS=true",
    "TODIR_RABBITMQ_TLS_SERVER_NAME=rabbitmq",
    "TODIR_RABBITMQ_CA_CERTIFICATE_PATH=/etc/rabbitmq/tls/ca.crt",
    "TODIR_RABBITMQ_CONSUMER=true",
    "TODIR_MAINTENANCE_INTERVAL_SECONDS=2",
    "TODIR_FAILURE_INJECTION=${var.failure_injection}",
    "TODIR_FAILURE_INJECTION_POISON_MARKER=/tmp/poison-message",
  ]
  volumes {
    host_path      = abspath("${var.rabbit_tls_directory}/ca.crt")
    container_path = "/etc/rabbitmq/tls/ca.crt"
    read_only      = true
  }
  networks_advanced {
    name = docker_network.private.name
  }
  depends_on = [docker_container.migrator, docker_container.rabbitmq]
}

resource "docker_container" "web" {
  name     = "${local.project}-web"
  image    = var.web_image
  restart  = "on-failure"
  must_run = false
  ports {
    ip       = var.web_bind_ip
    internal = 18443
    external = var.web_port
  }
  volumes {
    host_path      = abspath("${path.root}/../containers/staging-web.conf")
    container_path = "/etc/nginx/conf.d/default.conf"
    read_only      = true
  }
  volumes {
    host_path      = abspath(var.web_tls_directory)
    container_path = "/etc/nginx/tls"
    read_only      = true
  }
  networks_advanced {
    name         = docker_network.private.name
    ipv4_address = var.reverse_proxy_ip
    aliases      = ["files.localhost"]
  }
  depends_on = [docker_container.api]
}
