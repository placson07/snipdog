param(
    [string]$OutExe = "",
    [switch]$StoreBuild,
    [switch]$SkipTests
)
$ErrorActionPreference = "Stop"

$Root = Split-Path -Parent $MyInvocation.MyCommand.Path
$SrcDir = Join-Path $Root "src"
$TestDir = Join-Path $Root "tests"
$BuildDir = Join-Path $Root "build"
$DistDir = Join-Path $Root "dist"
$IconPath = Join-Path $BuildDir "snipdog_optc.ico"
$MakeIconScript = Join-Path $Root "make_optc_icon.ps1"
if (Test-Path $MakeIconScript) {
    & $MakeIconScript -OutPath $IconPath
}
if (-not (Test-Path $IconPath)) {
    $IconPath = Join-Path $Root "..\assets\snipdog.ico"
}

New-Item -ItemType Directory -Force -Path $BuildDir, $DistDir | Out-Null

# Locate Roslyn csc.exe (preferred) or .NET Framework csc.exe fallback
$Csc = "C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\Roslyn\csc.exe"
if (-not (Test-Path $Csc)) {
    $Csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
}
if (-not (Test-Path $Csc)) {
    throw "No C# compiler found!"
}
Write-Host "Using compiler: $Csc"

$FxDir = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319"
$WpfDir = "$FxDir\WPF"
$WinMdDir = "C:\Windows\System32\WinMetadata"

$Refs = @(
    "/r:$FxDir\System.dll",
    "/r:$FxDir\System.Core.dll",
    "/r:$FxDir\System.Drawing.dll",
    "/r:$FxDir\System.Windows.Forms.dll",
    "/r:$FxDir\System.Web.Extensions.dll",
    "/r:$FxDir\System.Xaml.dll",
    "/r:$FxDir\System.IO.Compression.dll",
    "/r:$FxDir\System.IO.Compression.FileSystem.dll",
    "/r:$FxDir\System.Runtime.dll",
    "/r:$FxDir\System.Runtime.InteropServices.WindowsRuntime.dll",
    "/r:$FxDir\System.Runtime.WindowsRuntime.dll",
    "/r:$WpfDir\PresentationCore.dll",
    "/r:$WpfDir\PresentationFramework.dll",
    "/r:$WpfDir\WindowsBase.dll",
    "/r:$WpfDir\WindowsFormsIntegration.dll",
    "/r:$WinMdDir\Windows.Foundation.winmd",
    "/r:$WinMdDir\Windows.Globalization.winmd",
    "/r:$WinMdDir\Windows.Graphics.winmd",
    "/r:$WinMdDir\Windows.Media.winmd",
    "/r:$WinMdDir\Windows.Storage.winmd"
)

$SrcFiles = Get-ChildItem -Path $SrcDir -Filter "*.cs" | ForEach-Object { $_.FullName }
$DefaultExeName = if ($StoreBuild) { "SnipDog-Store.exe" } else { "SnipDog.exe" }
$ExePath = if ([string]::IsNullOrWhiteSpace($OutExe)) { Join-Path $DistDir $DefaultExeName } else { $OutExe }
$OutDir = Split-Path -Parent $ExePath
if ($OutDir -and -not (Test-Path $OutDir)) { New-Item -ItemType Directory -Force -Path $OutDir | Out-Null }

Write-Host "`n[1/4] Compiling $ExePath (StoreBuild=$StoreBuild) ..."
$AppArgs = @(
    "/nologo",
    "/target:winexe",
    "/optimize+",
    "/unsafe+",
    "/platform:anycpu",
    "/out:$ExePath",
    "/win32manifest:$SrcDir\app.manifest"
) + $Refs
if ($StoreBuild) {
    $AppArgs += "/define:STORE_BUILD"
}
if (Test-Path $IconPath) {
    $AppArgs += "/win32icon:$IconPath"
}
$AppArgs += $SrcFiles

& $Csc @AppArgs
if ($LASTEXITCODE -ne 0) {
    throw "SnipDog.exe compilation failed with exit code $LASTEXITCODE"
}

$ExeInfo = Get-Item $ExePath
$ExeKb = [math]::Round($ExeInfo.Length / 1024.0, 1)
Write-Host "Built $ExePath ($ExeKb KB)"

if (-not $SkipTests) {
    Write-Host "`n[2/4] Compiling test suite ..."
    $TestExe = Join-Path $BuildDir "SnipDog.Tests.exe"
    $TestSrcs = @($SrcFiles) + (Join-Path $TestDir "SnipDogTests.cs")
    $TestArgs = @(
        "/nologo",
        "/target:exe",
        "/optimize+",
        "/unsafe+",
        "/platform:anycpu",
        "/main:SnipDog.Tests.TestRunner",
        "/out:$TestExe"
    ) + $Refs + $TestSrcs

    & $Csc @TestArgs
    if ($LASTEXITCODE -ne 0) {
        throw "SnipDog.Tests.exe compilation failed with exit code $LASTEXITCODE"
    }

    Write-Host "`n[3/4] Running automated test suite ..."
    & $TestExe
    if ($LASTEXITCODE -ne 0) {
        throw "Automated tests failed with exit code $LASTEXITCODE"
    }
} else {
    Write-Host "`n[2/4] & [3/4] Skipping unit test suite (-SkipTests)."
}

Write-Host "`n[4/4] Running compiled SnipDog.exe --self-test ..."
$SelfTestJson = Join-Path $BuildDir "selftest.json"
if (Test-Path $SelfTestJson) { Remove-Item $SelfTestJson -Force }
$Proc = Start-Process -FilePath $ExePath -ArgumentList "--self-test", $SelfTestJson -Wait -PassThru
if ($Proc.ExitCode -ne 0) {
    throw "SnipDog.exe --self-test exited with code $($Proc.ExitCode)"
}
$SelfTestContent = Get-Content $SelfTestJson -Raw
Write-Host "Self-test JSON: $SelfTestContent"
$Parsed = $SelfTestContent | ConvertFrom-Json
if (-not $Parsed.ok) {
    throw "Self-test reported ok=false: $($Parsed.error)"
}

Write-Host "`n=== BUILD & VERIFICATION PASSED ==="
Write-Host "Binary : $ExePath ($ExeKb KB)"
Write-Host "Startup: $($Parsed.startup_ms) ms (self-test incl. icon + blur + OCR probe)"
Write-Host "RAM    : $($Parsed.working_set_mb) MB"
Write-Host "OCR    : available=$($Parsed.ocr_available) ($($Parsed.ocr_lang))"
