param(
    [int]$IntervalSeconds = 5
)

$ErrorActionPreference = "Continue"
$repoRoot = Split-Path -Parent $PSScriptRoot
Set-Location $repoRoot

Write-Host "ClipVault Auto-Push watcher started on $repoRoot (checking every $IntervalSeconds s). Press Ctrl+C to stop." -ForegroundColor Cyan

while ($true) {
    $status = git status --porcelain
    if (-not [string]::IsNullOrWhiteSpace($status)) {
        git add -A
        $ts = Get-Date -Format "yyyy-MM-dd HH:mm:ss"
        git commit -m "Auto-sync: $ts" | Out-Null
        git push origin main
        if ($LASTEXITCODE -eq 0) {
            Write-Host "[$ts] Pushed changes to origin/main." -ForegroundColor Green
        } else {
            Write-Host "[$ts] Push failed; will retry on next change." -ForegroundColor Yellow
        }
    }
    Start-Sleep -Seconds $IntervalSeconds
}
