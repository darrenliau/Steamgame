<#
.SYNOPSIS
  Automated SETUP.md Checkpoint 2: two copies of the game on this PC, one hosting and one joining over
  Tugboat (localhost), both driven by bots. Checks the checkpoint from their logs and records video.

.DESCRIPTION
  1. (Optional) builds the Windows player.
  2. Starts a host bot, then a client bot 3 s later. The client leaves after 15 s.
  3. Checks: both connect · both see 2 players · each owns exactly 1 player · exactly 1 camera each ·
     each sees the other move · name tags synced · host sees the client leave.
  4. Encodes host.mp4, client.mp4 and a side-by-side video (Unity editor must be closed).

  Output: TestResults/Captures/Checkpoint2/  (logs, shots/, *.mp4)
  Exit code 0 = all checks passed.

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File Tools\run-checkpoint2.ps1
  powershell -ExecutionPolicy Bypass -File Tools\run-checkpoint2.ps1 -SkipBuild
#>
param(
    [switch]$SkipBuild,
    [switch]$SkipVideo,
    [string]$Unity = "C:\Program Files\Unity\Hub\Editor\6000.6.11f1\Editor\Unity.exe"
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$project = Join-Path $root 'PaperPushers'
$exe = Join-Path $project 'Builds\Windows\PaperPushers.exe'
$out = Join-Path $root 'TestResults\Captures\Checkpoint2'
$logs = Join-Path $root 'UnityLogs'
New-Item -ItemType Directory -Force $logs | Out-Null
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
New-Item -ItemType Directory -Force $out | Out-Null

function Q([string]$s) { '"' + $s + '"' }

function Invoke-Unity([string[]]$UnityArgs, [string]$LogName) {
    $log = Join-Path $logs $LogName
    $all = @('-batchmode', '-projectPath', (Q $project)) + $UnityArgs + @('-logFile', (Q $log))
    $p = Start-Process -FilePath $Unity -ArgumentList $all -Wait -PassThru -WindowStyle Hidden
    if ($p.ExitCode -ne 0) { throw "Unity failed (exit $($p.ExitCode)). See $log" }
}

# ---------------------------------------------------------------- 1. build
if (-not $SkipBuild) {
    Write-Host 'Building Windows player...'
    Invoke-Unity @('-nographics', '-buildTarget', 'Win64', '-buildWindows64Player', (Q $exe), '-quit') 'cp2-build.log'
}
if (-not (Test-Path $exe)) { throw "No build at $exe - run without -SkipBuild." }

# ---------------------------------------------------------------- 2. run both bots
$window = @('-screen-fullscreen', '0', '-screen-width', '960', '-screen-height', '540')
$hostLog = Join-Path $out 'host.log'
$clientLog = Join-Path $out 'client.log'

$hostArgs = @('-autohost', '-bot', 'circle-right', '-playername', (Q 'Host Bot'),
              '-capture', (Q (Join-Path $out 'host')), '-quitAfter', '26', '-logFile', (Q $hostLog)) + $window
$clientArgs = @('-autojoin', 'localhost', '-bot', 'circle-left', '-playername', (Q 'Client Bot'),
                '-capture', (Q (Join-Path $out 'client')), '-leaveAfter', '15', '-quitAfter', '19',
                '-logFile', (Q $clientLog)) + $window

Write-Host 'Starting host bot...'
$hostProc = Start-Process -FilePath $exe -ArgumentList $hostArgs -PassThru
Start-Sleep -Seconds 3
Write-Host 'Starting client bot...'
$clientProc = Start-Process -FilePath $exe -ArgumentList $clientArgs -PassThru

$deadline = (Get-Date).AddSeconds(60)
foreach ($p in @($clientProc, $hostProc)) {
    while (-not $p.HasExited -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 500 }
    if (-not $p.HasExited) { Write-Warning "Process $($p.Id) didn't quit in time - killing it."; $p.Kill() }
}
Start-Sleep -Seconds 1

# ---------------------------------------------------------------- 3. check the logs
function Get-Status([string]$log) {
    Get-Content $log | Where-Object { $_ -like '`[AutoPilot`] STATUS*' } | ForEach-Object {
        $h = @{}
        foreach ($m in [regex]::Matches($_, '(\w+)=(\[[^\]]*\]|\S+)')) { $h[$m.Groups[1].Value] = $m.Groups[2].Value }
        $others = @()
        $inner = $h['others'].Trim('[', ']')
        if ($inner) {
            foreach ($o in $inner.Split(';')) {
                if ($o -match '^(\d+):([^@]*)@\(([-\d.]+),([-\d.]+),([-\d.]+)\)$') {
                    $others += [pscustomobject]@{ Id = $Matches[1]; Name = $Matches[2]
                        Pos = [double[]]@([double]$Matches[3], [double]$Matches[4], [double]$Matches[5]) }
                }
            }
        }
        [pscustomobject]@{
            T = [double]$h['t']; Connected = $h['connected'] -eq 'True'; Players = [int]$h['players']
            Owned = [int]$h['owned']; Cameras = [int]$h['cameras']; ServerClients = [int]$h['serverClients']
            Others = $others
        }
    }
}

function Test-Event([string]$log, [string]$name) {
    [bool](Select-String -Path $log -SimpleMatch "EVENT" | Where-Object { $_.Line -match "EVENT t=[\d.]+ $name" })
}

function Get-MaxPeerTravel($status) {
    # Leading comma: emit each [x,y,z] as one item (otherwise PowerShell unrolls it into three numbers).
    $pts = @($status | Where-Object { $_.Others.Count -ge 1 } | ForEach-Object { , $_.Others[0].Pos })
    if ($pts.Count -lt 2) { return 0 }
    $max = 0
    foreach ($p in $pts) {
        $dx = $p[0] - $pts[0][0]; $dz = $p[2] - $pts[0][2]
        $d = [math]::Sqrt($dx * $dx + $dz * $dz)
        if ($d -gt $max) { $max = $d }
    }
    return $max
}

$results = New-Object System.Collections.Generic.List[object]
function Check([string]$name, [bool]$ok, [string]$detail) {
    $results.Add([pscustomobject]@{ Check = $name; Result = $(if ($ok) { 'PASS' } else { 'FAIL' }); Detail = $detail })
}

foreach ($log in @($hostLog, $clientLog)) { if (-not (Test-Path $log)) { throw "Missing log $log - did the game start?" } }
$hs = @(Get-Status $hostLog)
$cs = @(Get-Status $clientLog)
$hostConnected = @($hs | Where-Object Connected)
$clientConnected = @($cs | Where-Object Connected)

Check 'Host connects' (Test-Event $hostLog 'connected') "$($hostConnected.Count) connected status lines"
Check 'Client joins' (Test-Event $clientLog 'connected') "$($clientConnected.Count) connected status lines"
Check 'Host sees 2 players' (Test-Event $hostLog 'sees-two-players') "max players seen: $(($hs | Measure-Object Players -Maximum).Maximum)"
Check 'Client sees 2 players' (Test-Event $clientLog 'sees-two-players') "max players seen: $(($cs | Measure-Object Players -Maximum).Maximum)"

# Ignore the instant between "connected" and "my player spawned" (players=0): ownership only means
# something once players exist.
$badOwnH = @($hostConnected | Where-Object { $_.Players -gt 0 -and $_.Owned -ne 1 }).Count
$badOwnC = @($clientConnected | Where-Object { $_.Players -gt 0 -and $_.Owned -ne 1 }).Count
Check 'Each window controls only its own player' (($badOwnH + $badOwnC) -eq 0 -and $hostConnected.Count -gt 0 -and $clientConnected.Count -gt 0) "status lines with owned != 1: host $badOwnH, client $badOwnC"

$badCamH = @($hostConnected | Where-Object { $_.Cameras -ne 1 }).Count
$badCamC = @($clientConnected | Where-Object { $_.Cameras -ne 1 }).Count
Check 'Exactly one active camera per window' (($badCamH + $badCamC) -eq 0) "status lines with cameras != 1: host $badCamH, client $badCamC"

$hostSeesTravel = Get-MaxPeerTravel $hs
$clientSeesTravel = Get-MaxPeerTravel $cs
Check 'Host sees the client move' ($hostSeesTravel -gt 2) ('client travelled {0:F1} m in host view' -f $hostSeesTravel)
Check 'Client sees the host move' ($clientSeesTravel -gt 2) ('host travelled {0:F1} m in client view' -f $clientSeesTravel)

$hostSeesName = @($hs | ForEach-Object { $_.Others } | Where-Object { $_.Name -eq 'Client_Bot' }).Count -gt 0
$clientSeesName = @($cs | ForEach-Object { $_.Others } | Where-Object { $_.Name -eq 'Host_Bot' }).Count -gt 0
Check 'Name tags synced' ($hostSeesName -and $clientSeesName) "host sees 'Client Bot': $hostSeesName, client sees 'Host Bot': $clientSeesName"

$afterLeave = @($hs | Where-Object { $_.T -gt 22 })
$leftOk = (Test-Event $hostLog 'peer-left') -and $afterLeave.Count -gt 0 -and
          (@($afterLeave | Where-Object { $_.Players -ne 1 -or $_.ServerClients -ne 1 }).Count -eq 0)
Check 'Client Leave removes its capsule on host' $leftOk "host status after t=22: players=$(($afterLeave | ForEach-Object Players) -join ',')"

$exceptions = @(Select-String -Path $hostLog, $clientLog -Pattern 'Exception' | Where-Object { $_.Line -notmatch 'RecordExceptions' })
Check 'No exceptions in logs' ($exceptions.Count -eq 0) "$($exceptions.Count) exception lines"

$results | Format-Table -AutoSize | Out-String -Width 200 | Write-Host
$failed = @($results | Where-Object Result -eq 'FAIL').Count

# ---------------------------------------------------------------- 4. videos
if (-not $SkipVideo) {
    Write-Host 'Encoding videos...'
    $combine = (Join-Path $out 'host') + '|' + (Join-Path $out 'client')
    Invoke-Unity @('-executeMethod', 'PaperPushers.EditorTools.CaptureEncoder.EncodeBatch',
                   '-captureRoot', (Q $out), '-combine', (Q $combine),
                   '-combineOut', (Q (Join-Path $out 'checkpoint2-side-by-side.mp4'))) 'cp2-encode.log'
    Get-ChildItem $out -Recurse -Include *.mp4 | ForEach-Object { Write-Host "  $($_.FullName)" }
}

if ($failed -gt 0) { Write-Host "Checkpoint 2: $failed check(s) FAILED" -ForegroundColor Red; exit 1 }
Write-Host 'Checkpoint 2: all checks passed' -ForegroundColor Green
exit 0
