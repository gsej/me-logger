output "container_id" {
  description = "VMID of the me-logger container"
  value       = proxmox_virtual_environment_container.melogger.vm_id
}

output "container_ip" {
  description = "IPv4 address of the container"
  value       = local.container_ip
}

output "api_url" {
  description = "me-logger API on the LAN (phase 1)"
  value       = "http://${local.container_ip}:5200"
}
