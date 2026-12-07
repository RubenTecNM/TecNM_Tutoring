<#
.SYNOPSIS
  Respaldo físico base/incremental (pg_basebackup + WAL) para PostgreSQL 18 en tecnm-db.
#>
param(
  [string]$EnvFile,
  [string]$BackupDir,
  [int]$RetentionDays = 14,
  [switch]$Base
)

$ErrorActionPreference = 'Stop'
$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path
if (-not $EnvFile) { $EnvFile = Join-Path $RepoRoot '.env' }

$envMap = @{}
if (Test-Path $EnvFile) {
  foreach ($line in Get-Content $EnvFile) {
    if ($line -match '^\s*([^#\s=]+)\s*=\s*(.*)\s*$') {
      $envMap[$Matches[1]] = $Matches[2].Trim('"').Trim("'")
    }
  }
}

$DbContainer = if ($env:DB_CONTAINER) { $env:DB_CONTAINER } elseif ($envMap['DB_CONTAINER']) { $envMap['DB_CONTAINER'] } else { 'tecnm-db' }
$PgUser      = if ($env:POSTGRES_USER) { $env:POSTGRES_USER } elseif ($envMap['POSTGRES_USER']) { $envMap['POSTGRES_USER'] } else { 'tecnm_app' }
if (-not $BackupDir) { $BackupDir = Join-Path $RepoRoot 'backups\incremental' }

New-Item -ItemType Directory -Force -Path $BackupDir | Out-Null
$Timestamp = Get-Date -Format 'yyyyMMdd_HHmmss'
$ContainerTmp = "/tmp/pg_inc_${Timestamp}"
$TargetDir = Join-Path $BackupDir "pg_${Timestamp}"
New-Item -ItemType Directory -Force -Path $TargetDir | Out-Null

$summarizeWal = (docker exec $DbContainer psql -U $PgUser -d postgres -tAc "SHOW summarize_wal;").Trim()
$lastManifest = Get-ChildItem -Path $BackupDir -Recurse -Filter 'backup_manifest' -Depth 2 -ErrorAction SilentlyContinue |
  Sort-Object FullName | Select-Object -Last 1

try {
  if (-not $Base -and $summarizeWal -eq 'on' -and $lastManifest) {
    Write-Host "[backup_incremental] Modo: INCREMENTAL NATIVO PG 18 (base: $($lastManifest.FullName))"
    $prevInContainer = "/tmp/prev_manifest_${Timestamp}"
    docker cp $lastManifest.FullName "${DbContainer}:${prevInContainer}"
    docker exec $DbContainer pg_basebackup -U $PgUser -D $ContainerTmp -Ft -z -X stream --manifest-checksums=SHA256 --incremental=$prevInContainer
    docker exec $DbContainer rm -f $prevInContainer | Out-Null
  } else {
    Write-Host "[backup_incremental] Modo: BASE FÍSICO + WAL (-X stream, summarize_wal=$summarizeWal)"
    if ($summarizeWal -ne 'on') {
      Write-Host '[backup_incremental] Nota: para incrementales por bloque en PG 18 habilita summarize_wal=on y wal_level=replica.'
    }
    docker exec $DbContainer pg_basebackup -U $PgUser -D $ContainerTmp -Ft -z -X stream --manifest-checksums=SHA256
  }
  if ($LASTEXITCODE -ne 0) { throw 'pg_basebackup falló.' }

  docker cp "${DbContainer}:${ContainerTmp}/." $TargetDir
  if (-not (Test-Path (Join-Path $TargetDir 'backup_manifest'))) {
    throw "No se generó backup_manifest en $TargetDir"
  }
  Write-Host "[backup_incremental] Respaldo verificado en $TargetDir (manifest SHA256 presente)."
} finally {
  docker exec $DbContainer rm -rf $ContainerTmp | Out-Null
}

$cutoff = (Get-Date).AddDays(-$RetentionDays)
Get-ChildItem -Path $BackupDir -Directory -Filter 'pg_*' | Where-Object { $_.LastWriteTime -lt $cutoff } | Remove-Item -Recurse -Force
