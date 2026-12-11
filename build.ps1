param(
    [Parameter(Mandatory)][string]$GamePath,
    [string]$OutputDirectory = (Join-Path $PSScriptRoot 'dist'),
    [string]$BepInExArchive,
    [string]$YamlDotNetArchive
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$managed = Join-Path (Resolve-Path -LiteralPath $GamePath).Path 'REPO_Data\Managed'
$gameNames = @(
    'UnityEngine.dll', 'UnityEngine.CoreModule.dll', 'UnityEngine.IMGUIModule.dll',
    'UnityEngine.TextRenderingModule.dll', 'Facepunch.Steamworks.Win64.dll', 'netstandard.dll'
)
$gameReferences = foreach ($file in $gameNames) {
    (Resolve-Path -LiteralPath (Join-Path $managed $file)).Path
}
$output = [IO.Directory]::CreateDirectory($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)).FullName
$stage = [IO.Directory]::CreateDirectory((Join-Path $output '.build')).FullName

function Get-PinnedArchive($LocalArchive, $Name, $Url, $Sha256) {
    $path = if ($LocalArchive) { (Resolve-Path -LiteralPath $LocalArchive).Path } else { Join-Path $stage $Name }
    if (!$LocalArchive -and !(Test-Path -LiteralPath $path)) {
        [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
        Invoke-WebRequest -UseBasicParsing -Uri $Url -OutFile $path
    }
    if ((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ne $Sha256) {
        throw "SHA-256 mismatch: $path"
    }
    return $path
}

function Expand-Reference($Archive, $Entry, $Destination) {
    $zip = [IO.Compression.ZipFile]::OpenRead($Archive)
    try {
        $item = $zip.GetEntry($Entry)
        if ($null -eq $item) { throw "Missing archive entry: $Entry" }
        [IO.Compression.ZipFileExtensions]::ExtractToFile($item, $Destination, $true)
    } finally { $zip.Dispose() }
}

$bep = Get-PinnedArchive $BepInExArchive 'bepinex.zip' 'https://github.com/BepInEx/BepInEx/releases/download/v5.4.23.2/BepInEx_win_x64_5.4.23.2.zip' 'F752CE4E838F4C305B9DA1404B6745F2CFF23B8BFD494F79F0C84D0A01F59B46'
$yaml = Get-PinnedArchive $YamlDotNetArchive 'yamldotnet.nupkg' 'https://api.nuget.org/v3-flatcontainer/yamldotnet/13.7.1/yamldotnet.13.7.1.nupkg' 'BFCC35861F050B12503043EAF98521F4E8B82C4FE7762FAF1368A02C96B354D4'
$dependencies = foreach ($file in @('BepInEx.dll','0Harmony.dll')) {
    $path = Join-Path $stage $file
    Expand-Reference $bep "BepInEx/core/$file" $path
    $path
}
$yamlDll = Join-Path $stage 'YamlDotNet.dll'
$yamlLicense = Join-Path $stage 'YamlDotNet-LICENSE.txt'
Expand-Reference $yaml 'lib/net45/YamlDotNet.dll' $yamlDll
Expand-Reference $yaml 'LICENSE.txt' $yamlLicense
$dependencies += $yamlDll

$plugin = Join-Path $stage 'LobbySync.dll'
$launcher = Join-Path $stage 'RepoModSync.exe'
$pluginSources = foreach ($file in @('LobbySync.cs','ModSet.cs','Texts.cs')) { Join-Path $PSScriptRoot $file }
& $compiler /nologo /codepage:65001 /target:library ("/reference:" + (($dependencies + $gameReferences) -join ',')) "/out:$plugin" @pluginSources
if ($LASTEXITCODE -ne 0) { throw 'LobbySync compilation failed.' }

$resources = @{ 'LobbySync.dll' = $plugin; 'YamlDotNet.dll' = $yamlDll; 'YamlDotNet-LICENSE.txt' = $yamlLicense }
$license = Join-Path $PSScriptRoot 'LICENSE'
$launcherOptions = foreach ($line in Get-Content -LiteralPath (Join-Path $PSScriptRoot 'launcher.rsp')) {
    if ($line -match '^/resource:([^,]+),(.+)$') { "/resource:$($resources[$Matches[1]]),$($Matches[2])" }
    elseif ($line.EndsWith('.cs')) { Join-Path $PSScriptRoot $line }
    elseif ($line.Trim()) { $line }
}
& $compiler "/out:$launcher" "/resource:$license,LICENSE" @launcherOptions
if ($LASTEXITCODE -ne 0) { throw 'Launcher compilation failed.' }

Copy-Item -LiteralPath $launcher -Destination (Join-Path $output 'RepoModSync.exe') -Force
$releasePath = Join-Path $stage ([Guid]::NewGuid().ToString('N') + '.zip')
try {
    $release = [IO.Compression.ZipFile]::Open($releasePath, 'Create')
    try {
        $files = @{ 'RepoModSync.exe' = $launcher; 'README.txt' = (Join-Path $PSScriptRoot 'README.txt'); 'LICENSE' = $license }
        foreach ($name in $resources.Keys) { $files[$name] = $resources[$name] }
        foreach ($name in $files.Keys) {
            [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($release, $files[$name], $name) | Out-Null
        }
    } finally { $release.Dispose() }
    Copy-Item -LiteralPath $releasePath -Destination (Join-Path $output 'REPO-LobbySync-Windows.zip') -Force
} finally { [IO.File]::Delete($releasePath) }
Write-Output "Built RepoModSync.exe and REPO-LobbySync-Windows.zip in $output"
