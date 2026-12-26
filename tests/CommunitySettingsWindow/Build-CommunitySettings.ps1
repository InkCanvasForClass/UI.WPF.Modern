[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$CommunityRoot,
    [string]$PageTag = "HomePage",
    [string]$SettingKey = ""
)

$ErrorActionPreference = "Stop"

function Write-Step {
    param([string]$Message)
    Write-Output ""
    Write-Output "==> $Message"
}

$CommunityRoot = (Resolve-Path -LiteralPath $CommunityRoot).Path
$uiRepositoryRoot = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
$projectPath = Join-Path $CommunityRoot "Ink Canvas\InkCanvasForClass.csproj"
$targetsPath = Join-Path $PSScriptRoot "UseLocalUIWPFModern.targets"

if (-not (Test-Path -LiteralPath $projectPath -PathType Leaf)) {
    throw "The community repository does not contain 'Ink Canvas/InkCanvasForClass.csproj': $CommunityRoot"
}
if (-not (Test-Path -LiteralPath $targetsPath -PathType Leaf)) {
    throw "The local UI.WPF.Modern MSBuild targets file is missing: $targetsPath"
}

try {
    $branch = (& git -C $CommunityRoot branch --show-current 2>$null).Trim()
    if ($branch -and $branch -ne "net6") {
        Write-Warning "The selected community checkout is on '$branch', not 'net6'. The selected working tree will still be built."
    }
}
catch {
    Write-Warning "Could not determine the selected community Git branch."
}

Write-Step "Build the production community SettingsWindow against this UI.WPF.Modern checkout"
$buildArguments = @(
    "build",
    $projectPath,
    "--configuration", "Debug",
    "-p:Platform=AnyCPU",
    "-p:RestorePackagesWithLockFile=false",
    "-p:RestoreLockedMode=false",
    "-p:UIWPFModernRoot=$uiRepositoryRoot",
    "-p:CustomAfterMicrosoftCommonTargets=$targetsPath"
)

Push-Location $CommunityRoot
try {
    & dotnet @buildArguments
    if ($LASTEXITCODE -ne 0) {
        throw "community/net6 build failed with exit code $LASTEXITCODE."
    }
}
finally {
    Pop-Location
}

$expectedExe = Join-Path $CommunityRoot "Ink Canvas\bin\Debug\AnyCPU\net6.0-windows10.0.19041.0\InkCanvasForClass.exe"
if (Test-Path -LiteralPath $expectedExe -PathType Leaf) {
    $sourceExe = $expectedExe
}
else {
    $debugOutput = Join-Path $CommunityRoot "Ink Canvas\bin\Debug"
    $sourceExe = Get-ChildItem -LiteralPath $debugOutput -Filter "InkCanvasForClass.exe" -File -Recurse |
        Where-Object { $_.FullName -match "net6\.0-windows10\.0\.19041\.0" } |
        Select-Object -First 1 -ExpandProperty FullName
}

if (-not $sourceExe -or -not (Test-Path -LiteralPath $sourceExe -PathType Leaf)) {
    throw "The community build succeeded but InkCanvasForClass.exe was not found under 'Ink Canvas/bin/Debug'."
}

Write-Step "Create an isolated test runtime"
$runtimeRoot = Join-Path $env:TEMP ("UI.WPF.Modern\CommunitySettingsWindowTest\" + [Guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $runtimeRoot -Force | Out-Null
$sourceOutputDirectory = Split-Path -Parent $sourceExe

Get-ChildItem -LiteralPath $sourceOutputDirectory -Force | ForEach-Object {
    Copy-Item -LiteralPath $_.FullName -Destination $runtimeRoot -Recurse -Force
}

# The production URI handler is intentionally opt-in. Enable it only in this disposable test copy.
$testSettings = '{"advanced":{"isEnableUriScheme":true}}'
[System.IO.File]::WriteAllText(
    (Join-Path $runtimeRoot "Settings.json"),
    $testSettings,
    [System.Text.UTF8Encoding]::new($false))

$runtimeExe = Join-Path $runtimeRoot "InkCanvasForClass.exe"
if (-not (Test-Path -LiteralPath $runtimeExe -PathType Leaf)) {
    throw "The isolated test runtime does not contain InkCanvasForClass.exe."
}

$uri = "icc://settings/$PageTag"
if (-not [string]::IsNullOrWhiteSpace($SettingKey)) {
    $uri += "?key=$([Uri]::EscapeDataString($SettingKey))"
}

Write-Step "Launch the real SettingsWindow"
Write-Output "Source: $CommunityRoot"
Write-Output "UI.WPF.Modern: $uiRepositoryRoot"
Write-Output "Page: $PageTag"
Write-Output "Runtime copy: $runtimeRoot"

Start-Process -FilePath $runtimeExe -ArgumentList @("--skip-mutex-check", $uri) -WorkingDirectory $runtimeRoot
Write-Output "Launched the production InkCanvasForClass.exe with $uri"
