param(
    [string]$IdentityName = "PaulLacson.SnipDog",
    [string]$Publisher = "CN=378A8DF5-9B2F-4C7B-A780-E3BF12079F45",
    [string]$PublisherDisplayName = "Paul Lacson",
    [string]$Version = "1.0.10.0"
)
$ErrorActionPreference = "Stop"

$MsixDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$Root = Split-Path -Parent $MsixDir
$BuildScript = Join-Path $Root "build.ps1"
$AssetScript = Join-Path $MsixDir "make_store_assets.ps1"
$TemplatePath = Join-Path $MsixDir "AppxManifest.template.xml"
$StageDir = Join-Path $Root "build\msix_stage"
$DistDir = Join-Path $Root "dist"
$OutMsix = Join-Path $DistDir "SnipDog-$Version.msix"

if (Test-Path $StageDir) {
    Remove-Item -Path $StageDir -Recurse -Force
}
New-Item -ItemType Directory -Force -Path $StageDir, $DistDir | Out-Null

# 1. Build STORE_BUILD executable directly into staging folder
$StageExe = Join-Path $StageDir "SnipDog.exe"
Write-Host "`n[MSIX 1/4] Building STORE_BUILD SnipDog.exe ..."
& $BuildScript -StoreBuild -OutExe $StageExe

# 2. Generate Microsoft Store PNG assets
$AssetsDir = Join-Path $StageDir "Assets"
Write-Host "`n[MSIX 2/4] Generating Store PNG assets ..."
& $AssetScript -OutDir $AssetsDir

# 3. Render AppxManifest.xml
Write-Host "`n[MSIX 3/4] Rendering AppxManifest.xml ..."
$ManifestXml = Get-Content $TemplatePath -Raw
$ManifestXml = $ManifestXml.Replace("{{IDENTITY_NAME}}", $IdentityName)
$ManifestXml = $ManifestXml.Replace("{{PUBLISHER}}", $Publisher)
$ManifestXml = $ManifestXml.Replace("{{PUBLISHER_DISPLAY_NAME}}", $PublisherDisplayName)
$ManifestXml = $ManifestXml.Replace("{{VERSION}}", $Version)
$ManifestOut = Join-Path $StageDir "AppxManifest.xml"
[System.IO.File]::WriteAllText($ManifestOut, $ManifestXml, (New-Object System.Text.UTF8Encoding($false)))

# 4. Locate MakeAppx.exe and pack MSIX
$MakeAppx = "C:\Program Files (x86)\Windows Kits\10\bin\10.0.26100.0\x64\makeappx.exe"
if (-not (Test-Path $MakeAppx)) {
    $Found = Get-ChildItem "C:\Program Files (x86)\Windows Kits\10\bin" -Filter "makeappx.exe" -Recurse -ErrorAction SilentlyContinue |
        Where-Object { $_.FullName -match "\\x64\\" } |
        Sort-Object FullName -Descending |
        Select-Object -First 1
    if ($Found) { $MakeAppx = $Found.FullName }
}
if (-not (Test-Path $MakeAppx)) {
    throw "MakeAppx.exe not found! Install Windows 10/11 SDK."
}

Write-Host "`n[MSIX 4/4] Packing $OutMsix using $MakeAppx ..."
& $MakeAppx pack /d $StageDir /p $OutMsix /o
if ($LASTEXITCODE -ne 0) {
    throw "MakeAppx.exe failed with exit code $LASTEXITCODE"
}

if (-not (Test-Path $OutMsix)) {
    throw "Expected MSIX file was not created: $OutMsix"
}

$MsixInfo = Get-Item $OutMsix
$MsixKb = [math]::Round($MsixInfo.Length / 1024.0, 1)
Write-Host "`n=== MSIX PACKAGE CREATED ==="
Write-Host "Package  : $OutMsix ($MsixKb KB)"
Write-Host "Identity : $IdentityName"
Write-Host "Publisher: $Publisher"
Write-Host "Version  : $Version"
if ($Publisher -like "*REPLACE_WITH_*") {
    Write-Warning "Placeholder Publisher ID used. Rebuild with your real Partner Center Publisher ID before uploading to Microsoft Store."
}
