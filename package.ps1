# Builds, then writes release\Featherstart-<version>-win-x64.zip, its SHA-256, and a winget manifest.
# Usage: .\package.ps1 [-Version 1.0.0] [-GitHubRepo owner/name]
param([string]$Version = '1.0.0', [string]$GitHubRepo = 'OWNER/featherstart')
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot

# A release version must match the version compiled into the exe.
if ($Version -notmatch '-') {
    $src = Get-Content (Join-Path $root 'src\App.cs') -Raw
    if ($src -notmatch 'AssemblyInformationalVersion\("([^"]+)"\)' -or $Matches[1] -ne $Version) {
        throw "Version $Version does not match AssemblyInformationalVersion in src\App.cs. Update it there first."
    }
}

& (Join-Path $root 'build.ps1') | Out-Null

$rel = Join-Path $root 'release'
$stage = Join-Path $rel 'stage'
Remove-Item $rel -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force $stage | Out-Null
Copy-Item (Join-Path $root 'dist\Featherstart.exe'), (Join-Path $root 'README.md'), (Join-Path $root 'CHANGELOG.md') $stage
if (Test-Path (Join-Path $root 'LICENSE')) { Copy-Item (Join-Path $root 'LICENSE') $stage }

$zipName = "Featherstart-$Version-win-x64.zip"
$zip = Join-Path $rel $zipName
Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $zip
Remove-Item $stage -Recurse -Force
$hash = (Get-FileHash $zip -Algorithm SHA256).Hash
"$hash  $zipName" | Set-Content (Join-Path $rel 'SHA256SUMS.txt') -Encoding ascii

# winget manifest (portable app inside a zip). Submit to microsoft/winget-pkgs once the release URL is live.
$id = 'Featherstart.Featherstart'
$man = Join-Path $rel "winget\$Version"
New-Item -ItemType Directory -Force $man | Out-Null
$url = "https://github.com/$GitHubRepo/releases/download/v$Version/$zipName"
@"
PackageIdentifier: $id
PackageVersion: $Version
DefaultLocale: en-US
ManifestType: version
ManifestVersion: 1.6.0
"@ | Set-Content (Join-Path $man "$id.yaml") -Encoding utf8
@"
PackageIdentifier: $id
PackageVersion: $Version
InstallerType: zip
NestedInstallerType: portable
NestedInstallerFiles:
  - RelativeFilePath: Featherstart.exe
    PortableCommandAlias: featherstart
Installers:
  - Architecture: x64
    InstallerUrl: $url
    InstallerSha256: $hash
ManifestType: installer
ManifestVersion: 1.6.0
"@ | Set-Content (Join-Path $man "$id.installer.yaml") -Encoding utf8
@"
PackageIdentifier: $id
PackageVersion: $Version
PackageLocale: en-US
Publisher: Featherstart
PackageName: Featherstart
License: MIT
LicenseUrl: https://github.com/$GitHubRepo/blob/main/LICENSE
PackageUrl: https://github.com/$GitHubRepo
ShortDescription: Choose what starts with Windows, free memory with one shortcut, and unload local AI models.
Tags:
  - startup
  - memory
  - ram
  - ollama
  - lm-studio
ManifestType: defaultLocale
ManifestVersion: 1.6.0
"@ | Set-Content (Join-Path $man "$id.locale.en-US.yaml") -Encoding utf8

"Package: $zip"
"SHA-256: $hash"
"winget manifest: $man  (check InstallerUrl and Publisher before submitting)"
