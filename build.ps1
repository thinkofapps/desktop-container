$ErrorActionPreference = "Stop"
$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$outDir = Join-Path $root "bin"
if (-not (Test-Path $outDir)) { New-Item -ItemType Directory -Path $outDir | Out-Null }

$exeOut = Join-Path $outDir "DesktopContainer.exe"
$oldOut = Join-Path $outDir "DesktopContainer.exe.old"
$newOut = Join-Path $outDir "DesktopContainer.exe.new"

if (Test-Path $oldOut) {
    Remove-Item -Path $oldOut -Force -ErrorAction SilentlyContinue
}
if (Test-Path $newOut) {
    Remove-Item -Path $newOut -Force -ErrorAction SilentlyContinue
}

$asmInfoPath = Join-Path $root "AssemblyInfo.cs"
$origAsmInfo = [System.IO.File]::ReadAllText($asmInfoPath, [System.Text.Encoding]::UTF8)
$newVersion = "1.2.0.1"

if ($origAsmInfo -match '\[assembly:\s*AssemblyFileVersion\("(\d+)\.(\d+)\.(\d+)\.(\d+)"\)\]') {
    $vMajor = [int]$Matches[1]
    $vMinor = [int]$Matches[2]
    $vPatch = [int]$Matches[3]
    $vBuild = [int]$Matches[4] + 1
    if ($vBuild -ge 65535) {
        $vBuild = 0
        $vPatch = $vPatch + 1
    }
    $newVersion = "$vMajor.$vMinor.$vPatch.$vBuild"
}

$updatedAsmInfo = [System.Text.RegularExpressions.Regex]::Replace(
    $origAsmInfo,
    '\[assembly:\s*AssemblyVersion\("[^"]+"\)\]',
    "[assembly: AssemblyVersion(`"$newVersion`")]")
$updatedAsmInfo = [System.Text.RegularExpressions.Regex]::Replace(
    $updatedAsmInfo,
    '\[assembly:\s*AssemblyFileVersion\("[^"]+"\)\]',
    "[assembly: AssemblyFileVersion(`"$newVersion`")]")

$utf8NoBom = New-Object System.Text.UTF8Encoding($false)
[System.IO.File]::WriteAllText($asmInfoPath, $updatedAsmInfo, $utf8NoBom)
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
    (Join-Path $root "Program.cs")
)

& $csc /nologo /platform:x64 /target:winexe /optimize+ "/win32manifest:$(Join-Path $root 'app.manifest')" "/out:$newOut" @refs @sources
if ($LASTEXITCODE -ne 0) {
    [System.IO.File]::WriteAllText($asmInfoPath, $origAsmInfo, $utf8NoBom)
    exit $LASTEXITCODE
}

if (Test-Path $exeOut) {
    try {
        Remove-Item -Path $exeOut -Force -ErrorAction Stop
    } catch {
        if (Test-Path $oldOut) {
            $oldOut = Join-Path $outDir ("DesktopContainer.exe.old." + [Environment]::TickCount)
        }
        Move-Item -Path $exeOut -Destination $oldOut -Force
    }
}
Move-Item -Path $newOut -Destination $exeOut -Force
$licenseSrc = Join-Path $root "LICENSE"
if (Test-Path $licenseSrc) {
    Copy-Item -Path $licenseSrc -Destination (Join-Path $outDir "LICENSE") -Force
}
Write-Host "Built: $exeOut (Version $newVersion)"
