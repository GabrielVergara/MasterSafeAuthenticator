# File:    build-android.ps1
# Project: MasterSafe
# Author:  Gabriel Vergara Ezcurdia
# License: See LICENSE
#
# Builds the Android app. Needs the Android workload (dotnet workload install android) and the Android SDK in
# %LOCALAPPDATA%\Android\Sdk.
#
#   .\scripts\build-android.ps1              test APK, signed with the debug key (fine for testing, not for publishing)
#   .\scripts\build-android.ps1 -Emulator    the same, with x86_64 for the emulator too
#   .\scripts\build-android.ps1 -Sign        APK signed with MasterSafe's own key (scripts\new-android-key.ps1)
#   .\scripts\build-android.ps1 -Sign -Bundle   app bundle (.aab) for Google Play, signed with the same key
#
# -Sign asks for the keystore password, hands it to the build only through an environment variable of this process, and
# afterwards checks with apksigner that the APK carries the certificate in signing\android-signing-cert.sha256.
param(
    [switch]$Emulator,
    [switch]$Sign,
    [switch]$Bundle,
    [string]$KeyStore = (Join-Path $HOME ".masterSafe-signing\mastersafe-android.p12")
)
$ErrorActionPreference = 'Stop'
Set-Location (Join-Path $PSScriptRoot '..')
if ($Bundle -and -not $Sign) { throw '-Bundle is for Google Play and needs -Sign.' }
if ($Sign -and $Emulator) { throw 'A signed build is for phones; leave out -Emulator.' }

$properties = @()
if ($Emulator) { $properties += '-p:MasterSafeEmulator=true' }
if ($Bundle) { $properties += '-p:AndroidPackageFormat=aab' }

$bstr = [IntPtr]::Zero
try {
    if ($Sign) {
        if (-not (Test-Path $KeyStore)) { throw "No keystore at $KeyStore. Make it once with .\scripts\new-android-key.ps1." }
        $expected = (Get-Content signing\android-signing-cert.sha256 -Raw -ErrorAction Stop).Trim()
        $secure = Read-Host 'Keystore password' -AsSecureString
        $bstr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure)
        $env:MASTERSAFE_ANDROID_KEY_PASS = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($bstr)
        $properties += '-p:AndroidKeyStore=true', "-p:AndroidSigningKeyStore=$KeyStore", '-p:AndroidSigningKeyAlias=mastersafe',
            '-p:AndroidSigningStorePass=env:MASTERSAFE_ANDROID_KEY_PASS', '-p:AndroidSigningKeyPass=env:MASTERSAFE_ANDROID_KEY_PASS'
    }

    # A clean build: publish copies what an earlier build left in bin (such as a bundle signed with another key).
    Remove-Item artifacts/android, src/MasterSafe.Android/bin/Release, src/MasterSafe.Android/obj/Release -Recurse -Force -ErrorAction SilentlyContinue
    # An old file left behind (such as a bundle signed with another key) must never be published by mistake.
    if (Test-Path artifacts/android) { throw 'artifacts/android could not be emptied. Close what uses it and try again.' }
    dotnet publish src/MasterSafe.Android -c Release -o artifacts/android @properties
    if ($LASTEXITCODE -ne 0) { throw 'Android build failed.' }
}
finally {
    Remove-Item Env:MASTERSAFE_ANDROID_KEY_PASS -ErrorAction SilentlyContinue
    if ($bstr -ne [IntPtr]::Zero) { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($bstr) }
}

$outputs = if ($Bundle) { Get-ChildItem artifacts/android/*-Signed.aab } else { Get-ChildItem artifacts/android/*-Signed.apk }
if ($Sign) {
    $tools = Get-ChildItem "$env:LOCALAPPDATA\Android\Sdk\build-tools\*" -Directory | Sort-Object { [version]$_.Name } | Select-Object -Last 1
    # apksigner and keytool need Java: the JDK that the Android workload installs.
    $jdk = if ($env:JAVA_HOME) { Get-Item $env:JAVA_HOME } else { Get-ChildItem 'C:\Program Files\Android\openjdk\*' -Directory | Select-Object -Last 1 }
    if (-not $jdk) { throw 'No JDK found for apksigner. Set JAVA_HOME.' }
    $env:JAVA_HOME = $jdk.FullName
    foreach ($file in $outputs) {
        if ($Bundle) {
            # Google Play checks the bundle's upload signature itself; jarsigner shows which certificate signed it.
            $printed = & (Join-Path $jdk.FullName 'bin\keytool.exe') -printcert -jarfile $file.FullName
        }
        else {
            $printed = & (Join-Path $tools.FullName 'apksigner.bat') verify --print-certs $file.FullName
            if ($LASTEXITCODE -ne 0) { throw "apksigner does not accept $($file.Name)." }
        }
        $actual = ([regex]::Match(($printed -join "`n"), '(?i)SHA-?256[^:]*:\s*([0-9a-f:]{64,95})')).Groups[1].Value.Replace(':', '').ToLowerInvariant()
        if ($actual -ne $expected) { throw "$($file.Name) is not signed with MasterSafe's key ($actual, expected $expected)." }
        Set-Content -Path "$($file.FullName).sha256" -Value "$((Get-FileHash $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant())  $($file.Name)" -Encoding ascii
        "Signed with MasterSafe's key: $($file.Name)"
    }
}
$outputs | ForEach-Object { "$($_.FullName)  $([math]::Round($_.Length / 1MB, 1)) MB" }
