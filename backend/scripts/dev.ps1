<#
.SYNOPSIS
  Starts the local development stack in one command: .env, PostgreSQL (Docker), the connection
  string (user secrets) and the API with the "dev" launch profile. See docs/depannage.md.

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File scripts\dev.ps1
  powershell -ExecutionPolicy Bypass -File scripts\dev.ps1 -DbPort 5432 -NoRun
  powershell -ExecutionPolicy Bypass -File scripts\dev.ps1 -Reset   # erases the local database

  Works with Windows PowerShell 5.1 and PowerShell 7 (Windows, macOS, Linux). Development only:
  the password written to .env is a local one, never a real secret.
#>
param(
    [int]$DbPort = 0,          # port of the database on this machine; default: DB_PORT of .env, else 55432
    [switch]$Reset,            # erase the local database and recreate it (docker compose down -v)
    [switch]$NoRun             # prepare everything but do not start the API
)

# Native tools (docker, dotnet) write progress on stderr: with 'Stop', Windows PowerShell 5.1 would turn a
# redirected line into a failure. Their exit codes are checked one by one instead.
$ErrorActionPreference = 'Continue'
$backend = Split-Path -Parent $PSScriptRoot
Set-Location -LiteralPath $backend

function Step($text) { Write-Host "==> $text" -ForegroundColor Cyan }
function Fail($text) { Write-Host "ERREUR : $text" -ForegroundColor Red; exit 1 }

# --- 1. Tools
foreach ($tool in 'docker', 'dotnet') {
    if (-not (Get-Command $tool -ErrorAction SilentlyContinue)) { Fail "$tool est introuvable. Installez-le (voir docs/guide-essai.md)." }
}
docker info *> $null
if ($LASTEXITCODE -ne 0) { Fail "Docker ne répond pas. Lancez Docker Desktop, attendez qu'il soit prêt, puis relancez ce script." }

# --- 2. .env: local password and port (P-01, P-02, P-05)
Step "Fichier .env"
$envFile = Join-Path $backend '.env'
if (-not (Test-Path -LiteralPath $envFile)) { Copy-Item -LiteralPath (Join-Path $backend '.env.example') -Destination $envFile -ErrorAction Stop }
$lines = @(Get-Content -LiteralPath $envFile -ErrorAction Stop)

function Get-EnvValue($name) {
    foreach ($line in $lines) { if ($line -match "^\s*$name\s*=\s*(.*)$") { return $Matches[1].Trim() } }
    return $null
}
function Set-EnvValue($name, $value) {
    $found = $false
    $script:lines = @($script:lines | ForEach-Object {
        if ($_ -match "^\s*#?\s*$name\s*=") { if (-not $found) { $found = $true; "$name=$value" } } else { $_ }
    })
    if (-not $found) { $script:lines += "$name=$value" }
}

$password = Get-EnvValue 'POSTGRES_PASSWORD'
if ([string]::IsNullOrWhiteSpace($password) -or $password -eq 'change-me-locally') { $password = 'servnova-dev' }
if ($password -match '[;''"]') { Fail "POSTGRES_PASSWORD ne doit contenir ni ; ni guillemets. Corrigez .env puis relancez." }
Set-EnvValue 'POSTGRES_PASSWORD' $password

if ($DbPort -eq 0) {
    $fromFile = Get-EnvValue 'DB_PORT'
    if ($fromFile -match '^\d+$') { $DbPort = [int]$fromFile } else { $DbPort = 55432 }
}
Set-EnvValue 'DB_PORT' $DbPort
# No BOM: docker compose would read it as part of the first variable name.
[System.IO.File]::WriteAllLines($envFile, [string[]]$lines, (New-Object System.Text.UTF8Encoding($false)))
Write-Host "    POSTGRES_PASSWORD défini, base sur le port $DbPort"

# --- 3. Database
if ($Reset) {
    Step "Suppression de la base locale (-Reset)"
    docker compose down -v
}
Step "Base PostgreSQL (docker compose up -d)"
docker compose up -d
if ($LASTEXITCODE -ne 0) {
    Fail "Docker n'a pas pu démarrer la base. Si le port $DbPort est refusé, relancez avec un autre port : scripts\dev.ps1 -DbPort 56432 (docs/depannage.md, P-02)."
}

Step "Attente de la base"
$ready = $false
for ($i = 0; $i -lt 30; $i++) {
    docker compose exec -T db pg_isready -U servnova -d servnova *> $null
    if ($LASTEXITCODE -eq 0) { $ready = $true; break }
    Start-Sleep -Seconds 2
}
if (-not $ready) { Fail "La base ne répond pas après 60 s. Voir : docker compose logs db" }

# The volume keeps the password of its first start (P-05): align it on .env, without losing data.
# Inside the container the local socket trusts the servnova user, so no password is needed here.
docker compose exec -T db psql -q -U servnova -d servnova -c "ALTER USER servnova PASSWORD '$password';" *> $null
if ($LASTEXITCODE -ne 0) { Fail "Impossible d'aligner le mot de passe de la base. Relancez avec -Reset (efface la base locale)." }

# --- 4. Connection string for the API (user secrets, never in the repository)
Step "Chaîne de connexion de l'API (user-secrets)"
$connection = "Host=localhost;Port=$DbPort;Database=servnova;Username=servnova;Password=$password"
dotnet user-secrets set "ConnectionStrings:Default" $connection --project src/ServNova.Api | Out-Null
if ($LASTEXITCODE -ne 0) {
    Fail "user-secrets a échoué. Êtes-vous sur une branche récente ? git fetch ; git checkout feat/lot2-offers-notifications ; git pull (docs/depannage.md, P-03)."
}

if ($NoRun) { Step "Prêt. Lancez l'API avec : dotnet run --project src/ServNova.Api --launch-profile dev"; exit 0 }

# --- 5. API
Step "API sur http://localhost:5080 (Ctrl+C pour arrêter). Vérifier : http://localhost:5080/api/v1/health"
dotnet run --project src/ServNova.Api --launch-profile dev
