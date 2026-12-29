#!/bin/bash
# Keeps the team's data and records, once a day, for fourteen days. "once" keeps them now and leaves.
set -euo pipefail

keep() {
  local name
  name="team-$(date +%Y%m%d-%H%M%S).tar.gz"
  tar -czf "/backups/.$name" -C /team data records
  # Put in place only when whole.
  mv "/backups/.$name" "/backups/$name"
  find /backups -maxdepth 1 -name 'team-*.tar.gz' -mtime +14 -delete
  echo "backup: $name"
}

if [ "${1:-}" = once ]; then
  keep
  exit 0
fi

while true; do
  keep || echo "backup failed" >&2
  sleep 86400
done
