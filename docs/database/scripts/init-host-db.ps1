<#
.SYNOPSIS
  Inicialización segura de PostgreSQL nativo en Host para TecNM Tutorías (solo tecnm_tutoring).
  Nunca modifica postgresql.conf, pg_hba.conf ni bases de datos internas del colegio.
#>
param([string]$EnvFile)

$ErrorActionPreference = 'Stop'
$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path
if (-not $EnvFile) { $EnvFile = Join-Path $RepoRoot '.env' }
if (-not (Test-Path $EnvFile)) { throw "No se encontró $EnvFile. Copia .env.example a .env primero." }

$envMap = @{}
foreach ($line in Get-Content $EnvFile) {
  if ($line -match '^\s*([^#\s=]+)\s*=\s*(.*)\s*$') {
    $envMap[$Matches[1]] = $Matches[2].Trim('"').Trim("'")
  }
}

$PgDb    = $envMap['POSTGRES_DB']
$PgUser  = $envMap['POSTGRES_USER']
$PgPwd   = $envMap['POSTGRES_PASSWORD']
$PgPort  = if ($envMap['POSTGRES_PORT']) { $envMap['POSTGRES_PORT'] } else { '5432' }
$PgMaint = if ($envMap['POSTGRES_MAINTENANCE_DB']) { $envMap['POSTGRES_MAINTENANCE_DB'] } else { 'postgres' }
$PgHost  = if ($envMap['POSTGRES_HOST_CLI']) { $envMap['POSTGRES_HOST_CLI'] } elseif ($envMap['POSTGRES_HOST'] -and $envMap['POSTGRES_HOST'] -ne 'host.docker.internal') { $envMap['POSTGRES_HOST'] } else { '127.0.0.1' }
$PgSsl   = if ($envMap['POSTGRES_SSL_MODE']) { $envMap['POSTGRES_SSL_MODE'].ToLowerInvariant() } else { 'prefer' }
if ($PgSsl -eq 'verifyfull') { $PgSsl = 'verify-full' }

if (-not $PgDb -or -not $PgUser -or -not $PgPwd) { throw "Defina POSTGRES_DB, POSTGRES_USER y POSTGRES_PASSWORD en $EnvFile." }
if ($PgPwd -match 'CHANGE_ME') { throw 'POSTGRES_PASSWORD contiene un placeholder CHANGE_ME.' }

$env:PGPASSWORD = $PgPwd
$env:PGSSLMODE  = $PgSsl

try {
  Write-Host "[1/4] Verificando conectividad con '$PgDb' en ${PgHost}:${PgPort}..."
  & psql -h $PgHost -p $PgPort -U $PgUser -d $PgDb -tAc 'SELECT 1;' *> $null
  if ($LASTEXITCODE -ne 0) {
    $canCreate = ((& psql -h $PgHost -p $PgPort -U $PgUser -d $PgMaint -tAc "SELECT rolcreatedb FROM pg_roles WHERE rolname = current_user;") -join '').Trim()
    if ($canCreate -eq 't') {
      Write-Host "  [INFO] Creando base de datos propia '$PgDb' (UTF-8)..."
      & psql -v ON_ERROR_STOP=1 -h $PgHost -p $PgPort -U $PgUser -d $PgMaint -c "CREATE DATABASE `"$PgDb`" ENCODING 'UTF8';"
      if ($LASTEXITCODE -ne 0) { throw "No se pudo crear '$PgDb'." }
    } else {
      throw "La base '$PgDb' no existe y '$PgUser' no tiene CREATEDB. Solicite al DBA crearla."
    }
  }

  Write-Host '[2/4] Verificando permisos USAGE y CREATE en SCHEMA public...'
  $hasPerm = ((& psql -h $PgHost -p $PgPort -U $PgUser -d $PgDb -tAc "SELECT has_schema_privilege(current_user, 'public', 'USAGE') AND has_schema_privilege(current_user, 'public', 'CREATE');") -join '').Trim()
  if ($hasPerm -ne 't') { throw "'$PgUser' carece de USAGE/CREATE en SCHEMA public de '$PgDb'." }

  Write-Host '[3/4] Evaluando estado del esquema (guardia anti-destrucción)...'
  $coreCount = ((& psql -h $PgHost -p $PgPort -U $PgUser -d $PgDb -tAc "SELECT count(*) FROM information_schema.tables WHERE table_schema='public' AND table_name='tutoring_deliverables';") -join '').Trim()

  $mig22 = Join-Path $RepoRoot 'docs\database\22_external_identity_users.sql'
  $tut02 = Join-Path $RepoRoot 'docs\database\02_tutoring.sql'
  $mig21 = Join-Path $RepoRoot 'docs\database\21_audit_log_triggers.sql'
  $mig23 = Join-Path $RepoRoot 'docs\database\23_tutor_group_students.sql'
  $mig24 = Join-Path $RepoRoot 'docs\database\24_standalone_tutoring_db.sql'
  $mig25 = Join-Path $RepoRoot 'docs\database\25_tutoring_students_master.sql'
  $mig26 = Join-Path $RepoRoot 'docs\database\26_allow_pending_user_role.sql'

  if ($coreCount -eq '0') {
    Write-Host '  [INFO] Base vacía detectada. Aplicando 22_external_identity_users.sql y 02_tutoring.sql...'
    & psql -v ON_ERROR_STOP=1 -h $PgHost -p $PgPort -U $PgUser -d $PgDb -f $mig22
    if ($LASTEXITCODE -ne 0) { throw 'Error aplicando 22_external_identity_users.sql' }
    & psql -v ON_ERROR_STOP=1 -h $PgHost -p $PgPort -U $PgUser -d $PgDb -f $tut02
    if ($LASTEXITCODE -ne 0) { throw 'Error aplicando 02_tutoring.sql' }
  } else {
    Write-Host '  [OK] Base ya inicializada. Aplicando migraciones idempotentes 22, 21, 23, 24, 25 y 26...'
    foreach ($m in @($mig22, $mig21, $mig23, $mig24, $mig25, $mig26)) {
      & psql -v ON_ERROR_STOP=1 -h $PgHost -p $PgPort -U $PgUser -d $PgDb -f $m
      if ($LASTEXITCODE -ne 0) { throw "Error aplicando $m" }
    }
  }

  Write-Host "[4/4] Verificando tablas en '$PgDb'..."
  & psql -h $PgHost -p $PgPort -U $PgUser -d $PgDb -c '\dt'
  Write-Host "[OK] Inicialización de '$PgDb' completada (sin modificar BDs internas del colegio)."
} finally {
  Remove-Item Env:PGPASSWORD -ErrorAction SilentlyContinue
}
