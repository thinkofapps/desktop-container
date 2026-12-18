$ErrorActionPreference = "Stop"
$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$outDir = Join-Path $root "bin"
if (-not (Test-Path $outDir)) { New-Item -ItemType Directory -Path $outDir | Out-Null }

$testExe = Join-Path $outDir "DesktopContainerTests.exe"
$refs = @(
    "/r:System.dll",
    "/r:System.Core.dll",
    "/r:System.Drawing.dll",
    "/r:System.Windows.Forms.dll",
    "/r:System.Runtime.Serialization.dll",
    "/r:System.Xml.dll"
)
$sources = @(
    (Join-Path $root "AssemblyInfo.cs"),
    (Join-Path $root "Models.cs"),
    (Join-Path $root "ConfigStore.cs"),
    (Join-Path $root "StartupRegistration.cs"),
    (Join-Path $root "Win32.cs"),
    (Join-Path $root "WallpaperProvider.cs"),
    (Join-Path $root "DesktopManager.cs"),
    (Join-Path $root "LayoutEngine.cs"),
    (Join-Path $root "MonitorLayout.cs"),
    (Join-Path $root "ContainerRenderer.cs"),
    (Join-Path $root "ContainerForm.cs"),
    (Join-Path $root "ContainerVeilForm.cs"),
    (Join-Path $root "DrawContainerOverlayForm.cs"),
    (Join-Path $root "Dialogs.cs"),
    (Join-Path $root "ContainerCoordinator.cs"),
    (Join-Path $root "Tests.cs")
)

& $csc /nologo /platform:x64 /target:exe "/out:$testExe" @refs @sources
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
& $testExe
exit $LASTEXITCODE
