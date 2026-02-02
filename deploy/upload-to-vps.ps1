param(
  [string]$HostIp = "",
  [string]$User = "root",
  [string]$KeyPpk = "$env:USERPROFILE\.ssh\pkey.ppk",
  [string]$RemoteDir = "/opt/buggypyramid",
  [string]$TarName = "buggypyramid-src.tgz"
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

$projectRoot = Split-Path -Parent $PSScriptRoot
$tarPath = Join-Path $PSScriptRoot $TarName

Write-Host "Building source tarball: $tarPath"
if (Test-Path $tarPath) { Remove-Item $tarPath -Force }

Push-Location $projectRoot
try {
  # Only ship what the VPS needs to build: Go server + AdminWebApp source + deploy files.
  # Exclude node_modules/dist to keep upload small.
  tar -czf $tarPath `
    --exclude=AdminWebApp/node_modules `
    --exclude=AdminWebApp/dist `
    --exclude=deploy/$TarName `
    Server AdminWebApp deploy
} finally {
  Pop-Location
}

Write-Host "Uploading tarball via pscp..."
$remote = "$User@${HostIp}:/root/$TarName"
& "C:\Program Files\PuTTY\pscp.exe" -i $KeyPpk $tarPath $remote

Write-Host "Uploaded to $remote"
Write-Host "Next on the VPS (over SSH):"
Write-Host "  mkdir -p $RemoteDir"
Write-Host "  tar -xzf /root/$TarName -C $RemoteDir"
Write-Host "  bash $RemoteDir/deploy/vps-setup-ubuntu.sh"
Write-Host "  cp $RemoteDir/deploy/.env.example $RemoteDir/deploy/.env  # edit admin key + BUGGYPYRAMID_PUBLIC_HOST + LETSENCRYPT_EMAIL"
Write-Host "  cd $RemoteDir/deploy && docker compose -f docker-compose.yml --env-file .env up -d --build"
Write-Host "  # one-time: issue cert then restart public"
Write-Host "  docker compose -f docker-compose.yml --env-file .env run --rm certbot certonly --webroot -w /var/www/certbot -d api.yourdomain.com --email you@example.com --agree-tos --no-eff-email"
Write-Host "  docker compose -f docker-compose.yml --env-file .env restart public"
