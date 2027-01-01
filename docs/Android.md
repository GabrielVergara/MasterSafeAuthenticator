# MasterSafe on Android

MasterSafe for Android is a **test version**. It runs on Android 8.0 or newer, keeps its own encrypted vault on the phone
and can sync with MasterSafe on your computers. Until it is in Google Play, it is installed from a file (an APK) from the
GitHub release page. This page explains how, step by step.

## What it does

- Sign-in codes (TOTP and HOTP), added by scanning the site's QR code with the camera or by typing the key. A
  counter-based (HOTP) code moves on with Next code, after the one shown was used.
- Passwords: add, change, delete, generate and copy them.
- Sync with your computers through your own WebDAV server: on the computer, Backup, Sync, **Add a phone**, then scan
  the QR code with the phone and type the 8-digit PIN.
- Fill passwords and sign-in codes in other apps and in Chrome (Android autofill), and save new sign-ins.
- Unlock with a fingerprint or the phone's PIN (Android 11 or newer), after the master password.
- Copied codes and passwords leave the clipboard after 30 seconds, 1 or 2 minutes (Settings), with a bar that counts
  down and Clear now. Samsung phones keep their own clipboard history, which no app can empty: there, use Fill with
  MasterSafe for passwords, or delete the copies from that history.
- Several vaults, a lock delay, light, dark and high contrast themes in teal or blue, and English, Spanish and Finnish.
- It asks only for the internet (sync, https only), the fingerprint (optional) and the camera (QR codes). The vault is
  left out of Android's cloud backup, and MasterSafe's screens cannot be captured. Other apps' overlays are hidden over
  MasterSafe (Android 12 and newer), and a tap that comes through another app's window is ignored, so a screen drawn on
  top cannot trick you into tapping something in MasterSafe.

## Install it without Google Play

1. **Download.** On the phone, open the latest Android release:
   <https://github.com/GabrielVergara/MasterSafeAuthenticator/releases/tag/android-0.1.0-preview.23>. Under
   **Assets**, tap `MasterSafe-Android-0.1.0-preview.23.apk`. Download only from this page.
2. **Open the file.** When the download ends, tap **Open**. You can also find it later in the **Files** (or **My Files**)
   app, in **Downloads**.
3. **Allow this app to install apps.** The first time, Android says that it cannot install apps from this source. Tap
   **Settings**, turn on **Allow from this source** for the app you opened the file from (for example Chrome or My
   Files), then go back.
4. **Install.** Tap **Install**. If Google Play Protect says the app is unknown or asks to scan it, you can let it scan.
   If it warns that the developer is not known, tap **More details**, then **Install anyway**. The app is new and not
   in Play yet, so Play Protect does not know it.
5. **Open MasterSafe.** Make a new vault with a master password, or join your computer's sync (below).
6. **Optional:** turn **Allow from this source** off again for Chrome or My Files (Settings, Apps, Special access,
   Install unknown apps).

The names of the settings differ a little between phones (Samsung, Pixel, Xiaomi and others), but the steps are the same.

## Check the download (optional)

On a computer, the file's SHA-256 must match the `.sha256` file next to it on the release page:

- Windows (PowerShell): `Get-FileHash MasterSafe-Android-0.1.0-preview.23.apk`
- Linux: `sha256sum MasterSafe-Android-0.1.0-preview.23.apk`

With the Android SDK, `apksigner verify --print-certs MasterSafe-Android-0.1.0-preview.23.apk` must show the certificate
fingerprint in [signing/android-signing-cert.sha256](../signing/android-signing-cert.sha256):
`131a73476dcfaf9f214b13034515bcb3996105dc2930047e005aa189a35a2c23`. Once MasterSafe is installed, Android only accepts
updates signed with that same key.

## Bring your vault from the computer

1. On the computer: MasterSafe, **Backup**, **Sync**. Sync must use a WebDAV server; a folder cannot reach the phone.
2. Choose **Add a phone**. A QR code and an 8-digit PIN show for 10 minutes.
3. On the phone: under **Sync**, choose **Scan the computer's QR code**, then type the PIN.

The phone then syncs by itself after it unlocks and a little after each change. You can also join by typing the sync
code instead. See [Security.md](Security.md) for how the QR code and PIN are protected.

## Fill passwords in other apps and in Chrome

1. In MasterSafe: **More**, **Settings**, **Fill passwords in other apps**, **Turn on**, and choose MasterSafe as the
   autofill service.
2. For Chrome: Chrome, **Settings**, **Autofill services**, choose **Autofill using another service**, then restart
   Chrome.
3. In the phone's settings, keep MasterSafe as the autofill service and turn off the others, such as Samsung Pass or
   Google, so they do not offer themselves first.

A sign-in field then offers **Fill with MasterSafe**; a code field offers the sign-in code. The phone's **Help** (under
More) explains each step.

## Update

There are no automatic updates outside Google Play. To be told about new versions, choose **Watch**, **Custom**,
**Releases** on the GitHub project page, or check the releases from time to time. To update, download the newer APK and
install it over the old one, as above: the vault and the settings are kept.

## Coming from an older test build

Test builds 0.1.0-preview.17 and older were signed with a test key. Android does not let an app signed with another key
replace them ("App not installed"). To move to a signed APK:

1. Make sure the phone's vault is also on a computer (Sync) or in a backup file.
2. Uninstall the old MasterSafe. **This deletes the vault on the phone.**
3. Install the new APK and join the sync again with **Add a phone**.

## Remove it

Uninstalling MasterSafe deletes the vaults kept on the phone. Sync them to a computer first if you want to keep them.

## Problems

| What you see | What to do |
| --- | --- |
| "App not installed" or "conflicts with an existing package" | An older test build signed with another key is installed. See "Coming from an older test build" |
| "There was a problem parsing the package" | The download is incomplete, or the phone runs Android older than 8.0. Download it again |
| The **Install** button does nothing | Close apps that draw over the screen (bubbles, screen filters), then try again |
| Chrome does not offer MasterSafe | Set Chrome's **Autofill using another service**, as above |
| Fingerprint unlock is missing | It needs Android 11 or newer and a fingerprint or PIN set up on the phone |

## Google Play

Google Play comes later. It starts with a closed test: a new developer account needs at least 12 testers for 14 days
before the app can be offered to everyone. The Play version is signed with the same key, so an APK installed from
GitHub can then be updated from Play without losing the vault.
