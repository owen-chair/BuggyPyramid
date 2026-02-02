param(
  [string]$HostIp = "",
  [string]$User = "root",
  [string]$KeyPpk = "$env:USERPROFILE\.ssh\pkey.ppk",
  [string]$RemoteDir = "/opt/buggypyramid",
  [string]$TarName = "buggypyramid-src.tgz",
  [string]$PublicHost = "",
  [string]$LetsEncryptEmail = "",
  [string]$DnsServer = "1.1.1.1",
  [int]$DnsRetries = 12,
  [int]$DnsDelaySeconds = 5,
  [switch]$SkipDnsPreflight,
  [switch]$RunSetup,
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
    throw "HostIp not provided; set BUGGYPYRAMID_HOST_IP (or pass -HostIp)."
  }
}

if ([string]::IsNullOrWhiteSpace($PublicHost)) {
  $PublicHost = @(
    $env:BUGGYPYRAMID_PUBLIC_HOST,
    $env:PUBLIC_HOST
  ) | Where-Object { -not [string]::IsNullOrWhiteSpace($_) } | Select-Object -First 1
}

if ([string]::IsNullOrWhiteSpace($PublicHost)) {
  throw "PublicHost is required (sslip.io fallback removed). Set BUGGYPYRAMID_PUBLIC_HOST or pass -PublicHost, and ensure its A record points to $HostIp (or use -SkipDnsPreflight while DNS propagates)."
}

if ([string]::IsNullOrWhiteSpace($LetsEncryptEmail)) {
  $LetsEncryptEmail = @(
    $env:LETSENCRYPT_EMAIL,
    $env:BUGGYPYRAMID_LETSENCRYPT_EMAIL
  ) | Where-Object { -not [string]::IsNullOrWhiteSpace($_) } | Select-Object -First 1
}

function Resolve-ARecords([string]$name, [string]$dnsServer) {
  $ips = @()

  # Prefer Resolve-DnsName when available.
  $resolveCmd = Get-Command Resolve-DnsName -ErrorAction SilentlyContinue
  if ($null -ne $resolveCmd) {
    try {
      if ([string]::IsNullOrWhiteSpace($dnsServer)) {
        $answers = Resolve-DnsName -Name $name -Type A -ErrorAction Stop
      } else {
        $answers = Resolve-DnsName -Name $name -Type A -Server $dnsServer -ErrorAction Stop
      }
      foreach ($a in $answers) {
        if ($a.IPAddress) { $ips += $a.IPAddress }
      }
      $ips = $ips | Where-Object { $_ } | Select-Object -Unique
      return $ips
    } catch {
      # fall back
    }
  }

  # Fallback to nslookup (available almost everywhere).
  try {
    if ([string]::IsNullOrWhiteSpace($dnsServer)) {
      $out = & nslookup $name 2>$null
    } else {
      $out = & nslookup $name $dnsServer 2>$null
    }
    if ($LASTEXITCODE -ne 0) { return @() }
    foreach ($line in $out) {
      if ($line -match '\bAddress:\s*([0-9]{1,3}(\.[0-9]{1,3}){3})\b') {
        $ips += $Matches[1]
      }
    }
  } catch {
    return @()
  }

  return ($ips | Where-Object { $_ } | Select-Object -Unique)
}

function Require-DnsPointsToHostIp([string]$publicHost, [string]$hostIp, [string]$dnsServer, [int]$retries, [int]$delaySeconds) {
  if ($retries -lt 1) { $retries = 1 }
  if ($delaySeconds -lt 0) { $delaySeconds = 0 }
  $serverLabel = if ([string]::IsNullOrWhiteSpace($dnsServer)) { "system" } else { $dnsServer }

  for ($attempt = 1; $attempt -le $retries; $attempt++) {
    Write-Host "DNS preflight ($attempt/$retries): checking A record for $publicHost -> $hostIp via $serverLabel"
    $ips = Resolve-ARecords $publicHost $dnsServer

    if ($ips.Count -gt 0 -and ($ips -contains $hostIp)) {
      Write-Host "DNS preflight OK: $publicHost resolves to $hostIp"
      return
    }

    if ($attempt -lt $retries -and $delaySeconds -gt 0) {
      Start-Sleep -Seconds $delaySeconds
    }
  }

  $ips = Resolve-ARecords $publicHost $dnsServer
  if ($ips.Count -eq 0) {
    throw "DNS preflight failed: could not resolve an A record for $publicHost (checked via $serverLabel). Wait for propagation or fix DNS, or re-run with -SkipDnsPreflight."
  }
  $joined = ($ips -join ', ')
  throw "DNS preflight failed: $publicHost resolves to [$joined], not $hostIp (checked via $serverLabel). Fix the A record and try again, or re-run with -SkipDnsPreflight."
}

# Ensure the hostname is pointing at this VPS before we try to issue/renew certs.
if (-not $SkipDnsPreflight) {
  Require-DnsPointsToHostIp -publicHost $PublicHost -hostIp $HostIp -dnsServer $DnsServer -retries $DnsRetries -delaySeconds $DnsDelaySeconds
} else {
  Write-Host "DNS preflight skipped (requested)."
}

function Require-File([string]$path, [string]$name) {
  if (-not (Test-Path $path)) {
    throw "Missing $name at: $path"
  }
}

$pscp = Join-Path $PuTTYDir "pscp.exe"
$plink = Join-Path $PuTTYDir "plink.exe"
Require-File $pscp "pscp.exe (PuTTY)"
Require-File $plink "plink.exe (PuTTY)"
Require-File $KeyPpk "SSH key (.ppk)"

$projectRoot = Split-Path -Parent $PSScriptRoot
$tarPath = Join-Path $PSScriptRoot $TarName

Write-Host "Building source tarball: $tarPath"
if (Test-Path $tarPath) { Remove-Item $tarPath -Force }

Push-Location $projectRoot
try {
  # Only ship what the VPS needs to build: Go server + AdminWebApp source + deploy files.
  # Exclude node_modules/dist/Unity build artifacts to keep uploads small.
  tar -czf $tarPath `
    --exclude=AdminWebApp/node_modules `
    --exclude=AdminWebApp/dist `
    --exclude=Server/bin `
    --exclude=Server/.env `
    --exclude=deploy/.env `
    --exclude=deploy/$TarName `
    --exclude=Library `
    --exclude=Temp `
    Server AdminWebApp deploy
} finally {
  Pop-Location
}

$remoteTar = "/root/$TarName"
$remote = "$User@${HostIp}:$remoteTar"

Write-Host "Uploading tarball via pscp -> $remote"
& $pscp -i $KeyPpk $tarPath $remote
if ($LASTEXITCODE -ne 0) {
  throw "pscp failed with exit code $LASTEXITCODE"
}

Write-Host "Deploying on VPS via plink (extract + docker compose up --build)"

# We preserve the existing deploy/.env on the VPS (if present) so admin key stays stable.
# Source is extracted into a staging dir then swapped into place.
$setupLine = if ($RunSetup) { 'bash "$LIVE/deploy/vps-setup-ubuntu.sh"' } else { ":" }

$remoteCmdTemplate = @'
set -euo pipefail

PUBLIC_HOST="__PUBLIC_HOST__"
LE_EMAIL="__LE_EMAIL__"

REMOTE_DIR="__REMOTE_DIR__"
LIVE="__REMOTE_DIR__/src"
STAGE="__REMOTE_DIR__/src.new"
OLD="__REMOTE_DIR__/src.old"
TAR="__REMOTE_TAR__"

mkdir -p "__REMOTE_DIR__"
rm -rf "$STAGE"
mkdir -p "$STAGE"

tar -xzf "$TAR" -C "$STAGE"

# Keep the existing env file (admin key) if it exists on the VPS.
if [ -f "$LIVE/deploy/.env" ]; then
  cp -f "$LIVE/deploy/.env" "$STAGE/deploy/.env"
fi

rm -rf "$OLD"
if [ -d "$LIVE" ]; then
  mv "$LIVE" "$OLD"
fi
mv "$STAGE" "$LIVE"

cd "$LIVE/deploy"

# Some Docker/Compose installs don't auto-detect compose files depending on cwd.
# Be explicit and fail fast with a helpful error.
if [ ! -f docker-compose.yml ]; then
  echo "ERROR: docker-compose.yml not found in $(pwd)" >&2
  ls -la >&2 || true
  exit 1
fi

# Ensure an env file exists (only created if missing).
if [ ! -f .env ]; then
  ADMINKEY=$(head -c 256 /dev/urandom | tr -dc A-Za-z0-9 | head -c 48)
  echo "BUGGYPYRAMID_ADMIN_KEY=$ADMINKEY" > .env
  chmod 600 .env
  echo "Created deploy/.env with a new BUGGYPYRAMID_ADMIN_KEY"
fi

# Ensure Postgres env vars exist.
if ! grep -qE '^BUGGYPYRAMID_DB_NAME=' .env; then
  echo "BUGGYPYRAMID_DB_NAME=buggypyramid" >> .env
fi
if ! grep -qE '^BUGGYPYRAMID_DB_USER=' .env; then
  echo "BUGGYPYRAMID_DB_USER=buggypyramid" >> .env
fi
if ! grep -qE '^BUGGYPYRAMID_DB_PASSWORD=' .env; then
  DBPASS=$(head -c 256 /dev/urandom | tr -dc A-Za-z0-9 | head -c 48)
  echo "BUGGYPYRAMID_DB_PASSWORD=$DBPASS" >> .env
fi

# Ensure HTTPS-related env vars exist.

# Set/replace env vars (removes duplicates, keeps file permissions tight).
set_env_var() {
  KEY="$1"
  VAL="$2"
  if [ -z "$KEY" ]; then return 1; fi
  if [ -z "$VAL" ]; then return 0; fi
  TMP=$(mktemp)
  (grep -v "^${KEY}=" .env || true) > "$TMP"
  echo "${KEY}=${VAL}" >> "$TMP"
  mv "$TMP" .env
  chmod 600 .env
}

set_env_var "BUGGYPYRAMID_PUBLIC_HOST" "$PUBLIC_HOST"
set_env_var "LETSENCRYPT_EMAIL" "$LE_EMAIL"

$setupLine

docker compose -f docker-compose.yml --env-file .env up -d --build

# Always restart the public Nginx container after deploy.
# Reason: nginx-public.conf is mounted as a template and rendered at container startup;
# `docker compose up` may keep the existing container running if the image didn't change,
# which would leave Nginx serving the old allowlist.
docker compose -f docker-compose.yml --env-file .env restart public

# Issue a LetsEncrypt cert if missing.
HOST_IN_ENV=$(grep -E '^BUGGYPYRAMID_PUBLIC_HOST=' .env | tail -n 1 | cut -d= -f2-)
EMAIL_IN_ENV=$(grep -E '^LETSENCRYPT_EMAIL=' .env | tail -n 1 | cut -d= -f2-)

# /etc/letsencrypt is a Docker named volume, so checks/cleanup must be done inside the certbot container.
# Ignore empty renewal stubs (0-byte conf files).
CERT_NAME=$(docker compose -f docker-compose.yml --env-file .env run --rm --entrypoint sh certbot -lc \
  "pick=''; \
   for f in /etc/letsencrypt/renewal/${HOST_IN_ENV}.conf /etc/letsencrypt/renewal/${HOST_IN_ENV}-*.conf; do \
     if [ -s \"\$f\" ]; then pick=\"\$f\"; break; fi; \
   done; \
   if [ -n \"\$pick\" ]; then basename \"\$pick\" .conf; fi")

# Remove empty renewal stubs and stale live/$HOST_IN_ENV dirs that can contain self-signed certs.
docker compose -f docker-compose.yml --env-file .env run --rm --entrypoint sh certbot -lc \
  "if [ -f /etc/letsencrypt/renewal/${HOST_IN_ENV}.conf ] && [ ! -s /etc/letsencrypt/renewal/${HOST_IN_ENV}.conf ]; then \
     echo 'Removing empty renewal stub /etc/letsencrypt/renewal/${HOST_IN_ENV}.conf' >&2; \
     rm -f /etc/letsencrypt/renewal/${HOST_IN_ENV}.conf || true; \
   fi; \
   if [ -d /etc/letsencrypt/live/${HOST_IN_ENV} ] && [ ! -f /etc/letsencrypt/renewal/${HOST_IN_ENV}.conf ]; then \
     if ls -1 /etc/letsencrypt/renewal/${HOST_IN_ENV}-*.conf >/dev/null 2>&1; then \
       echo 'Removing stale /etc/letsencrypt/live/${HOST_IN_ENV} (no valid renewal config).' >&2; \
       rm -rf /etc/letsencrypt/live/${HOST_IN_ENV} /etc/letsencrypt/archive/${HOST_IN_ENV} || true; \
     fi; \
   fi" || true

# Back-compat cleanup: if a live dir exists for the hostname but there is no renewal config,
# it's a leftover from the old self-signed bootstrap (not managed by certbot). Remove it.
if [ -z "$CERT_NAME" ]; then
  docker compose -f docker-compose.yml --env-file .env run --rm --entrypoint sh certbot -lc \
    "if [ -d /etc/letsencrypt/live/${HOST_IN_ENV} ] && [ ! -f /etc/letsencrypt/renewal/${HOST_IN_ENV}.conf ]; then \
       echo 'Found /etc/letsencrypt/live/${HOST_IN_ENV} without renewal config; removing non-certbot live dir.' >&2; \
       rm -rf /etc/letsencrypt/live/${HOST_IN_ENV} /etc/letsencrypt/archive/${HOST_IN_ENV} /etc/letsencrypt/renewal/${HOST_IN_ENV}.conf || true; \
     fi" || true
fi

CERT_DIR=""
if [ -n "$CERT_NAME" ]; then
  CERT_DIR="/etc/letsencrypt/live/$CERT_NAME"
fi

if [ -n "$CERT_DIR" ]; then
  HAS_CERT=$(docker compose -f docker-compose.yml --env-file .env run --rm --entrypoint sh certbot -lc \
    "test -f '${CERT_DIR}/fullchain.pem' -a -f '${CERT_DIR}/privkey.pem' && echo yes || true")
else
  HAS_CERT=""
fi

if [ "$HAS_CERT" = "yes" ]; then
  echo "LetsEncrypt cert already exists for $HOST_IN_ENV (cert-name: $CERT_NAME); skipping issuance." >&2
else
  if [ -z "$EMAIL_IN_ENV" ]; then
    echo "Missing LETSENCRYPT_EMAIL in deploy/.env; set it and re-run deploy to auto-issue cert." >&2
  else
    echo "Issuing LetsEncrypt cert for $HOST_IN_ENV" >&2
    if docker compose -f docker-compose.yml --env-file .env run --rm --entrypoint certbot certbot certonly \
      --webroot -w /var/www/certbot \
      -d "$HOST_IN_ENV" --cert-name "$HOST_IN_ENV" \
      --email "$EMAIL_IN_ENV" --agree-tos --no-eff-email \
      --non-interactive --keep-until-expiring; then
      docker compose -f docker-compose.yml --env-file .env restart public
    else
      EC=$?
      echo "WARNING: certbot failed (exit=$EC). Leaving stack running; fix DNS/ports and re-run deploy to retry." >&2
      true
    fi
  fi
fi

docker ps --format 'table {{.Names}}\t{{.Status}}\t{{.Ports}}'
'@

$remoteCmd = $remoteCmdTemplate.
  Replace('__REMOTE_DIR__', $RemoteDir).
  Replace('__REMOTE_TAR__', $remoteTar).
  Replace('__PUBLIC_HOST__', $PublicHost).
  Replace('__LE_EMAIL__', $LetsEncryptEmail).
  Replace('$setupLine', $setupLine)

function New-TempFilePath([string]$prefix, [string]$suffix) {
  $name = "$prefix$([Guid]::NewGuid().ToString('N'))$suffix"
  return (Join-Path $env:TEMP $name)
}

$remoteBashPath = "/tmp/buggypyramid-deploy.sh"
$remoteCmdsPath = New-TempFilePath "buggypyramid-plink-" ".txt"
try {
  # plink -m runs commands using the remote login shell (often /bin/sh).
  # To ensure bash-isms (pipefail), write a bash script to /tmp then execute with bash.
  $cmdFile = @(
    "set -e",
    "cat > $remoteBashPath <<'EOF_BUGGYPYRAMID'",
    $remoteCmd,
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

Write-Host "Done. Quick checks:" 
Write-Host "  curl -I https://${PublicHost}/" 
Write-Host "  curl -I https://${PublicHost}/data/top10/<base64_json>" 
