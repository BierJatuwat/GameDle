# Updates the team's server: backup, keep the team's work, take in main, build, check, switch.
# Any step that fails leaves the old one running and says why. It never picks a side of a conflict
# and never pushes.
param(
    [Parameter(Mandatory)][string]$TeamHome,
    [string]$Docker = 'docker',
    [string]$From = 'origin/main'
)
$ErrorActionPreference = 'Stop'
$repo = Join-Path $TeamHome 'repo'
$stage = Join-Path $TeamHome 'stage'
$compose = @('compose', '--env-file', (Join-Path $TeamHome 'config/team.env'), '-f', (Join-Path $repo 'deploy/compose.yml'))

# A native program's failure does not stop PowerShell by itself.
function Invoke-Step([string]$What, [string]$Program, [string[]]$With) {
    Write-Host "== $What"
    $before = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    & $Program @With | Out-Host
    $code = $LASTEXITCODE
    $ErrorActionPreference = $before
    if ($code -ne 0) { throw "ขั้น '$What' ไม่สำเร็จ (รหัส $code)" }
}

function Get-Head([string]$At) { (& git -C $At rev-parse HEAD).Trim() }

function Save-Work {
    Invoke-Step 'เก็บงานของทีม' 'git' @('-C', $repo, 'add', '-A', '--', 'data')
    & git -C $repo diff --cached --quiet
    if ($LASTEXITCODE -ne 0) {
        Invoke-Step 'commit งานของทีม' 'git' @('-C', $repo, 'commit', '-q', '-m', "team work $(Get-Date -Format 'yyyy-MM-dd HH:mm')")
    }
}

function Test-Data([string]$At) {
    Invoke-Step 'ตรวจว่าโหลดข้อมูลได้' $Docker @('run', '--rm', '-v', "$(Join-Path $At 'data'):/team/data:ro",
        'hexbound-web:next', '--check', '--content', '/team/data/content/stages')
}

$switching = $false
$before = $null
try {
    if ((& git -C $repo branch --show-current) -ne 'team-content') { throw "$repo ต้องอยู่ที่ branch team-content" }

    Invoke-Step 'backup' $Docker ($compose + @('run', '--rm', 'backup', 'once'))
    Save-Work
    Invoke-Step 'ดึงของใหม่' 'git' @('-C', $repo, 'fetch', '-q', 'origin')

    # The merge and the build are tried aside; what is running reads the live folder and is not touched.
    if (Test-Path $stage) { Invoke-Step 'ล้างที่เตรียมรอบก่อน' 'git' @('-C', $repo, 'worktree', 'remove', '--force', $stage) }
    Invoke-Step 'เตรียมที่ลอง' 'git' @('-C', $repo, 'worktree', 'add', '-q', '--detach', $stage, 'team-content')
    Invoke-Step "รวม $From" 'git' @('-C', $stage, 'merge', '--no-edit', '-q', $From)
    $code = (& git -C $stage rev-parse --short=12 HEAD).Trim()
    Invoke-Step 'build' $Docker @('build', '-q', '-f', (Join-Path $stage 'deploy/Dockerfile'),
        '--build-arg', "CODE_VERSION=$code", '-t', 'hexbound-web:next', $stage)
    Test-Data $stage
    $staged = Get-Head $stage

    # Switch. The web is stopped so that nobody saves between the last commit and the merge.
    $switching = $true
    Invoke-Step 'หยุดตัวเดิม' $Docker ($compose + @('stop', 'web'))
    Save-Work
    $before = Get-Head $repo
    Invoke-Step 'รวมเข้าข้อมูลจริง' 'git' @('-C', $repo, 'merge', '--no-edit', '-q', $staged)
    Test-Data $repo
    & $Docker tag hexbound-web:current hexbound-web:previous 2>$null
    Invoke-Step 'เปลี่ยนรุ่น' $Docker @('tag', 'hexbound-web:next', 'hexbound-web:current')
    Invoke-Step 'เปิดตัวใหม่' $Docker ($compose + @('up', '-d'))

    Write-Host "อัปเดตแล้ว เป็นโค้ด $code"
    Write-Host 'ส่งงานของทีมเข้า main (สคริปต์ไม่ push ให้):'
    Write-Host "  git -C `"$repo`" push origin team-content"
    Write-Host '  gh pr create --base main --head team-content --title "Team content" --body ""'
}
catch {
    # Putting things back must run to the end, whatever git or docker says on the way.
    $ErrorActionPreference = 'Continue'
    Write-Host "อัปเดตไม่สำเร็จ: $($_.Exception.Message)" -ForegroundColor Red
    & git -C $repo merge --abort 2>$null
    if ($switching) {
        # Everything was committed before the merge, so going back loses nothing.
        if ($before) { & git -C $repo reset -q --keep $before }
        $back = $compose + @('up', '-d')
        & $Docker @back
    }
    Write-Host 'ตัวเดิมยังใช้งานอยู่ งานของทีมอยู่ครบใน branch team-content'
    exit 1
}
finally {
    $ErrorActionPreference = 'Continue'
    if (Test-Path $stage) { & git -C $repo worktree remove --force $stage 2>$null }
}
