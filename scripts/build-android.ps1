# File:    build-android.ps1
# Project: MasterSafe
# Author:  Gabriel Vergara Ezcurdia
# License: See LICENSE
#
# Builds the Android test version (APK). Needs the Android workload (dotnet workload install android) and the Android
# SDK in %LOCALAPPDATA%\Android\Sdk. -Emulator adds x86_64 for the emulator. Without a keystore the APK is signed with
# the debug key, which is fine for testing but not for publishing.
param([switch]$Emulator)
$ErrorActionPreference = 'Stop'
Set-Location (Join-Path $PSScriptRoot '..')
$extra = if ($Emulator) { '-p:MasterSafeEmulator=true' } else { '' }
dotnet publish src/MasterSafe.Android -c Release -o artifacts/android $extra
if ($LASTEXITCODE -ne 0) { throw 'Android build failed.' }
Get-ChildItem artifacts/android/*-Signed.apk | ForEach-Object { "$($_.FullName)  $([math]::Round($_.Length / 1MB, 1)) MB" }
