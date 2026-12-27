<#
.SYNOPSIS
  Makes MasterSafe's own Android signing key. Run it once, yourself, on your own computer.

.DESCRIPTION
  Android only installs an update that is signed with the same key as the app already on the phone, so this key signs
  every APK and app bundle of MasterSafe from now on: the APK on the release page and the upload to Google Play.

    - The key is a 4096-bit RSA key in a PKCS#12 keystore, valid for 30 years (Google Play asks for 25 or more).
    - It is written to $HOME\.masterSafe-signing\mastersafe-android.p12, next to the release signing key, and never
      to the repository or a cloud-synced folder. An existing keystore is never replaced.
    - The password is typed here, twice, and handed to keytool through an environment variable of this process only;
      it is not written anywhere. Keep it in your password manager.
    - The certificate's SHA-256 fingerprint is written to signing\android-signing-cert.sha256 (public), so
      build-android.ps1 -Sign can check that it signs with this key, and people can check the APK they download.

  After it: copy the keystore to the same offline place as the release key. Losing it means the app can no longer be
  updated on phones that have it. See docs/ReleaseProcess.md, "Android".

.PARAMETER Path
  Where to write the keystore. Default: $HOME\.masterSafe-signing\mastersafe-android.p12

.EXAMPLE
  .\scripts\new-android-key.ps1
#>
param(
    [string]$Path = (Join-Path $HOME ".masterSafe-signing\mastersafe-android.p12")
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$alias = "mastersafe"
$certFile = Join-Path $root "signing\android-signing-cert.sha256"

function Find-Keytool {
    $candidates = @()
    if ($env:JAVA_HOME) { $candidates += Join-Path $env:JAVA_HOME "bin\keytool.exe" }
    $candidates += Get-ChildItem "C:\Program Files\Android\openjdk\*\bin\keytool.exe", "C:\Program Files\Microsoft\jdk-*\bin\keytool.exe",
        "C:\Program Files\Android\Android Studio\jbr\bin\keytool.exe" -ErrorAction SilentlyContinue | ForEach-Object FullName
    $found = $candidates | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1
    if (-not $found) { throw "keytool was not found. It comes with the JDK that the Android workload installs." }
    return $found
}

if (Test-Path $Path) { throw "A keystore already exists at $Path. It is never replaced: an app signed with it could no longer be updated." }

# Not in a folder that a cloud service copies.
$full = [IO.Path]::GetFullPath($Path)
foreach ($cloud in @($env:OneDrive, $env:OneDriveConsumer, $env:OneDriveCommercial, (Join-Path $HOME "Dropbox"), (Join-Path $HOME "Google Drive"))) {
    if ($cloud -and $full.StartsWith([IO.Path]::GetFullPath($cloud), [StringComparison]::OrdinalIgnoreCase)) {
        throw "$Path is in a cloud-synced folder. Choose a folder on this computer only."
    }
}

$keytool = Find-Keytool
$first = Read-Host "Password for the new keystore (at least 12 characters)" -AsSecureString
$second = Read-Host "The same password again" -AsSecureString
$a = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($first)
$b = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($second)
try {
    $plain = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($a)
    if ($plain -ne [Runtime.InteropServices.Marshal]::PtrToStringBSTR($b)) { throw "The two passwords are not the same." }
    if ($plain.Length -lt 12) { throw "The password needs at least 12 characters." }

    $folder = Split-Path -Parent $full
    New-Item -ItemType Directory -Force -Path $folder | Out-Null
    # Only this user may read the folder.
    & icacls $folder /inheritance:r /grant:r "$($env:USERNAME):(OI)(CI)F" | Out-Null

    $env:MASTERSAFE_ANDROID_KEY_PASS = $plain
    & $keytool -genkeypair -v -storetype PKCS12 -keystore $full -alias $alias -keyalg RSA -keysize 4096 -validity 10950 `
        -dname "CN=Gabriel Vergara Ezcurdia, O=MasterSafe Authenticator" `
        -storepass:env MASTERSAFE_ANDROID_KEY_PASS -keypass:env MASTERSAFE_ANDROID_KEY_PASS
    if ($LASTEXITCODE -ne 0) { throw "keytool could not make the key." }

    $listing = & $keytool -list -v -keystore $full -alias $alias -storepass:env MASTERSAFE_ANDROID_KEY_PASS
    if ($LASTEXITCODE -ne 0) { throw "keytool could not read the new key." }
}
finally {
    Remove-Item Env:MASTERSAFE_ANDROID_KEY_PASS -ErrorAction SilentlyContinue
    [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($a)
    [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($b)
    $plain = $null
}

$line = $listing | Where-Object { $_ -match 'SHA256:\s*([0-9A-F:]{95})' } | Select-Object -First 1
if (-not $line) { throw "The certificate fingerprint was not found in keytool's output." }
$fingerprint = ([regex]::Match($line, '([0-9A-F]{2}:){31}[0-9A-F]{2}')).Value.Replace(':', '').ToLowerInvariant()
Set-Content -Path $certFile -Value $fingerprint -NoNewline -Encoding ascii

Write-Host ""
Write-Host "Done. The keystore is at $full"
Write-Host "Certificate SHA-256: $fingerprint  (written to signing\android-signing-cert.sha256)"
Write-Host "Now: copy the keystore to your offline backup, and keep its password in your password manager."
