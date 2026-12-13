#requires -Version 7.2
# Build in isolation, then publish the entry DLL last for Dalamud's dev-plugin watcher.
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root 'src/SubmarineEtaPlanner'
$build = Join-Path $project 'bin/Development'
$destination = Join-Path $root 'artifacts/dev'
$id = 'SubmarineEtaPlannerDev'
$dll = "$id.dll"
$deps = "$id.deps.json"

& (Join-Path $PSScriptRoot 'Verify-RouteData.ps1')
dotnet build (Join-Path $project 'SubmarineEtaPlanner.csproj') --configuration Development --disable-build-servers -m:1 -p:RestoreLockedMode=true -p:NuGetAudit=false
if ($LASTEXITCODE -ne 0) { throw 'Development build failed. The staged plugin was left unchanged.' }

$assembly = [Reflection.AssemblyName]::GetAssemblyName((Join-Path $build $dll))
$manifest = Get-Content -LiteralPath (Join-Path $project 'SubmarineEtaPlanner.json') -Raw | ConvertFrom-Json -AsHashtable
if ($assembly.Name -cne $id -or $manifest.InternalName -cne 'SubmarineEtaPlanner') {
    throw 'Unexpected plugin identity. Refusing to stage a release DLL as a dev plugin.'
}
$manifest.InternalName = $id
$manifest.Name = 'Submarine ETA Planner (Dev)'
$manifest.Description = 'Local development build. Open with /setadev. Uses separate settings and observations.'
$manifest.Punchline = 'Test the local planner alongside /seta.'
$manifest.AssemblyVersion = $assembly.Version.ToString()
$manifest.DalamudApiLevel = (Get-Content -LiteralPath (Join-Path $root 'repo.json') -Raw | ConvertFrom-Json)[0].DalamudApiLevel
$manifest.AcceptsFeedback = $false
$manifest.Remove('Changelog')
$manifest | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath (Join-Path $build "$id.json") -Encoding utf8NoBOM

$dependencies = Get-Content -LiteralPath (Join-Path $build $deps) -Raw | ConvertFrom-Json -AsHashtable
$assets = $dependencies.targets[$dependencies.runtimeTarget.name]
if (!$assets.Contains("$id/$($assembly.Version)")) { throw 'Development dependency manifest mismatch.' }
$libraries = foreach ($asset in $assets.Values) {
    foreach ($path in $asset.runtime.Keys) {
        $file = [IO.Path]::GetFileName($path)
        if ($file -ne $dll) { $file }
    }
}
$files = @($libraries) + @('CalculatedData.msgpack', $deps, "$id.json", $dll)
$hashes = @{}
foreach ($file in $files) {
    $hashes[$file] = (Get-FileHash -LiteralPath (Join-Path $build $file)).Hash
}
if ($hashes['CalculatedData.msgpack'] -ne (Get-FileHash -LiteralPath (Join-Path $project 'CalculatedData.msgpack')).Hash) {
    throw 'Development build contains outdated route data.'
}

[void][IO.Directory]::CreateDirectory($destination)
foreach ($file in $files) {
    $target = Join-Path $destination $file
    if ($file -ne $dll -and (Test-Path -LiteralPath $target) -and (Get-FileHash -LiteralPath $target).Hash -eq $hashes[$file]) {
        continue
    }
    [IO.File]::Copy((Join-Path $build $file), $target, $true)
    if ((Get-FileHash -LiteralPath $target).Hash -ne $hashes[$file]) { throw "Copy failed for $file" }
}
Write-Host "Dev plugin ready for /setadev at $(Join-Path $destination $dll)"
