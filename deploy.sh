#!/usr/bin/env bash
# Redeploy me-logger (the API and the frontend) to the M900 Proxmox LXC.
#
# Re-runs the Ansible playbook, which updates the box's clone to origin/master,
# rebuilds both images, restarts the containers, and waits for /api/healthz
# (port 5200) and the frontend (port 5201).
# Idempotent. The SQLite DB is on a separate mount and is not touched.
#
# Prerequisites:
# - The code must already be pushed to origin/master — the box builds from its
#   own clone, not this checkout.
# - KeePassXC unlocked: the API keys and the OIDC client secret come from its
#   Secret Service, and the SSH deploy key from its SSH agent. See "Secrets" in README.md.
set -euo pipefail

if ! MELOGGER_API_KEYS="$(secret-tool lookup Title me-logger.apikeys)" || [[ -z "$MELOGGER_API_KEYS" ]]; then
  echo "Couldn't read me-logger.apikeys from KeePassXC: is it unlocked, and is the entry in the homelab group?" >&2
  exit 1
fi
export MELOGGER_API_KEYS

if ! MELOGGER_OIDC_CLIENT_SECRET="$(secret-tool lookup Title me-logger.oidc.client-secret)" || [[ -z "$MELOGGER_OIDC_CLIENT_SECRET" ]]; then
  echo "Couldn't read me-logger.oidc.client-secret from KeePassXC: is it unlocked, and is the entry in the homelab group?" >&2
  exit 1
fi
export MELOGGER_OIDC_CLIENT_SECRET

cd "$(dirname "$0")/ansible"
ansible-playbook -i m900-inventory.ini site.yml
