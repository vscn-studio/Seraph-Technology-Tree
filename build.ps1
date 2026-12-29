[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')][string]$Configuration = 'Release',
    [string]$VsGamePath = $env:VS_GAME,
    [string]$TestModsPath,
    [switch]$RunTests
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$root = (Resolve-Path -LiteralPath $PSScriptRoot).Path
if ([string]::IsNullOrWhiteSpace($VsGamePath)) {
    $VsGamePath = Join-Path $root '..\vs_client_linux-x64_1.22.7\vintagestory'
}
$VsGamePath = (Resolve-Path -LiteralPath $VsGamePath).Path
function Invoke-TechnologyDotnet([string[]]$Arguments) {
    & dotnet @Arguments
    if ($LASTEXITCODE -ne 0) { throw "dotnet failed with exit code $LASTEXITCODE" }
}
$tempArchive = $null
Push-Location -LiteralPath $root
try {
    $project = if ($RunTests) { 'Seraph.slnx' } else { 'src/SeraphTechnologyTree.csproj' }
    Invoke-TechnologyDotnet @('build',$project,'--configuration',$Configuration,'--nologo',"-p:VsGamePath=$VsGamePath")
    if ($RunTests) {
        Invoke-TechnologyDotnet @('tests/bin/' + $Configuration + '/net10.0/Tests.dll')
    }
    $metadata = Get-Content -LiteralPath (Join-Path $root 'modinfo.json') -Raw | ConvertFrom-Json
    $assembly = [Reflection.AssemblyName]::GetAssemblyName((Join-Path $root "src/bin/$Configuration/net10.0/vssttmod.dll"))
    if ($assembly.Version.ToString(3) -ne $metadata.version) { throw 'Assembly and metadata versions differ' }
    New-Item -ItemType Directory -Force -Path (Join-Path $root 'artifacts') | Out-Null
    $archive = Join-Path $root "artifacts/vssttmod-$($metadata.version).zip"
    $tempArchive = Join-Path $root ('artifacts/' + [IO.Path]::GetRandomFileName())
    Add-Type -AssemblyName System.IO.Compression
    $zip = [IO.Compression.ZipFile]::Open($tempArchive, [IO.Compression.ZipArchiveMode]::Create)
    try {
        $files = @('modinfo.json', 'modicon.png', 'LICENSE', 'ASSET-CREDITS.md', "src/bin/$Configuration/net10.0/vssttmod.dll")
        foreach ($directory in @('assets/vssttmod/config', 'assets/vssttmod/lang')) {
            $files += @(Get-ChildItem -LiteralPath (Join-Path $root $directory) -File -Filter '*.json' |
                ForEach-Object { [IO.Path]::GetRelativePath($root, $_.FullName) })
        }
        foreach ($relative in $files) {
            $entry = switch ($relative) {
                "src/bin/$Configuration/net10.0/vssttmod.dll" { 'vssttmod.dll' }
                'ASSET-CREDITS.md' { 'THIRD-PARTY-NOTICES/ASSET-CREDITS.txt' }
                default { $relative.Replace('\','/') }
            }
            [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, (Join-Path $root $relative), $entry) | Out-Null
        }
    }
    finally { $zip.Dispose() }
    [IO.File]::Move($tempArchive, $archive, $true)
    $name = [IO.Path]::GetFileName($archive)
    $sha = (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash.ToLowerInvariant()
    # Both manifests resolve paths relative to their directory. The book stays under version control.
    $book = Join-Path $root 'books/seraph/questbook.json'
    $bookName = [IO.Path]::GetRelativePath([IO.Path]::GetDirectoryName($archive), $book).Replace('\','/')
    $bookSha = (Get-FileHash -LiteralPath $book -Algorithm SHA256).Hash.ToLowerInvariant()
    $manifest = [ordered]@{
        modid = $metadata.modid
        version = $metadata.version
        configuration = $Configuration
        gameApiVersion = [Reflection.AssemblyName]::GetAssemblyName((Join-Path $VsGamePath 'VintagestoryAPI.dll')).Version.ToString()
        testsRun = [bool]$RunTests
        packages = @([ordered]@{ file = $name; sha256 = $sha }, [ordered]@{ file = $bookName; sha256 = $bookSha })
    }
    $manifest | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath 'artifacts/build-manifest.json' -Encoding utf8
    @("$sha  $name", "$bookSha  $bookName") | Set-Content -LiteralPath 'artifacts/sha256-manifest.txt' -Encoding ascii
    Write-Host "Created $archive"
    Write-Host "Server quest book: $book"
    $localTarget = Join-Path $root 'testmods.user'
    if (!$PSBoundParameters.ContainsKey('TestModsPath') -and (Test-Path -LiteralPath $localTarget -PathType Leaf)) {
        $TestModsPath = (Get-Content -LiteralPath $localTarget -Raw -Encoding utf8).Trim()
    }
    if ($TestModsPath) {
        & (Join-Path $root 'scripts/Install-TestPackage.ps1') -ModsPath $TestModsPath -Archive $archive -Sha256 $sha
    }
}
finally {
    if ($tempArchive -and (Test-Path -LiteralPath $tempArchive -PathType Leaf)) { Remove-Item -LiteralPath $tempArchive }
    Pop-Location
}
