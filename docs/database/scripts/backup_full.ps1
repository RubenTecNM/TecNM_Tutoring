<#
.SYNOPSIS
  Respaldo lógico completo (pg_dump -Fc) de tecnm_tutoring y tecnm_main con verificación y rotación.
#>
param(
  [string]$EnvFile,
  [string]$BackupDir,
  [int]$RetentionDays = 7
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
$TutoringDb  = if ($env:POSTGRES_DB) { $env:POSTGRES_DB } elseif ($envMap['POSTGRES_DB']) { $envMap['POSTGRES_DB'] } else { 'tecnm_tutoring' }
$MainDb      = if ($env:MAIN_DB) { $env:MAIN_DB } elseif ($envMap['MAIN_DB']) { $envMap['MAIN_DB'] } else { 'tecnm_main' }
if (-not $BackupDir) { $BackupDir = Join-Path $RepoRoot 'backups\full' }

New-Item -ItemType Directory -Force -Path $BackupDir | Out-Null
$Timestamp = Get-Date -Format 'yyyyMMdd_HHmmss'

foreach ($dbName in @($TutoringDb, $MainDb)) {
  $outFile = Join-Path $BackupDir "${dbName}_${Timestamp}.dump"
  $tmpInContainer = "/tmp/${dbName}_${Timestamp}.dump"

  Write-Host "[backup_full] Respaldando '$dbName' -> $outFile"
  docker exec $DbContainer pg_dump -U $PgUser -d $dbName -Fc -Z 6 -f $tmpInContainer
  if ($LASTEXITCODE -ne 0) { throw "pg_dump falló para $dbName" }

  try {
    docker cp "${DbContainer}:${tmpInContainer}" $outFile
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path $outFile) -or (Get-Item $outFile).Length -eq 0) {
      throw "Archivo de respaldo vacío o no copiado: $outFile"
    }

    $listOut = docker exec $DbContainer pg_restore --list $tmpInContainer
    if ($LASTEXITCODE -ne 0) { throw "pg_restore --list falló para $dbName" }
    $count = ($listOut | Where-Object { $_ -and -not $_.StartsWith(';') }).Count
    $sizeKb = [math]::Round((Get-Item $outFile).Length / 1KB, 1)
    Write-Host "[backup_full] Integridad OK ($dbName): $count objetos verificados ($sizeKb KB)"
  } finally {
    docker exec $DbContainer rm -f $tmpInContainer | Out-Null
  }
}

Write-Host "[backup_full] Rotando respaldos con antigüedad > $RetentionDays días en $BackupDir"
$cutoff = (Get-Date).AddDays(-$RetentionDays)
Get-ChildItem -Path $BackupDir -Filter '*.dump' | Where-Object { $_.LastWriteTime -lt $cutoff } | Remove-Item -Force
Write-Host '[backup_full] Completado.'
