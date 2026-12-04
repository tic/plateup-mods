<#
.SYNOPSIS
  Runs PlateUp! test scenarios unattended: back up saves, deploy mods, start the game with the harness, run each
  scenario's steps, collect logs/screenshots/JSON, quit, restore saves. Exit code 0 = every scenario passed.

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File plateup\mods\MechChef\runner\run.ps1 -Scenario plateup\mods\MechChef\scenarios\smoke.json

.EXAMPLE
  ...\run.ps1 -Scenario ...\scenarios\rr-milestone-b.json -Build
#>
param(
    # One or more scenario files. They run in order in one game process (each should start with new_game).
    # With -Validate and no -Scenario: every file in scenarios\.
    [string[]]$Scenario = @(),
    # Only validate the scenarios offline (JSON, commands, args, references, prefs, call hooks); never launches the
    # game. Exit code 0 when there are no errors, 2 otherwise. Validation also runs before every launch.
    [switch]$Validate,
    # Keep going after a failed step or check: only steps that depend on it ("$save" references, "requires") are
    # skipped. Same as "keepGoing": true in a scenario. See docs\DEVELOPMENT.md, "Keep-going mode".
    [switch]$KeepGoing,
    # Rebuild the deployed mods (their build.sh, in Docker) before deploying. Default: deploy the DLLs already in bin/.
    [switch]$Build,
    # Extra mods to deploy beyond the scenarios' own "mods" lists.
    [string[]]$Mods = @(),
    # Leave the MechChef mod in <game>/Mods afterwards (it is inert without -harness anyway).
    [switch]$KeepHarness,
    [int]$Port = 47811,
    [int]$BootTimeoutSec = 180,
    # Hard limit for the whole run; the game is killed after it.
    [int]$TimeoutSec = 900,
    # Start the game without muting it.
    [switch]$Sound,
    # Another run holds the machine-wide run lock: wait up to this long (exit code 3 when it runs out). See README,
    # "Concurrent runs".
    [int]$WaitMinutes = 30,
    # Fail at once (exit code 3) instead of queueing behind another run.
    [switch]$NoWait,
    # Don't draw the in-game progress overlay (scenario, step, PASS/FAIL tally). Screenshots never include it unless
    # the step has "overlay": true (or the scenario "screenshotOverlay": true).
    [switch]$NoOverlay
)

$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'HarnessRunner.psm1') -Force -DisableNameChecking
Import-Module (Join-Path $PSScriptRoot 'ScenarioValidation.psm1') -Force -DisableNameChecking

# With powershell -File, "-Scenario a.json,b.json" arrives as one string; split it.
$Scenario = @($Scenario | ForEach-Object { $_ -split ',' } | Where-Object { $_ })
$Mods = @($Mods | ForEach-Object { $_ -split ',' } | Where-Object { $_ })
if ($Scenario.Count -eq 0) {
    if (-not $Validate) { Write-Host 'run.ps1: -Scenario is required (or pass -Validate alone to check every scenario)'; exit 2 }
    $Scenario = @(Get-ChildItem (Join-Path (Split-Path -Parent $PSScriptRoot) 'scenarios') -Filter *.json | ForEach-Object { $_.FullName })
}
foreach ($s in $Scenario) { if (-not (Test-Path $s)) { Write-Host "run.ps1: no scenario file $s"; exit 2 } }

# Offline validation, before the lock and before anything touches the machine. Every problem is reported at once.
# With -Validate each file is checked against its own "mods" (+ -Mods); a launch checks the whole run's mod set.
$paths = @($Scenario | ForEach-Object { (Resolve-Path $_).Path })
if ($Validate) {
    $errors = 0
    foreach ($p in $paths) {
        $own = @('MechChef') + $Mods
        try { $j = Get-Content $p -Raw | ConvertFrom-Json; if ($j.PSObject.Properties['mods']) { $own += @($j.mods) } } catch { }
        $errors += Test-Scenarios @($p) $own -Quiet
    }
    Write-Host ("Validated {0} scenario file(s): {1}" -f $paths.Count, $(if ($errors -eq 0) { 'no errors' } else { "$errors error(s)" }))
    if ($errors -gt 0) { exit 2 } else { exit 0 }
}
$runMods = @('MechChef') + $Mods
foreach ($p in $paths) { try { $j = Get-Content $p -Raw | ConvertFrom-Json; if ($j.PSObject.Properties['mods']) { $runMods += @($j.mods) } } catch { } }
if ((Test-Scenarios $paths $runMods -Quiet) -gt 0) {
    Write-Host 'Scenario validation failed; the game was not launched. Fix every problem above, then run again (run.ps1 -Validate checks without launching).'
    exit 2
}

$config = Get-HarnessConfig
$scenarios = @()
foreach ($s in $Scenario) {
    $path = (Resolve-Path $s).Path
    $scenarios += [pscustomobject]@{ Path = $path; Data = (Get-Content $path -Raw | ConvertFrom-Json) }
}
$name = if ($scenarios.Count -eq 1) { $scenarios[0].Data.name } else { 'batch' }
$dir = New-ResultDir $name
Write-Note $dir "Results: $dir"

$game = $null
$deploy = $null
$restoreFailed = $false
$conn = $null
$backup = $null
$allResults = @()
$exitCode = 1
$foreignGame = $false

# Queue behind any other run. Nothing (deploy, backup, launch) happens before the lock is held.
$lock = Enter-HarnessLock -Label ("run.ps1: " + (($scenarios | ForEach-Object { $_.Data.name }) -join ', ')) -Dir $dir -WaitMinutes $WaitMinutes -NoWait:$NoWait
if ($null -eq $lock) { exit 3 }
$deadline = (Get-Date).AddSeconds($TimeoutSec)

try {
    if (-not (Wait-NoForeignGame -Dir $dir -WaitMinutes $WaitMinutes -NoWait:$NoWait)) { $foreignGame = $true; throw 'A PlateUp process this runner did not start is still running' }
    if (Restore-PendingSaves) { Write-Note $dir 'Restored saves from an interrupted earlier run' }
    Assert-ReadyToLaunch

    $deploy = New-Object System.Collections.Generic.List[string]
    $deploy.Add('MechChef')
    foreach ($m in $Mods) { if (-not $deploy.Contains($m)) { $deploy.Add($m) } }
    foreach ($sc in $scenarios) {
        if ($sc.Data.PSObject.Properties['mods']) { foreach ($m in $sc.Data.mods) { if (-not $deploy.Contains($m)) { $deploy.Add($m) } } }
    }
    # Exactly this run's mod set: everything else in the game's Mods folder is moved aside (and comes back afterwards).
    Initialize-ModSet $config $dir
    Write-Note $dir ("Mod set for this run: " + ($deploy -join ', '))
    Install-Mods $config ($deploy | Where-Object { $_ -ne 'MechChef' }) -Build:$Build -Dir $dir
    Install-Mods $config @('MechChef') -Build:$Build -Dir $dir

    $backup = Backup-Saves $dir
    Write-Note $dir "Saves backed up to $backup"

    $extra = if ($Sound) { @('-harness-mute', '0') } else { @() }
    $game = Start-PlateUp $config $dir $Port $extra
    Write-Note $dir "Started PlateUp (pid $($game.Process.Id)); waiting for the harness..."
    $ready = Wait-HarnessReady $game $BootTimeoutSec
    if (-not $ready.Ok) { throw "Harness not ready: $($ready.Error)" }
    Write-Note $dir "Harness ready after $($ready.Seconds) s"
    $conn = Connect-Harness $Port $dir

    foreach ($sc in $scenarios) {
        if ((Get-Date) -gt $deadline) { throw "Run timeout ($TimeoutSec s)" }
        Write-Note $dir "=== Scenario $($sc.Data.name) ($($sc.Path))"
        $sub = Join-Path $dir ($sc.Data.name -replace '[^A-Za-z0-9_.-]', '_')
        New-Item -ItemType Directory -Force -Path (Join-Path $sub 'json') | Out-Null
        $conn.ResultDir = $sub
        # Scenario-level KitchenLib preferences, set before any step (they're read when the run starts).
        if ($sc.Data.PSObject.Properties['prefs']) {
            foreach ($mod in $sc.Data.prefs.PSObject.Properties) {
                foreach ($kv in $mod.Value.PSObject.Properties) {
                    $r = Invoke-Harness $conn @{ cmd = 'set_pref'; mod = $mod.Name; key = $kv.Name; value = $kv.Value } 10
                    if (-not $r.ok) { throw "set_pref $($mod.Name).$($kv.Name) failed: $($r.error)" }
                    Write-Note $dir "pref $($mod.Name).$($kv.Name) = $($kv.Value)"
                }
            }
        }
        $kg = $KeepGoing -or ($sc.Data.PSObject.Properties['keepGoing'] -and [bool]$sc.Data.keepGoing)
        if ($kg) { Write-Note $dir 'Keep-going mode: failed steps do not stop the scenario' }
        $steps = Invoke-Scenario $conn $sc.Data $sub -KeepGoing:$kg -Deadline $deadline -Index ([array]::IndexOf($scenarios, $sc) + 1) -Count $scenarios.Count -NoOverlay:$NoOverlay
        $allow = if ($sc.Data.PSObject.Properties['allowLog']) { [string[]]$sc.Data.allowLog } else { @() }
        $allResults += [pscustomobject]@{ Scenario = $sc.Data.name; Steps = $steps; Allow = $allow }
        # Game gone, connection lost or run timeout: don't start further scenarios; the finally block still stops the
        # game and restores the saves.
        if (@($steps | Where-Object { $_.fatal }).Count -gt 0) {
            $rest = @($scenarios | Select-Object -Skip ([array]::IndexOf($scenarios, $sc) + 1))
            foreach ($r in $rest) {
                $allResults += [pscustomobject]@{ Scenario = $r.Data.name; Steps = @([pscustomobject]@{ n = 0; name = '(not run)'; cmd = ''; status = 'skipped'; error = 'an earlier scenario ended fatally'; checks = @() }); Allow = @() }
            }
            break
        }
    }
}
catch {
    Write-Note $dir "ERROR: $($_.Exception.Message)"
    $allResults += [pscustomobject]@{ Scenario = '(runner)'; Steps = @([pscustomobject]@{ n = 0; name = 'runner'; cmd = ''; status = 'fail'; error = $_.Exception.Message; checks = @() }); Allow = @() }
}
finally {
    # Every step is guarded so the lock is always released (Ctrl+C and errors included).
    $gameGone = $true
    try { $gameGone = [bool](Stop-PlateUp $game $conn) } catch { $gameGone = $false; Write-Note $dir "Stopping the game failed: $($_.Exception.Message)" }
    if ($null -eq $game) { $gameGone = $true }
    $restoreFailed = $false
    if ($backup) {
        # Only once the launched game and its crash handler are verifiably gone; retried a few times.
        if (-not $gameGone -or -not (Restore-SavesWithRetry $backup $dir)) {
            $restoreFailed = $true
            Write-Note $dir "SAVE RESTORE FAILED. Backup is at $backup; results\.restore-pending is kept and the next run restores it before anything else."
        }
    }
    # Leave the Mods folder alone if someone else's game is running (it may have the DLLs loaded). Otherwise remove
    # everything this run deployed and put back what was moved aside.
    if (-not $foreignGame) {
        try { Reset-ModSet $config $dir -KeepHarness:$KeepHarness } catch { Write-Note $dir "Mods cleanup failed: $($_.Exception.Message)" }
    }
    Exit-HarnessLock $lock
    Write-Note $dir 'Run lock released'
}
if ($foreignGame) { exit 4 }

# Report
$allowAll = @()
foreach ($r in $allResults) { $allowAll += $r.Allow }
$logProblems = Get-LogProblems (Join-Path $dir 'player.log') $allowAll
$failedSteps = @($allResults | ForEach-Object { $_.Steps } | Where-Object { $_.status -eq 'fail' })
# Which mods the game really loaded (its own log). Local mods are listed by folder name, workshop mods by ID. Any
# local mod outside this run's set, or a requested one missing, makes the run invalid.
$loaded = Get-LoadedMods (Join-Path $dir 'player.log')
$localLoaded = @($loaded.mods | Where-Object { $_ -notmatch '^\d+$' })
$wanted = if ($deploy) { @($deploy) } else { @() }
$modProblems = @()
if ($null -ne $loaded.count) {
    foreach ($m in $localLoaded) { if ($wanted -notcontains $m) { $modProblems += "unexpected mod loaded: $m" } }
    foreach ($m in $wanted) { if ($localLoaded -notcontains $m) { $modProblems += "requested mod not loaded: $m" } }
}
$pass = ($failedSteps.Count -eq 0) -and ($logProblems.Count -eq 0) -and ($modProblems.Count -eq 0) -and -not $restoreFailed
$exitCode = if ($pass) { 0 } else { 1 }

$summary = New-Object System.Text.StringBuilder
[void]$summary.AppendLine("Result: $(if ($pass) { 'PASS' } else { 'FAIL' })")
if ($restoreFailed) { [void]$summary.AppendLine("!!! SAVE RESTORE FAILED: your saves/preferences are still the test ones until the next harness run restores them (marker results\.restore-pending kept). Backup: $backup") }
[void]$summary.AppendLine("Mods loaded (game log): " + $(if ($null -eq $loaded.count) { 'unknown (no player.log)' } else { "$($loaded.count): " + ($loaded.mods -join ', ') }))
foreach ($p in $modProblems) { [void]$summary.AppendLine("  MOD SET PROBLEM: $p") }
# Every failure in one list, so one relaunch can fix them all.
$failLines = @()
foreach ($r in $allResults) {
    foreach ($s in @($r.Steps | Where-Object { $_.status -eq 'fail' })) {
        $e = if ($s.error) { " - $($s.error)" } else { '' }
        $failLines += "  [$($r.Scenario)] step $($s.n) $($s.name)$e"
        foreach ($c in @($s.checks)) {
            if ($c -and -not $c.pass) { $failLines += "      expected $($c.path) $($c.op) $($c.expected) (tol $($c.tol)), got $($c.actual)" }
        }
    }
}
$skippedCount = @($allResults | ForEach-Object { $_.Steps } | Where-Object { $_.status -eq 'skipped' }).Count
if ($failedSteps.Count -gt 0) {
    [void]$summary.AppendLine("Failures ($($failedSteps.Count) step(s); $skippedCount skipped):")
    foreach ($l in $failLines) { [void]$summary.AppendLine($l) }
}
foreach ($r in $allResults) {
    [void]$summary.AppendLine("Scenario $($r.Scenario)")
    foreach ($s in $r.Steps) {
        $e = if ($s.error) { " - $($s.error)" } else { '' }
        [void]$summary.AppendLine(("  {0,-7} {1}{2}" -f $s.status.ToUpper(), $s.name, $e))
        foreach ($c in @($s.checks)) {
            if ($c -and -not $c.pass) { [void]$summary.AppendLine("          expected $($c.path) $($c.op) $($c.expected) (tol $($c.tol)), got $($c.actual)") }
        }
    }
}
if ($logProblems.Count -gt 0) {
    [void]$summary.AppendLine("Unexpected exceptions/errors in player.log ($($logProblems.Count)):")
    foreach ($l in ($logProblems | Select-Object -First 20)) { [void]$summary.AppendLine("  $l") }
}
$summary.ToString() | Set-Content -Path (Join-Path $dir 'summary.txt') -Encoding UTF8
[pscustomobject]@{ pass = $pass; restoreFailed = $restoreFailed; modsLoaded = $loaded; modSet = $wanted; modProblems = $modProblems; scenarios = $allResults; logProblems = $logProblems } |
    ConvertTo-Json -Depth 12 | Set-Content -Path (Join-Path $dir 'report.json') -Encoding UTF8
Write-Host ''
Write-Host $summary.ToString()
Write-Host "Results folder: $dir"
exit $exitCode
