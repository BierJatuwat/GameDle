# Puts back the data and records of one backup. What is there now is moved aside, never deleted.
param(
    [Parameter(Mandatory)][string]$TeamHome,
    [Parameter(Mandatory)][string]$Backup,
    [string]$Docker = 'docker'
)
$ErrorActionPreference = 'Stop'
$compose = @('compose', '--env-file', (Join-Path $TeamHome 'config/team.env'), '-f', (Join-Path $TeamHome 'repo/deploy/compose.yml'))
$file = (Resolve-Path $Backup).Path

$aside = Join-Path $TeamHome "before-restore-$(Get-Date -Format 'yyyyMMdd-HHmmss')"
$unpacked = Join-Path $aside 'from-backup'
New-Item -ItemType Directory -Force $unpacked | Out-Null
# Unpacked first: a broken file is found before anything is moved.
# Windows' own tar: another on the path may read "C:" as the name of a machine.
$tar = Join-Path $env:SystemRoot 'System32\tar.exe'
& $tar -xzf $file -C $unpacked
if ($LASTEXITCODE -ne 0 -or -not (Test-Path (Join-Path $unpacked 'data'))) { throw "แตกไฟล์ backup ไม่ได้: $file" }

$stop = $compose + @('stop', 'web')
& $Docker @stop
Move-Item (Join-Path $TeamHome 'repo/data') (Join-Path $aside 'data')
Move-Item (Join-Path $unpacked 'data') (Join-Path $TeamHome 'repo/data')
if (Test-Path (Join-Path $unpacked 'records')) {
    if (Test-Path (Join-Path $TeamHome 'records')) { Move-Item (Join-Path $TeamHome 'records') (Join-Path $aside 'records') }
    Move-Item (Join-Path $unpacked 'records') (Join-Path $TeamHome 'records')
}
$up = $compose + @('up', '-d')
& $Docker @up
Write-Host "กู้คืนแล้ว ของก่อนกู้อยู่ที่ $aside"
