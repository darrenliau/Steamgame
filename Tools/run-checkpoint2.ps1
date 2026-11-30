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
#   host:     circle -> starts a 40 s shift at 4 s (5 s briefing; 17:00 at ~49 s) -> fridge fish at 6 s -> microwave -> pizza side A at 23 s -> quit 62
#   client:   circle -> Test Button 6 s -> Power Nap 8-18 s -> pizza side B at 20 s (= host 23), talks (test tone) 21-25 s -> sees results -> Leave 52 s -> quit 56
#   observer: joins after the shift started (late joiner: must get a team + list), reports what it sees,
#             snitches on Marketing at 12 s (= host ~17, while the client naps) -> quit 54
#   Boss: passive on the host (patrols and notices, never catches, so the timelines above hold); at host 11 s
#         a debug catch of the observer checks the "SEE ME IN MY OFFICE" broadcast (Accounts has 0 points then).
$hostArgs = @('-autohost', '-bot', 'circle-right', '-playername', (Q 'Host Bot'),
              '-capture', (Q (Join-Path $out 'host')), '-fishAt', '6', '-pizzaAt', '23', '-pizzaSide', 'A',
              '-startShiftAt', '4', '-shiftSeconds', '40', '-taskPool', 'power_nap,microwave_fish', '-bossPassive', '-bossCatchAt', '11', '-drawFace', '1', '-kickAt', '57',
              '-quitAfter', '62', '-logFile', (Q $hostLog)) + $window
$clientArgs = @('-autojoin', 'localhost', '-bot', 'circle-left', '-playername', (Q 'Client Bot'),
                '-capture', (Q (Join-Path $out 'client')), '-buttonAt', '6', '-napAt', '8', '-napFor', '10',
                '-pizzaAt', '20', '-pizzaSide', 'B', '-voiceTone', '-talkAt', '21', '-talkFor', '4', '-drawFace', '2',
                '-leaveAfter', '52', '-quitAfter', '56', '-logFile', (Q $clientLog)) + $window
$observerArgs = @('-autojoin', 'localhost', '-playername', (Q 'Observer Bot'), '-snitchAt', '12', '-drawFace', '3', '-quitAfter', '54',
                  '-logFile', (Q $observerLog)) + $window

Write-Host 'Starting host bot...'
$hostProc = Start-Process -FilePath $exe -ArgumentList $hostArgs -PassThru
Start-Sleep -Seconds 3
Write-Host 'Starting client bot...'
$clientProc = Start-Process -FilePath $exe -ArgumentList $clientArgs -PassThru
Start-Sleep -Seconds 2
Write-Host 'Starting observer bot...'
$observerProc = Start-Process -FilePath $exe -ArgumentList $observerArgs -PassThru

$deadline = (Get-Date).AddSeconds(110)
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

# voice=[1:180:0:2:0.95:0:Positional;...] -> speaker id, packets, gaps, lost, gain, muffled, route
function Get-Voice([string]$raw) {
    if (-not $raw) { return }
    $inner = $raw.Trim('[', ']')
    if (-not $inner) { return }
    foreach ($e in $inner.Split(';')) {
        $p = $e.Split(':')
        if ($p.Count -eq 7) {
            [pscustomobject]@{ Id = $p[0]; Packets = [int]$p[1]; Gaps = [int]$p[2]; Lost = [int]$p[3]
                Gain = [double]$p[4]; Muffled = $p[5] -eq '1'; Route = $p[6] }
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
            Overlays = [int]$h['overlays']; FpRemote = [int]$h['fpRemote']; SelfHeadHidden = $h['selfHeadHidden'] -eq 'True'
            Voice = @(Get-Voice $h['voice'])
            Boss = $(if ($h['boss'] -match '^\(([-\d.]+),([-\d.]+),([-\d.]+)\)~(\w+)~([-\d.]+)$') {
                         [pscustomobject]@{ Pos = [double[]]@([double]$Matches[1], [double]$Matches[2], [double]$Matches[3])
                                            State = $Matches[4]; Suspicion = [double]$Matches[5] } } else { $null })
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
Check 'Exactly one active camera per window' (($badCamH + $badCamC) -eq 0) "status lines with cameras != 1: host $badCamH, client $badCamC (viewmodel overlays not counted)"

# P7.3b: each window hides its own head + shows its own viewmodel arms, never anyone else's.
$allStatus = @($hs + $cs + $os | Where-Object { $_.Players -gt 1 })
$fpLeaks = @($allStatus | Where-Object { $_.FpRemote -gt 0 }).Count
$tooManyOverlays = @($allStatus | Where-Object { $_.Overlays -gt 1 }).Count
$ownHeadHidden = @($allStatus | Where-Object { $_.SelfHeadHidden }).Count
Check 'P7.3b First-person body only on your own screen' ($fpLeaks -eq 0 -and $tooManyOverlays -eq 0 -and $ownHeadHidden -gt 0) "lines where a remote player's head is hidden / has arms: $fpLeaks; lines with >1 viewmodel camera: $tooManyOverlays; lines with own head hidden: $ownHeadHidden of $($allStatus.Count)"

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
Check 'P1.4 Client gets the nap toast (+13 = 10 x1.25, smaller team)' (Test-Event $clientLog 'toast Power_Nap \+13') 'toast event in client log'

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

# ---- Phase 3: a full Slack Off shift with 3 players (observer joins late)
$logs3 = @{ host = $hostLog; client = $clientLog; observer = $observerLog }
$shiftAll = $true; $resultsAll = $true
foreach ($k in $logs3.Keys) {
    if (-not (Test-Event $logs3[$k] 'phase Shift')) { $shiftAll = $false }
    if (-not (Test-Event $logs3[$k] 'phase Results')) { $resultsAll = $false }
}
Check 'P3.1 Shift runs 09:00 -> 17:00 for all 3' ($shiftAll -and $resultsAll) 'Shift and Results phases seen by host, client and observer'

$noon = @{}
foreach ($k in $logs3.Keys) {
    $m = Select-String -Path $logs3[$k] -Pattern 'EVENT t=[\d.]+ hour 12:00 utc=(\d+)' | Select-Object -First 1
    if ($m) { $noon[$k] = [double]$m.Matches[0].Groups[1].Value }
}
$spread = -1
if ($noon.Count -eq 3) { $spread = ($noon.Values | Measure-Object -Maximum).Maximum - ($noon.Values | Measure-Object -Minimum).Minimum }
Check 'P3.1 Clocks agree (12:00 within 1.5 s on all 3)' ($noon.Count -eq 3 -and $spread -ge 0 -and $spread -lt 1500) ('12:00 reached within {0:F0} ms across {1} instances' -f $spread, $noon.Count)

function Last-Teams([string]$log) {
    $line = Get-Content $log | Where-Object { $_ -like '`[AutoPilot`] STATUS*' -and $_ -match 'players=3' -and $_ -match 'teams=\[([^\]]*)\]' } | Select-Object -Last 1
    if ($line -and $line -match 'teams=\[([^\]]*)\]') { return $Matches[1] }
    return ''
}
$tH = Last-Teams $hostLog; $tC = Last-Teams $clientLog; $tO = Last-Teams $observerLog
$split = (@($tH -split ',' | Where-Object { $_ -like '*:Accounts' }).Count -eq 2) -and (@($tH -split ',' | Where-Object { $_ -like '*:Marketing' }).Count -eq 1)
Check 'P3.2 Teams 2 v 1, identical on all 3' ($tH -ne '' -and $tH -eq $tC -and $tH -eq $tO -and $split) "host [$tH] client [$tC] observer [$tO]"

$hostLines = Get-Content $hostLog
$shiftLine = ($hostLines | Select-String -SimpleMatch '[Match] Shift #1 starting' | Select-Object -First 1).LineNumber
$lateLine = ($hostLines | Select-String -Pattern '\[Teams\] Client 2 ' | Select-Object -First 1).LineNumber
$observerList = [bool](Select-String -Path $observerLog -SimpleMatch '[Lists] My team')
Check 'P3.2 Late joiner gets a team and a Slacker List' ($shiftLine -and $lateLine -and ($lateLine -gt $shiftLine) -and $observerList) "observer assigned on host line $lateLine (shift started line $shiftLine); list received: $observerList"

function My-Team([string]$teams, [int]$id) { if ($teams -match "(?:^|,)${id}:(\w+)") { $Matches[1] } else { '?' } }
$ownOnly = $true; $detail = @()
foreach ($pair in @(@($hostLog, 0), @($clientLog, 1), @($observerLog, 2))) {
    $mine = My-Team $tH $pair[1]
    $got = @(Select-String -Path $pair[0] -Pattern '\[Lists\] My team \((\w+)\)' | ForEach-Object { $_.Matches[0].Groups[1].Value } | Sort-Object -Unique)
    if ($got.Count -ne 1 -or $got[0] -ne $mine) { $ownOnly = $false }
    $detail += "$(Split-Path $pair[0] -Leaf): team $mine got [$($got -join ',')]"
}
Check 'P3.4 Each player only receives their own team list' $ownOnly ($detail -join '; ')

$fishScore = [bool](Select-String -Path $hostLog -SimpleMatch '[Score] Accounts +15')
$napScore = [bool](Select-String -Path $hostLog -SimpleMatch '[Score] Marketing +13')
Check 'P3.3 Fish +15 Accounts, nap +13 Marketing (x1.25 smaller team)' ($fishScore -and $napScore) "fish +15: $fishScore, nap +13: $napScore"

$res = @{}
foreach ($k in $logs3.Keys) {
    $m = Select-String -Path $logs3[$k] -Pattern 'EVENT t=[\d.]+ results (.*)$' | Select-Object -First 1
    if ($m) { $res[$k] = $m.Matches[0].Groups[1].Value.Trim() }
}
$same = ($res.Count -eq 3) -and (@($res.Values | Sort-Object -Unique).Count -eq 1)
Check 'P3.5 Same results for all 3' ($same -and $res['host'] -eq 'A=15 M=13 winner=Accounts') "host [$($res['host'])] client [$($res['client'])] observer [$($res['observer'])]"

# ---- Phase 4: the Boss over the network
function Get-BossTravel($status) {
    $pts = @($status | Where-Object { $_.Boss -ne $null } | ForEach-Object { , $_.Boss.Pos })
    if ($pts.Count -lt 2) { return 0 }
    $max = 0
    foreach ($p in $pts) {
        $dx = $p[0] - $pts[0][0]; $dz = $p[2] - $pts[0][2]
        $d = [math]::Sqrt($dx * $dx + $dz * $dz)
        if ($d -gt $max) { $max = $d }
    }
    return $max
}
$bossTravel = @{ host = Get-BossTravel $hs; client = Get-BossTravel $cs; observer = Get-BossTravel $os }
$bossPatrols = @($hs + $cs + $os | Where-Object { $_.Boss -ne $null -and $_.Boss.State -eq 'Patrol' }).Count
$allSawHimMove = ($bossTravel.Values | Where-Object { $_ -lt 5 }).Count -eq 0
Check 'P4.1 Boss patrols, seen moving by all 3' ($allSawHimMove -and $bossPatrols -gt 0) ('travel host {0:F1} m, client {1:F1} m, observer {2:F1} m; {3} Patrol lines' -f $bossTravel['host'], $bossTravel['client'], $bossTravel['observer'], $bossPatrols)

function Get-HourBoss([string]$log) {
    $map = @{}
    Select-String -Path $log -Pattern 'EVENT t=[\d.]+ hour (\d\d):00 .*boss=\(([-\d.]+),([-\d.]+),([-\d.]+)\)' | ForEach-Object {
        $g = $_.Matches[0].Groups
        # First event per hour only (a kicked window can re-fire hour events while disconnecting).
        if (-not $map.ContainsKey($g[1].Value)) { $map[$g[1].Value] = [double[]]@([double]$g[2].Value, [double]$g[3].Value, [double]$g[4].Value) }
    }
    return $map
}
$hb = Get-HourBoss $hostLog
$worst = 0; $compared = 0
foreach ($other in @((Get-HourBoss $clientLog), (Get-HourBoss $observerLog))) {
    foreach ($hour in $hb.Keys) {
        if (-not $other.ContainsKey($hour) -or $hour -eq '09') { continue }
        $d = Get-Distance $hb[$hour] $other[$hour]
        $compared++
        if ($d -gt $worst) { $worst = $d }
    }
}
Check 'P4.1 Boss in the same place on all 3 (each hour)' ($compared -ge 6 -and $worst -lt 2.0) ('{0} comparisons, worst {1:F2} m apart' -f $compared, $worst)

$tipped = [bool](Select-String -Path $hostLog -SimpleMatch '[Boss] Accounts snitched on client')
$heardTip = @($hostLog, $clientLog, $observerLog | Where-Object { Select-String -Path $_ -Pattern 'EVENT t=[\d.]+ announce Someone_from_Accounts_snitched' -Quiet }).Count
Check 'P4.5 Snitch: a true tip sends the Boss, all 3 hear it' ($tipped -and $heardTip -eq 3) "host tip-off: $tipped, windows that heard it: $heardTip/3"

$sawCatch = @($hostLog, $clientLog, $observerLog | Where-Object { Select-String -Path $_ -Pattern 'EVENT t=[\d.]+ caught Observer_Bot' -Quiet }).Count
$catches = @(Select-String -Path $hostLog -SimpleMatch '[Boss] Caught').Count
Check 'P4.3 "SEE ME IN MY OFFICE" reaches every client' ($sawCatch -eq 3) "windows that saw the observer caught: $sawCatch/3"
Check 'P4 Passive Boss caught nobody else' ($catches -eq 1) "$catches catch(es) on the host (1 = the debug catch)"

# ---- Phase 5: proximity voice (the client talks with a test tone for 4 s while carrying the pizza)
function Get-VoiceFrom($status, [string]$speaker) {
    # Last stats for that speaker, plus the gain on lines where new packets were arriving (= while they talked).
    $last = $null; $prev = 0; $gains = @()
    foreach ($s in $status) {
        foreach ($v in $s.Voice) {
            if ($v.Id -ne $speaker) { continue }
            if ($v.Packets -gt $prev) { $gains += $v.Gain }
            $prev = $v.Packets; $last = $v
        }
    }
    $avg = if ($gains.Count -gt 0) { ($gains | Measure-Object -Average).Average } else { -1 }
    [pscustomobject]@{ Last = $last; AvgGain = $avg }
}
$clientId = '1'
$hv = Get-VoiceFrom $hs $clientId
$ov = Get-VoiceFrom $os $clientId
$hPackets = if ($hv.Last) { $hv.Last.Packets } else { 0 }
$oPackets = if ($ov.Last) { $ov.Last.Packets } else { 0 }
$heardBy = @($hostLog, $observerLog | Where-Object { Select-String -Path $_ -Pattern "EVENT t=[\d.]+ voice-heard client $clientId" -Quiet }).Count
Check 'P5.1 Voice relayed: host and observer hear the client' ($hPackets -ge 100 -and $oPackets -ge 100 -and $heardBy -eq 2) "host $hPackets packets, observer $oPackets packets (4 s at ~50/s)"
$hGaps = if ($hv.Last) { $hv.Last.Gaps } else { -1 }
$oGaps = if ($ov.Last) { $ov.Last.Gaps } else { -1 }
$hLost = if ($hv.Last) { $hv.Last.Lost } else { -1 }
# 3 game windows on one PC: a listener's own frame hitch can starve its audio once; the cushion then grows.
Check 'P5.2 No audible gaps (at most 1 per listener in 4 s)' ($hGaps -ge 0 -and $hGaps -le 1 -and $oGaps -ge 0 -and $oGaps -le 1) "dropouts: host $hGaps, observer $oGaps (lost packets on host: $hLost)"
Check 'P5.2 Quieter further away (host next to the talker, observer across the office)' ($hv.AvgGain -gt 0.6 -and $ov.AvgGain -ge 0 -and $hv.AvgGain -gt $ov.AvgGain + 0.3) ('gain while talking: host {0:F2}, observer {1:F2}' -f $hv.AvgGain, $ov.AvgGain)

# ---- Phase 6: drawn faces (each bot draws one; the observer joins late) and the host kick
$myFace = @{}
foreach ($k in @('host', 'client', 'observer')) {
    $m = Select-String -Path $logs3[$k] -Pattern 'EVENT t=[\d.]+ my-face hash=(\d+)' | Select-Object -First 1
    if ($m) { $myFace[$k] = $m.Matches[0].Groups[1].Value }
}
$expectedFaces = (@($myFace.Values) | Sort-Object) -join ','
$fullSets = @{}
foreach ($k in @('host', 'client', 'observer')) {
    # The first status line where this window has 3 faces (before anyone leaves).
    foreach ($line in (Select-String -Path $logs3[$k] -Pattern 'STATUS .* faces=\[([^\]]*)\]')) {
        $set = $line.Matches[0].Groups[1].Value
        if (@($set.Split(';') | Where-Object { $_ }).Count -eq 3) { $fullSets[$k] = $set; break }
    }
}
$hashesOk = $true
foreach ($set in $fullSets.Values) {
    $h = (@($set.Split(';') | ForEach-Object { $_.Split(':')[1] }) | Sort-Object) -join ','
    if ($h -ne $expectedFaces) { $hashesOk = $false }
}
$sameEverywhere = ($fullSets.Count -eq 3) -and (@($fullSets.Values | Sort-Object -Unique).Count -eq 1)
Check 'P6.2 Everyone sees all 3 drawn faces, byte-identical (incl. late joiner)' ($myFace.Count -eq 3 -and $sameEverywhere -and $hashesOk) "host [$($fullSets['host'])] client [$($fullSets['client'])] observer [$($fullSets['observer'])]"

$kicked = [bool](Select-String -Path $hostLog -Pattern 'EVENT t=[\d.]+ kick client \d+ ok=True')
$observerOut = [bool](Select-String -Path $observerLog -Pattern 'EVENT t=[\d.]+ disconnected')
$hostDown = [bool](Select-String -Path $hostLog -Pattern 'EVENT t=[\d.]+ player-left now 1')
Check 'P6.3 Host kicks a player' ($kicked -and $observerOut -and $hostDown) "host kicked: $kicked, observer disconnected: $observerOut, host down to 1 player: $hostDown"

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
