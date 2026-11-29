<#
.SYNOPSIS
  Automated SETUP.md Checkpoint 2 + Phase 1 over the network: two copies of the game on this PC, one hosting and one joining over
  Tugboat (localhost), both driven by bots. Checks the checkpoint from their logs and records video.

.DESCRIPTION
  1. (Optional) builds the Windows player.
  2. Starts a host bot, then a client bot 3 s later. The client presses the Test Button, naps in the closet, then leaves at 22 s.
  3. Checks: both connect , both see 2 players , each owns exactly 1 player , exactly 1 camera each , client uses the Test Button , both see the client's Power Nap progress , host sees it lying down , nap completes once , client gets the toast ,
     each sees the other move , name tags synced , host sees the client leave.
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
$observerLog = Join-Path $out 'observer.log'

# Timelines (each bot's own clock; the client starts ~3 s after the host, the observer ~5 s after):
#   host:     circle -> fridge fish at 6 s -> microwave (10 s microwaving -> stink) -> pizza side A at 23 s -> quit 42
#   client:   circle -> Test Button 6 s -> Power Nap 8-18 s -> pizza side B at 20 s (= host 23) -> Leave 30 s -> quit 34
#   observer: just stands there and reports what it sees (3rd client, for consistency) -> quit 33
$hostArgs = @('-autohost', '-bot', 'circle-right', '-playername', (Q 'Host Bot'),
              '-capture', (Q (Join-Path $out 'host')), '-fishAt', '6', '-pizzaAt', '23', '-pizzaSide', 'A',
              '-quitAfter', '42', '-logFile', (Q $hostLog)) + $window
$clientArgs = @('-autojoin', 'localhost', '-bot', 'circle-left', '-playername', (Q 'Client Bot'),
                '-capture', (Q (Join-Path $out 'client')), '-buttonAt', '6', '-napAt', '8', '-napFor', '10',
                '-pizzaAt', '20', '-pizzaSide', 'B',
                '-leaveAfter', '30', '-quitAfter', '34', '-logFile', (Q $clientLog)) + $window
$observerArgs = @('-autojoin', 'localhost', '-playername', (Q 'Observer Bot'), '-quitAfter', '33',
                  '-logFile', (Q $observerLog)) + $window

Write-Host 'Starting host bot...'
$hostProc = Start-Process -FilePath $exe -ArgumentList $hostArgs -PassThru
Start-Sleep -Seconds 3
Write-Host 'Starting client bot...'
$clientProc = Start-Process -FilePath $exe -ArgumentList $clientArgs -PassThru
Start-Sleep -Seconds 2
Write-Host 'Starting observer bot...'
$observerProc = Start-Process -FilePath $exe -ArgumentList $observerArgs -PassThru

$deadline = (Get-Date).AddSeconds(80)
foreach ($p in @($clientProc, $observerProc, $hostProc)) {
    while (-not $p.HasExited -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 500 }
    if (-not $p.HasExited) { Write-Warning "Process $($p.Id) didn't quit in time - killing it."; $p.Kill() }
}
Start-Sleep -Seconds 1

# ---------------------------------------------------------------- 3. check the logs
# items=[Pizza_Box#41:0,1:1@(0.10,1.20,-9.30);Fish#12:-:0@(...)] -> objects
function Get-Items([string]$raw) {
    if (-not $raw) { return }
    $inner = $raw.Trim('[', ']')
    if (-not $inner) { return }
    foreach ($e in $inner.Split(';')) {
        if ($e -match '^([^#]+)#(\d+):([^:]*):([01])@\(([-\d.]+),([-\d.]+),([-\d.]+)\)$') {
            $holders = if ($Matches[3] -eq '-') { @() } else { @($Matches[3].Split(',')) }
            [pscustomobject]@{ Name = $Matches[1]; Id = $Matches[2]; Holders = $holders; Lifted = $Matches[4] -eq '1'
                Pos = [double[]]@([double]$Matches[5], [double]$Matches[6], [double]$Matches[7]) }
        }
    }
}

function Get-Distance([double[]]$a, [double[]]$b) {
    $dx = $a[0] - $b[0]; $dy = $a[1] - $b[1]; $dz = $a[2] - $b[2]
    [math]::Sqrt($dx * $dx + $dy * $dy + $dz * $dz)
}

function Get-Status([string]$log) {
    Get-Content $log | Where-Object { $_ -like '`[AutoPilot`] STATUS*' } | ForEach-Object {
        $h = @{}
        foreach ($m in [regex]::Matches($_, '(\w+)=(\[[^\]]*\]|\S+)')) { $h[$m.Groups[1].Value] = $m.Groups[2].Value }
        $others = @()
        $inner = $h['others'].Trim('[', ']')
        if ($inner) {
            foreach ($o in $inner.Split(';')) {
                if ($o -match '^(\d+):([^@]*)@\(([-\d.]+),([-\d.]+),([-\d.]+)\)(?:~(\w+))?(?:\^(\w+):([-\d.]+))?$') {
                    $others += [pscustomobject]@{ Id = $Matches[1]; Name = $Matches[2]
                        Pos = [double[]]@([double]$Matches[3], [double]$Matches[4], [double]$Matches[5])
                        Pose = $Matches[6]; Anim = $Matches[7]
                        AnimSpeed = $(if ($Matches[8]) { [double]$Matches[8] } else { 0 }) }
                }
            }
        }
        $stations = @()
        $sInner = if ($h['stations']) { $h['stations'].Trim('[', ']') } else { '' }
        if ($sInner) {
            foreach ($s in $sInner.Split(';')) {
                $parts = $s.Split(':')
                if ($parts.Count -eq 4) {
                    $stations += [pscustomobject]@{ Name = $parts[0]; Task = $parts[1]
                        Progress = [double]$parts[2]; Workers = [int]$parts[3] }
                }
            }
        }
        [pscustomobject]@{
            T = [double]$h['t']; Connected = $h['connected'] -eq 'True'; Players = [int]$h['players']
            Owned = [int]$h['owned']; Cameras = [int]$h['cameras']; ServerClients = [int]$h['serverClients']
            Others = $others; Stations = $stations; Items = @(Get-Items $h['items'])
        }
    }
}

function Test-Event([string]$log, [string]$name) {
    [bool](Select-String -Path $log -SimpleMatch "EVENT" | Where-Object { $_.Line -match "EVENT t=[\d.]+ $name" })
}

function Get-MaxPeerTravel($status, [string]$peerName) {
    # Leading comma: emit each [x,y,z] as one item (otherwise PowerShell unrolls it into three numbers).
    $pts = @($status | ForEach-Object { $_.Others } | Where-Object { $_.Name -eq $peerName } | ForEach-Object { , $_.Pos })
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

foreach ($log in @($hostLog, $clientLog, $observerLog)) { if (-not (Test-Path $log)) { throw "Missing log $log - did the game start?" } }
$hs = @(Get-Status $hostLog)
$cs = @(Get-Status $clientLog)
$os = @(Get-Status $observerLog)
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

$hostSeesTravel = Get-MaxPeerTravel $hs 'Client_Bot'
$clientSeesTravel = Get-MaxPeerTravel $cs 'Host_Bot'
Check 'Host sees the client move' ($hostSeesTravel -gt 2) ('client travelled {0:F1} m in host view' -f $hostSeesTravel)
Check 'Client sees the host move' ($clientSeesTravel -gt 2) ('host travelled {0:F1} m in client view' -f $clientSeesTravel)

$hostSeesName = @($hs | ForEach-Object { $_.Others } | Where-Object { $_.Name -eq 'Client_Bot' }).Count -gt 0
$clientSeesName = @($cs | ForEach-Object { $_.Others } | Where-Object { $_.Name -eq 'Host_Bot' }).Count -gt 0
Check 'Name tags synced' ($hostSeesName -and $clientSeesName) "host sees 'Client Bot': $hostSeesName, client sees 'Host Bot': $clientSeesName"

# ---- Phase 1 over the network (client acts, host validates, both see it)
$buttonUse = @(Select-String -Path $hostLog -Pattern '\[Interact\] Test Button used by client [1-9]')
Check 'P1.1 Client uses Test Button (host logs it)' ($buttonUse.Count -ge 1) "$($buttonUse.Count) use(s) by a remote client in host log"

$hostNap = @($hs | ForEach-Object { $_.Stations } | Where-Object { $_.Task -eq 'Power_Nap' -and $_.Progress -ge 0.3 -and $_.Workers -ge 1 })
$clientNap = @($cs | ForEach-Object { $_.Stations } | Where-Object { $_.Task -eq 'Power_Nap' -and $_.Progress -ge 0.3 })
$hostMax = ($hs | ForEach-Object { $_.Stations } | Where-Object { $_.Task -eq 'Power_Nap' } | Measure-Object Progress -Maximum).Maximum
Check 'P1.3 Both see the nap progress bar' ($hostNap.Count -gt 0 -and $clientNap.Count -gt 0) ('host saw up to {0:P0}, client saw {1} lines >= 30%' -f $hostMax, $clientNap.Count)

$sleeping = @($hs | ForEach-Object { $_.Others } | Where-Object { $_.Pose -eq 'Sleeping' })
Check 'P1.4 Host sees the client lying down' ($sleeping.Count -gt 0) "$($sleeping.Count) host status lines with the client Sleeping"

# ---- Human characters animate correctly for the OTHER player (driven only by synced movement/pose/RPCs)
$clientSeesRun = @($cs | ForEach-Object { $_.Others } | Where-Object { $_.Anim -eq 'Locomotion' -and $_.AnimSpeed -ge 2.5 })
Check 'Anim: client sees the host running' ($clientSeesRun.Count -gt 0) "$($clientSeesRun.Count) client lines with host in Locomotion >= 2.5 m/s"
$hostSeesNap = @($hs | ForEach-Object { $_.Others } | Where-Object { $_.Anim -eq 'Nap' })
Check 'Anim: host sees the client napping (lying down)' ($hostSeesNap.Count -gt 0) "$($hostSeesNap.Count) host lines with client in Nap"
$hostSeesPress = @($hs | ForEach-Object { $_.Others } | Where-Object { $_.Anim -eq 'Interact' })
Check 'Anim: host sees the client press the button' ($hostSeesPress.Count -gt 0) "$($hostSeesPress.Count) host lines with client in Interact"
$hostSeesCheer = @($hs | ForEach-Object { $_.Others } | Where-Object { $_.Anim -eq 'Celebrate' })
Check 'Anim: host sees the client celebrate the nap' ($hostSeesCheer.Count -gt 0) "$($hostSeesCheer.Count) host lines with client in Celebrate"

$completed = @(Select-String -Path $hostLog -Pattern 'EVENT t=[\d.]+ task-completed Power_Nap by [1-9]')
Check 'P1.3 Nap completes once, credited to client' ($completed.Count -eq 1) "$($completed.Count) completion event(s) on host"
Check 'P1.4 Client gets "+10 Slack Points"' (Test-Event $clientLog 'toast Power_Nap \+10') 'toast event in client log'

# ---- Phase 2: items over the network (host + client + observer = 3 views)
function Items-Named($status, [string]$name) { @($status | ForEach-Object { $_.Items } | Where-Object { $_.Name -eq $name }) }

$allSeeItems = (Items-Named $hs 'Red_Stapler').Count -gt 0 -and (Items-Named $cs 'Red_Stapler').Count -gt 0 -and
               (Items-Named $os 'Red_Stapler').Count -gt 0 -and (Items-Named $os 'Pizza_Box').Count -gt 0
Check 'P2.2 Stapler + pizza delivery seen by all 3' $allSeeItems 'Red_Stapler and Pizza_Box in host, client and observer status'

$clientSeesFish = @(Items-Named $cs 'Fish' | Where-Object { $_.Lifted -and $_.Holders -contains '0' }).Count
$observerSeesFish = @(Items-Named $os 'Fish' | Where-Object { $_.Lifted -and $_.Holders -contains '0' }).Count
Check 'P2.1 Others see the host carrying the fish' ($clientSeesFish -gt 0 -and $observerSeesFish -gt 0) "client $clientSeesFish, observer $observerSeesFish lines"

$fishDone = @(Select-String -Path $hostLog -Pattern 'EVENT t=[\d.]+ task-completed Microwave_Fish by 0')
$stink = @(Select-String -Path $hostLog -SimpleMatch '[Stink] Stink zone')
$smell = @(Select-String -Path $hostLog -SimpleMatch '] Smell loudness')
Check 'P2.3 Microwave Fish completes -> stink + smell' ($fishDone.Count -eq 1 -and $stink.Count -ge 1 -and $smell.Count -ge 1) "completions $($fishDone.Count), stink zones $($stink.Count), smell noises $($smell.Count)"
$othersSeeMicrowave = @($cs + $os | ForEach-Object { $_.Stations } | Where-Object { $_.Task -eq 'Microwave_Fish' -and $_.Progress -gt 0.3 }).Count
Check 'P2.3 Others see the microwave progress' ($othersSeeMicrowave -gt 0) "$othersSeeMicrowave client/observer lines with Microwave_Fish > 30%"

$pizzaHost = Items-Named $hs 'Pizza_Box'
$oneCorner = @($pizzaHost | Where-Object { $_.Holders.Count -eq 1 -and -not $_.Lifted }).Count
$twoLifted = @($pizzaHost | Where-Object { $_.Holders.Count -eq 2 -and $_.Lifted })
Check 'P2.1 Pizza: one person cannot lift it' ((Test-Event $hostLog 'pizza-lifted') -and ($oneCorner -ge 0) -and
      @(Select-String -Path $hostLog -Pattern 'Pizza Box grabbed by client \d+ \(1 holder\(s\), lifted=False\)').Count -ge 1) "host log: first grab not lifted; $oneCorner status lines with one holder"
Check 'P2.1 Pizza: two people lift it' ($twoLifted.Count -gt 0) "$($twoLifted.Count) host lines with 2 holders, lifted"
$moved = 0
if ($twoLifted.Count -gt 0) { $moved = Get-Distance $twoLifted[0].Pos $pizzaHost[-1].Pos }
Check 'P2.1 Pizza carried together (moved >= 2 m)' ($moved -ge 2) ('pizza moved {0:F1} m from where it was lifted' -f $moved)
$observerSawLift = @(Items-Named $os 'Pizza_Box' | Where-Object { $_.Holders.Count -eq 2 -and $_.Lifted }).Count
Check 'P2.1 Observer sees both carrying the pizza' ($observerSawLift -gt 0) "$observerSawLift observer lines with 2 holders"

$lastHost = $pizzaHost[-1]
$lastClient = @(Items-Named ($cs | Where-Object Connected) 'Pizza_Box')[-1]
$lastObserver = @(Items-Named ($os | Where-Object Connected) 'Pizza_Box')[-1]
$consistent = $false; $dc = -1; $do = -1
if ($lastHost -and $lastClient -and $lastObserver) {
    $dc = Get-Distance $lastHost.Pos $lastClient.Pos; $do = Get-Distance $lastHost.Pos $lastObserver.Pos
    $consistent = $dc -lt 0.3 -and $do -lt 0.3 -and $lastHost.Holders.Count -eq 0 -and $lastClient.Holders.Count -eq 0 -and $lastObserver.Holders.Count -eq 0
}
Check 'P2.1 Dropped pizza rests in the same place for all 3' $consistent ('client {0:F2} m, observer {1:F2} m from host' -f $dc, $do)

# ---- Leaving (3 players -> the client leaves -> host sees 2)
$leftOk = [bool](Select-String -Path $hostLog -Pattern 'EVENT t=[\d.]+ player-left now 2')
Check 'Client Leave removes its capsule on host' $leftOk 'host EVENT player-left now 2'

$exceptions = @(Select-String -Path $hostLog, $clientLog, $observerLog -Pattern 'Exception' | Where-Object { $_.Line -notmatch 'RecordExceptions' })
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
