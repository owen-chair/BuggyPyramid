# VPS Deploy (SSH-only, no git)

Target: Ubuntu VPS

## 0) Upload source (from Windows)

From repo root:

- `powershell -ExecutionPolicy Bypass -File .\deploy\upload-to-vps.ps1`

This uploads a tarball containing:
- `Server` (Go API server)
- `AdminWebApp` (admin UI source, without node_modules/dist)
- `deploy` (Dockerfiles + compose)

## 1) SSH into VPS

Using PuTTY plink with your `.ppk`:

- "C:\Program Files\PuTTY\plink.exe" -i C:\Users\<you>\.ssh\pkey.ppk root@<your-vps-ip>`

## 2) Extract + install Docker + swap

On the VPS:

- `mkdir -p /opt/buggypyramid`
- `tar -xzf /root/buggypyramid-src.tgz -C /opt/buggypyramid`
- `bash /opt/buggypyramid/deploy/vps-setup-ubuntu.sh`

## 3) Configure admin key + start

- `cp /opt/buggypyramid/deploy/.env.example /opt/buggypyramid/deploy/.env`
- `nano /opt/buggypyramid/deploy/.env`  (set `BUGGYPYRAMID_ADMIN_KEY`, Postgres `BUGGYPYRAMID_DB_*`, `BUGGYPYRAMID_PUBLIC_HOST`, `LETSENCRYPT_EMAIL`)

Notes:
- Postgres runs in Docker and is **not exposed publicly** (no host port published). Only other containers can reach it.

Start stack:

- `cd /opt/buggypyramid/deploy`
- `docker compose -f docker-compose.yml --env-file .env up -d --build`

## 3.1) Issue HTTPS certificate (LetsEncrypt)

VRChat blocks insecure `http://` requests from worlds. This deploy terminates TLS on the `public` Nginx container using LetsEncrypt (Certbot).

One-time certificate issuance (replace hostname/email if needed):

- `cd /opt/buggypyramid/deploy`
- `docker compose -f docker-compose.yml --env-file .env run --rm --entrypoint certbot certbot certonly --webroot -w /var/www/certbot -d api.yourdomain.com --email you@example.com --agree-tos --no-eff-email`
- `docker compose -f docker-compose.yml --env-file .env restart public`

Notes:
- The automated deploy script will **not** prompt if a certificate already exists; it will keep the existing cert.
- To force-renew/replace a cert on demand, use `deploy/renew-cert-to-vps.ps1`.

Public API (via Nginx HTTPS -> Go server):
- `https://api.yourdomain.com/` (intentionally not served)
- Allowed paths:
	- `/time/submit/...`
	- `/data/top10/...`
	- `/data/top100/...`
	- `/data/page/...`
	- `/data/personal/...`
	- `/metrics/checkpointUnlock/...`
- `/admin/*` is blocked on the public listener

Important:
- Do NOT use `:8080` in your VRChat URLs. Port `8080` is internal HTTP; the public endpoint is `https://api.yourdomain.com/...`.

Admin UI is bound to WireGuard on the VPS:
- `http://10.20.10.1:8081/` (reachable only from your WireGuard clients)

## 4) Firewall (recommended)

If UFW is enabled, allow the admin UI only on WireGuard:

- `ufw allow in on wg0 to 10.20.10.1 port 8081 proto tcp`

## Notes

- The admin site reverse-proxies `/admin/*` to the Go server inside Docker, so in the UI you can keep **Backend Base URL** blank.
- Docker resource limits are set per-service in `deploy/docker-compose.yml`.
- VRChat blocks insecure `http://` requests from worlds (UnityWebRequest will throw `InvalidOperationException: Insecure connection not allowed`). This deploy uses **Nginx + LetsEncrypt (Certbot)** to terminate TLS for the host in `BUGGYPYRAMID_PUBLIC_HOST` (a real DNS name with an A record pointing at your VPS).
- Ensure the VPS firewall allows inbound TCP `80` and `443`.
