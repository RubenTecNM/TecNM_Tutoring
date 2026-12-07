<#
.SYNOPSIS
  Carga explícita de datos semilla de verificación LOCAL (NO usar en producción).
  Pobla periodos Febrero - Junio y Agosto - Enero, calendarios, entregables, métricas y canalizaciones.
#>
param([string]$EnvFile)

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

$seedMain = Join-Path $RepoRoot 'docs\database\seeds\seed_local_main.sql'
$seedTut  = Join-Path $RepoRoot 'docs\database\seeds\seed_local_tutoring.sql'

Write-Host "[load_local_seed] Aplicando semilla en '$MainDb'..."
Get-Content $seedMain -Raw | docker exec -i $DbContainer psql -v ON_ERROR_STOP=1 -U $PgUser -d $MainDb
if ($LASTEXITCODE -ne 0) { throw "Error aplicando $seedMain" }

Write-Host "[load_local_seed] Aplicando semilla en '$TutoringDb'..."
Get-Content $seedTut -Raw | docker exec -i $DbContainer psql -v ON_ERROR_STOP=1 -U $PgUser -d $TutoringDb
if ($LASTEXITCODE -ne 0) { throw "Error aplicando $seedTut" }

Write-Host '[load_local_seed] Semilla local cargada correctamente.'
