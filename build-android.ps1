# Android debug/release build.
# Usage (from the repo root):
#   powershell -File build-android.ps1
#   powershell -File build-android.ps1 -Install
#   powershell -File build-android.ps1 -Release
#   powershell -File build-android.ps1 -Screenshots
# -Screenshots builds the English store-capture APK
# (com.siarheikuchuk.butil.screenshots). It is not a release.
# Debug APK: Output/butil_android_debug.apk (F-Droid flavor)
# Release: Output/butil_<version>_android.apk (standalone, F-Droid flavor),
#   android_google.aab, android_rustore.aab, android_huawei.aab
# Release reads CHANGELOG.md when -VersionName is omitted.
# Signing uses ANDROID_KEYSTORE_FILE, ANDROID_KEYSTORE_PASSWORD,
# ANDROID_KEY_ALIAS, and ANDROID_KEY_PASSWORD when they are set.

param(
    [switch]$Install,
    [switch]$Release,
    [switch]$Screenshots,
    [string]$VersionName = "",
    [string]$VersionCode = ""
)

$ErrorActionPreference = "Stop"
$ProjectRoot = $PSScriptRoot
$AndroidRoot = Join-Path $ProjectRoot "sources\android"

function Find-JavaHome {
    $candidates = @(
        $env:JAVA_HOME,
        "C:\Program Files\Android\openjdk\jdk-21.0.8",
        "C:\Program Files\Android\openjdk\jdk-17.0.14",
        "C:\Program Files\Microsoft\jdk-21.0.8-hotspot",
        "C:\Program Files\Eclipse Adoptium\jdk-21*"
    )
    foreach ($c in $candidates) {
        if ([string]::IsNullOrWhiteSpace($c)) { continue }
        $resolved = Get-Item $c -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($null -eq $resolved) { continue }
        $java = Join-Path $resolved.FullName "bin\java.exe"
        if (Test-Path $java) { return $resolved.FullName }
    }
    throw "JDK 17+ not found. Install a JDK or set JAVA_HOME."
}

function Find-AndroidSdk {
    $candidates = @(
        $env:ANDROID_HOME,
        $env:ANDROID_SDK_ROOT,
        "${env:LOCALAPPDATA}\Android\Sdk",
        "${env:LOCALAPPDATA}\BUtilAndroidSdk",
        "${env:LOCALAPPDATA}\FtpsServerAndroidSdk"
    )
    foreach ($c in $candidates) {
        if ([string]::IsNullOrWhiteSpace($c)) { continue }
        if (Test-Path (Join-Path $c "platforms")) { return $c }
    }
    throw "Android SDK not found. Set ANDROID_HOME to your SDK directory."
}

function Invoke-Gradle([string[]]$Tasks, [string[]]$ExtraArgs = @()) {
    $gradleArgs = @("--no-daemon") + $Tasks + $ExtraArgs
    if ($VersionName) { $gradleArgs += "-PappVersionName=$VersionName" }
    if ($VersionCode) { $gradleArgs += "-PappVersionCode=$VersionCode" }
    Write-Host "Building $($Tasks -join ', ') ..."
    Push-Location $AndroidRoot
    try {
        & .\gradlew.bat @gradleArgs
        if ($LASTEXITCODE -ne 0) { throw "Gradle $($Tasks -join ' ') failed with exit code $LASTEXITCODE" }
    } finally {
        Pop-Location
    }
}

function Copy-ToOutput($src, $fileName) {
    if (-not $src -or -not (Test-Path $src)) {
        throw "APK not found: $src"
    }
    $outDir = Join-Path $ProjectRoot "Output"
    New-Item -ItemType Directory -Force -Path $outDir | Out-Null
    $dest = Join-Path $outDir $fileName
    Copy-Item $src $dest -Force
    Write-Host ("{0}: {1}" -f $fileName, $dest)
    Write-Host ("  Size: {0:N2} MB" -f ((Get-Item $dest).Length / 1MB))
    return $dest
}

if ($Release -and [string]::IsNullOrWhiteSpace($VersionName)) {
    $heading = Get-Content (Join-Path $ProjectRoot "CHANGELOG.md") -First 1
    if ($heading.Length -gt 0 -and [int][char]$heading[0] -eq 65279) {
        $heading = $heading.Substring(1)
    }
    $VersionName = $heading.Substring(2).Trim()
    if ([string]::IsNullOrWhiteSpace($VersionCode)) {
        $VersionCode = $VersionName -replace '\.', ''
    }
    Write-Host "Version is $VersionName"
}

$javaHome = Find-JavaHome
$sdk = Find-AndroidSdk
$env:JAVA_HOME = $javaHome
$env:ANDROID_HOME = $sdk
$env:ANDROID_SDK_ROOT = $sdk
$env:Path = "$javaHome\bin;$sdk\platform-tools;$env:Path"

Write-Host "JAVA_HOME    = $javaHome"
Write-Host "ANDROID_HOME = $sdk"

$sdkDirProp = ($sdk -replace '\\', '\\') -replace ':', '\:'
Set-Content -Path (Join-Path $AndroidRoot "local.properties") -Value "sdk.dir=$sdkDirProp" -Encoding ASCII

$apkOutputs = Join-Path $AndroidRoot "app\build\outputs\apk"
$bundleOutputs = Join-Path $AndroidRoot "app\build\outputs\bundle"

if ($Release -and $Screenshots) {
    throw "-Screenshots is a debug store-capture build and cannot be combined with -Release."
}

function Copy-First($dir, $names, $fileName, $versionedName) {
    $src = $names |
        ForEach-Object { Join-Path $dir $_ } |
        Where-Object { Test-Path $_ } |
        Select-Object -First 1
    $copied = Copy-ToOutput $src $fileName
    if ($VersionName -and $versionedName) {
        Copy-ToOutput $copied $versionedName | Out-Null
    }
    return $copied
}

if ($Release) {
    Invoke-Gradle @(
        "assembleGeneralFdroidRelease",
        "bundleGeneralRustoreRelease",
        "bundleChinaPiplPolicyHuaweiRelease",
        "bundleGeneralGooglePlay"
    )
    $copied = Copy-First (Join-Path $apkOutputs "generalFdroid\release") @(
        "app-general-fdroid-release.apk",
        "app-general-fdroid-release-unsigned.apk"
    ) "butil_android.apk" "butil_${VersionName}_android.apk"
    Copy-First (Join-Path $bundleOutputs "generalGooglePlay") @(
        "app-general-google-play.aab",
        "app-general-google-play-unsigned.aab"
    ) "butil_android_google.aab" "butil_${VersionName}_android_google.aab" | Out-Null
    Copy-First (Join-Path $bundleOutputs "generalRustoreRelease") @(
        "app-general-rustore-release.aab",
        "app-general-rustore-release-unsigned.aab"
    ) "butil_android_rustore.aab" "butil_${VersionName}_android_rustore.aab" | Out-Null
    Copy-First (Join-Path $bundleOutputs "chinaPiplPolicyHuaweiRelease") @(
        "app-chinaPiplPolicy-huawei-release.aab",
        "app-chinaPiplPolicy-huawei-release-unsigned.aab"
    ) "butil_android_huawei.aab" "butil_${VersionName}_android_huawei.aab" | Out-Null
    $mapping = Join-Path $AndroidRoot "app\build\outputs\mapping\generalGooglePlay\mapping.txt"
    if (Test-Path $mapping) {
        Copy-ToOutput $mapping "butil_${VersionName}_android_google.mapping.txt" | Out-Null
    }
    $packageId = "com.siarheikuchuk.butil"
} elseif ($Screenshots) {
    # -Pscreenshots=true rewrites the application id, so it cannot share a Gradle
    # run with the normal debug build. Store images use the F-Droid flavor.
    Invoke-Gradle @("assembleGeneralFdroidDebug") @("-Pscreenshots=true")
    $copied = Copy-ToOutput (Join-Path $apkOutputs "generalFdroid\debug\app-general-fdroid-debug.apk") "butil_android_screenshots_debug.apk"
    $packageId = "com.siarheikuchuk.butil.screenshots"
} else {
    Invoke-Gradle @("assembleGeneralFdroidDebug")
    $copied = Copy-ToOutput (Join-Path $apkOutputs "generalFdroid\debug\app-general-fdroid-debug.apk") "butil_android_debug.apk"
    $packageId = "com.siarheikuchuk.butil"
}

if ($Install) {
    $adb = Join-Path $sdk "platform-tools\adb.exe"
    if (-not (Test-Path $adb)) { throw "adb not found at $adb" }
    $devices = & $adb devices | Select-String "`tdevice$"
    if (-not $devices) {
        Write-Host "No Android device/emulator with status 'device'. Start an emulator or plug in a phone, then re-run with -Install."
        exit 0
    }
    Write-Host "Installing $packageId ..."
    & $adb install -r $copied
    if ($LASTEXITCODE -ne 0) { throw "adb install failed for $packageId" }
}

Write-Host "OK"
