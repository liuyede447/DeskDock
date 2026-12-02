# Build DeskDock.exe with the C# compiler that ships with Windows (.NET Framework 4.x).
# No Visual Studio or .NET SDK needed.
#   powershell -ExecutionPolicy Bypass -File build.ps1            -> bin\DeskDock.exe
#   powershell -ExecutionPolicy Bypass -File build.ps1 -Install   -> also copy to %LOCALAPPDATA%\DeskDock
param([switch]$Install)
$ErrorActionPreference = 'Stop'

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { throw "csc.exe not found at $csc (.NET Framework 4.x is required)." }

$bin = Join-Path $PSScriptRoot 'bin'
New-Item -ItemType Directory -Force $bin | Out-Null
$exe = Join-Path $bin 'DeskDock.exe'

& $csc /nologo /target:winexe /optimize+ `
    /win32icon:"$PSScriptRoot\DeskDock.ico" `
    /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Management.dll `
    /out:"$exe" "$PSScriptRoot\DeskDock.cs"
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
"Built $exe"

if ($Install) {
    $dest = Join-Path $env:LOCALAPPDATA 'DeskDock'
    New-Item -ItemType Directory -Force $dest | Out-Null
    if (Get-Process DeskDock -ErrorAction SilentlyContinue) { throw 'Quit DeskDock first (right-click the dock -> 退出程序坞).' }
    Copy-Item $exe (Join-Path $dest 'DeskDock.exe') -Force
    Copy-Item "$PSScriptRoot\DeskDock.ico" (Join-Path $dest 'DeskDock.ico') -Force
    "Installed to $dest"
}
