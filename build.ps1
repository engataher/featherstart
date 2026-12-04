# Builds Featherstart.exe with the C# compiler that ships with Windows (.NET Framework 4.8). Nothing to install.
$ErrorActionPreference = 'Stop'
$fw   = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$wpf  = "$fw\WPF"
$root = $PSScriptRoot
$ico  = Join-Path $root 'assets\app.ico'
if (-not (Test-Path $ico)) { & (Join-Path $root 'tools\make-icon.ps1') | Out-Null }
$dist = Join-Path $root 'dist'
New-Item -ItemType Directory -Force $dist | Out-Null
$out = Join-Path $dist 'Featherstart.exe'

$cscArgs = @(
    '/nologo', '/target:winexe', '/platform:x64', '/optimize+', "/out:$out",
    "/win32icon:$ico", "/win32manifest:$root\app.manifest",
    "/resource:$root\src\MainWindow.xaml,MainWindow.xaml", "/resource:$ico,app.ico",
    "/r:$wpf\PresentationFramework.dll", "/r:$wpf\PresentationCore.dll", "/r:$wpf\WindowsBase.dll", "/r:$fw\System.Xaml.dll",
    '/r:System.Windows.Forms.dll', '/r:System.Drawing.dll', '/r:System.Management.dll', '/r:System.Web.Extensions.dll',
    "$root\src\Core.cs", "$root\src\App.cs")
& "$fw\csc.exe" @cscArgs
if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
"Built $out"
