#!/usr/bin/env bash
set -euo pipefail

PROVIDER="${1:-sqlite}"
BACKUP_DIR="${2:-./backups}"
TIMESTAMP="$(date +%Y%m%d_%H%M%S)"
mkdir -p "$BACKUP_DIR"

case "$PROVIDER" in
  sqlite)
    cp "${SQLITE_PATH:-./src/ClassDesk.Api/classdesk_dev.db}" "$BACKUP_DIR/classdesk_${TIMESTAMP}.db"
    echo "SQLite backup saved."
    ;;
  postgresql)
    pg_dump "$DATABASE_URL" > "$BACKUP_DIR/classdesk_${TIMESTAMP}.sql"
    echo "PostgreSQL backup saved."
    ;;
  *)
    echo "Usage: ./backup-db.sh [sqlite|postgresql] [backup_dir]"
    exit 1
    ;;
esac
