# Shared functions for run.ps1 and phase0.ps1. Windows PowerShell 5.1, no extra modules.
# Everything that touches the user's machine state is here: save backup/restore, mod deploy, game start/stop.

Set-StrictMode -Version 2.0
$ErrorActionPreference = 'Stop'

$script:HarnessDir = Split-Path -Parent $PSScriptRoot           # mods/MechChef
$script:ModsDir = Split-Path -Parent $script:HarnessDir         # mods
$script:ResultsRoot = Join-Path $script:HarnessDir 'results'
$script:RestoreMarker = Join-Path $script:ResultsRoot '.restore-pending'
$script:SaveDir = Join-Path $env:USERPROFILE "AppData\LocalLow\It's Happening\PlateUp"

# ---- config ------------------------------------------------------------------------------------------------------

function Get-HarnessConfig {
    $envFile = Join-Path $script:HarnessDir 'env\.env'
    if (-not (Test-Path $envFile)) { throw "Missing $envFile (copy env\.env.template and set PLATEUP_DIR)" }
    $values = @{}
    foreach ($line in Get-Content $envFile) {
        if ($line -match '^\s*([A-Z_]+)\s*=\s*(.*)$') {
            $values[$Matches[1]] = $Matches[2].Trim().Trim('"').Replace('/', '\')
        }
    }
    if (-not $values.ContainsKey('PLATEUP_DIR')) { throw "PLATEUP_DIR not set in $envFile" }
    $game = $values['PLATEUP_DIR']
    $exe = Join-Path $game 'PlateUp.exe'
    if (-not (Test-Path $exe)) { throw "PlateUp.exe not found at $exe" }
    [pscustomobject]@{
        GameDir     = $game
        Exe         = $exe
        ModsTarget  = Join-Path $game 'Mods'
        SaveDir     = $script:SaveDir
        HarnessDir  = $script:HarnessDir
        ModsDir     = $script:ModsDir
        ResultsRoot = $script:ResultsRoot
    }
}

function New-ResultDir([string]$Name) {
    # Unique per invocation even when two runners start in the same second: the runner's PID is part of the name, and
    # creation fails (and retries with a suffix) if the folder already exists.
    $stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
    $safe = ($Name -replace '[^A-Za-z0-9_.-]', '_')
    New-Item -ItemType Directory -Force -Path $script:ResultsRoot | Out-Null
    $dir = $null
    for ($n = 0; $null -eq $dir; $n++) {
        $suffix = if ($n -eq 0) { '' } else { "-$n" }
        $candidate = Join-Path $script:ResultsRoot "$stamp-$safe-p$PID$suffix"
        try { New-Item -ItemType Directory -Path $candidate -ErrorAction Stop | Out-Null; $dir = $candidate } catch { if ($n -gt 50) { throw } }
    }
    New-Item -ItemType Directory -Force -Path (Join-Path $dir 'json') | Out-Null
    return $dir
}

function Write-Note([string]$Dir, [string]$Text) {
    $line = "[{0}] {1}" -f (Get-Date -Format 'HH:mm:ss'), $Text
    Write-Host $line
    if ($Dir) { Add-Content -Path (Join-Path $Dir 'runner.log') -Value $line -Encoding UTF8 }
}

# ---- preconditions -----------------------------------------------------------------------------------------------

function Test-SteamRunning { return [bool](Get-Process -Name 'steam' -ErrorAction SilentlyContinue) }

function Test-GameRunning { return [bool](Get-Process -Name 'PlateUp' -ErrorAction SilentlyContinue) }

function Assert-ReadyToLaunch([switch]$AllowNoSteam) {
    if (Test-GameRunning) { throw 'PlateUp is already running. Close it first (the harness never attaches to a running game).' }
    if (-not $AllowNoSteam -and -not (Test-SteamRunning)) { throw 'Steam is not running. Start Steam (logged in) and try again.' }
}

# ---- saves -------------------------------------------------------------------------------------------------------

function Invoke-Robocopy([string]$From, [string]$To, [switch]$Mirror) {
    $mode = if ($Mirror) { '/MIR' } else { '/E' }
    & robocopy $From $To $mode /R:2 /W:1 /NFL /NDL /NJH /NJS /NP | Out-Null
    if ($LASTEXITCODE -ge 8) { throw "robocopy $From -> $To failed with exit code $LASTEXITCODE" }
    $global:LASTEXITCODE = 0
}

# Vanilla game preferences (Kitchen.Preferences) are Unity PlayerPrefs, which on Windows live in the registry, not in
# the save folder. The runner exports this key next to the save backup (<backup>.reg) and restores it exactly
# (delete + import) afterwards, so preference changes made by a run (set_game_pref, new_game's "skip new recipe
# popups", Unity's window size) never reach the user's own game.
$script:PrefsKey = "HKCU\Software\It's Happening\PlateUp"

# reg.exe writes "The operation completed successfully." to stderr; under $ErrorActionPreference = 'Stop' PowerShell
# 5.1 turns redirected native stderr into a terminating error, so reg runs through cmd with its output discarded and
# only the exit code is checked.
function Invoke-Reg([string]$Arguments) {
    cmd.exe /c "reg.exe $Arguments >nul 2>&1"
    $code = $LASTEXITCODE
    $global:LASTEXITCODE = 0
    return $code
}

function Export-GamePrefs([string]$File) {
    if ((Invoke-Reg "query `"$script:PrefsKey`"") -ne 0) { return $false }
    $code = Invoke-Reg "export `"$script:PrefsKey`" `"$File`" /y"
    if ($code -ne 0) { throw "reg export of $script:PrefsKey failed ($code)" }
    return $true
}

function Import-GamePrefs([string]$File) {
    if (-not (Test-Path $File)) { return $false }
    [void](Invoke-Reg "delete `"$script:PrefsKey`" /f")
    $code = Invoke-Reg "import `"$File`""
    if ($code -ne 0) { throw "reg import of $File failed ($code); the export is kept there" }
    return $true
}

# A previous run that died before restoring leaves a marker naming its backup. Restore it before anything else.
function Restore-PendingSaves {
    if (-not (Test-Path $script:RestoreMarker)) { return $false }
    $backup = (Get-Content $script:RestoreMarker -Raw).Trim()
    if (Test-GameRunning) { throw "A save restore is pending from $backup but PlateUp is running. Close it and rerun." }
    if (-not (Test-Path $backup)) { throw "Restore marker points at missing backup $backup. Check $script:RestoreMarker by hand." }
    Write-Host "Restoring saves left over from an interrupted run: $backup"
    Invoke-Robocopy $backup $script:SaveDir -Mirror
    [void](Import-GamePrefs "$backup.reg")
    Remove-Item $script:RestoreMarker -Force
    return $true
}

function Backup-Saves([string]$ResultDir) {
    $backup = Join-Path $ResultDir 'save-backup'
    if (Test-Path $script:SaveDir) {
        Invoke-Robocopy $script:SaveDir $backup
    } else {
        New-Item -ItemType Directory -Force -Path $backup | Out-Null
    }
    [void](Export-GamePrefs "$backup.reg")
    New-Item -ItemType Directory -Force -Path $script:ResultsRoot | Out-Null
    Set-Content -Path $script:RestoreMarker -Value $backup -Encoding UTF8
    return $backup
}

function Restore-Saves([string]$Backup) {
    if (Test-GameRunning) { throw 'PlateUp still running; refusing to restore saves under it' }
    Invoke-Robocopy $Backup $script:SaveDir -Mirror
    [void](Import-GamePrefs "$Backup.reg")
    if (Test-Path $script:RestoreMarker) { Remove-Item $script:RestoreMarker -Force }
}

# ---- run lock (concurrent runners) -------------------------------------------------------------------------------
# One run at a time per machine: a named mutex held from before the pending-restore check until the game is gone, the
# saves are restored and the harness mod is removed. The OS releases it if the PowerShell process dies (the next
# waiter then gets AbandonedMutexException, which counts as acquiring it; the leftover save restore is then done by
# Restore-PendingSaves). Who holds it is written to results\.lock-info.json for waiters to print.

$script:LockInfoPath = Join-Path $script:ResultsRoot '.lock-info.json'
$script:ExitLockTimeout = 3
$script:ExitForeignGame = 4

function Get-LockHolderText {
    try {
        $i = Get-Content $script:LockInfoPath -Raw -ErrorAction Stop | ConvertFrom-Json
        $alive = [bool](Get-Process -Id $i.pid -ErrorAction SilentlyContinue)
        return ("pid {0}{1}, {2}, since {3}, results {4}" -f $i.pid, $(if ($alive) { '' } else { ' (gone)' }), $i.label, $i.started, $i.results)
    } catch {
        return 'unknown holder (no lock info yet)'
    }
}

# Returns the held mutex, or $null when it could not be acquired in time (or at once with -NoWait).
function Enter-HarnessLock([string]$Label, [string]$Dir, [int]$WaitMinutes = 30, [switch]$NoWait) {
    New-Item -ItemType Directory -Force -Path $script:ResultsRoot | Out-Null
    $mutex = $null
    foreach ($name in 'Global\PlateUpMechChefRun', 'Local\PlateUpMechChefRun') {
        try { $mutex = New-Object System.Threading.Mutex($false, $name); break } catch [System.UnauthorizedAccessException] { }
    }
    if ($null -eq $mutex) { throw 'Could not create the harness run mutex' }
    $deadline = (Get-Date).AddMinutes($WaitMinutes)
    $acquired = $false
    $first = $true
    while (-not $acquired) {
        $waitMs = if ($NoWait) { 0 } elseif ($first) { 0 } else { 30000 }
        try {
            $acquired = $mutex.WaitOne($waitMs)
        } catch {
            $e = $_.Exception
            while ($e -and -not ($e -is [System.Threading.AbandonedMutexException])) { $e = $e.InnerException }
            if (-not $e) { throw }
            $acquired = $true
            Write-Note $Dir 'Previous lock holder died without releasing the lock; taking it over (a pending save restore runs next).'
        }
        if ($acquired) { break }
        if ($NoWait) { $mutex.Dispose(); Write-Note $Dir ("Run lock is held by {0}; -NoWait given, not waiting." -f (Get-LockHolderText)); return $null }
        if ((Get-Date) -gt $deadline) { $mutex.Dispose(); Write-Note $Dir ("Gave up after {0} min waiting for the run lock (held by {1})." -f $WaitMinutes, (Get-LockHolderText)); return $null }
        Write-Note $Dir ("Waiting for the run lock, held by {0}" -f (Get-LockHolderText))
        $first = $false
    }
    [ordered]@{ pid = $PID; label = $Label; started = (Get-Date).ToString('yyyy-MM-dd HH:mm:ss'); results = $Dir } |
        ConvertTo-Json | Set-Content -Path $script:LockInfoPath -Encoding UTF8
    Write-Note $Dir "Run lock acquired (pid $PID)."
    return $mutex
}

function Exit-HarnessLock($Mutex) {
    if ($null -eq $Mutex) { return }
    try {
        $i = Get-Content $script:LockInfoPath -Raw -ErrorAction Stop | ConvertFrom-Json
        if ($i.pid -eq $PID) { Remove-Item $script:LockInfoPath -Force -ErrorAction SilentlyContinue }
    } catch { }
    try { $Mutex.ReleaseMutex() } catch { }
    $Mutex.Dispose()
}

# Inside the lock: a PlateUp process we didn't start (the user playing, or a runner from before the lock existed)
# means wait. It is never killed. Returns $false if it is still running when the wait runs out.
function Wait-NoForeignGame([string]$Dir, [int]$WaitMinutes = 30, [switch]$NoWait) {
    $deadline = (Get-Date).AddMinutes($WaitMinutes)
    while ($true) {
        $p = @(Get-Process -Name 'PlateUp' -ErrorAction SilentlyContinue)
        if ($p.Count -eq 0) { return $true }
        $ids = ($p | ForEach-Object { $_.Id }) -join ', '
        if ($NoWait -or (Get-Date) -gt $deadline) {
            Write-Note $Dir "PlateUp is running (pid $ids) and this runner did not start it; not touching it. Giving up."
            return $false
        }
        Write-Note $Dir "PlateUp is running (pid $ids) and this runner did not start it (someone playing, or an older runner). Waiting; it is never killed."
        Start-Sleep -Seconds 30
    }
}

# ---- deploy ------------------------------------------------------------------------------------------------------

function Invoke-ModBuild([string]$Mod, [string]$Dir) {
    $bash = 'C:\Program Files\Git\bin\bash.exe'
    if (-not (Test-Path $bash)) { throw "Git Bash not found at $bash (needed to run $Mod/build.sh)" }
    $modDir = (Join-Path $script:ModsDir $Mod).Replace('\', '/')
    Write-Note $Dir "Building $Mod (Docker)..."
    & $bash -lc "cd '$modDir' && ./build.sh" 2>&1 | Out-File -FilePath (Join-Path $Dir "build-$Mod.log") -Encoding UTF8
    if ($LASTEXITCODE -ne 0) { throw "$Mod build failed; see build-$Mod.log" }
}

# Copies <Mod>/bin/<Mod>.dll into <game>/Mods/<Mod>/ (what build.sh deploy does), optionally building first.
function Install-Mods($Config, [string[]]$Mods, [switch]$Build, [string]$Dir) {
    foreach ($mod in $Mods) {
        if ($Build) { Invoke-ModBuild $mod $Dir }
        $dll = Join-Path $script:ModsDir "$mod\bin\$mod.dll"
        if (-not (Test-Path $dll)) { throw "No built DLL at $dll (run $mod/build.sh, or pass -Build)" }
        $dest = Join-Path $Config.ModsTarget $mod
        New-Item -ItemType Directory -Force -Path $dest | Out-Null
        # Another process may be rebuilding this DLL. Wait until its size and write time are stable for 2 s, take a
        # private snapshot, check the snapshot is still identical to the source, then rename it into place, so the
        # game never sees a half-written file.
        $snapshot = $null
        for ($try = 0; $try -lt 30 -and -not $snapshot; $try++) {
            $a = Get-Item $dll
            Start-Sleep -Seconds 2
            $b = Get-Item $dll
            if ($a.Length -ne $b.Length -or $a.LastWriteTimeUtc -ne $b.LastWriteTimeUtc) { continue }
            $tmp = Join-Path $dest "$mod.dll.harness-tmp"
            Copy-Item $dll $tmp -Force
            $c = Get-Item $dll
            if ($c.LastWriteTimeUtc -ne $b.LastWriteTimeUtc -or (Get-FileHash $tmp).Hash -ne (Get-FileHash $dll).Hash) { Remove-Item $tmp -Force; continue }
            $snapshot = $tmp
        }
        if (-not $snapshot) { throw "$dll kept changing for a minute; is a build running?" }
        Move-Item $snapshot (Join-Path $dest "$mod.dll") -Force
        $item = Get-Item (Join-Path $dest "$mod.dll")
        $hash = (Get-FileHash $item.FullName -Algorithm SHA256).Hash.Substring(0, 12)
        Write-Note $Dir ("Deployed {0} (sha256 {1}, built {2:yyyy-MM-dd HH:mm:ss}, {3} bytes) to {4}" -f $mod, $hash, (Get-Item $dll).LastWriteTime, $item.Length, $dest)
        Add-Content -Path (Join-Path $Dir 'deployed.txt') -Value ("{0}`t{1}`t{2:o}`t{3}" -f $mod, $hash, (Get-Item $dll).LastWriteTime, $item.Length) -Encoding UTF8
        # Marks the folder as put there by the harness, so cleanup only ever removes harness-deployed folders.
        Set-Content -Path (Join-Path $dest $script:DeployMarker) -Value ("deployed by runner pid {0} at {1:o} for {2}" -f $PID, (Get-Date), $Dir) -Encoding UTF8
    }
}

function Remove-HarnessMod($Config) {
    $dest = Join-Path $Config.ModsTarget 'MechChef'
    if (Test-Path $dest) { Remove-Item $dest -Recurse -Force }
}

# ---- per-run mod set ---------------------------------------------------------------------------------------------
# Each run loads exactly MechChef + the mods it asked for. Inside the lock, before deploying:
#  - folders moved aside by an earlier run that died are put back first;
#  - leftover harness-deployed folders (they contain .harness-deployed) are removed;
#  - every other folder in <game>\Mods (not put there by the harness: a manual build.sh deploy, a user's own mod) is
#    moved to <game>\Mods-harness-aside\<run>\ for the run and put back afterwards. Nothing the harness didn't deploy
#    is ever deleted.
# After the run, all harness-deployed folders are removed (MechChef kept with -KeepHarness) and the aside folders
# return.

$script:DeployMarker = '.harness-deployed'

function Get-AsideRoot($Config) { return (Join-Path (Split-Path -Parent $Config.ModsTarget) 'Mods-harness-aside') }

function Restore-AsideMods($Config, [string]$Dir) {
    $root = Get-AsideRoot $Config
    if (-not (Test-Path $root)) { return }
    New-Item -ItemType Directory -Force -Path $Config.ModsTarget | Out-Null
    foreach ($run in Get-ChildItem $root -Directory) {
        foreach ($folder in Get-ChildItem $run.FullName -Directory) {
            $target = Join-Path $Config.ModsTarget $folder.Name
            if (Test-Path $target) {
                Write-Note $Dir "Mods: can't put '$($folder.Name)' back, a folder of that name exists; it stays in $($run.FullName)"
                continue
            }
            Move-Item $folder.FullName $target
            Write-Note $Dir "Mods: put '$($folder.Name)' back (it was moved aside for a harness run)"
        }
        if (-not (Get-ChildItem $run.FullName -Force)) { Remove-Item $run.FullName -Force }
    }
    if (-not (Get-ChildItem $root -Force)) { Remove-Item $root -Force }
}

function Clear-DeployedMods($Config, [string]$Dir, [switch]$KeepHarness) {
    if (-not (Test-Path $Config.ModsTarget)) { return }
    foreach ($folder in Get-ChildItem $Config.ModsTarget -Directory) {
        if ($KeepHarness -and $folder.Name -eq 'MechChef') { continue }
        if (Test-Path (Join-Path $folder.FullName $script:DeployMarker)) {
            Remove-Item $folder.FullName -Recurse -Force
            Write-Note $Dir "Mods: removed harness-deployed '$($folder.Name)'"
        }
    }
}

# Call inside the lock, before Install-Mods.
function Initialize-ModSet($Config, [string]$Dir) {
    Restore-AsideMods $Config $Dir
    Clear-DeployedMods $Config $Dir
    if (-not (Test-Path $Config.ModsTarget)) { return }
    $others = @(Get-ChildItem $Config.ModsTarget -Directory)
    if ($others.Count -eq 0) { return }
    $aside = Join-Path (Get-AsideRoot $Config) ("{0}-p{1}" -f (Get-Date -Format 'yyyyMMdd-HHmmss'), $PID)
    New-Item -ItemType Directory -Force -Path $aside | Out-Null
    foreach ($folder in $others) {
        Move-Item $folder.FullName (Join-Path $aside $folder.Name)
        Write-Note $Dir "Mods: moved '$($folder.Name)' aside to $aside for this run (not deployed by the harness; it comes back afterwards)"
    }
}

# Call in finally, after the game is gone.
function Reset-ModSet($Config, [string]$Dir, [switch]$KeepHarness) {
    Clear-DeployedMods $Config $Dir -KeepHarness:$KeepHarness
    Restore-AsideMods $Config $Dir
}

# What the game actually loaded, from its own log: "Loaded N mods...", then "   Activate <name>" per mod (workshop mods
# by numeric ID, local mods by folder name).
function Get-LoadedMods([string]$LogPath) {
    $r = [ordered]@{ count = $null; mods = @() }
    if (-not (Test-Path $LogPath)) { return [pscustomobject]$r }
    foreach ($line in Get-Content $LogPath -TotalCount 400) {
        if ($line -match '^Loaded (\d+) mods') { $r.count = [int]$Matches[1] }
        elseif ($line -match '^\s+Activate (\S+)\s*$') { $r.mods += $Matches[1] }
    }
    return [pscustomobject]$r
}

# ---- game process ------------------------------------------------------------------------------------------------

function Start-PlateUp($Config, [string]$ResultDir, [int]$Port, [string[]]$ExtraArgs = @()) {
    $log = Join-Path $ResultDir 'player.log'
    $argList = @('-harness', '-harness-port', "$Port", '-harness-out', "`"$ResultDir`"", '-logFile', "`"$log`"",
        '-w', '1280', '-h', '720', '-noklbetawarning') + $ExtraArgs
    $started = Get-Date
    $proc = Start-Process -FilePath $Config.Exe -ArgumentList ($argList -join ' ') -WorkingDirectory $Config.GameDir -PassThru
    Set-Content -Path (Join-Path $ResultDir 'game.pid') -Value $proc.Id
    return [pscustomobject]@{ Process = $proc; Started = $started; Port = $Port; ResultDir = $ResultDir }
}

function Wait-HarnessReady($Game, [int]$TimeoutSec = 180) {
    $ready = Join-Path $Game.ResultDir 'ready.json'
    $deadline = (Get-Date).AddSeconds($TimeoutSec)
    while ((Get-Date) -lt $deadline) {
        if (Test-Path $ready) {
            Start-Sleep -Milliseconds 200
            return [pscustomobject]@{
                Ok = $true
                Seconds = [math]::Round(((Get-Item $ready).LastWriteTime - $Game.Started).TotalSeconds, 1)
                Info = (Get-Content $ready -Raw | ConvertFrom-Json)
            }
        }
        if ($Game.Process.HasExited) {
            return [pscustomobject]@{ Ok = $false; Seconds = $null; Info = $null; Error = "game exited with code $($Game.Process.ExitCode) before ready" }
        }
        Start-Sleep -Milliseconds 500
    }
    return [pscustomobject]@{ Ok = $false; Seconds = $null; Info = $null; Error = "no ready.json after $TimeoutSec s" }
}

function Read-Heartbeat($Game) {
    $path = Join-Path $Game.ResultDir 'heartbeat.json'
    for ($i = 0; $i -lt 5; $i++) {
        try { return (Get-Content $path -Raw -ErrorAction Stop | ConvertFrom-Json) } catch { Start-Sleep -Milliseconds 100 }
    }
    return $null
}

# Quit through the harness, then make sure the process and its crash handler are gone.
function Stop-PlateUp($Game, $Conn) {
    if ($null -eq $Game) { return }
    if ($Conn) {
        try { Invoke-Harness $Conn @{ cmd = 'quit' } 10 | Out-Null } catch { }
        Close-Harness $Conn
    }
    # Only the game this runner started (by PID), and crash handlers that game spawned. Never any other PlateUp.
    # The game can take a while to exit (it saves on quit), and the save restore must not start before it is really
    # gone, so: wait for a clean exit, then kill by PID, then poll until the process and its crash handlers are gone.
    $p = $Game.Process
    $gamePid = $p.Id
    $dir = $Game.ResultDir
    $handlers = @(Get-CimInstance Win32_Process -Filter "Name='UnityCrashHandler64.exe'" -ErrorAction SilentlyContinue |
        Where-Object { $_.ParentProcessId -eq $gamePid } | ForEach-Object { [int]$_.ProcessId })
    if (-not $p.HasExited) { $null = $p.WaitForExit(30000) }
    if (-not $p.HasExited) {
        Write-Note $dir "Game (pid $gamePid) did not exit within 30 s of quit; killing it"
        try { $p.Kill() } catch { }
    }
    $deadline = (Get-Date).AddSeconds(90)
    $lastKill = Get-Date
    while ($true) {
        $alive = @(@($gamePid) + $handlers | Where-Object { Get-Process -Id $_ -ErrorAction SilentlyContinue })
        if ($alive.Count -eq 0) { return $true }
        if ((Get-Date) -gt $deadline) {
            Write-Note $dir ("Processes still alive after 90 s: pid {0}" -f ($alive -join ', '))
            return $false
        }
        if (((Get-Date) - $lastKill).TotalSeconds -ge 10) {
            foreach ($id in $alive) { & taskkill.exe /PID $id /F 2>&1 | Out-Null }
            $global:LASTEXITCODE = 0
            $lastKill = Get-Date
        }
        Start-Sleep -Milliseconds 500
    }
}

# Restores the saves (folder + registry), retrying while something still holds files. $false = gave up; the
# .restore-pending marker stays so the next run restores it.
function Restore-SavesWithRetry([string]$Backup, [string]$Dir, [int]$Tries = 6) {
    for ($i = 1; $i -le $Tries; $i++) {
        try {
            Restore-Saves $Backup
            Write-Note $Dir $(if ($i -eq 1) { 'Saves restored' } else { "Saves restored (attempt $i)" })
            return $true
        } catch {
            Write-Note $Dir "Save restore attempt $i failed: $($_.Exception.Message)"
            Start-Sleep -Seconds 5
        }
    }
    return $false
}

# ---- window state (Phase 0) --------------------------------------------------------------------------------------

if (-not ('HarnessWin32' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class HarnessWin32 {
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
    [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
}
'@
}

# 7 = SW_SHOWMINNOACTIVE (minimize, don't activate), 4 = SW_SHOWNOACTIVATE (restore without focus).
function Set-GameWindow($Game, [ValidateSet('minimize', 'restore-unfocused')] [string]$State) {
    $Game.Process.Refresh()
    $h = $Game.Process.MainWindowHandle
    if ($h -eq [IntPtr]::Zero) { return $false }
    if ($State -eq 'minimize') {
        [void][HarnessWin32]::ShowWindow($h, 6)   # SW_MINIMIZE also hands focus to the next window
        [void][HarnessWin32]::ShowWindow($h, 7)
    } else {
        [void][HarnessWin32]::ShowWindow($h, 4)
    }
    return $true
}

function Get-GameWindowInfo($Game) {
    $Game.Process.Refresh()
    $h = $Game.Process.MainWindowHandle
    [pscustomobject]@{
        Handle = $h
        Minimized = ($h -ne [IntPtr]::Zero) -and [HarnessWin32]::IsIconic($h)
        Foreground = ($h -ne [IntPtr]::Zero) -and ([HarnessWin32]::GetForegroundWindow() -eq $h)
    }
}

# ---- command channel ---------------------------------------------------------------------------------------------

function Connect-Harness([int]$Port, [string]$ResultDir) {
    $client = New-Object System.Net.Sockets.TcpClient
    $client.Connect('127.0.0.1', $Port)
    $client.NoDelay = $true
    $stream = $client.GetStream()
    $enc = New-Object System.Text.UTF8Encoding($false)
    $reader = New-Object System.IO.StreamReader($stream, $enc)
    $writer = New-Object System.IO.StreamWriter($stream, $enc)
    $writer.AutoFlush = $true
    $writer.NewLine = "`n"
    [pscustomobject]@{ Client = $client; Reader = $reader; Writer = $writer; NextId = 1; ResultDir = $ResultDir }
}

function Close-Harness($Conn) {
    if ($null -eq $Conn) { return }
    try { $Conn.Client.Close() } catch { }
}

# Sends one command and waits for its answer. The command's own timeout is enforced in game; the socket timeout
# (command timeout + 20 s) catches a game whose main loop stopped. Every request and response goes to steps.jsonl.
function Invoke-Harness($Conn, $Command, [double]$TimeoutSec = 30) {
    $req = [ordered]@{ id = $Conn.NextId }
    foreach ($k in $Command.Keys) { $req[$k] = $Command[$k] }
    if (-not $req.Contains('timeout')) { $req['timeout'] = $TimeoutSec } else { $TimeoutSec = [double]$req['timeout'] }
    $Conn.NextId++
    $json = $req | ConvertTo-Json -Compress -Depth 30
    $Conn.Client.ReceiveTimeout = [int](($TimeoutSec + 20) * 1000)
    $log = Join-Path $Conn.ResultDir 'steps.jsonl'
    Add-Content -Path $log -Value ('>> ' + $json) -Encoding UTF8
    $Conn.Writer.WriteLine($json)
    try {
        $line = $Conn.Reader.ReadLine()
    } catch {
        Add-Content -Path $log -Value "<< (no answer: $($_.Exception.Message))" -Encoding UTF8
        return [pscustomobject]@{ ok = $false; error = "no answer within $($TimeoutSec + 20) s (game loop stalled?)"; data = $null; noAnswer = $true }
    }
    if ($null -eq $line) {
        return [pscustomobject]@{ ok = $false; error = 'connection closed'; data = $null; noAnswer = $true }
    }
    Add-Content -Path $log -Value ('<< ' + $line) -Encoding UTF8
    return ($line | ConvertFrom-Json)
}

function Save-Json($Dir, [string]$Name, $Object) {
    $path = Join-Path (Join-Path $Dir 'json') "$Name.json"
    $Object | ConvertTo-Json -Depth 30 | Set-Content -Path $path -Encoding UTF8
}

# ---- scenario evaluation -----------------------------------------------------------------------------------------

# Path into an object: "players[0].pos.z", "count", "entities[1].CRrCrew.Truck".
function Get-PathValue($Object, [string]$Path) {
    $cur = $Object
    foreach ($part in ($Path -split '\.')) {
        if ($part -eq '') { continue }
        $m = [regex]::Match($part, '^([^\[]*)((\[\d+\])*)$')
        $name = $m.Groups[1].Value
        if ($name -ne '') {
            if ($null -eq $cur) { return $null }
            $prop = $cur.PSObject.Properties[$name]
            if ($null -eq $prop) { return $null }
            $cur = $prop.Value
        }
        foreach ($idx in [regex]::Matches($m.Groups[2].Value, '\d+')) {
            $i = [int]$idx.Value
            # @(): PowerShell unwraps a one-element JSON array into the element itself (strict mode has no .Count on it).
            if ($null -eq $cur -or @($cur).Count -le $i) { return $null }
            $cur = @($cur)[$i]
        }
    }
    return $cur
}

# "$name.path" refers to a saved step result (its data).
function Resolve-Ref($Value, $Saved) {
    if ($Value -is [string] -and $Value.StartsWith('$')) {
        $ref = $Value.Substring(1)
        $dot = $ref.IndexOf('.')
        $name = if ($dot -ge 0) { $ref.Substring(0, $dot) } else { $ref }
        $rest = if ($dot -ge 0) { $ref.Substring($dot + 1) } else { '' }
        if (-not $Saved.ContainsKey($name)) { throw "unknown reference `$$name" }
        return (Get-PathValue $Saved[$name] $rest)
    }
    return $Value
}

# Copies a scenario node, replacing "$ref" strings with saved values.
function Resolve-Refs($Node, $Saved) {
    if ($null -eq $Node) { return $null }
    if ($Node -is [string]) { return (Resolve-Ref $Node $Saved) }
    if ($Node -is [System.Management.Automation.PSCustomObject]) {
        $h = [ordered]@{}
        foreach ($p in $Node.PSObject.Properties) { $h[$p.Name] = Resolve-Refs $p.Value $Saved }
        return $h
    }
    if ($Node -is [System.Collections.IEnumerable] -and -not ($Node -is [string])) {
        return , @($Node | ForEach-Object { Resolve-Refs $_ $Saved })
    }
    return $Node
}

function Get-Distance2D($A, $B) {
    $dx = [double]$A.x - [double]$B.x
    $dz = [double]$A.z - [double]$B.z
    return [math]::Sqrt($dx * $dx + $dz * $dz)
}

# One check: { "path": "...", "op": "==|!=|<|<=|>|>=|near|far|exists|missing|matches|contains", "value": ..., "tol": 1.0 }
function Test-Expectation($Data, $Check, $Saved) {
    $actual = Get-PathValue $Data $Check.path
    $op = if ($Check.PSObject.Properties['op']) { $Check.op } else { '==' }
    $expected = if ($Check.PSObject.Properties['value']) { Resolve-Ref $Check.value $Saved } else { $null }
    $tol = if ($Check.PSObject.Properties['tol']) { [double]$Check.tol } else { 0.5 }
    $pass = $false
    switch ($op) {
        'exists' { $pass = $null -ne $actual }
        'missing' { $pass = $null -eq $actual }
        '==' { $pass = ($null -ne $actual) -and ("$actual" -eq "$expected") }
        '!=' { $pass = "$actual" -ne "$expected" }
        '<' { $pass = ($null -ne $actual) -and ([double]$actual -lt [double]$expected) }
        '<=' { $pass = ($null -ne $actual) -and ([double]$actual -le [double]$expected) }
        '>' { $pass = ($null -ne $actual) -and ([double]$actual -gt [double]$expected) }
        '>=' { $pass = ($null -ne $actual) -and ([double]$actual -ge [double]$expected) }
        'near' { $pass = ($null -ne $actual) -and ($null -ne $expected) -and ((Get-Distance2D $actual $expected) -le $tol) }
        'far' { $pass = ($null -ne $actual) -and ($null -ne $expected) -and ((Get-Distance2D $actual $expected) -gt $tol) }
        'matches' { $pass = ($null -ne $actual) -and ("$actual" -match "$expected") }
        'contains' { $pass = ($null -ne $actual) -and ("$actual".IndexOf("$expected", [StringComparison]::OrdinalIgnoreCase) -ge 0) }
        default { throw "unknown op '$op'" }
    }
    $shown = if ($null -eq $actual) { 'null' } elseif ($actual -is [string] -or $actual -is [ValueType]) { "$actual" } else { $actual | ConvertTo-Json -Compress -Depth 5 }
    $want = if ($null -eq $expected) { '' } elseif ($expected -is [string] -or $expected -is [ValueType]) { "$expected" } else { $expected | ConvertTo-Json -Compress -Depth 5 }
    return [pscustomobject]@{ pass = $pass; path = $Check.path; op = $op; expected = $want; actual = $shown; tol = $tol }
}

# Default log lines that are not test failures (seen on a clean boot of this install).
$script:DefaultLogAllow = @(
    'ResultException: InternalError',          # Discord SDK not running
    'SocketException', 'WebException',        # KitchenLib's update check without network
    'Fallback handler could not load library'
)

# Exception headers in player.log that aren't allowed.
function Get-LogProblems([string]$LogPath, [string[]]$Allow = @()) {
    if (-not (Test-Path $LogPath)) { return @() }
    $allowAll = $script:DefaultLogAllow + $Allow
    $problems = New-Object System.Collections.Generic.List[string]
    foreach ($line in Get-Content $LogPath) {
        # Harness command failures are judged per step (optional steps may fail), so they are not counted here.
        if ($line -match '^\s*(\w+\.)*\w*Exception\b' -or $line -match '^\[ERROR\]') {
            $ok = $false
            foreach ($a in $allowAll) { if ($line -match $a) { $ok = $true; break } }
            if (-not $ok) { $problems.Add($line) }
        }
    }
    return , $problems.ToArray()
}

# Step fields the runner consumes; the rest is sent to the game.
$script:StepMetaFields = @('name', 'save', 'expect', 'optional', 'always', 'allowFail', 'timeout', 'requires', 'fatal', 'comment')
# Commands whose failure leaves nothing for later steps to work on (no world, no scene, no players). In keep-going
# mode a failed one still stops the scenario; "fatal": true/false on a step overrides this list.
$script:GateCommands = @('new_game', 'wait_scene', 'start_run', 'scene_transition', 'add_player')

# Every "$name..." reference in a node (command args and check values).
function Get-ScenarioRefNames($Node) {
    $out = New-Object System.Collections.Generic.List[string]
    $stack = New-Object System.Collections.Stack
    $stack.Push($Node)
    while ($stack.Count -gt 0) {
        $x = $stack.Pop()
        if ($null -eq $x) { continue }
        if ($x -is [string]) {
            if ($x.Length -gt 1 -and $x.StartsWith('$')) { $r = $x.Substring(1); $d = $r.IndexOf('.'); $out.Add($(if ($d -ge 0) { $r.Substring(0, $d) } else { $r })) }
        }
        elseif ($x -is [System.Management.Automation.PSCustomObject]) { foreach ($p in $x.PSObject.Properties) { $stack.Push($p.Value) } }
        elseif ($x -is [System.Collections.IEnumerable]) { foreach ($e in $x) { $stack.Push($e) } }
    }
    return , $out.ToArray()
}

# Runs a scenario's steps over an open connection. Returns step results. Never throws for a failed step.
# Default: the first failed step skips everything after it except "always" steps.
# KeepGoing: a failed step or check is recorded and the run goes on; only steps that refer to a save of a failed or
# skipped step ("$name..."), or "requires" a failed/skipped step (by name or save), are skipped. A failed gate step
# (GateCommands, or "fatal": true) stops the scenario as in default mode.
# Fatal (game stopped answering, connection lost, run deadline passed): every later step is skipped, "always"
# included, and a result carries fatal = $true so the caller stops running scenarios.
# Overlay: before each step the game's progress panel is updated (overlay command; errors ignored, so an older game
# without the command still runs). -NoOverlay sends nothing and the game never draws it. Index/Count: this scenario's
# place in the batch.
function Send-Overlay($Conn, [hashtable]$Fields) {
    $c = @{ cmd = 'overlay' }
    foreach ($k in $Fields.Keys) { $c[$k] = $Fields[$k] }
    try { Invoke-Harness $Conn $c 5 | Out-Null } catch { }
}

function Invoke-Scenario($Conn, $Scenario, [string]$ResultDir, [switch]$KeepGoing, $Deadline = $null, [int]$Index = 1, [int]$Count = 1, [switch]$NoOverlay) {
    $total = @($Scenario.steps).Count
    $tally = @{ pass = 0; fail = 0; skip = 0 }
    $lastFail = ''
    $shotOverlay = $Scenario.PSObject.Properties['screenshotOverlay'] -and [bool]$Scenario.screenshotOverlay
    $saved = @{}
    $badSaves = @{}      # save name -> why it can't be trusted
    $badSteps = @{}      # step name -> failed/skipped
    $results = New-Object System.Collections.Generic.List[object]
    $stopped = $null
    $fatal = $null
    $n = 0
    foreach ($step in $Scenario.steps) {
        $n++
        $name = if ($step.PSObject.Properties['name']) { $step.name } else { "$n-$($step.cmd)" }
        $isAlways = $step.PSObject.Properties['always'] -and $step.always
        $saveName = if ($step.PSObject.Properties['save']) { [string]$step.save } else { $null }
        $skip = $null
        if ($fatal) { $skip = "not run: $fatal" }
        elseif ($null -ne $Deadline -and (Get-Date) -gt $Deadline) { $fatal = 'run timeout'; $skip = "not run: $fatal" }
        elseif ($stopped -and -not $isAlways) { $skip = "not run: $stopped" }
        else {
            $refNames = Get-ScenarioRefNames $step
            $deps = @($refNames) + @(if ($step.PSObject.Properties['requires']) { @($step.requires) } else { @() })
            foreach ($d in $deps) {
                if ($badSaves.ContainsKey($d)) { $skip = "depends on `$$d ($($badSaves[$d]))"; break }
                if ($badSteps.ContainsKey($d)) { $skip = "requires '$d' ($($badSteps[$d]))"; break }
            }
        }
        if ($skip) {
            $results.Add([pscustomobject]@{ n = $n; name = $name; cmd = $step.cmd; status = 'skipped'; seconds = 0; error = $skip; checks = @(); data = $null; fatal = $false })
            if ($saveName) { $badSaves[$saveName] = "step '$name' skipped" }
            $badSteps[$name] = 'skipped'
            $tally.skip++
            Write-Note $ResultDir ("[{0}/{1}] SKIP {2} - {3}" -f $n, $total, $name, $skip)
            continue
        }
        $timeout = if ($step.PSObject.Properties['timeout']) { [double]$step.timeout } else { 30 }
        if (-not $NoOverlay) {
            Send-Overlay $Conn @{ scenario = [string]$Scenario.name; index = $Index; count = $Count; step = $n; steps = $total; name = [string]$name; stepCmd = [string]$step.cmd; pass = $tally.pass; fail = $tally.fail; skip = $tally.skip; lastFail = $lastFail; state = 'running' }
        }
        $started = Get-Date
        $isFatal = $false
        try {
            # Only the command is resolved here. Checks are resolved after this step's save is stored, so a check
            # may compare two fields of the same response through the step's own save.
            $plain = [pscustomobject]@{}
            foreach ($p in $step.PSObject.Properties) { if ($script:StepMetaFields -notcontains $p.Name) { $plain | Add-Member -NotePropertyName $p.Name -NotePropertyValue $p.Value } }
            $cmd = Resolve-Refs $plain $saved
            if ($step.PSObject.Properties['timeout']) { $cmd['timeout'] = $step.timeout }
            if ($step.cmd -eq 'screenshot' -and $shotOverlay -and -not $cmd.Contains('overlay')) { $cmd['overlay'] = $true }
            try { $resp = Invoke-Harness $Conn $cmd $timeout }
            catch { $resp = [pscustomobject]@{ ok = $false; error = "connection failed: $($_.Exception.Message)"; data = $null; noAnswer = $true } }
            if ($resp.PSObject.Properties['noAnswer'] -and $resp.noAnswer) { $isFatal = $true }
        }
        catch {
            $resp = [pscustomobject]@{ ok = $false; error = $_.Exception.Message; data = $null }
        }
        $elapsed = [math]::Round(((Get-Date) - $started).TotalSeconds, 2)
        $data = if ($resp.PSObject.Properties['data']) { $resp.data } else { $null }
        if ($saveName) {
            $saved[$saveName] = $data
            Save-Json $ResultDir $saveName $data
        }
        $checks = @()
        if ($step.PSObject.Properties['expect']) {
            foreach ($c in @($step.expect)) {
                try { $checks += Test-Expectation $data $c $saved }
                catch {
                    $cp = if ($c.PSObject.Properties['path']) { $c.path } else { '?' }
                    $co = if ($c.PSObject.Properties['op']) { $c.op } else { '==' }
                    $checks += [pscustomobject]@{ pass = $false; path = $cp; op = $co; expected = ''; actual = "error: $($_.Exception.Message)"; tol = '' }
                }
            }
        }
        $okResp = [bool]$resp.ok -or ($step.PSObject.Properties['allowFail'] -and $step.allowFail)
        $okChecks = -not ($checks | Where-Object { -not $_.pass })
        $optional = $step.PSObject.Properties['optional'] -and $step.optional
        $status = if ($okResp -and $okChecks) { 'pass' } elseif ($optional) { 'warn' } else { 'fail' }
        $err = if ($resp.PSObject.Properties['error']) { $resp.error } else { $null }
        if ($isFatal) { $status = 'fail'; $fatal = "game stopped answering at step $n '$name' ($err)" }
        $results.Add([pscustomobject]@{ n = $n; name = $name; cmd = $step.cmd; status = $status; seconds = $elapsed; error = $err; checks = $checks; data = $data; fatal = $isFatal })
        $mark = switch ($status) { 'pass' { 'PASS' } 'warn' { 'WARN' } default { 'FAIL' } }
        $detail = if ($err) { " - $err" } else { '' }
        if ($status -eq 'fail') { $tally.fail++; $lastFail = [string]$name } elseif ($status -eq 'pass') { $tally.pass++ }
        Write-Note $ResultDir ("[{0}/{1}] {2} {3} ({4}s){5}" -f $n, $total, $mark, $name, $elapsed, $detail)
        foreach ($c in $checks) {
            if (-not $c.pass) { Write-Note $ResultDir ("     expected {0} {1} {2} (tol {3}), got {4}" -f $c.path, $c.op, $c.expected, $c.tol, $c.actual) }
        }
        if ($status -eq 'fail') {
            if ($saveName) { $badSaves[$saveName] = "step '$name' failed" }
            $badSteps[$name] = 'failed'
            $gate = if ($step.PSObject.Properties['fatal']) { [bool]$step.fatal } else { $script:GateCommands -contains $step.cmd }
            if (-not $stopped -and (-not $KeepGoing -or $gate)) { $stopped = "step $n '$name' failed" }
        }
    }
    if (-not $NoOverlay -and -not $fatal) {
        $end = if ($tally.fail -gt 0) { 'FAILED' } else { 'passed' }
        Send-Overlay $Conn @{ scenario = [string]$Scenario.name; index = $Index; count = $Count; pass = $tally.pass; fail = $tally.fail; skip = $tally.skip; lastFail = $lastFail; state = $end }
    }
    if ($fatal) {
        Write-Note $ResultDir "FATAL: $fatal"
        if ($results.Count -gt 0 -and -not ($results | Where-Object { $_.fatal })) { $results[$results.Count - 1].fatal = $true }
    }
    return , $results.ToArray()
}

Export-ModuleMember -Function * -Variable DefaultLogAllow
