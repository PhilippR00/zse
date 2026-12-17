<#
.SYNOPSIS
    1-Click ZSE Windows x64 Release Pipeline (BUG-050).
    Builds Unity Windows x64 (with SteamBuildPostProcessor verification), packages ZSE_Win64_<ver>.zip,
    generates release_manifest.json with SHA-256, builds ZSE_Setup.exe (Launcher/Installer),
    and optionally tags + uploads a GitHub Release via REST API.

.EXAMPLE
    .\Tools\Release\publish_release.ps1 -Version 0.1.0 -DryRun
.EXAMPLE
    .\Tools\Release\publish_release.ps1 -Version 0.1.1 -GitHubOwner PhilippR00 -GitHubRepo zse
#>
[CmdletBinding()]
param(
    [string]$Version = "",
    [string]$GitHubOwner = "PhilippR00",
    [string]$GitHubRepo = "zse",
    [string]$GitHubToken = "",
    [string]$ReleaseNotes = "ZSE Windows x64 Update",
    [switch]$SkipUnityBuild,
    [switch]$SkipLauncherBuild,
    [switch]$SelfContainedLauncher,
    [switch]$SkipUpload,
    [switch]$DryRun
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
$ProjectSettingsPath = Join-Path $RepoRoot "ProjectSettings\ProjectSettings.asset"
$CoopConfigPath = Join-Path $RepoRoot "Assets\_Project\Data\coop_raid.json"
$BuildsDir = Join-Path $RepoRoot "Builds"
$LauncherProject = Join-Path $RepoRoot "Tools\Launcher\ZSE.Launcher\ZSE.Launcher.csproj"

function Read-BundleVersion([string]$settingsPath) {
    $line = Select-String -Path $settingsPath -Pattern '^\s*bundleVersion:\s*(.+)$' | Select-Object -First 1
    if (-not $line) { throw "Could not find bundleVersion in $settingsPath" }
    return $line.Matches[0].Groups[1].Value.Trim()
}

function Set-BundleVersion([string]$settingsPath, [string]$newVersion) {
    $raw = [System.IO.File]::ReadAllText($settingsPath)
    $updated = [System.Text.RegularExpressions.Regex]::Replace(
        $raw,
        '(?m)^(\s*bundleVersion:\s*).*$',
        ('${1}' + $newVersion))
    [System.IO.File]::WriteAllText($settingsPath, $updated, (New-Object System.Text.UTF8Encoding($false)))
}

# 1. Resolve / update SemVer version
if ([string]::IsNullOrWhiteSpace($Version)) {
    $Version = Read-BundleVersion $ProjectSettingsPath
} else {
    $Version = $Version.Trim().TrimStart('v', 'V')
    if ($Version -notmatch '^\d+\.\d+\.\d+(-[0-9A-Za-z\.-]+)?$') {
        throw "Invalid SemVer version '$Version'. Expected e.g. 0.1.1"
    }
    $currentVer = Read-BundleVersion $ProjectSettingsPath
    if ($currentVer -ne $Version -and -not $DryRun) {
        Write-Host "[ZSE Release] Updating ProjectSettings bundleVersion: $currentVer -> $Version"
        Set-BundleVersion $ProjectSettingsPath $Version
    }
}

$ReleaseOutDir = Join-Path $RepoRoot ("Releases\" + $Version)
New-Item -ItemType Directory -Force -Path $ReleaseOutDir | Out-Null
Write-Host "[ZSE Release] Version: $Version | Output: $ReleaseOutDir"

# 2. Build Unity Windows x64 (triggers SteamBuildPostProcessor automatically)
if (-not $SkipUnityBuild) {
    Write-Host "[ZSE Release] Building Unity StandaloneWindows64 via Unity CLI..."
    $unityCmd = Get-Command unity -ErrorAction SilentlyContinue
    if (-not $unityCmd) {
        throw "Unity CLI ('unity') not found on PATH. Install Unity CLI or pass -SkipUnityBuild."
    }

    & unity build $RepoRoot --target StandaloneWindows64 --output (Join-Path $BuildsDir "zse.exe") --no-tail
    if ($LASTEXITCODE -ne 0) {
        throw "Unity Windows x64 build failed with exit code $LASTEXITCODE."
    }
}

# 3. Hard-verify build outputs (zse.exe, steam_appid.txt, steam_api64.dll)
$exePath = Join-Path $BuildsDir "zse.exe"
$steamAppIdPath = Join-Path $BuildsDir "steam_appid.txt"
if (-not (Test-Path $exePath)) {
    throw "Missing Windows x64 executable: $exePath"
}
if (-not (Test-Path $steamAppIdPath)) {
    throw "Missing steam_appid.txt next to zse.exe (SteamBuildPostProcessor check failed)."
}

$expectedAppId = "480"
if (Test-Path $CoopConfigPath) {
    $coopJson = Get-Content $CoopConfigPath -Raw | ConvertFrom-Json
    if ($coopJson.steamAppId) { $expectedAppId = [string]$coopJson.steamAppId }
}
$actualAppId = (Get-Content $steamAppIdPath -Raw).Trim()
if ($actualAppId -ne $expectedAppId) {
    throw "steam_appid.txt mismatch! Expected '$expectedAppId', found '$actualAppId'."
}

$steamDll = Get-ChildItem -Path $BuildsDir -Recurse -Filter "steam_api64.dll" -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $steamDll) {
    throw "Missing steam_api64.dll inside $BuildsDir! Steamworks.NET Windows x64 plugin is required."
}
Write-Host "[ZSE Release] Verified zse.exe, steam_appid.txt ($actualAppId), and $($steamDll.FullName)."

# 4. Package clean ZIP (excluding BackUpThisFolder & BurstDebugInformation)
$packageFileName = "ZSE_Win64_$Version.zip"
$packageZipPath = Join-Path $ReleaseOutDir $packageFileName
$stageDir = Join-Path $ReleaseOutDir "_stage_build"
if (Test-Path $stageDir) { Remove-Item -Recurse -Force $stageDir }
if (Test-Path $packageZipPath) { Remove-Item -Force $packageZipPath }
New-Item -ItemType Directory -Force -Path $stageDir | Out-Null

$excludedDirPatterns = @(
    "BackUpThisFolder_ButDontShipItWithYourGame",
    "BurstDebugInformation_DoNotShip"
)
Get-ChildItem -Path $BuildsDir | ForEach-Object {
    $name = $_.Name
    if ($name -like "*.zip") { return }
    foreach ($pat in $excludedDirPatterns) {
        if ($name -like "*$pat*") { return }
    }
    Copy-Item -Path $_.FullName -Destination (Join-Path $stageDir $name) -Recurse -Force
}

Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::CreateFromDirectory(
    $stageDir,
    $packageZipPath,
    [System.IO.Compression.CompressionLevel]::Optimal,
    $false)
Remove-Item -Recurse -Force $stageDir

$sha256 = (Get-FileHash -Path $packageZipPath -Algorithm SHA256).Hash.ToLowerInvariant()
$sizeBytes = (Get-Item $packageZipPath).Length
Write-Host "[ZSE Release] Packaged $packageFileName ($([Math]::Round($sizeBytes / 1MB, 2)) MB, SHA-256: $sha256)."

# 5. Write release_manifest.json
$manifestObj = [ordered]@{
    schemaVersion          = 1
    version                = $Version
    publishedAtUtc         = (Get-Date).ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ")
    packageFileName        = $packageFileName
    packageDownloadUrl     = "https://github.com/$GitHubOwner/$GitHubRepo/releases/download/v$Version/$packageFileName"
    packageSha256          = $sha256
    packageSizeBytes       = $sizeBytes
    executableRelativePath = "zse.exe"
    releaseNotes           = $ReleaseNotes
}
$manifestPath = Join-Path $ReleaseOutDir "release_manifest.json"
$manifestJson = ($manifestObj | ConvertTo-Json -Depth 4) + "`n"
[System.IO.File]::WriteAllText($manifestPath, $manifestJson, (New-Object System.Text.UTF8Encoding($false)))
Write-Host "[ZSE Release] Wrote $manifestPath."

# 6. Build ZSE_Setup.exe (Installer / Auto-Updater Launcher)
$setupExeOutPath = Join-Path $ReleaseOutDir "ZSE_Setup.exe"
if (-not $SkipLauncherBuild) {
    $launcherPublishDir = Join-Path $ReleaseOutDir "_launcher_publish"
    if (Test-Path $launcherPublishDir) { Remove-Item -Recurse -Force $launcherPublishDir }
    $selfContainedArg = if ($SelfContainedLauncher) { "true" } else { "false" }

    Write-Host "[ZSE Release] Publishing ZSE Launcher (self-contained=$selfContainedArg)..."
    & dotnet publish $LauncherProject -c Release -r win-x64 --self-contained $selfContainedArg `
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true `
        -p:Version=$Version -o $launcherPublishDir
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet publish for ZSE.Launcher failed with exit code $LASTEXITCODE."
    }

    $publishedLauncherExe = Join-Path $launcherPublishDir "ZSE_Launcher.exe"
    if (-not (Test-Path $publishedLauncherExe)) {
        throw "Expected published launcher at $publishedLauncherExe"
    }
    Copy-Item -Path $publishedLauncherExe -Destination $setupExeOutPath -Force

    # Emit configured launcher_config.json next to ZSE_Setup.exe
    $launcherCfgObj = [ordered]@{
        githubOwner         = $GitHubOwner
        githubRepo          = $GitHubRepo
        releaseApiBaseUrl   = "https://api.github.com"
        manifestAssetName   = "release_manifest.json"
        gameExeRelativePath = "zse.exe"
        authToken           = ""
        installDirectory    = ""
    }
    $launcherCfgPath = Join-Path $ReleaseOutDir "launcher_config.json"
    [System.IO.File]::WriteAllText($launcherCfgPath, (($launcherCfgObj | ConvertTo-Json -Depth 4) + "`n"), (New-Object System.Text.UTF8Encoding($false)))
    Remove-Item -Recurse -Force $launcherPublishDir
    Write-Host "[ZSE Release] Built $setupExeOutPath."
}

# 7. Tag & Upload to GitHub Releases (skipped on -DryRun or -SkipUpload)
if ($DryRun -or $SkipUpload) {
    Write-Host "[ZSE Release] DryRun/SkipUpload active — skipping git tag push and GitHub Release upload."
    Write-Host "[ZSE Release] Local artifacts ready in: $ReleaseOutDir"
    exit 0
}

if ([string]::IsNullOrWhiteSpace($GitHubToken)) {
    if ($env:ZSE_GITHUB_TOKEN) { $GitHubToken = $env:ZSE_GITHUB_TOKEN }
    elseif ($env:GITHUB_TOKEN) { $GitHubToken = $env:GITHUB_TOKEN }
}
if ([string]::IsNullOrWhiteSpace($GitHubToken)) {
    throw "No GitHub token supplied. Set -GitHubToken or `$env:ZSE_GITHUB_TOKEN (with repo/contents:write scope), or pass -SkipUpload."
}

$tagName = "v$Version"
Push-Location $RepoRoot
try {
    $remotes = & git remote
    if (-not ($remotes -contains "origin")) {
        throw "Git remote 'origin' is not configured in $RepoRoot. Run: git remote add origin https://github.com/$GitHubOwner/$GitHubRepo.git"
    }

    $existingTag = & git tag -l $tagName
    if ([string]::IsNullOrWhiteSpace($existingTag)) {
        & git tag -a $tagName -m "ZSE Release $tagName"
    }
    & git push origin main
    & git push origin $tagName
}
finally {
    Pop-Location
}

$headers = @{
    "Authorization"        = "Bearer $GitHubToken"
    "Accept"               = "application/vnd.github+json"
    "User-Agent"           = "ZSE-ReleasePipeline/1.0"
    "X-GitHub-Api-Version" = "2022-11-28"
}

$releaseApiUrl = "https://api.github.com/repos/$GitHubOwner/$GitHubRepo/releases"
$releaseBody = @{
    tag_name   = $tagName
    name       = "ZSE $tagName"
    body       = $ReleaseNotes
    draft      = $false
    prerelease = $false
} | ConvertTo-Json

Write-Host "[ZSE Release] Creating GitHub Release $tagName on $GitHubOwner/$GitHubRepo..."
[System.Net.ServicePointManager]::SecurityProtocol = [System.Net.SecurityProtocolType]::Tls12
$releaseBodyBytes = [System.Text.Encoding]::UTF8.GetBytes($releaseBody)
$releaseResp = Invoke-RestMethod -Method Post -Uri $releaseApiUrl -Headers $headers -Body $releaseBodyBytes -ContentType "application/json; charset=utf-8"
$uploadBaseUrl = ($releaseResp.upload_url -replace '\{\?name,label\}$', '')

$assetsToUpload = @(
    @{ Path = $manifestPath; ContentType = "application/json" },
    @{ Path = $packageZipPath; ContentType = "application/zip" }
)
if (Test-Path $setupExeOutPath) {
    $assetsToUpload += @{ Path = $setupExeOutPath; ContentType = "application/octet-stream" }
}

foreach ($asset in $assetsToUpload) {
    $fileName = [System.IO.Path]::GetFileName($asset.Path)
    $uploadUri = "${uploadBaseUrl}?name=$([System.Uri]::EscapeDataString($fileName))"
    Write-Host "[ZSE Release] Uploading $fileName..."
    Invoke-RestMethod -Method Post -Uri $uploadUri -Headers $headers -InFile $asset.Path -ContentType $asset.ContentType | Out-Null
}

Write-Host "[ZSE Release] Release $tagName published successfully: $($releaseResp.html_url)"
