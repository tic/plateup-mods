# Offline scenario validation for run.ps1 (-Validate, and before every launch). Windows PowerShell 5.1.
# Catches the mistakes that otherwise cost a game launch: malformed JSON, unknown commands, missing required args,
# "$name.path" references to saves that don't exist yet, KitchenLib preferences no settings.json declares, and `call`
# hooks whose class or method isn't in the mod sources. Errors block the launch; warnings are only printed.

Set-StrictMode -Version 2.0
$ErrorActionPreference = 'Stop'

$script:HarnessDir = Split-Path -Parent $PSScriptRoot           # mods/MechChef
$script:ModsDir = Split-Path -Parent $script:HarnessDir         # mods

# Step fields the runner consumes itself; everything else is sent to the game as a command argument.
$script:StepMeta = @('cmd', 'name', 'save', 'expect', 'optional', 'allowFail', 'always', 'timeout', 'requires', 'fatal', 'comment')
$script:TopLevel = @('name', 'description', 'mods', 'prefs', 'allowLog', 'steps', 'keepGoing', 'screenshotOverlay')
$script:Ops = @('==', '!=', '<', '<=', '>', '>=', 'near', 'far', 'exists', 'missing', 'matches', 'contains')

function Get-Prop($Obj, [string]$Name) {
    if ($null -eq $Obj -or -not ($Obj -is [System.Management.Automation.PSCustomObject])) { return $null }
    $p = $Obj.PSObject.Properties[$Name]
    if ($null -eq $p) { return $null }
    return $p.Value
}

function Test-Prop($Obj, [string]$Name) {
    return ($Obj -is [System.Management.Automation.PSCustomObject]) -and ($null -ne $Obj.PSObject.Properties[$Name])
}

# ---- reference data (built once per process) ---------------------------------------------------------------------

$script:CommandTable = $null
$script:SourceIndex = $null
$script:PrefIndex = $null

# The command table (runner/commands.json), checked against every _handlers["x"] in src/*.cs so the two can't drift.
function Get-CommandTable {
    if ($script:CommandTable) { return $script:CommandTable }
    $tablePath = Join-Path $PSScriptRoot 'commands.json'
    $table = (Get-Content $tablePath -Raw | ConvertFrom-Json).commands
    $inTable = @($table.PSObject.Properties | ForEach-Object { $_.Name })
    $inSource = @()
    foreach ($f in Get-ChildItem (Join-Path $script:HarnessDir 'src') -Filter *.cs) {
        foreach ($m in [regex]::Matches((Get-Content $f.FullName -Raw), '_handlers\["([A-Za-z0-9_]+)"\]\s*=')) { $inSource += $m.Groups[1].Value }
    }
    $drift = @()
    foreach ($c in ($inSource | Sort-Object -Unique)) { if ($inTable -notcontains $c) { $drift += "command '$c' is handled in src/ but missing from runner/commands.json" } }
    foreach ($c in $inTable) { if ($inSource -notcontains $c) { $drift += "command '$c' is in runner/commands.json but no _handlers[`"$c`"] exists in src/" } }
    $script:CommandTable = [pscustomobject]@{ Table = $table; Drift = $drift }
    return $script:CommandTable
}

# "Namespace.Class" -> files declaring it, from every mod's C# sources (bin/obj excluded).
function Get-SourceIndex {
    if ($script:SourceIndex) { return $script:SourceIndex }
    $index = @{}
    $files = Get-ChildItem $script:ModsDir -Recurse -Filter *.cs -File | Where-Object { $_.FullName -notmatch '\\(bin|obj|out)\\' }
    foreach ($f in $files) {
        $text = Get-Content $f.FullName -Raw
        if (-not $text) { continue }
        $ns = [regex]::Match($text, '(?m)^\s*namespace\s+([\w.]+)')
        $nsName = if ($ns.Success) { $ns.Groups[1].Value + '.' } else { '' }
        $rel = $f.FullName.Substring($script:ModsDir.Length + 1)
        $owner = ($rel -split '\\')[0]
        foreach ($m in [regex]::Matches($text, '\b(?:class|struct)\s+(\w+)')) {
            $full = $nsName + $m.Groups[1].Value
            if (-not $index.ContainsKey($full)) { $index[$full] = @() }
            $index[$full] += [pscustomobject]@{ Path = $f.FullName; Owner = $owner; Text = $text }
        }
    }
    $script:SourceIndex = $index
    return $index
}

# KitchenLib preference id -> owning mod and keys, from every mod's settings.json (ModCommon registers one
# PreferenceManager per group, under the group's prefsId, with one preference per setting key).
function Get-PrefIndex {
    if ($script:PrefIndex) { return $script:PrefIndex }
    $index = @{}
    foreach ($dir in Get-ChildItem $script:ModsDir -Directory) {
        $file = Join-Path $dir.FullName 'settings.json'
        if (-not (Test-Path $file)) { continue }
        $json = Get-Content $file -Raw | ConvertFrom-Json
        foreach ($g in @($json.groups)) {
            $id = Get-Prop $g 'prefsId'
            if (-not $id) { continue }
            $keys = @(@(Get-Prop $g 'settings') | Where-Object { $_ } | ForEach-Object { $_.key })
            $index[$id] = [pscustomobject]@{ Owner = $dir.Name; Keys = $keys; File = $file }
        }
    }
    $script:PrefIndex = $index
    return $index
}

# ---- checks ------------------------------------------------------------------------------------------------------

# Every "$name..." string anywhere in a node.
function Get-RefNames($Node) {
    $out = @()
    if ($null -eq $Node) { return , $out }
    if ($Node -is [string]) {
        if ($Node.StartsWith('$') -and $Node.Length -gt 1) {
            $ref = $Node.Substring(1)
            $dot = $ref.IndexOf('.')
            $out += $(if ($dot -ge 0) { $ref.Substring(0, $dot) } else { $ref })
        }
        return , $out
    }
    if ($Node -is [System.Management.Automation.PSCustomObject]) {
        foreach ($p in $Node.PSObject.Properties) { $out += Get-RefNames $p.Value }
        return , $out
    }
    if ($Node -is [System.Collections.IEnumerable]) {
        foreach ($x in $Node) { $out += Get-RefNames $x }
    }
    return , $out
}

function Test-Regex([string]$Pattern) {
    try { [void][regex]::new($Pattern); return $null } catch { return $_.Exception.InnerException.Message }
}

# Pref check shared by the scenario "prefs" block and set_pref steps. Returns @(level, message) or $null.
function Test-PrefKey([string]$Mod, [string]$Key, [string[]]$Deployed) {
    $prefs = Get-PrefIndex
    if (-not $prefs.ContainsKey($Mod)) {
        return @('warn', "preference id '$Mod' is not declared by any mod's settings.json (can't check '$Key'; if it's a mod id, a settings group with its own prefsId may hold it)")
    }
    $p = $prefs[$Mod]
    if ($p.Keys -notcontains $Key) {
        return @('error', "no preference '$Key' under '$Mod' (see $($p.Owner)\settings.json)")
    }
    if ($p.Owner -ne 'MechChef' -and $Deployed -notcontains $p.Owner) {
        return @('error', "preference '$Mod.$Key' belongs to $($p.Owner), which this run doesn't deploy (add it to `"mods`" or -Mods)")
    }
    return $null
}

function Test-CallStep($Step, [string[]]$Deployed) {
    $type = Get-Prop $Step 'type'
    $method = Get-Prop $Step 'method'
    if (-not ($type -is [string]) -or -not ($method -is [string]) -or $type.StartsWith('$') -or $method.StartsWith('$')) { return $null }
    $index = Get-SourceIndex
    if (-not $index.ContainsKey($type)) {
        return @('warn', "call: class '$type' not found in the mod sources (fine for a game/library type; can't check '$method')")
    }
    $decls = $index[$type]
    $rx = '(?:public\s+static|static\s+public)\s[^;={}()]*?\b' + [regex]::Escape($method) + '\s*(?:<[^>]*>)?\s*\('
    if (-not ($decls | Where-Object { $_.Text -match $rx })) {
        return @('error', "call: no 'public static $method(...)' in $type ($(@($decls | ForEach-Object { $_.Path.Substring($script:ModsDir.Length + 1) }) -join ', '))")
    }
    $owners = @($decls | ForEach-Object { $_.Owner } | Sort-Object -Unique)
    if ($owners -notcontains 'ModCommon' -and $owners -notcontains 'MechChef' -and -not ($owners | Where-Object { $Deployed -contains $_ })) {
        return @('error', "call: $type is in $($owners -join '/'), which this run doesn't deploy (add it to `"mods`" or -Mods)")
    }
    return $null
}

# Validates one scenario file. $Deployed: every mod the run will deploy (all scenarios' "mods", -Mods, MechChef).
# Returns problem objects { level = error|warn; file; where; message }.
function Test-ScenarioFile([string]$Path, [string[]]$Deployed = $null) {
    $problems = New-Object System.Collections.Generic.List[object]
    $file = Split-Path -Leaf $Path
    $add = { param($level, $where, $msg) $problems.Add([pscustomobject]@{ level = $level; file = $file; where = $where; message = $msg }) }

    $tbl = Get-CommandTable
    foreach ($d in $tbl.Drift) { & $add 'error' 'runner/commands.json' $d }

    try { $sc = Get-Content $Path -Raw | ConvertFrom-Json }
    catch { & $add 'error' 'json' "not valid JSON: $($_.Exception.Message)"; return $problems.ToArray() }
    if (-not ($sc -is [System.Management.Automation.PSCustomObject])) { & $add 'error' 'json' 'top level must be an object'; return $problems.ToArray() }

    foreach ($p in $sc.PSObject.Properties) { if ($script:TopLevel -notcontains $p.Name) { & $add 'warn' 'scenario' "unknown top-level field '$($p.Name)'" } }
    if (-not (Get-Prop $sc 'name')) { & $add 'error' 'scenario' "missing 'name'" }
    $mods = @(Get-Prop $sc 'mods' | Where-Object { $_ })
    foreach ($m in $mods) {
        if (-not (Test-Path (Join-Path $script:ModsDir $m))) { & $add 'error' 'mods' "no mod folder mods\$m" }
    }
    if ($null -eq $Deployed) { $Deployed = @('MechChef') + $mods }
    foreach ($a in @(Get-Prop $sc 'allowLog' | Where-Object { $_ })) {
        $e = Test-Regex $a
        if ($e) { & $add 'error' 'allowLog' "invalid regex '$a': $e" }
    }
    $prefs = Get-Prop $sc 'prefs'
    if ($null -ne $prefs) {
        foreach ($mod in $prefs.PSObject.Properties) {
            foreach ($kv in $mod.Value.PSObject.Properties) {
                $r = Test-PrefKey $mod.Name $kv.Name $Deployed
                if ($r) { & $add $r[0] "prefs.$($mod.Name).$($kv.Name)" $r[1] }
            }
        }
    }

    $steps = Get-Prop $sc 'steps'
    if ($null -eq $steps) { & $add 'error' 'scenario' "missing 'steps'"; return $problems.ToArray() }
    $saves = @{}
    $stepNames = @{}
    $n = 0
    foreach ($step in @($steps)) {
        $n++
        $label = $(if (Get-Prop $step 'name') { "step $n '$($step.name)'" } else { "step $n" })
        if (-not ($step -is [System.Management.Automation.PSCustomObject])) { & $add 'error' $label 'a step must be an object'; continue }
        $cmd = Get-Prop $step 'cmd'
        $soft = [bool](Get-Prop $step 'optional') -or [bool](Get-Prop $step 'allowFail')
        $softLevel = $(if ($soft) { 'warn' } else { 'error' })
        if (-not $cmd) { & $add 'error' $label "missing 'cmd'" }
        elseif (-not (Test-Prop $tbl.Table $cmd)) { & $add 'error' $label "unknown command '$cmd'" }
        else {
            $def = $tbl.Table.$cmd
            foreach ($r in @(Get-Prop $def 'required' | Where-Object { $_ })) {
                if (-not (Test-Prop $step $r)) { & $add 'error' $label "$cmd needs '$r'" }
            }
            foreach ($group in @(Get-Prop $def 'oneOf' | Where-Object { $_ })) {
                if (-not (@($group) | Where-Object { Test-Prop $step $_ })) { & $add 'error' $label "$cmd needs one of: $(@($group) -join ', ')" }
            }
            $known = @(Get-Prop $def 'required') + @(Get-Prop $def 'args') + @(Get-Prop $def 'oneOf' | ForEach-Object { $_ })
            foreach ($p in $step.PSObject.Properties) {
                if ($script:StepMeta -notcontains $p.Name -and $known -notcontains $p.Name) { & $add 'warn' $label "$cmd has no argument '$($p.Name)' (ignored by the game; typo?)" }
            }
            switch ($cmd) {
                'set_pref' {
                    $m = Get-Prop $step 'mod'; $k = Get-Prop $step 'key'
                    if ($m -is [string] -and $k -is [string] -and -not $m.StartsWith('$') -and -not $k.StartsWith('$')) {
                        $r = Test-PrefKey $m $k $Deployed
                        if ($r) { & $add $(if ($r[0] -eq 'error') { $softLevel } else { 'warn' }) $label $r[1] }
                    }
                }
                'call' {
                    $r = Test-CallStep $step $Deployed
                    if ($r) { & $add $(if ($r[0] -eq 'error') { $softLevel } else { 'warn' }) $label $r[1] }
                }
                { $_ -in 'wait_log', 'log' } {
                    $m = Get-Prop $step 'match'
                    if ($m -is [string] -and -not $m.StartsWith('$')) { $e = Test-Regex $m; if ($e) { & $add 'error' $label "invalid regex '$m': $e" } }
                }
            }
        }
        foreach ($c in @(Get-Prop $step 'expect' | Where-Object { $null -ne $_ })) {
            if (-not (Test-Prop $c 'path')) { & $add 'error' $label "a check without 'path'" ; continue }
            $op = $(if (Test-Prop $c 'op') { $c.op } else { '==' })
            if ($script:Ops -notcontains $op) { & $add 'error' $label "check $($c.path): unknown op '$op' (one of $($script:Ops -join ' '))" }
            elseif ($op -notin 'exists', 'missing' -and -not (Test-Prop $c 'value')) { & $add 'error' $label "check $($c.path) $op needs 'value'" }
            if ($op -eq 'matches' -and (Get-Prop $c 'value') -is [string] -and -not $c.value.StartsWith('$')) {
                $e = Test-Regex $c.value; if ($e) { & $add 'error' $label "check $($c.path): invalid regex: $e" }
            }
        }
        # Command arguments resolve before the step runs, so they need a save from an earlier step. Check values
        # resolve after the step's own save is stored, so they may also use the step's own save.
        $own = Get-Prop $step 'save'
        $argNode = [pscustomobject]@{}
        foreach ($p in $step.PSObject.Properties) { if ($p.Name -ne 'expect') { $argNode | Add-Member -NotePropertyName $p.Name -NotePropertyValue $p.Value } }
        $argRefs = Get-RefNames $argNode
        foreach ($ref in ($argRefs | Sort-Object -Unique)) {
            if (-not $saves.ContainsKey($ref)) {
                & $add 'error' $label $(if ($own -eq $ref) { "argument refers to `$$ref, this step's own save; arguments resolve before the step runs, so use an earlier step's save" } else { "unknown reference `$$ref (no earlier step has `"save`": `"$ref`")" })
            }
        }
        $checkRefs = Get-RefNames (Get-Prop $step 'expect')
        foreach ($ref in ($checkRefs | Sort-Object -Unique)) {
            if (-not $saves.ContainsKey($ref) -and $own -ne $ref) { & $add 'error' $label "check refers to unknown reference `$$ref (no earlier step or this step has `"save`": `"$ref`")" }
        }
        foreach ($req in @(Get-Prop $step 'requires' | Where-Object { $_ })) {
            if (-not $stepNames.ContainsKey($req) -and -not $saves.ContainsKey($req)) { & $add 'error' $label "requires '$req': no earlier step has that name or save" }
        }
        $save = Get-Prop $step 'save'
        if ($save) {
            if ($save -notmatch '^[A-Za-z0-9_-]+$') { & $add 'error' $label "save name '$save' must be letters, digits, _ or - (it is a file name and the part of a reference before the first dot)" }
            $saves[$save] = $n
        }
        if (Get-Prop $step 'name') { $stepNames[$step.name] = $n }
    }
    return $problems.ToArray()
}

# Validates several files; prints every problem; returns the number of errors.
function Test-Scenarios([string[]]$Paths, [string[]]$Deployed = $null, [switch]$Quiet) {
    $all = @()
    foreach ($p in $Paths) { $all += @(Test-ScenarioFile $p $Deployed) }
    # Drift problems are reported once, not per file.
    $seen = @{}
    $all = @($all | Where-Object { $k = "$($_.where)|$($_.message)"; if ($_.where -eq 'runner/commands.json') { if ($seen.ContainsKey($k)) { $false } else { $seen[$k] = 1; $true } } else { $true } })
    $errors = @($all | Where-Object { $_.level -eq 'error' })
    $warns = @($all | Where-Object { $_.level -eq 'warn' })
    foreach ($p in ($errors + $warns)) { Write-Host ("{0,-5} {1}: {2}: {3}" -f $p.level.ToUpper(), $p.file, $p.where, $p.message) }
    if (-not $Quiet -or $errors.Count -gt 0) { Write-Host ("Validation: {0} file(s), {1} error(s), {2} warning(s)" -f $Paths.Count, $errors.Count, $warns.Count) }
    return $errors.Count
}

Export-ModuleMember -Function Test-ScenarioFile, Test-Scenarios, Get-RefNames
