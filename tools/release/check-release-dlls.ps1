<#
.SYNOPSIS
  Release gate used by .github/workflows/release.yml. For every mods/*/mod.json: the committed DLL exists, its
  Product version equals mod.json's version with no "+dev", and, if the mod has a settings.json, it embeds the manifest resource ModSettings.json
  (mods without one, such as DevTools and MechChef, have no resource by design).
  Needs Windows PowerShell 5.1 (it uses Assembly.ReflectionOnlyLoadFrom, which PowerShell 7 does not support).
  The DLL is never run.
#>
param(
    [string]$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path,
    [string]$RequiredResource = 'ModSettings.json'
)

$ErrorActionPreference = 'Stop'
$failures = 0

$files = @(Get-ChildItem -Path (Join-Path $RepoRoot 'mods') -Filter mod.json -Recurse -Depth 1 | Sort-Object FullName)
if ($files.Count -eq 0) { throw "No mods/*/mod.json under $RepoRoot" }

foreach ($file in $files) {
    $name = $file.Directory.Name
    $want = [string]((Get-Content -LiteralPath $file.FullName -Raw | ConvertFrom-Json).version)
    $dll = Join-Path $file.Directory.FullName "bin\$name.dll"
    if (-not (Test-Path -LiteralPath $dll)) { Write-Host "FAIL ${name}: $dll is missing"; $failures++; continue }

    $got = (Get-Item -LiteralPath $dll).VersionInfo.ProductVersion
    if ($got -ne $want -or $got -like '*+dev*') {
        Write-Host "FAIL ${name}: product version '$got', mod.json version '$want' (no +dev allowed)"; $failures++
    }

    $resources = @()
    try {
        $asm = [Reflection.Assembly]::ReflectionOnlyLoadFrom((Resolve-Path -LiteralPath $dll).Path)
        $resources = @($asm.GetManifestResourceNames())
    } catch {
        Write-Host "FAIL ${name}: cannot read the assembly: $($_.Exception.Message)"; $failures++; continue
    }
    $needsResource = Test-Path -LiteralPath (Join-Path $file.Directory.FullName 'settings.json')
    $resourceOk = (-not $needsResource) -or ($resources -contains $RequiredResource)
    if (-not $resourceOk) {
        Write-Host "FAIL ${name}: no manifest resource '$RequiredResource' (found: $($resources -join ', '))"; $failures++
    }
    if ($got -eq $want -and $resourceOk) { Write-Host "ok   $name $got" }
}

if ($failures -gt 0) { Write-Host "$failures problem(s)"; exit 1 }
Write-Host 'All mod DLLs pass.'
