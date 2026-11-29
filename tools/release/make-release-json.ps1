<#
.SYNOPSIS
  Writes release.json for a release: the manager's version and SHA-256 plus one entry per mod (from
  mods/*/mod.json and the committed mods/<Mod>/bin/<Mod>.dll). Used by .github/workflows/release.yml; runs on
  Windows PowerShell 5.1 and PowerShell 7, so it can be tested locally.

.EXAMPLE
  powershell -File tools\release\make-release-json.ps1 -Tag v2026.12.1 -ManagerExe out\PlateUpModManager.exe -OutFile out\release.json
#>
param(
    [Parameter(Mandatory = $true)] [string]$Tag,
    [Parameter(Mandatory = $true)] [string]$ManagerExe,
    [Parameter(Mandatory = $true)] [string]$OutFile,
    [string]$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path,
    # Default: the <Version> element of tools\ModManager\Directory.Build.props.
    [string]$ManagerVersion = ''
)

$ErrorActionPreference = 'Stop'

function Get-Sha256([string]$Path) {
    (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()
}

if (-not $ManagerVersion) {
    $props = Join-Path $RepoRoot 'tools\ModManager\Directory.Build.props'
    $m = [regex]::Match((Get-Content -LiteralPath $props -Raw), '<Version>\s*([^<\s]+)\s*</Version>')
    if (-not $m.Success) { throw "No <Version> in $props" }
    $ManagerVersion = $m.Groups[1].Value
}
if (-not (Test-Path -LiteralPath $ManagerExe)) { throw "Manager exe not found: $ManagerExe" }

$mods = @()
foreach ($file in (Get-ChildItem -Path (Join-Path $RepoRoot 'mods') -Filter mod.json -Recurse -Depth 1 | Sort-Object FullName)) {
    $dir = $file.Directory
    $info = Get-Content -LiteralPath $file.FullName -Raw | ConvertFrom-Json
    $dllName = "$($dir.Name).dll"
    $dll = Join-Path $dir.FullName "bin\$dllName"
    if (-not (Test-Path -LiteralPath $dll)) { throw "Missing $dll" }

    $requires = @()
    if ($info.PSObject.Properties.Name -contains 'requires' -and $info.requires) {
        foreach ($r in $info.requires) { $requires += [ordered]@{ workshop = [int64]$r.workshop; name = [string]$r.name } }
    }
    $isDev = $false
    if ($info.PSObject.Properties.Name -contains 'dev') { $isDev = [bool]$info.dev }

    $mods += [ordered]@{
        id       = [string]$info.id
        folder   = $dir.Name
        name     = [string]$info.name
        version  = [string]$info.version
        dev      = $isDev
        requires = $requires
        asset    = $dllName
        sha256   = Get-Sha256 $dll
        size     = (Get-Item -LiteralPath $dll).Length
    }
}
if ($mods.Count -eq 0) { throw "No mods/*/mod.json under $RepoRoot" }

$doc = [ordered]@{
    tag     = $Tag
    manager = [ordered]@{ version = $ManagerVersion; sha256 = Get-Sha256 $ManagerExe }
    mods    = $mods
}
$json = ConvertTo-Json -InputObject $doc -Depth 6
$out = [IO.Path]::GetFullPath($OutFile)
New-Item -ItemType Directory -Force -Path ([IO.Path]::GetDirectoryName($out)) | Out-Null
[IO.File]::WriteAllText($out, $json + "`n", (New-Object Text.UTF8Encoding($false)))
Write-Host "Wrote $out ($($mods.Count) mods, manager $ManagerVersion)"
