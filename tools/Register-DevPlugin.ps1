#requires -Version 7.5
# Run without -Apply to check discovery without changing Dalamud.
[CmdletBinding()]
param(
    [switch]$Apply,
    [switch]$CopySettings,
    [string]$Launcher = (Join-Path $env:APPDATA 'XIVLauncher')
)

$ErrorActionPreference = 'Stop'
$id = 'SubmarineEtaPlannerDev'
$folder = Join-Path (Split-Path -Parent $PSScriptRoot) 'artifacts/dev'
$dll = (Resolve-Path -LiteralPath (Join-Path $folder "$id.dll")).Path
$manifest = Get-Content -LiteralPath (Join-Path $folder "$id.json") -Raw | ConvertFrom-Json
$assembly = [Reflection.AssemblyName]::GetAssemblyName($dll)
if ($assembly.Name -cne $id -or $manifest.InternalName -cne $id -or
    $assembly.Version.ToString() -ne $manifest.AssemblyVersion -or $manifest.DalamudApiLevel -ne 15) {
    throw 'Build the development plugin first.'
}

function Assert-PlannerGameClosed {
    if (Get-Process -Name ffxiv,ffxiv_dx11,XIVLauncher,Dalamud.Injector -ErrorAction SilentlyContinue) {
        throw 'Close FFXIV and XIVLauncher before registering the development plugin.'
    }
}
function New-PlannerJsonNode($fields) {
    return ,([System.Text.Json.Nodes.JsonNode]::Parse(($fields | ConvertTo-Json -Compress)))
}

$config = (Resolve-Path -LiteralPath (Join-Path $Launcher 'dalamudConfig.json')).Path
$originalHash = (Get-FileHash -LiteralPath $config).Hash
$original = [System.Text.Json.Nodes.JsonNode]::Parse([IO.File]::ReadAllText($config))
$updated = $original.DeepClone()
$locations = $updated['DevPluginLoadLocations']['$values']
$dev = $updated['DevPluginSettings']
$plugins = $updated['DefaultProfile']['Plugins']['$values']
if ($locations -isnot [System.Text.Json.Nodes.JsonArray] -or $plugins -isnot [System.Text.Json.Nodes.JsonArray] -or
    $dev -isnot [System.Text.Json.Nodes.JsonObject]) { throw 'Unrecognized Dalamud configuration format.' }
if ($updated['DevMode']?.ToString() -ne 'true') { throw 'Enable developer mode in Dalamud first.' }
if ($dev.ContainsKey($dll) -or ($locations | Where-Object { [IO.Path]::GetFileName([string]$_['Path']) -eq "$id.dll" }) -or
    ($plugins | Where-Object { [string]$_['InternalName'] -eq $id })) {
    throw 'The dev plugin is already registered. Use Build-DevPlugin.ps1 for updates.'
}

$key = [guid]::NewGuid().ToString()
$locations.Add((New-PlannerJsonNode ([ordered]@{
    '$type'='Dalamud.Configuration.DevPluginLocationSettings, Dalamud'
    Path=$dll; IsEnabled=$true; Nickname=$null
})))
$dev[$dll] = New-PlannerJsonNode ([ordered]@{
    '$type'='Dalamud.Configuration.Internal.DevPluginSettings, Dalamud'
    WorkingPluginId=$key; StartOnBoot=$true; NotifyForErrors=$true; AutomaticReloading=$true
})
$plugins.Add((New-PlannerJsonNode ([ordered]@{
    '$type'='Dalamud.Plugin.Internal.Profiles.ProfileModelV1+ProfileModelV1Plugin, Dalamud'
    InternalName=$id; WorkingPluginId=$key; IsEnabled=$true
})))
$options = [System.Text.Json.JsonSerializerOptions]::new()
$options.WriteIndented = $true
$options.Encoder = [System.Text.Encodings.Web.JavaScriptEncoder]::UnsafeRelaxedJsonEscaping
$json = $updated.ToJsonString($options)
$check = [System.Text.Json.Nodes.JsonNode]::Parse($json)
$check['DevPluginLoadLocations']['$values'].RemoveAt($locations.Count - 1)
[void]$check['DevPluginSettings'].Remove($dll)
$check['DefaultProfile']['Plugins']['$values'].RemoveAt($plugins.Count - 1)
if (![System.Text.Json.Nodes.JsonNode]::DeepEquals($check, $original)) { throw 'Unexpected changes to other settings.' }

$seed = $null
$source = Join-Path $Launcher 'pluginConfigs/SubmarineEtaPlanner.json'
$target = Join-Path $Launcher "pluginConfigs/$id.json"
if ($CopySettings -and (Test-Path -LiteralPath $source) -and !(Test-Path -LiteralPath $target)) {
    $seed = [System.Text.Json.Nodes.JsonNode]::Parse([IO.File]::ReadAllText($source))
    if ($seed['$type']?.ToString() -cne 'SubmarineEtaPlanner.Configuration, SubmarineEtaPlanner') {
        throw 'Unrecognized planner settings. Omit -CopySettings to start fresh.'
    }
    $seed['$type'] = [System.Text.Json.Nodes.JsonValue]::Create("SubmarineEtaPlanner.Configuration, $id")
    $seed['WindowOpen'] = [System.Text.Json.Nodes.JsonValue]::Create($false)
}
if (!$Apply) { Write-Host "Preflight passed for $dll"; return }

Assert-PlannerGameClosed
$backup = Join-Path $Launcher "dalamudConfig.pre-$id-$key.bak"
$stage = Join-Path $Launcher "$id-$key.tmp"
try {
    [IO.File]::WriteAllText($stage, $json)
    if ($seed) {
        $stream = [IO.File]::Open($target, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write)
        try {
            $bytes = [Text.Encoding]::UTF8.GetBytes($seed.ToJsonString($options))
            $stream.Write($bytes, 0, $bytes.Length)
        } finally { $stream.Dispose() }
    }
    Assert-PlannerGameClosed
    if ((Get-FileHash -LiteralPath $config).Hash -ne $originalHash) { throw 'Dalamud settings changed during registration.' }
    [IO.File]::Replace($stage, $config, $backup, $true)
} finally {
    if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage }
}
$saved = [System.Text.Json.Nodes.JsonNode]::Parse([IO.File]::ReadAllText($config))
if ((Get-FileHash -LiteralPath $backup).Hash -ne $originalHash -or
    ![System.Text.Json.Nodes.JsonNode]::DeepEquals($saved, $updated)) { throw "Verify registration against $backup." }
Write-Host "Registered $dll with automatic reload. Backup saved to $backup"
