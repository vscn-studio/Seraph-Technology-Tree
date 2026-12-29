[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ModsPath,
    [Parameter(Mandatory)][string]$Archive,
    [Parameter(Mandatory)][string]$Sha256
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression

function Read-TechnologyPackageId([string]$Path) {
    $zip = [IO.Compression.ZipFile]::OpenRead($Path)
    try {
        $info = $zip.GetEntry('modinfo.json')
        if (!$info) { return }
        $reader = [IO.StreamReader]::new($info.Open())
        try { return ($reader.ReadToEnd() | ConvertFrom-Json).modid }
        finally { $reader.Dispose() }
    }
    finally { $zip.Dispose() }
}

$mods = Get-Item -LiteralPath $ModsPath
if (!$mods.PSIsContainer) { throw "Expected a Mods directory: $ModsPath" }
$source = Get-Item -LiteralPath $Archive
$target = Join-Path $mods.FullName $source.Name
if ($source.DirectoryName -eq $mods.FullName -or (Read-TechnologyPackageId $source.FullName) -ne 'vssttmod') {
    throw "Invalid technology tree build: $Archive"
}

# Identify older releases by mod ID, including renamed ZIPs. Never touch other mods.
$old = foreach ($file in Get-ChildItem -LiteralPath $mods.FullName -File -Filter '*.zip') {
    if ($file.LinkType) { continue }
    try { $id = Read-TechnologyPackageId $file.FullName }
    catch {
        Write-Warning "Skipped unreadable mod package: $($file.Name)"
        continue
    }
    if ($id -eq 'vssttmod') { $file.FullName }
}
if ((Test-Path -LiteralPath $target) -and $target -notin @($old)) {
    throw "Destination is not a verified vssttmod package: $target"
}

# Stage beside the destination so replacing a same-version ZIP takes one rename.
$staged = Join-Path $mods.FullName ([IO.Path]::GetRandomFileName() + '.tmp')
try {
    [IO.File]::Copy($source.FullName, $staged)
    if ((Get-FileHash -LiteralPath $staged -Algorithm SHA256).Hash -ne $Sha256) {
        throw "Test package checksum mismatch: $Archive"
    }
    [IO.File]::Move($staged, $target, $true)
    foreach ($path in $old) {
        if ($path -ne $target) { Remove-Item -LiteralPath $path }
    }
    Write-Host "Installed $target"
}
finally {
    if (Test-Path -LiteralPath $staged -PathType Leaf) { Remove-Item -LiteralPath $staged }
}
