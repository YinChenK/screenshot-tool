$ErrorActionPreference = "Stop"
$root = $PSScriptRoot
$csc = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) {
    $csc = Join-Path $env:WINDIR "Microsoft.NET\Framework\v4.0.30319\csc.exe"
}
if (-not (Test-Path $csc)) {
    throw "csc.exe not found (.NET Framework 4.x is required)"
}

$arguments = @(
    "/nologo",
    "/target:winexe",
    "/optimize+",
    "/codepage:65001",
    "/out:$root\StudySnap.exe",
    "/win32manifest:$root\src\app.manifest",
    "/r:System.dll",
    "/r:System.Core.dll",
    "/r:System.Drawing.dll",
    "/r:System.Windows.Forms.dll",
    "$root\src\StudySnap.cs"
)
if (Test-Path "$root\src\snap.ico") {
    $arguments = @("/win32icon:$root\src\snap.ico") + $arguments
}

& $csc $arguments
if ($LASTEXITCODE -ne 0) {
    throw "Build failed, exit code $LASTEXITCODE"
}
Write-Host "Built: $root\StudySnap.exe"

$setupName = [string]([char]0x5B89 + [char]0x88C5 + [char]0x622A + [char]0x56FE + [char]0x5DE5 + [char]0x5177) + ".exe"
$setupArguments = @(
    "/nologo",
    "/target:winexe",
    "/optimize+",
    "/codepage:65001",
    "/out:$root\$setupName",
    "/win32icon:$root\src\snap.ico",
    "/r:System.dll",
    "/r:System.Windows.Forms.dll",
    "$root\src\Installer.cs"
)
& $csc $setupArguments
if ($LASTEXITCODE -ne 0) {
    throw "Setup build failed, exit code $LASTEXITCODE"
}
Write-Host "Built: $root\$setupName"
