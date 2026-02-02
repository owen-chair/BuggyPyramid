param(
  [string]$HostIp = "",
  [string]$User = "root",
  [string]$KeyPpk = "$env:USERPROFILE\.ssh\pkey.ppk",
  [string]$RemoteDir = "/opt/buggypyramid",
  [switch]$Force,
  [string]$PuTTYDir = "C:\Program Files\PuTTY"
)

$ErrorActionPreference = "Stop"

if ([string]::IsNullOrWhiteSpace($HostIp)) {
  $HostIp = @(
    $env:BUGGYPYRAMID_HOST_IP,
    $env:BUGGYPYRAMID_VPS_IP,
    $env:BUGGYPYRAMID_VPS_HOST,
    $env:VPS_HOST,
    $env:HOST_IP
  ) | Where-Object { -not [string]::IsNullOrWhiteSpace($_) } | Select-Object -First 1

  if ([string]::IsNullOrWhiteSpace($HostIp)) {
    $HostIp = "209.222.4.144"
    Write-Warning "HostIp not provided; defaulting to $HostIp. Prefer setting BUGGYPYRAMID_HOST_IP (or pass -HostIp)."
  }
}

function Require-File([string]$path, [string]$name) {
  if (-not (Test-Path $path)) {
    throw "Missing $name at: $path"
  }
}

$plink = Join-Path $PuTTYDir "plink.exe"
Require-File $plink "plink.exe (PuTTY)"
Require-File $KeyPpk "SSH key (.ppk)"

$remoteBashPath = "/tmp/buggypyramid-renew-cert.sh"
$cmd = @'
set -euo pipefail

LIVE="__REMOTE_DIR__/src"
cd "$LIVE/deploy"

if [ ! -f .env ]; then
  echo "Missing deploy/.env on VPS. Run deploy-to-vps.ps1 first." >&2
  exit 1
fi

HOST_IN_ENV=$(grep -E '^BUGGYPYRAMID_PUBLIC_HOST=' .env | tail -n 1 | cut -d= -f2-)
EMAIL_IN_ENV=$(grep -E '^LETSENCRYPT_EMAIL=' .env | tail -n 1 | cut -d= -f2-)

if [ -z "$HOST_IN_ENV" ]; then
  echo "BUGGYPYRAMID_PUBLIC_HOST is missing in deploy/.env" >&2
  exit 1
fi
if [ -z "$EMAIL_IN_ENV" ]; then
  echo "LETSENCRYPT_EMAIL is missing in deploy/.env" >&2
  exit 1
fi

echo "Renewing/replacing LetsEncrypt cert for $HOST_IN_ENV" >&2

EXTRA=""
if [ "__FORCE__" = "1" ]; then
  EXTRA="--force-renewal"
fi

# Non-interactive by design.
docker compose --env-file .env run --rm --entrypoint certbot certbot certonly \
  --webroot -w /var/www/certbot -d "$HOST_IN_ENV" \
  --email "$EMAIL_IN_ENV" --agree-tos --no-eff-email \
  --non-interactive $EXTRA

docker compose --env-file .env restart public

echo "Done." >&2
'@

$cmd = $cmd.Replace('__REMOTE_DIR__', $RemoteDir).Replace('__FORCE__', ($(if ($Force) { '1' } else { '0' })))

function New-TempFilePath([string]$prefix, [string]$suffix) {
  $name = "$prefix$([Guid]::NewGuid().ToString('N'))$suffix"
  return (Join-Path $env:TEMP $name)
}

$remoteCmdsPath = New-TempFilePath "buggypyramid-renew-" ".txt"
try {
  $cmdFile = @(
    "set -e",
    "cat > $remoteBashPath <<'EOF_BUGGYPYRAMID'",
    $cmd,
    "EOF_BUGGYPYRAMID",
    "bash $remoteBashPath",
    "rm -f $remoteBashPath"
  ) -join "`n"

  $utf8NoBom = New-Object System.Text.UTF8Encoding($false)
  [System.IO.File]::WriteAllText($remoteCmdsPath, $cmdFile, $utf8NoBom)

  & $plink -batch -i $KeyPpk -m $remoteCmdsPath "$User@$HostIp"
  if ($LASTEXITCODE -ne 0) {
    throw "plink failed with exit code $LASTEXITCODE"
  }
} finally {
  if (Test-Path $remoteCmdsPath) { Remove-Item $remoteCmdsPath -Force -ErrorAction SilentlyContinue }
}
