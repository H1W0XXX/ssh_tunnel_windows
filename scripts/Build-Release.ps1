param(
    [switch]$KeepStaging
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$scriptDir = Split-Path -Parent $PSCommandPath
$projectRoot = Split-Path -Parent $scriptDir
$projectRoot = (Resolve-Path -LiteralPath $projectRoot).Path

$projectPath = Join-Path $projectRoot "SshTunnelProxy.csproj"
$releaseDir = Join-Path $projectRoot "release"
$stagingDir = Join-Path $projectRoot ".publish-staging"
$expectedReleaseDir = Join-Path $projectRoot "release"
$expectedStagingDir = Join-Path $projectRoot ".publish-staging"
$satelliteResourceLanguages = @("zh-CN")
$satelliteResourceLanguagesProperty = $satelliteResourceLanguages -join ";"

function Assert-ExactPath {
    param(
        [Parameter(Mandatory = $true)][string]$Actual,
        [Parameter(Mandatory = $true)][string]$Expected,
        [Parameter(Mandatory = $true)][string]$Name
    )

    if ($Actual -ne $Expected) {
        throw "Refusing to touch $Name. Expected '$Expected', got '$Actual'."
    }
}

function Clear-DirectoryContents {
    param([Parameter(Mandatory = $true)][string]$Path)

    $resolved = (Resolve-Path -LiteralPath $Path).Path
    Assert-ExactPath -Actual $resolved -Expected $expectedStagingDir -Name "staging directory"

    foreach ($item in Get-ChildItem -LiteralPath $resolved -Force) {
        if ((Split-Path -Parent $item.FullName) -ne $resolved) {
            throw "Refusing to remove '$($item.FullName)' because it is not a direct child of '$resolved'."
        }

        Remove-Item -LiteralPath $item.FullName -Recurse -Force -ErrorAction Stop
    }
}

function Test-FileUnlocked {
    param([Parameter(Mandatory = $true)][string]$Path)

    if (-not (Test-Path -LiteralPath $Path)) {
        return
    }

    try {
        $stream = [System.IO.File]::Open($Path, [System.IO.FileMode]::Open, [System.IO.FileAccess]::ReadWrite, [System.IO.FileShare]::None)
        $stream.Dispose()
    }
    catch {
        throw "Cannot overwrite '$Path'. Close the running app or any tool that is holding the exe, then run this script again."
    }
}

function Clear-ObsoleteSatelliteResourceDirectories {
    param(
        [Parameter(Mandatory = $true)][string]$Path,
        [Parameter(Mandatory = $true)][string]$ExpectedPath,
        [Parameter(Mandatory = $true)][string]$Name,
        [Parameter(Mandatory = $true)][string[]]$KeepLanguages
    )

    $resolved = (Resolve-Path -LiteralPath $Path).Path
    Assert-ExactPath -Actual $resolved -Expected $ExpectedPath -Name $Name

    foreach ($item in Get-ChildItem -LiteralPath $resolved -Directory -Force) {
        if ((Split-Path -Parent $item.FullName) -ne $resolved) {
            throw "Refusing to remove '$($item.FullName)' because it is not a direct child of '$resolved'."
        }

        if ($KeepLanguages -contains $item.Name) {
            continue
        }

        $muiFiles = @(Get-ChildItem -LiteralPath $item.FullName -File -Filter "*.dll.mui" -ErrorAction Stop)
        if ($muiFiles.Count -eq 0) {
            continue
        }

        Remove-Item -LiteralPath $item.FullName -Recurse -Force -ErrorAction Stop
    }
}

if (-not (Test-Path -LiteralPath $projectPath)) {
    throw "Project file not found: $projectPath"
}

New-Item -ItemType Directory -Path $releaseDir -Force | Out-Null
New-Item -ItemType Directory -Path $stagingDir -Force | Out-Null

$releaseDir = (Resolve-Path -LiteralPath $releaseDir).Path
$stagingDir = (Resolve-Path -LiteralPath $stagingDir).Path
Assert-ExactPath -Actual $releaseDir -Expected $expectedReleaseDir -Name "release directory"
Assert-ExactPath -Actual $stagingDir -Expected $expectedStagingDir -Name "staging directory"

if (-not $env:NUGET_PACKAGES) {
    $env:NUGET_PACKAGES = Join-Path $projectRoot ".nuget-packages"
}

Clear-DirectoryContents -Path $stagingDir

& dotnet publish $projectPath `
    -c Release `
    -r win-x64 `
    --self-contained true `
    -p:EnableNativeAot=true `
    -p:PublishAot=true `
    -p:WindowsAppSDKSelfContained=true `
    -p:PublishSingleFile=false `
    -p:SatelliteResourceLanguages=$satelliteResourceLanguagesProperty `
    -p:DebugType=None `
    -p:DebugSymbols=false `
    -o $stagingDir `
    -v:minimal

if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish failed with exit code $LASTEXITCODE."
}

$sourceExe = Join-Path $stagingDir "SshTunnelProxy.exe"
$targetExe = Join-Path $releaseDir "SshTunnelProxy.exe"

if (-not (Test-Path -LiteralPath $sourceExe)) {
    throw "Published exe not found: $sourceExe"
}

Clear-ObsoleteSatelliteResourceDirectories -Path $stagingDir -ExpectedPath $expectedStagingDir -Name "staging directory" -KeepLanguages $satelliteResourceLanguages
Test-FileUnlocked -Path $targetExe
Clear-ObsoleteSatelliteResourceDirectories -Path $releaseDir -ExpectedPath $expectedReleaseDir -Name "release directory" -KeepLanguages $satelliteResourceLanguages
foreach ($item in Get-ChildItem -LiteralPath $stagingDir -Force) {
    if ((Split-Path -Parent $item.FullName) -ne $stagingDir) {
        throw "Refusing to copy '$($item.FullName)' because it is not a direct child of '$stagingDir'."
    }

    Copy-Item -LiteralPath $item.FullName -Destination $releaseDir -Recurse -Force -ErrorAction Stop
}

if (-not $KeepStaging) {
    Clear-DirectoryContents -Path $stagingDir
    Remove-Item -LiteralPath $stagingDir -Force -ErrorAction Stop
}

Write-Host "Built release exe:"
Write-Host $targetExe
Write-Host "Native AOT publish output was copied into the release directory."
