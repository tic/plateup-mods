<#
.SYNOPSIS
  Phase 0: the first, supervised launch of PlateUp! with the test harness. One command, about 5 minutes of game time.
  It measures the unknowns from plateup/docs/TEST_HARNESS_PROPOSAL.md and writes summary.md with a verdict for each:

    E1  Direct launch of PlateUp.exe (Steam running), -w/-h windowed size, boot time, loopback command channel
    E3  Game keeps updating and screenshots work when the window is unfocused / minimized
    E4  HQ runs with only scripted players (no real player, no profile)
    E5  A "local" scripted player walks from ECS input; a "dummy" can only be teleported
    +   Extra: seeded run start, game speed x4, start/end day (informational)

  Optional separate mode -NoSteamTest (E2): run with Steam closed and record what the game does.

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File plateup\mods\TestHarness\runner\phase0.ps1
#>
param(
    [switch]$NoSteamTest,
    [switch]$Build,
    [int]$Port = 47811,
    # Queue behind another run for up to this long (exit code 3 after); -NoWait fails at once. README "Concurrent runs".
    [int]$WaitMinutes = 30,
    [switch]$NoWait
)

$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'HarnessRunner.psm1') -Force -DisableNameChecking

$config = Get-HarnessConfig
$dir = New-ResultDir ($(if ($NoSteamTest) { 'phase0-nosteam' } else { 'phase0' }))
$verdicts = [ordered]@{}
$notes = New-Object System.Collections.Generic.List[string]
function Set-Verdict([string]$Id, [string]$Verdict, [string]$Evidence) {
    $script:verdicts[$Id] = [pscustomobject]@{ verdict = $Verdict; evidence = $Evidence }
    Write-Note $script:dir "$Id -> $Verdict : $Evidence"
}
function Note([string]$Text) { $script:notes.Add($Text); Write-Note $script:dir $Text }

$game = $null
$conn = $null
$backup = $null

# Frames advanced over a few seconds, from the heartbeat file (written by the game's main thread only).
function Measure-Frames([int]$Seconds) {
    $a = Read-Heartbeat $script:game
    Start-Sleep -Seconds $Seconds
    $b = Read-Heartbeat $script:game
    if ($null -eq $a -or $null -eq $b) { return [pscustomobject]@{ frames = -1; focused = $null; fps = 0 } }
    $frames = [int]$b.frame - [int]$a.frame
    [pscustomobject]@{ frames = $frames; fps = [math]::Round($frames / $Seconds, 1); focused = $b.focused }
}

function Shot([string]$Name) {
    $r = Invoke-Harness $script:conn @{ cmd = 'screenshot'; file = $Name; method = 'both' } 20
    Save-Json $script:dir "shot-$Name" $r
    return $r
}

function Describe-Shot($r) {
    if (-not $r.ok) { return "no answer ($($r.error))" }
    $d = $r.data
    $parts = @()
    foreach ($k in 'screen', 'camera', 'direct') {
        $p = $d.PSObject.Properties[$k]
        if ($p) {
            $v = $p.Value
            if ($v.ok) { $parts += ("{0}: {1}" -f $k, $(if ($v.blank) { 'BLANK' } else { "ok (luma sd $($v.sdLuma))" })) }
            else { $parts += "${k}: failed ($($v.error))" }
        }
    }
    if ($d.PSObject.Properties['endOfFrame'] -and -not $d.endOfFrame) { $parts += 'end-of-frame never came' }
    return ($parts -join '; ')
}

function Shot-Usable($r) {
    if (-not $r.ok) { return $false }
    foreach ($k in 'screen', 'camera', 'direct') {
        $p = $r.data.PSObject.Properties[$k]
        if ($p -and $p.Value.ok -and -not $p.Value.blank) { return $true }
    }
    return $false
}

$foreignGame = $false
$lock = Enter-HarnessLock -Label 'phase0.ps1' -Dir $dir -WaitMinutes $WaitMinutes -NoWait:$NoWait
if ($null -eq $lock) { exit 3 }
try {
    if (-not (Wait-NoForeignGame -Dir $dir -WaitMinutes $WaitMinutes -NoWait:$NoWait)) { $foreignGame = $true; throw 'A PlateUp process this runner did not start is still running' }
    if (Restore-PendingSaves) { Note 'Restored saves from an interrupted earlier run first.' }
    if ($NoSteamTest) {
        if (Test-SteamRunning) { throw 'For -NoSteamTest, exit Steam completely first (Steam menu > Exit), then rerun.' }
        Assert-ReadyToLaunch -AllowNoSteam
    } else {
        Assert-ReadyToLaunch
    }
    Initialize-ModSet $config $dir
    Install-Mods $config @('TestHarness') -Build:$Build -Dir $dir
    $backup = Backup-Saves $dir
    Note "Saves backed up to $backup"

    # ---- E1 / E2: launch ----------------------------------------------------------------------------------------
    $game = Start-PlateUp $config $dir $Port
    Note "Launched PlateUp.exe directly (pid $($game.Process.Id)). Please don't click the game window."
    $ready = Wait-HarnessReady $game ($(if ($NoSteamTest) { 90 } else { 180 }))

    if ($NoSteamTest) {
        Start-Sleep -Seconds 5
        $exited = $game.Process.HasExited
        $log = if (Test-Path (Join-Path $dir 'player.log')) { Get-Content (Join-Path $dir 'player.log') } else { @() }
        $steamLines = @($log | Where-Object { $_ -match 'Steam|PLAT' } | Select-Object -First 15)
        $state = if ($exited) { "the game exited by itself (code $($game.Process.ExitCode))" }
                 elseif ($ready.Ok) { "the game reached its main menu without Steam after $($ready.Seconds) s" }
                 else { 'the game is still running but never reached the main menu (likely waiting for the platform)' }
        Set-Verdict 'E2' 'MEASURED' $state
        Note ('Steam/platform log lines: ' + ($steamLines -join ' | '))
        throw [System.OperationCanceledException]::new('no-steam test done')
    }

    if (-not $ready.Ok) {
        Set-Verdict 'E1' 'REFUTED' "harness never became ready: $($ready.Error) (see player.log)"
        throw 'Stopping: the game did not reach a usable state.'
    }
    $conn = Connect-Harness $Port $dir
    $status = Invoke-Harness $conn @{ cmd = 'status' } 10
    Save-Json $dir 'status-boot' $status
    $rib = (Select-String -Path (Join-Path $dir 'player.log') -Pattern 'runInBackground was (\w+)' | Select-Object -First 1)
    $ribText = if ($rib) { $rib.Matches[0].Groups[1].Value } else { 'unknown' }
    $screen = $status.data.screen
    Set-Verdict 'E1' $(if ($screen -eq '1280x720') { 'CONFIRMED' } else { 'PARTIAL' }) ("direct launch works; boot to main menu {0} s; window {1} (asked for 1280x720 windowed); command channel answered; game's own runInBackground was {2}" -f $ready.Seconds, $screen, $ribText)

    # ---- E3: focus / minimized ----------------------------------------------------------------------------------
    Start-Sleep -Seconds 2
    $win = Get-GameWindowInfo $game
    $base = Measure-Frames 3
    $shotFocused = Shot 'e3-1-as-launched'
    Note ("As launched: foreground={0}, {1} fps, focused={2}; screenshot {3}" -f $win.Foreground, $base.fps, $base.focused, (Describe-Shot $shotFocused))

    [void](Set-GameWindow $game 'minimize'); Start-Sleep -Milliseconds 500
    [void](Set-GameWindow $game 'restore-unfocused'); Start-Sleep -Seconds 1
    $win2 = Get-GameWindowInfo $game
    $unf = Measure-Frames 3
    $shotUnfocused = Shot 'e3-2-unfocused'
    Note ("Visible, unfocused: foreground={0}, {1} fps, focused={2}; screenshot {3}" -f $win2.Foreground, $unf.fps, $unf.focused, (Describe-Shot $shotUnfocused))

    [void](Set-GameWindow $game 'minimize'); Start-Sleep -Seconds 1
    $win3 = Get-GameWindowInfo $game
    $min = Measure-Frames 3
    $shotMin = Shot 'e3-3-minimized'
    Note ("Minimized: iconic={0}, {1} fps; screenshot {2}" -f $win3.Minimized, $min.fps, (Describe-Shot $shotMin))
    [void](Set-GameWindow $game 'restore-unfocused'); Start-Sleep -Seconds 1

    $unfOk = ($unf.frames -gt 10) -and ($unf.focused -eq $false)
    $minRuns = $min.frames -gt 10
    $e3 = if ($unfOk -and (Shot-Usable $shotUnfocused) -and $minRuns) { 'CONFIRMED' }
          elseif ($unfOk -and (Shot-Usable $shotUnfocused)) { 'PARTIAL' }
          elseif ($unf.focused -ne $false) { 'INCONCLUSIVE' }
          else { 'REFUTED' }
    Set-Verdict 'E3' $e3 ("unfocused: {0} fps, screenshot {1}. minimized: {2} fps, screenshot {3}. (CONFIRMED needs both states to keep running and the unfocused screenshot to be usable; INCONCLUSIVE = the window kept focus, so the unfocused state wasn't reached)" -f $unf.fps, (Describe-Shot $shotUnfocused), $min.fps, (Describe-Shot $shotMin))

    # ---- E4: HQ with scripted players only ------------------------------------------------------------------------
    $r = Invoke-Harness $conn @{ cmd = 'new_game' } 30
    $r2 = Invoke-Harness $conn @{ cmd = 'wait_scene'; scene = 'Franchise' } 90
    $p1 = Invoke-Harness $conn @{ cmd = 'add_player'; kind = 'dummy' } 20
    $p2 = Invoke-Harness $conn @{ cmd = 'add_player'; kind = 'local' } 20
    $settle = Invoke-Harness $conn @{ cmd = 'wait_seconds'; seconds = 5 } 20
    $hq = Invoke-Harness $conn @{ cmd = 'status' } 10
    $players = Invoke-Harness $conn @{ cmd = 'dump'; what = 'players' } 10
    Save-Json $dir 'e4-status' $hq
    Save-Json $dir 'e4-players' $players
    $shotHq = Shot 'e4-hq'
    $count = if ($players.ok) { @($players.data.players).Count } else { 0 }
    $errs = if ($hq.ok) { [int]$hq.data.errorsSinceMark } else { -1 }
    $e4ok = $r.ok -and $r2.ok -and $p1.ok -and $p2.ok -and ($count -eq 2) -and ($errs -eq 0)
    Set-Verdict 'E4' $(if ($e4ok) { 'CONFIRMED' } else { 'REFUTED' }) ("new_game {0}, HQ reached {1}, players present {2}/2, errors logged since new_game {3}, still 2 after 5 s: {4}; screenshot {5}" -f $r.ok, $r2.ok, $count, $errs, ($count -eq 2), (Describe-Shot $shotHq))

    # ---- E5: walking vs teleport --------------------------------------------------------------------------------
    $walkLocal = Invoke-Harness $conn @{ cmd = 'move'; player = 1; dir = @(1, 0); seconds = 1.5 } 15
    if ($walkLocal.ok -and [double]$walkLocal.data.moved -lt 0.3) {
        $walkLocal = Invoke-Harness $conn @{ cmd = 'move'; player = 1; dir = @(-1, 0); seconds = 1.5 } 15
    }
    if ($walkLocal.ok -and [double]$walkLocal.data.moved -lt 0.3) {
        $walkLocal = Invoke-Harness $conn @{ cmd = 'move'; player = 1; dir = @(0, 1); seconds = 1.5 } 15
    }
    $walkDummy = Invoke-Harness $conn @{ cmd = 'move'; player = 0; dir = @(1, 0); seconds = 1.5 } 15
    $before = Invoke-Harness $conn @{ cmd = 'dump'; what = 'players' } 10
    $dummyPos = ($before.data.players | Where-Object { $_.scripted -eq 0 }).pos
    $tp = Invoke-Harness $conn @{ cmd = 'teleport'; player = 0; pos = @(([double]$dummyPos.x + 1), [double]$dummyPos.z) } 10
    $settle2 = Invoke-Harness $conn @{ cmd = 'wait_seconds'; seconds = 1 } 10
    $after = Invoke-Harness $conn @{ cmd = 'dump'; what = 'players' } 10
    $dummyAfter = ($after.data.players | Where-Object { $_.scripted -eq 0 }).pos
    $tpMoved = if ($dummyPos -and $dummyAfter) { [math]::Round((Get-Distance2D $dummyPos $dummyAfter), 2) } else { -1 }
    $localMoved = if ($walkLocal.ok) { [double]$walkLocal.data.moved } else { -1 }
    $dummyMoved = if ($walkDummy.ok) { [double]$walkDummy.data.moved } else { -1 }
    Save-Json $dir 'e5-walk-local' $walkLocal
    Save-Json $dir 'e5-walk-dummy' $walkDummy
    $shotWalk = Shot 'e5-after-moves'
    $e5 = if ($localMoved -ge 0.3) { 'CONFIRMED' } else { 'REFUTED' }
    Set-Verdict 'E5' $e5 ("local player walked {0} tiles in 1.5 s; dummy walked {1} (expected ~0: remote view); dummy teleport moved it {2} (expected ~1)" -f $localMoved, $dummyMoved, $tpMoved)

    # ---- Extra: run flow (informational) --------------------------------------------------------------------------
    $run = Invoke-Harness $conn @{ cmd = 'start_run'; seed = 'harness1' } 90
    Save-Json $dir 'x-start-run' $run
    if ($run.ok) {
        Note ("start_run: Kitchen reached, dish {0}, save slot note: {1}" -f $run.data.dish, $(if ($run.data.PSObject.Properties['saveSlot']) { $run.data.saveSlot } else { 'selected slot used' }))
        $null = Invoke-Harness $conn @{ cmd = 'wait_seconds'; seconds = 3 } 10
        $null = Shot 'x-restaurant-setup'
        $speed = Invoke-Harness $conn @{ cmd = 'time'; speed = 4 } 10
        $w = Invoke-Harness $conn @{ cmd = 'wait_seconds'; seconds = 5 } 15
        if ($w.ok) { Note ("game speed x4: {0} game s in {1} real s" -f $w.data.gameSeconds, $w.data.realSeconds) }
        $null = Invoke-Harness $conn @{ cmd = 'time'; speed = 1 } 10
        $day = Invoke-Harness $conn @{ cmd = 'start_day' } 20
        Save-Json $dir 'x-start-day' $day
        if ($day.ok) {
            Note 'start_day: day started'
            $null = Invoke-Harness $conn @{ cmd = 'wait_seconds'; seconds = 3 } 10
            $null = Shot 'x-day-1'
            $end = Invoke-Harness $conn @{ cmd = 'end_day' } 30
            Note ("end_day: {0}" -f $(if ($end.ok) { 'night reached' } else { $end.error }))
        } else {
            Note "start_day did not start the day: $($day.error) (expected if parcels are unopened; see json/x-start-day.json startDayWarnings)"
        }
    } else {
        Note "start_run failed: $($run.error) (see json/x-start-run.json)"
    }
    $final = Invoke-Harness $conn @{ cmd = 'status' } 10
    Save-Json $dir 'status-final' $final
}
catch [System.OperationCanceledException] {
    # Normal end of the -NoSteamTest mode.
}
catch {
    Note "ERROR: $($_.Exception.Message)"
}
finally {
    $gameGone = $true
    try { $gameGone = [bool](Stop-PlateUp $game $conn) } catch { $gameGone = $false; Note "Stopping the game failed: $($_.Exception.Message)" }
    if ($null -eq $game) { $gameGone = $true }
    if ($backup) {
        if (-not $gameGone -or -not (Restore-SavesWithRetry $backup $dir)) {
            Note "!!! SAVE RESTORE FAILED. Backup: $backup (results\.restore-pending kept; the next run restores it first)."
        }
    }
    if (-not $foreignGame) { try { Reset-ModSet $config $dir } catch { Note "Mods cleanup failed: $($_.Exception.Message)" } }
    Exit-HarnessLock $lock
}
if ($foreignGame) { exit 4 }

# ---- summary ---------------------------------------------------------------------------------------------------------
$logProblems = Get-LogProblems (Join-Path $dir 'player.log')
$md = New-Object System.Text.StringBuilder
[void]$md.AppendLine('# Phase 0 results')
[void]$md.AppendLine('')
[void]$md.AppendLine("Folder: $dir")
[void]$md.AppendLine('')
[void]$md.AppendLine('| Item | Verdict | Evidence |')
[void]$md.AppendLine('|---|---|---|')
foreach ($k in $verdicts.Keys) { [void]$md.AppendLine("| $k | $($verdicts[$k].verdict) | $($verdicts[$k].evidence -replace '\|', '/') |") }
[void]$md.AppendLine('')
[void]$md.AppendLine('## Notes')
foreach ($n in $notes) { [void]$md.AppendLine("- $n") }
[void]$md.AppendLine('')
[void]$md.AppendLine("## Unexpected exceptions in player.log ($($logProblems.Count))")
foreach ($l in ($logProblems | Select-Object -First 30)) { [void]$md.AppendLine("- ``$l``") }
[void]$md.AppendLine('')
[void]$md.AppendLine('## For the human')
[void]$md.AppendLine('- Open `screenshots\` and check the images look like the game (HQ with two chefs; the restaurant if start_run worked).')
[void]$md.AppendLine('- Did a Windows Firewall prompt appear at launch? (Not expected: the harness listens on 127.0.0.1 only.)')
[void]$md.AppendLine('- Did anything appear on screen that the summary does not mention (error popup, stuck menu)?')
$md.ToString() | Set-Content -Path (Join-Path $dir 'summary.md') -Encoding UTF8
$verdicts | ConvertTo-Json -Depth 5 | Set-Content -Path (Join-Path $dir 'summary.json') -Encoding UTF8
Write-Host ''
Write-Host $md.ToString()
