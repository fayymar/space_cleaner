# One-time Sketchfab authorisation for the asset pipeline (run by the OWNER in their own PowerShell window).
#
#   powershell -NoProfile -ExecutionPolicy Bypass -File Tools\ExternalAssets\sketchfab_token_setup.ps1
#
# 1. Opens https://sketchfab.com/settings/password in your browser (log in there yourself; your password never leaves the browser).
# 2. Copy the "API token" shown on that page and paste it here. Input is hidden (SecureString).
# 3. The token is stored ENCRYPTED with Windows DPAPI for your Windows user only:
#      %LOCALAPPDATA%\SpaceCleaner\ExternalAssets\sketchfab_token.dpapi
#    It is not an environment variable, not in Git, not in logs, not in the chat. Delete that file to revoke locally;
#    regenerate the token on the same Sketchfab page to revoke it everywhere.
# Then Claude runs: python Tools/ExternalAssets/ea_ingest.py sketchfab WAVE   (official Download API, free CC BY models only).
param([switch]$Remove)
$dir = Join-Path $env:LOCALAPPDATA 'SpaceCleaner\ExternalAssets'
$file = Join-Path $dir 'sketchfab_token.dpapi'
if ($Remove) { Remove-Item $file -ErrorAction SilentlyContinue; Write-Host 'Token file removed.'; exit 0 }
New-Item -ItemType Directory -Force $dir | Out-Null
Start-Process 'https://sketchfab.com/settings/password'
$sec = Read-Host -AsSecureString 'Paste your Sketchfab API token (hidden), then Enter'
if ($sec.Length -lt 20) { Write-Host 'That does not look like a token (too short). Nothing saved.'; exit 1 }
# DPAPI (CurrentUser) encryption of the SecureString; only this Windows account on this PC can decrypt it.
ConvertFrom-SecureString $sec | Set-Content -Path $file -Encoding ascii
Write-Host "Saved encrypted: $file"
Write-Host 'Tell Claude: "токен Sketchfab сохранён".'
