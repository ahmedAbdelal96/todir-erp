output "web_url" {
  value = "https://127.0.0.1:${var.web_port}"
}

output "files_url" {
  value = "https://files.localhost:${var.web_port}"
}
