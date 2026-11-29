<#
.SYNOPSIS
  Runs every automated test: edit-mode, play-mode (incl. the recorded Checkpoint 1 tour) and,
  unless -SkipCheckpoint2, the two-instance Checkpoint 2 bot run. Encodes all recordings to .mp4.

  Close the Unity editor first. Results: TestResults/ (xml, Captures/**/*.mp4, Captures/**/shots/*.png).

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File Tools\run-tests.ps1
  powershell -ExecutionPolicy Bypass -File Tools\run-tests.ps1 -SkipCheckpoint2
#>
param(
    [switch]$SkipCheckpoint2,
    [string]$Unity = "C:\Program Files\Unity\Hub\Editor\6000.6.11f1\Editor\Unity.exe"
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$project = Join-Path $root 'PaperPushers'
$results = Join-Path $root 'TestResults'
$logs = Join-Path $root 'UnityLogs'
New-Item -ItemType Directory -Force $results, $logs | Out-Null

function Q([string]$s) { '"' + $s + '"' }

function Invoke-Unity([string[]]$UnityArgs, [string]$LogName) {
    $log = Join-Path $logs $LogName
    $all = @('-batchmode', '-projectPath', (Q $project)) + $UnityArgs + @('-logFile', (Q $log))
    (Start-Process -FilePath $Unity -ArgumentList $all -Wait -PassThru -WindowStyle Hidden).ExitCode
}

function Show-Result([string]$name, [string]$xml, [int]$code) {
    $summary = if (Test-Path $xml) {
        $run = ([xml](Get-Content $xml)).'test-run'
        "$($run.passed)/$($run.total) passed"
    } else { 'no results file' }
    $ok = $code -eq 0
    Write-Host ("{0,-12} {1,-6} {2}" -f $name, $(if ($ok) { 'PASS' } else { 'FAIL' }), $summary) -ForegroundColor $(if ($ok) { 'Green' } else { 'Red' })
    return $ok
}

$allOk = $true
$captures = Join-Path $results 'Captures'
if (Test-Path (Join-Path $captures 'Checkpoint1')) { Remove-Item (Join-Path $captures 'Checkpoint1') -Recurse -Force }

$code = Invoke-Unity @('-nographics', '-runTests', '-testPlatform', 'EditMode', '-testResults', (Q (Join-Path $results 'editmode.xml'))) 'tests-editmode.log'
$allOk = (Show-Result 'EditMode' (Join-Path $results 'editmode.xml') $code) -and $allOk

# Play mode needs a graphics device (no -nographics) to render the recorded frames.
$code = Invoke-Unity @('-runTests', '-testPlatform', 'PlayMode', '-testResults', (Q (Join-Path $results 'playmode.xml'))) 'tests-playmode.log'
$allOk = (Show-Result 'PlayMode' (Join-Path $results 'playmode.xml') $code) -and $allOk

# Every play-mode recording (Checkpoint1, Characters, Phase*, FirstPerson...); Checkpoint2 encodes its own below.
$playRoots = @(Get-ChildItem $captures -Directory | Where-Object { $_.Name -ne 'Checkpoint2' } | ForEach-Object { $_.FullName }) -join '|'
$code = Invoke-Unity @('-executeMethod', 'PaperPushers.EditorTools.CaptureEncoder.EncodeBatch', '-captureRoot', (Q $playRoots)) 'tests-encode.log'
if ($code -ne 0) { Write-Warning "Video encoding failed - see $(Join-Path $logs 'tests-encode.log')" }

if (-not $SkipCheckpoint2) {
    & powershell -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'run-checkpoint2.ps1')
    $allOk = ($LASTEXITCODE -eq 0) -and $allOk
}

Write-Host ''
Write-Host "Videos and screenshots: $captures"
if (-not $allOk) { Write-Host 'Some tests FAILED' -ForegroundColor Red; exit 1 }
Write-Host 'All tests passed' -ForegroundColor Green
exit 0
