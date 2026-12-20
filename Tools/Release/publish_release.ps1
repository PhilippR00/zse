<#
.SYNOPSIS
    1-Click ZSE Windows x64 Delta-Release Pipeline (Schema v2).
    Builds Unity Windows x64 (with SteamBuildPostProcessor verification),
    packs 64-KB content-addressed delta chunks via Tools/Release/ZSE.Packer
    (ZSE_Delta_<ver>.pack + ZSE_Chunks_<ver>.json.gz), writes schemaVersion 2
    release_manifest.json, conditionally rebuilds ZSE_Setup.exe only when
    Tools/Launcher/ or ZSE_DesktopIcon.ico changed, and optionally tags + uploads
    a GitHub Release via REST API.

.EXAMPLE
    .\Tools\Release\publish_release.ps1 -Version 0.5.4 -DryRun -SkipUnityBuild
.EXAMPLE
    .\Tools\Release\publish_release.ps1 -Version 0.5.4 -UploadFullZip
.EXAMPLE
    .\Tools\Release\publish_release.ps1 -Version 0.5.5 -GitHubOwner PhilippR00 -GitHubRepo zse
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
    [switch]$ForceLauncherBuild,
    [switch]$SelfContainedLauncher,
    [switch]$UploadFullZip,
    [switch]$FullBaseline,
    [string]$PreviousIndexPath = "",
    [string]$PreviousManifestPath = "",
    [string]$BuildsDir = "",
    [string]$OutputDir = "",
    [switch]$SkipUpload,
    [switch]$DryRun
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
$ProjectSettingsPath = Join-Path $RepoRoot "ProjectSettings\ProjectSettings.asset"
$CoopConfigPath = Join-Path $RepoRoot "Assets\_Project\Data\coop_raid.json"
$ResolvedBuildsDir = if ([string]::IsNullOrWhiteSpace($BuildsDir)) { Join-Path $RepoRoot "Builds" } else { (Resolve-Path $BuildsDir).Path }
$LauncherDir = Join-Path $RepoRoot "Tools\Launcher"
$LauncherProject = Join-Path $RepoRoot "Tools\Launcher\ZSE.Launcher\ZSE.Launcher.csproj"
$LauncherIconPath = Join-Path $RepoRoot "Docs\Art\Logo\ZSE_DesktopIcon.ico"
$LauncherKeyArtPath = Join-Path $RepoRoot "Docs\Art\ZSE_KeyArt_Vorstadt.png"
$LauncherTitleLogoPath = Join-Path $RepoRoot "Assets\_Project\Art\UI\T_UI_ZseTitleLogo.png"
$PackerProject = Join-Path $RepoRoot "Tools\Release\ZSE.Packer\ZSE.Packer.csproj"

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

function Get-EffectiveGitHubToken([string]$explicitToken) {
    if (-not [string]::IsNullOrWhiteSpace($explicitToken)) {
        return $explicitToken.Trim()
    }
    if ($env:ZSE_GITHUB_TOKEN) {
        return $env:ZSE_GITHUB_TOKEN.Trim()
    }
    if ($env:GITHUB_TOKEN) {
        return $env:GITHUB_TOKEN.Trim()
    }
    return ""
}

function Compute-LauncherInputHash([string]$repoRootPath, [string]$launcherRootPath, [string[]]$extraAssetPaths) {
    $files = New-Object System.Collections.Generic.List[object]

    if (Test-Path $launcherRootPath) {
        $allLauncherFiles = Get-ChildItem -Path $launcherRootPath -Recurse -File
        foreach ($f in $allLauncherFiles) {
            $relFromRepo = $f.FullName.Substring($repoRootPath.Length).TrimStart('\', '/').Replace('\', '/')
            if ($relFromRepo -match '(^|/)(bin|obj)(/|$)') {
                continue
            }
            if ($relFromRepo -match '\.(user|suo)$') {
                continue
            }
            $files.Add([PSCustomObject]@{ RelPath = $relFromRepo; FullPath = $f.FullName })
        }
    }

    foreach ($assetPath in $extraAssetPaths) {
        if (-not [string]::IsNullOrWhiteSpace($assetPath) -and (Test-Path $assetPath)) {
            $assetRel = $assetPath.Substring($repoRootPath.Length).TrimStart('\', '/').Replace('\', '/')
            $files.Add([PSCustomObject]@{ RelPath = $assetRel; FullPath = $assetPath })
        }
    }

    $sorted = $files | Sort-Object -Property @{ Expression = { $_.RelPath.ToLowerInvariant() } }, @{ Expression = { $_.RelPath } }

    $sha256 = [System.Security.Cryptography.SHA256]::Create()
    try {
        $cryptoStream = New-Object System.Security.Cryptography.CryptoStream(
            [System.IO.Stream]::Null,
            $sha256,
            [System.Security.Cryptography.CryptoStreamMode]::Write)
        try {
            $utf8 = New-Object System.Text.UTF8Encoding($false)
            foreach ($entry in $sorted) {
                $bytes = [System.IO.File]::ReadAllBytes($entry.FullPath)
                $header = $utf8.GetBytes($entry.RelPath + "`0" + $bytes.Length.ToString() + "`0")
                $cryptoStream.Write($header, 0, $header.Length)
                if ($bytes.Length -gt 0) {
                    $cryptoStream.Write($bytes, 0, $bytes.Length)
                }
            }
            $cryptoStream.FlushFinalBlock()
        }
        finally {
            $cryptoStream.Dispose()
        }

        $hashBytes = $sha256.Hash
        $sb = New-Object System.Text.StringBuilder(64)
        foreach ($b in $hashBytes) {
            [void]$sb.Append($b.ToString("x2"))
        }
        return $sb.ToString()
    }
    finally {
        $sha256.Dispose()
    }
}

function Invoke-GitHubAssetDownload([string]$url, [string]$destPath, [bool]$isApiAsset, [string]$token) {
    [System.Net.ServicePointManager]::SecurityProtocol = [System.Net.SecurityProtocolType]::Tls12
    $dlHeaders = @{
        "User-Agent" = "ZSE-ReleasePipeline/2.0"
    }
    if ($isApiAsset) {
        $dlHeaders["Accept"] = "application/octet-stream"
    }
    if (-not [string]::IsNullOrWhiteSpace($token) -and $isApiAsset) {
        $dlHeaders["Authorization"] = "Bearer $token"
    }
    Invoke-WebRequest -Uri $url -Headers $dlHeaders -OutFile $destPath -UseBasicParsing
}

function Try-FetchPreviousReleaseFromGitHub(
    [string]$owner,
    [string]$repo,
    [string]$token,
    [string]$scratchDir,
    [bool]$needIndex) {
    $result = [PSCustomObject]@{
        ManifestObj = $null
        IndexPath   = ""
    }

    [System.Net.ServicePointManager]::SecurityProtocol = [System.Net.SecurityProtocolType]::Tls12
    $apiHeaders = @{
        "Accept"               = "application/vnd.github+json"
        "User-Agent"           = "ZSE-ReleasePipeline/2.0"
        "X-GitHub-Api-Version" = "2022-11-28"
    }
    if (-not [string]::IsNullOrWhiteSpace($token)) {
        $apiHeaders["Authorization"] = "Bearer $token"
    }

    $latestUri = "https://api.github.com/repos/$owner/$repo/releases/latest"
    try {
        Write-Host "[ZSE Release] Fetching previous release metadata from $latestUri..."
        $latestResp = Invoke-RestMethod -Method Get -Uri $latestUri -Headers $apiHeaders
    }
    catch {
        Write-Host "[ZSE Release] No previous GitHub release available ($($_.Exception.Message))."
        return $result
    }

    if (-not $latestResp -or -not $latestResp.assets) {
        Write-Host "[ZSE Release] Latest GitHub release has no assets."
        return $result
    }

    New-Item -ItemType Directory -Force -Path $scratchDir | Out-Null
    $hasToken = -not [string]::IsNullOrWhiteSpace($token)

    $manifestAsset = $latestResp.assets | Where-Object { $_.name -eq "release_manifest.json" } | Select-Object -First 1
    if (-not $manifestAsset) {
        Write-Host "[ZSE Release] Previous release does not contain release_manifest.json."
        return $result
    }

    $prevManifestFile = Join-Path $scratchDir "prev_release_manifest.json"
    $manifestIsApi = $hasToken -and (-not [string]::IsNullOrWhiteSpace([string]$manifestAsset.url))
    $manifestUrl = if ($manifestIsApi) { [string]$manifestAsset.url } else { [string]$manifestAsset.browser_download_url }

    try {
        Invoke-GitHubAssetDownload -url $manifestUrl -destPath $prevManifestFile -isApiAsset $manifestIsApi -token $token
        $prevManifestObj = Get-Content $prevManifestFile -Raw -Encoding UTF8 | ConvertFrom-Json
        $result.ManifestObj = $prevManifestObj
    }
    catch {
        Write-Host "[ZSE Release] Could not download/parse previous release_manifest.json ($($_.Exception.Message))."
        return $result
    }

    if (-not $needIndex) {
        return $result
    }

    $hasDeltaProp = $null -ne $result.ManifestObj.PSObject.Properties["delta"]
    if (-not $hasDeltaProp -or $null -eq $result.ManifestObj.delta) {
        Write-Host "[ZSE Release] Previous release v$($result.ManifestObj.version) is schema v1 (no delta index) - falling back to --full-baseline."
        return $result
    }

    $prevIndexName = [string]$result.ManifestObj.delta.indexFileName
    $prevIndexSha = ([string]$result.ManifestObj.delta.indexSha256).ToLowerInvariant()
    if ([string]::IsNullOrWhiteSpace($prevIndexName)) {
        return $result
    }

    $indexAsset = $latestResp.assets | Where-Object { $_.name -eq $prevIndexName } | Select-Object -First 1
    $indexIsApi = $false
    $indexUrl = ""
    if ($indexAsset) {
        $indexIsApi = $hasToken -and (-not [string]::IsNullOrWhiteSpace([string]$indexAsset.url))
        $indexUrl = if ($indexIsApi) { [string]$indexAsset.url } else { [string]$indexAsset.browser_download_url }
    } elseif ($result.ManifestObj.delta.indexDownloadUrl) {
        $indexUrl = [string]$result.ManifestObj.delta.indexDownloadUrl
    }

    if ([string]::IsNullOrWhiteSpace($indexUrl)) {
        Write-Host "[ZSE Release] Previous delta index asset '$prevIndexName' not found - falling back to --full-baseline."
        return $result
    }

    $prevIndexFile = Join-Path $scratchDir $prevIndexName
    try {
        Write-Host "[ZSE Release] Downloading previous chunk index '$prevIndexName'..."
        Invoke-GitHubAssetDownload -url $indexUrl -destPath $prevIndexFile -isApiAsset $indexIsApi -token $token
        if (-not [string]::IsNullOrWhiteSpace($prevIndexSha)) {
            $actualSha = (Get-FileHash -Path $prevIndexFile -Algorithm SHA256).Hash.ToLowerInvariant()
            if ($actualSha -ne $prevIndexSha) {
                Write-Host "[ZSE Release] WARNING: Previous index SHA-256 mismatch ($actualSha != $prevIndexSha) - falling back to --full-baseline."
                return $result
            }
        }
        $result.IndexPath = $prevIndexFile
        Write-Host "[ZSE Release] Loaded verified previous chunk index from v$($result.ManifestObj.version)."
    }
    catch {
        Write-Host "[ZSE Release] Could not download previous chunk index ($($_.Exception.Message)) - falling back to --full-baseline."
    }

    return $result
}

# 1. Resolve / update SemVer version
if ([string]::IsNullOrWhiteSpace($Version)) {
    $Version = Read-BundleVersion $ProjectSettingsPath
} else {
    $Version = $Version.Trim().TrimStart('v', 'V')
    if ($Version -notmatch '^\d+\.\d+\.\d+(-[0-9A-Za-z\.-]+)?$') {
        throw "Invalid SemVer version '$Version'. Expected e.g. 0.5.4"
    }
    $currentVer = Read-BundleVersion $ProjectSettingsPath
    if ($currentVer -ne $Version -and -not $DryRun) {
        Write-Host "[ZSE Release] Updating ProjectSettings bundleVersion: $currentVer -> $Version"
        Set-BundleVersion $ProjectSettingsPath $Version
    }
}

$ReleaseOutDir = if ([string]::IsNullOrWhiteSpace($OutputDir)) {
    Join-Path $RepoRoot ("Releases\" + $Version)
} else {
    $OutputDir
}
New-Item -ItemType Directory -Force -Path $ReleaseOutDir | Out-Null
$tagName = "v$Version"
$downloadBaseUrl = "https://github.com/$GitHubOwner/$GitHubRepo/releases/download/$tagName"
$EffectiveToken = Get-EffectiveGitHubToken $GitHubToken

Write-Host "[ZSE Release] Version: $Version | Builds: $ResolvedBuildsDir | Output: $ReleaseOutDir"

# 2. Build Unity Windows x64 (triggers SteamBuildPostProcessor automatically)
if (-not $SkipUnityBuild) {
    Write-Host "[ZSE Release] Building Unity StandaloneWindows64 via Unity CLI..."
    $unityCmd = Get-Command unity -ErrorAction SilentlyContinue
    if (-not $unityCmd) {
        throw "Unity CLI ('unity') not found on PATH. Install Unity CLI or pass -SkipUnityBuild."
    }

    & unity build $RepoRoot --target StandaloneWindows64 --output (Join-Path $ResolvedBuildsDir "zse.exe") --no-tail
    if ($LASTEXITCODE -ne 0) {
        throw "Unity Windows x64 build failed with exit code $LASTEXITCODE."
    }
}

# 3. Hard-verify build outputs (zse.exe, steam_appid.txt, steam_api64.dll)
$exePath = Join-Path $ResolvedBuildsDir "zse.exe"
$steamAppIdPath = Join-Path $ResolvedBuildsDir "steam_appid.txt"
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

$steamDll = Get-ChildItem -Path $ResolvedBuildsDir -Recurse -Filter "steam_api64.dll" -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $steamDll) {
    throw "Missing steam_api64.dll inside $ResolvedBuildsDir! Steamworks.NET Windows x64 plugin is required."
}
Write-Host "[ZSE Release] Verified zse.exe, steam_appid.txt ($actualAppId), and $($steamDll.FullName)."

# 4. Resolve previous delta index & previous release_manifest.json (local override or GitHub releases/latest)
$prevScratchDir = Join-Path $ReleaseOutDir "_prev_release"
$resolvedPrevIndexPath = ""
$prevManifestObj = $null

if (-not [string]::IsNullOrWhiteSpace($PreviousManifestPath)) {
    if (-not (Test-Path $PreviousManifestPath)) {
        throw "PreviousManifestPath not found: $PreviousManifestPath"
    }
    $prevManifestObj = Get-Content $PreviousManifestPath -Raw -Encoding UTF8 | ConvertFrom-Json
}

if (-not [string]::IsNullOrWhiteSpace($PreviousIndexPath)) {
    if (-not (Test-Path $PreviousIndexPath)) {
        throw "PreviousIndexPath not found: $PreviousIndexPath"
    }
    $resolvedPrevIndexPath = (Resolve-Path $PreviousIndexPath).Path
    if ($null -eq $prevManifestObj) {
        $siblingManifest = Join-Path (Split-Path -Parent $resolvedPrevIndexPath) "release_manifest.json"
        if (Test-Path $siblingManifest) {
            $prevManifestObj = Get-Content $siblingManifest -Raw -Encoding UTF8 | ConvertFrom-Json
        }
    }
    Write-Host "[ZSE Release] Using local previous chunk index: $resolvedPrevIndexPath"
} else {
    $needPrevIndex = -not $FullBaseline
    $fetchedPrev = Try-FetchPreviousReleaseFromGitHub `
        -owner $GitHubOwner `
        -repo $GitHubRepo `
        -token $EffectiveToken `
        -scratchDir $prevScratchDir `
        -needIndex $needPrevIndex
    if ($null -eq $prevManifestObj -and $null -ne $fetchedPrev.ManifestObj) {
        $prevManifestObj = $fetchedPrev.ManifestObj
    }
    if ($needPrevIndex -and -not [string]::IsNullOrWhiteSpace($fetchedPrev.IndexPath)) {
        $resolvedPrevIndexPath = $fetchedPrev.IndexPath
    }
}

# 5. Run ZSE.Packer to generate ZSE_Delta_<ver>.pack + ZSE_Chunks_<ver>.json.gz
Write-Host "[ZSE Release] Building ZSE.Packer..."
& dotnet build $PackerProject -c Release --nologo
if ($LASTEXITCODE -ne 0) {
    throw "dotnet build for ZSE.Packer failed with exit code $LASTEXITCODE."
}

$statsJsonPath = Join-Path $ReleaseOutDir "_packer_stats.json"
$packerArgs = @(
    "run", "--project", $PackerProject, "-c", "Release", "--no-build", "--",
    "--input", $ResolvedBuildsDir,
    "--output", $ReleaseOutDir,
    "--version", $Version,
    "--download-base-url", $downloadBaseUrl,
    "--release-tag", $tagName,
    "--exclude-dir", "BackUpThisFolder_ButDontShipItWithYourGame",
    "--exclude-dir", "BurstDebugInformation_DoNotShip",
    "--stats-json", $statsJsonPath
)

if ($FullBaseline -or [string]::IsNullOrWhiteSpace($resolvedPrevIndexPath)) {
    $packerArgs += "--full-baseline"
} else {
    $packerArgs += @("--previous-index", $resolvedPrevIndexPath)
}

Write-Host "[ZSE Release] Running ZSE.Packer..."
& dotnet @packerArgs
if ($LASTEXITCODE -ne 0) {
    throw "ZSE.Packer failed with exit code $LASTEXITCODE."
}

$packStats = Get-Content $statsJsonPath -Raw -Encoding UTF8 | ConvertFrom-Json
Remove-Item -Force $statsJsonPath -ErrorAction SilentlyContinue
if (Test-Path $prevScratchDir) {
    Remove-Item -Recurse -Force $prevScratchDir -ErrorAction SilentlyContinue
}

# 6. Optional transitional Full ZIP (-UploadFullZip only)
$packageFileName = ""
$packageZipPath = ""
$packageDownloadUrl = ""
$packageSha256 = ""
$packageSizeBytes = 0L

if ($UploadFullZip) {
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
    Get-ChildItem -Path $ResolvedBuildsDir | ForEach-Object {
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

    $packageSha256 = (Get-FileHash -Path $packageZipPath -Algorithm SHA256).Hash.ToLowerInvariant()
    $packageSizeBytes = (Get-Item $packageZipPath).Length
    $packageDownloadUrl = "$downloadBaseUrl/$packageFileName"
    Write-Host "[ZSE Release] Transitional -UploadFullZip packaged $packageFileName ($([Math]::Round($packageSizeBytes / 1MB, 2)) MB)."
}

function Escape-CurlConfigValue([string]$value) {
    if ($null -eq $value) { return "" }
    return $value.Replace('\', '\\').Replace('"', '\"').Replace("`r", "").Replace("`n", "")
}

function Invoke-GitHubAssetUploadCurl([string]$uploadUri, [string]$filePath, [string]$contentType, [string]$token) {
    $curlCmd = Get-Command curl.exe -ErrorAction SilentlyContinue
    if (-not $curlCmd) {
        throw "curl.exe not found on PATH. Windows 10/11 includes curl.exe for reliable >200 MB streaming uploads."
    }

    $respFile = [System.IO.Path]::GetTempFileName()
    $cfgFile = [System.IO.Path]::GetTempFileName()
    try {
        # Write curl config as BOM-free UTF-8 temp file (avoids PowerShell 5.1 stdin BOM bug while keeping token out of CLI args).
        $configLines = @(
            "url = `"$(Escape-CurlConfigValue $uploadUri)`"",
            "request = `"POST`"",
            "header = `"Authorization: Bearer $(Escape-CurlConfigValue $token)`"",
            "header = `"Accept: application/vnd.github+json`"",
            "header = `"User-Agent: ZSE-ReleasePipeline/2.0`"",
            "header = `"X-GitHub-Api-Version: 2022-11-28`"",
            "header = `"Content-Type: $(Escape-CurlConfigValue $contentType)`"",
            "header = `"Expect:`""
        )
        $configPayload = ($configLines -join "`n") + "`n"
        [System.IO.File]::WriteAllBytes($cfgFile, [System.Text.Encoding]::UTF8.GetBytes($configPayload))

        $httpCodeRaw = & $curlCmd.Source --silent --show-error --retry 3 --http1.1 --config $cfgFile --data-binary "@$filePath" --output $respFile --write-out "%{http_code}"
        $curlExit = $LASTEXITCODE

        $httpCode = ($httpCodeRaw | Out-String).Trim()
        if ($curlExit -ne 0) {
            $errBody = if (Test-Path $respFile) { [System.IO.File]::ReadAllText($respFile, [System.Text.Encoding]::UTF8) } else { "" }
            throw "curl.exe upload failed for '$([System.IO.Path]::GetFileName($filePath))' (exit $curlExit, HTTP $httpCode). $errBody"
        }

        $statusInt = 0
        if (-not [int]::TryParse($httpCode, [ref]$statusInt) -or $statusInt -lt 200 -or $statusInt -ge 300) {
            $errBody = if (Test-Path $respFile) { [System.IO.File]::ReadAllText($respFile, [System.Text.Encoding]::UTF8) } else { "" }
            throw "GitHub asset upload failed for '$([System.IO.Path]::GetFileName($filePath))' (HTTP $httpCode). $errBody"
        }
    }
    finally {
        if (Test-Path $cfgFile) {
            Remove-Item -Force $cfgFile -ErrorAction SilentlyContinue
        }
        if (Test-Path $respFile) {
            Remove-Item -Force $respFile -ErrorAction SilentlyContinue
        }
    }
}

# 7. Deterministic launcherInputHash & conditional ZSE_Setup.exe build
$launcherInputHash = Compute-LauncherInputHash `
    -repoRootPath $RepoRoot `
    -launcherRootPath $LauncherDir `
    -extraAssetPaths @($LauncherIconPath, $LauncherKeyArtPath, $LauncherTitleLogoPath)
Write-Host "[ZSE Release] Launcher inputHash: $launcherInputHash"

$prevLauncher = $null
if ($null -ne $prevManifestObj -and ($null -ne $prevManifestObj.PSObject.Properties["launcher"]) -and ($null -ne $prevManifestObj.launcher)) {
    $prevLauncher = $prevManifestObj.launcher
}

$setupExeOutPath = Join-Path $ReleaseOutDir "ZSE_Setup.exe"
$launcherMeta = $null
$uploadLauncherAsset = $false

$canReusePrevLauncher = (
    ($null -ne $prevLauncher) -and
    (-not [string]::IsNullOrWhiteSpace([string]$prevLauncher.inputHash)) -and
    (([string]$prevLauncher.inputHash).ToLowerInvariant() -eq $launcherInputHash) -and
    (-not [string]::IsNullOrWhiteSpace([string]$prevLauncher.downloadUrl)) -and
    (-not [string]::IsNullOrWhiteSpace([string]$prevLauncher.sha256))
)

if ($SkipLauncherBuild) {
    Write-Host "[ZSE Release] -SkipLauncherBuild active - skipping ZSE_Setup.exe build."
    if ($null -ne $prevLauncher) {
        $launcherMeta = [ordered]@{
            version     = [string]$prevLauncher.version
            inputHash   = [string]$prevLauncher.inputHash
            assetName   = if ($prevLauncher.assetName) { [string]$prevLauncher.assetName } else { "ZSE_Setup.exe" }
            downloadUrl = [string]$prevLauncher.downloadUrl
            sizeBytes   = [long]$prevLauncher.sizeBytes
            sha256      = ([string]$prevLauncher.sha256).ToLowerInvariant()
        }
    }
} elseif ($canReusePrevLauncher -and (-not $ForceLauncherBuild)) {
    Write-Host "[ZSE Release] Launcher unchanged (inputHash matches v$($prevLauncher.version)) - reusing previous ZSE_Setup.exe, skipping rebuild/upload."
    $launcherMeta = [ordered]@{
        version     = [string]$prevLauncher.version
        inputHash   = [string]$prevLauncher.inputHash
        assetName   = if ($prevLauncher.assetName) { [string]$prevLauncher.assetName } else { "ZSE_Setup.exe" }
        downloadUrl = [string]$prevLauncher.downloadUrl
        sizeBytes   = [long]$prevLauncher.sizeBytes
        sha256      = ([string]$prevLauncher.sha256).ToLowerInvariant()
    }
} else {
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

    $launcherSha = (Get-FileHash -Path $setupExeOutPath -Algorithm SHA256).Hash.ToLowerInvariant()
    $launcherSize = (Get-Item $setupExeOutPath).Length
    $launcherMeta = [ordered]@{
        version     = $Version
        inputHash   = $launcherInputHash
        assetName   = "ZSE_Setup.exe"
        downloadUrl = "$downloadBaseUrl/ZSE_Setup.exe"
        sizeBytes   = $launcherSize
        sha256      = $launcherSha
    }
    $uploadLauncherAsset = $true
    Write-Host "[ZSE Release] Built $setupExeOutPath ($([Math]::Round($launcherSize / 1MB, 2)) MB, SHA-256: $launcherSha)."
}

# 8. Write schemaVersion 2 release_manifest.json
$deltaObj = [ordered]@{
    indexFileName    = [string]$packStats.indexFileName
    indexDownloadUrl = [string]$packStats.indexDownloadUrl
    indexSizeBytes   = [long]$packStats.indexSizeBytes
    indexSha256      = ([string]$packStats.indexSha256).ToLowerInvariant()
    chunkSizeBytes   = [int]$packStats.chunkSizeBytes
}
if (-not [string]::IsNullOrWhiteSpace([string]$packStats.baselineVersion)) {
    $deltaObj["baselineVersion"] = [string]$packStats.baselineVersion
}

$manifestObj = [ordered]@{
    schemaVersion          = 2
    version                = $Version
    publishedAtUtc         = (Get-Date).ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ")
    executableRelativePath = "zse.exe"
    releaseNotes           = $ReleaseNotes
    delta                  = $deltaObj
}

if ($UploadFullZip) {
    $manifestObj["packageFileName"] = $packageFileName
    $manifestObj["packageDownloadUrl"] = $packageDownloadUrl
    $manifestObj["packageSha256"] = $packageSha256
    $manifestObj["packageSizeBytes"] = $packageSizeBytes
}

if ($null -ne $launcherMeta) {
    $manifestObj["launcher"] = $launcherMeta
}

$manifestPath = Join-Path $ReleaseOutDir "release_manifest.json"
$manifestJson = ($manifestObj | ConvertTo-Json -Depth 6) + "`n"
[System.IO.File]::WriteAllText($manifestPath, $manifestJson, (New-Object System.Text.UTF8Encoding($false)))
Write-Host "[ZSE Release] Wrote schema v2 manifest: $manifestPath."

# 9. Tag & Upload to GitHub Releases (skipped on -DryRun or -SkipUpload)
if ($DryRun -or $SkipUpload) {
    Write-Host "[ZSE Release] DryRun/SkipUpload active - skipping git tag push and GitHub Release upload."
    Write-Host "[ZSE Release] Local artifacts ready in: $ReleaseOutDir"
    exit 0
}

if ([string]::IsNullOrWhiteSpace($EffectiveToken)) {
    throw "No GitHub token supplied. Set -GitHubToken or `$env:ZSE_GITHUB_TOKEN (with repo/contents:write scope), or pass -SkipUpload."
}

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
    "Authorization"        = "Bearer $EffectiveToken"
    "Accept"               = "application/vnd.github+json"
    "User-Agent"           = "ZSE-ReleasePipeline/2.0"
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

# Upload payload assets BEFORE release_manifest.json so clients never see a manifest pointing to missing assets
$assetsToUpload = @()
if (-not [string]::IsNullOrWhiteSpace([string]$packStats.packFilePath) -and (Test-Path ([string]$packStats.packFilePath)) -and ((Get-Item ([string]$packStats.packFilePath)).Length -gt 0)) {
    $assetsToUpload += @{ Path = [string]$packStats.packFilePath; ContentType = "application/octet-stream" }
}
$assetsToUpload += @{ Path = [string]$packStats.indexFilePath; ContentType = "application/gzip" }

if ($UploadFullZip -and (Test-Path $packageZipPath)) {
    $assetsToUpload += @{ Path = $packageZipPath; ContentType = "application/zip" }
}
if ($uploadLauncherAsset -and (Test-Path $setupExeOutPath)) {
    $assetsToUpload += @{ Path = $setupExeOutPath; ContentType = "application/octet-stream" }
}
$assetsToUpload += @{ Path = $manifestPath; ContentType = "application/json" }

foreach ($asset in $assetsToUpload) {
    $fileName = [System.IO.Path]::GetFileName($asset.Path)
    $fileSizeMb = [Math]::Round(((Get-Item $asset.Path).Length / 1MB), 2)
    $uploadUri = "${uploadBaseUrl}?name=$([System.Uri]::EscapeDataString($fileName))"
    Write-Host "[ZSE Release] Uploading $fileName ($fileSizeMb MB via curl.exe streaming)..."
    Invoke-GitHubAssetUploadCurl -uploadUri $uploadUri -filePath $asset.Path -contentType $asset.ContentType -token $EffectiveToken
}

Write-Host "[ZSE Release] Release $tagName published successfully: $($releaseResp.html_url)"
