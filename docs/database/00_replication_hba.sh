#!/usr/bin/env sh
set -eu
if ! grep -q '^host replication all all' "$PGDATA/pg_hba.conf"; then
  echo 'host replication all all scram-sha-256' >> "$PGDATA/pg_hba.conf"
fi
