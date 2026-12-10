<#
.SYNOPSIS
  Restauración controlada de respaldo lógico (.dump) con validación previa y confirmación explícita.
#>
param(
  [Parameter(Mandatory = $true)]
  [string]$DumpFile,
  [string]$TargetDb = 'tecnm_tutoring_restore_test',
  [string]$EnvFile,
  [switch]$Confirm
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

if (-not (Test-Path $DumpFile) -or (Get-Item $DumpFile).Length -eq 0) {
  throw "Archivo inválido o inexistente: $DumpFile"
}

$tmpInContainer = "/tmp/restore_$(Get-Date -Format 'yyyyMMdd_HHmmss').dump"
docker cp $DumpFile "${DbContainer}:${tmpInContainer}"

try {
  Write-Host "[restore_backup] Validando integridad de $DumpFile..."
  $listOut = docker exec $DbContainer pg_restore --list $tmpInContainer
  if ($LASTEXITCODE -ne 0) { throw 'Validación pg_restore --list falló.' }
  $count = ($listOut | Where-Object { $_ -and -not $_.StartsWith(';') }).Count
  Write-Host "[restore_backup] Validación OK: $count objetos detectados."

  if (-not $Confirm) {
    $answer = Read-Host "¿Restaurar '$DumpFile' en la base '$TargetDb' (puede sobrescribir datos)? Escribe SI para continuar"
    if ($answer -ne 'SI') {
      Write-Host '[restore_backup] Operación cancelada.'
      return
    }
  }

  $exists = ((docker exec $DbContainer psql -U $PgUser -d postgres -tAc "SELECT 1 FROM pg_database WHERE datname = '$TargetDb';") -join '').Trim()
  if ($exists -ne '1') {
    Write-Host "[restore_backup] Creando base destino '$TargetDb'..."
    docker exec $DbContainer psql -U $PgUser -d postgres -c "CREATE DATABASE `"$TargetDb`";"
  }

  Write-Host "[restore_backup] Restaurando en '$TargetDb'..."
  docker exec $DbContainer pg_restore -U $PgUser -d $TargetDb --clean --if-exists --no-owner --no-privileges $tmpInContainer
  if ($LASTEXITCODE -ne 0) { throw "pg_restore falló sobre $TargetDb" }
  Write-Host "[restore_backup] Restauración completada en '$TargetDb'."
} finally {
  docker exec $DbContainer rm -f $tmpInContainer | Out-Null
}
