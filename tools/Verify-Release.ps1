param(
    [string]$Archive = "$PSScriptRoot/../artifacts/latest.zip",
    [string]$PagesRoot = "$PSScriptRoot/../public"
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

function Assert-StagedCopy([string]$Source, [string]$RelativePath) {
    $staged = Join-Path $PagesRoot $RelativePath
    if ((Get-FileHash -LiteralPath $Source).Hash -ne (Get-FileHash -LiteralPath $staged).Hash) {
        throw "Staged $RelativePath differs from $Source."
    }
}

Assert-StagedCopy $Archive 'SubmarineEtaPlanner/latest.zip'
Assert-StagedCopy "$root/images/icon.png" 'images/icon.png'
Assert-StagedCopy "$root/repo.json" 'repo.json'

$repository = (Get-Content -LiteralPath "$root/repo.json" -Raw | ConvertFrom-Json)[0]
$zip = [IO.Compression.ZipFile]::OpenRead((Resolve-Path -LiteralPath $Archive).Path)
try {
    foreach ($name in @('SubmarineEtaPlanner.dll', 'SubmarineEtaPlanner.Core.dll',
            'SubmarineEtaPlanner.deps.json', 'SubmarineEtaPlanner.json', 'CalculatedData.msgpack',
            'MessagePack.dll', 'MessagePack.Annotations.dll', 'Microsoft.NET.StringTools.dll', 'System.Data.SQLite.dll')) {
        $entries = @($zip.Entries | Where-Object FullName -CEQ $name)
        if ($entries.Count -ne 1 -or $entries[0].Length -eq 0) {
            throw "Expected one non-empty $name at the root of $Archive."
        }
    }

    # The licenses of the plugin and of the libraries in the package have to be in it.
    foreach ($name in @('LICENSE', 'THIRD_PARTY_NOTICES.md')) {
        $entry = $zip.GetEntry($name)
        if ($null -eq $entry) { throw "Expected $name at the root of $Archive." }
        $text = $entry.Open()
        try { $hash = (Get-FileHash -InputStream $text).Hash }
        finally { $text.Dispose() }
        if ($hash -ne (Get-FileHash -LiteralPath "$root/$name").Hash) { throw "Packaged $name differs from the repository." }
    }

    # Every library that is not ours needs its notice.
    $notices = Get-Content -LiteralPath "$root/THIRD_PARTY_NOTICES.md" -Raw
    foreach ($library in $zip.Entries | Where-Object { $_.Name -like '*.dll' -and $_.Name -notlike 'SubmarineEtaPlanner*' }) {
        if (-not $notices.Contains($library.Name)) { throw "THIRD_PARTY_NOTICES.md does not mention $($library.Name)." }
    }

    $reader = [IO.StreamReader]::new($zip.GetEntry('SubmarineEtaPlanner.json').Open())
    try { $manifest = $reader.ReadToEnd() | ConvertFrom-Json }
    finally { $reader.Dispose() }
    foreach ($field in @('InternalName', 'AssemblyVersion', 'DalamudApiLevel')) {
        if ($manifest.$field -cne $repository.$field) {
            throw "Packaged $field differs from repo.json."
        }
    }

    $data = $zip.GetEntry('CalculatedData.msgpack').Open()
    try { $hash = (Get-FileHash -InputStream $data).Hash }
    finally { $data.Dispose() }
    if ($hash -ne (Get-FileHash -LiteralPath "$root/src/SubmarineEtaPlanner/CalculatedData.msgpack").Hash) {
        throw 'Packaged route data differs from the verified source file.'
    }
}
finally {
    $zip.Dispose()
}

Write-Host "Verified package and Pages files for $($manifest.InternalName) $($manifest.AssemblyVersion)."
