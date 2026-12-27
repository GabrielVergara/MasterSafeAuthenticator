# MasterSafe Authenticator

A privacy-first, offline-first authenticator for TOTP/HOTP with an encrypted vault for passwords and files,
targeting **.NET 10** and running on **Windows** and **Linux**, with an **Android** test version
([install it without Google Play](docs/Android.md)). Free for personal, non-commercial use
(see [License](#license)).

by Gabriel Vergara Ezcurdia

See the [changelog](CHANGELOG.md) for what changed in each version.

![A tour of MasterSafe Authenticator in six steps: create a vault, sign in, add an account, import, copy a code and keep passwords](docs/screenshots/tour.gif)

<table>
<tr>
<td width="50%"><img src="docs/screenshots/tour-5-codes.png" alt="Authenticator codes: accounts with six-digit codes, Copy code buttons and countdown rings"><br><sub>Codes: copy one when a website asks for it.</sub></td>
<td width="50%"><img src="docs/screenshots/tour-6-add-password.png" alt="Passwords: a list of logins and the form for a new entry with a strength meter and a password generator"><br><sub>Passwords, in the same encrypted vault.</sub></td>
</tr>
<tr>
<td width="50%"><img src="docs/screenshots/tour-3-add-account.png" alt="Add account: issuer, account label and secret key"><br><sub>Add an account by typing the key, or import it from a link, a QR picture or another app.</sub></td>
<td width="50%"><img src="docs/screenshots/tour-2-signin.png" alt="Unlock your vault: one master password box"><br><sub>Sign in with your master password (Windows Hello and security keys too, on Windows).</sub></td>
</tr>
</table>

The pictures use made-up data. The app keeps itself out of screenshots, so they are drawn by
[tools/MasterSafe.Screenshots](tools/MasterSafe.Screenshots/) from the real pages.

## Features

**Authenticator and passwords in one encrypted vault**
- TOTP / HOTP codes (RFC 6238 / RFC 4226; SHA-1, SHA-256, SHA-512; 6 or 8 digits) from an `otpauth://` link or a QR code: scanned from the screen (a site's set-up page), pasted, from a picture, or with the phone's camera
  image (drag it onto the window, or choose the file). Search, sort, your own order, groups and rename on the codes page,
  and codes can stay hidden until you click them.
- Password manager: folders with icons you choose (move a folder with everything in it by dragging), attached files (5 MB each), a recycle bin (30 days), entry history,
  a strength meter, a password generator, sorting, tags, shortcuts, right-click menus and drag and drop. Besides logins it
  keeps secure notes, payment cards, identities and extra fields, with letter icons and an optional website icon.
- **Password health**: weak, reused and old passwords, possible copies, `http://` addresses and expiry dates, plus an
  optional, privacy-preserving check against known data breaches.
- Import from **KeePass, KeePassXC, Bitwarden, 1Password, Proton Pass, Aegis, 2FAS and Google Authenticator** with a preview
  before anything is added, and export to **KeePass (`.kdbx`)** so you can always leave.
- **Sync between your computers and your phone** through a folder or WebDAV server of your own (optional): encrypted files
  only, locked with a random code, and nothing on a server is ever overwritten or deleted. **Add a phone** with a QR code
  and a one-time PIN, and see the devices that sync.
- Encrypted backups of everything, and a printable emergency sheet.

**Security**
- Available in **English, Spanish and Finnish** (follows your computer; see [docs/Translating.md](docs/Translating.md)), with screen-reader names, keyboard access, text zoom and a high-contrast theme ([docs/Accessibility.md](docs/Accessibility.md)).
- Vault contents encrypted with **AES-256-GCM**; the master password is stretched with **Argon2id** (128 MiB by default, up to 512 MiB tuned to your computer); the
  header and key slots are authenticated; saves are atomic and keep a `.bak` copy.
- An optional **key file** (`.mskey`), needed together with the master password, so a stolen vault cannot be opened by
  guessing the password alone.
- Unlock with the master password, **Windows Hello** or a **FIDO2 security key** (tested with a Thales SafeNet key).
  Each method is a separate key slot, so changing the master password never re-encrypts the vault.
- Sign-in pauses after repeated wrong passwords, timed so that changing the clock does not end it, and a counter turned back
  in the settings is reported; the vault locks after inactivity, when Windows locks or sleeps, and
  optionally on minimize; locking wipes the key and decrypted data. Weak master passwords are refused.
- Copied secrets are cleared from the clipboard (30 seconds, 1 or 2 minutes, your choice) and kept out of the Windows
  clipboard history and cloud clipboard; the window can be kept out of screenshots.
- Security settings are kept inside the encrypted vault, one copy runs at a time, a vault on a network share is not opened
  until you agree, and an older copy of the vault is noticed.
- **Recovery**: a recovery key and recovery backups (optionally automatic) let you get your data back if you forget the
  master password. The key can also be printed as QR codes and text, or split into 3 parts of which any 2 rebuild it.
  Recovery backups use a hybrid **ECDH-P384 + ML-KEM-768** (post-quantum) scheme.
- **Signed releases** (ML-DSA-65) with checksums, a signed version manifest and an SBOM; a built-in update check verifies
  them before it offers a download. Nothing updates automatically. At start-up the app checks its own program files
  against the list that came with the release.
- Hostile-file hardening: sizes, key-derivation settings and counts of everything the app opens are limited and tested.
- See the [OWASP self-assessment](docs/OwaspChecklist.md), the [threat model](docs/ThreatModel.md) and
  [SECURITY.md](SECURITY.md).

**Everyday comfort**
- Encrypted `.sauth` backups to a local folder or a WebDAV server (Nextcloud, ownCloud; https only).
- A **Vaults** page that shows where your files are, opens any vault file, keeps old vaults in an archive and restores one
  of the 7 daily copies.
- Reminders for the steps you have not done, a task-based in-app Help with search (also on the sign-in screen, F1), folders
  that open and close, light, dark and high-contrast themes in teal or in **blue** (easier with colour blindness), and a system tray
  icon. On Windows 11 a new tray icon starts under the ^ arrow; drag it onto the taskbar to keep it visible.

**On Android** (test version, Android 8.0 or newer; see [docs/Android.md](docs/Android.md))
- Its own encrypted vault, codes, passwords, QR scanning with the camera and sync with your computers.
- Fills passwords and sign-in codes in other apps and in Chrome, and saves new sign-ins; fingerprint unlock; several
  vaults; the same themes and languages.

**More to read** on the author's site: the article about MasterSafe Authenticator,
<https://www.gabriel-vergara.com/articles/mastersafe-authenticator/>; a step-by-step
[guided tour](https://www.gabriel-vergara.com/articles/mastersafe-getting-started/) with pictures; the
[daily snapshots and how to restore one](https://www.gabriel-vergara.com/articles/mastersafe-snapshots/); the
[recovery key on paper and in 3 parts](https://www.gabriel-vergara.com/articles/mastersafe-recovery-key/); the
[manual](https://www.gabriel-vergara.com/mastersafe-manual/) with pictures; and
[how to choose an authenticator app](https://www.gabriel-vergara.com/articles/choosing-an-authenticator-app/).

Planned: hardware unlock (security keys) on Linux, binding the vault to one computer, hardware-only unlock and Android in
Google Play. See [docs/Roadmap.md](docs/Roadmap.md), the known gaps in [docs/ThreatModel.md](docs/ThreatModel.md) and [how MasterSafe compares with other apps](docs/Comparison.md).

## Download and install

Author: [Gabriel Vergara Ezcurdia](https://www.gabriel-vergara.com/). Article:
[MasterSafe Authenticator](https://www.gabriel-vergara.com/articles/mastersafe-authenticator/).

Releases are published at <https://github.com/GabrielVergara/MasterSafeAuthenticator/releases>.

| System | File | How |
| --- | --- | --- |
| Windows 10/11 (x64), Microsoft Store | [MasterSafe Authenticator in the Microsoft Store](https://apps.microsoft.com/detail/9PBQMTB6GJT0) | Choose Get, or in a terminal run `winget install 9PBQMTB6GJT0`. The Store installs and updates it, and Windows trusts it without a SmartScreen warning |
| Windows 10/11 (x64) | `MasterSafe-Authenticator-<version>-win-x64-setup.exe` | Run it. Installs for your user, no administrator needed |
| Windows 10/11 (x64), portable | `MasterSafe-Authenticator-<version>-win-x64-portable.zip` | Unpack it into a folder only you can write to, and run `MasterSafe.App.exe`. Nothing is installed; delete the folder to remove it (your vault is kept) |
| Windows, Scoop | `scoop bucket add mastersafe https://github.com/GabrielVergara/MasterSafeAuthenticator` then `scoop install mastersafe` | Installs for your user, no administrator. `scoop update mastersafe` updates it |
| Linux x64 / arm64, Debian, Ubuntu, Mint | `mastersafe-authenticator_<version>_<amd64 or arm64>.deb` | Double click, or `sudo apt install ./<file>.deb`. To remove it: `sudo apt remove mastersafe-authenticator` (your vault is kept) |
| Android 8.0 or newer (test version) | `MasterSafe-Android-<version>.apk` from a release marked **Pre-release**; the latest is [0.1.0-preview.18](https://github.com/GabrielVergara/MasterSafeAuthenticator/releases/tag/android-0.1.0-preview.18) | Step by step, without Google Play: [docs/Android.md](docs/Android.md). Open the file on the phone and allow installing from that app when asked. Google Play comes later |
| Linux x64 / arm64 | `MasterSafe-Authenticator-<version>-linux-<arch>.tar.gz` | `tar xzf` the file, then `bash install.sh` (installs to `~/.local`). To remove it: `masterSafe-authenticator-uninstall` (your vault is kept) |

Coming soon, once the stores accept the package: `winget install mastersafe` (the GitHub release) on Windows, and
`flatpak install flathub io.github.GabrielVergara.MasterSafeAuthenticator` on Linux. Both install the same signed release files; see
[docs/Distribution.md](docs/Distribution.md).

### Verify the Android APK

Installing, updating and checking the APK are explained in [docs/Android.md](docs/Android.md).
The APK is signed with MasterSafe's own Android key. Its certificate's SHA-256 fingerprint is in
[signing/android-signing-cert.sha256](signing/android-signing-cert.sha256). Check the file's checksum against its
`.sha256`, and the signature with the Android SDK: `apksigner verify --print-certs MasterSafe-Android-<version>.apk`
must show that fingerprint. Android itself then refuses any update signed with another key.

Test builds from before the own key (0.1.0-preview.17 and older) were signed with a debug key. To move to a signed
APK, first make sure the phone's vault is also on a computer (Sync) or in a backup file, then uninstall the test build
and install the new one: Android does not let an app signed with another key replace it, and uninstalling removes the
phone's vault.

### How to verify a download

Every installer and package comes with a `.sha256` checksum file and an **ML-DSA-65** signature (`.sig`), and the
release page also has the project's public key (`masterSafe-release.pub`, also kept in
[signing/](signing/masterSafe-release.pub)) and a small verification tool.

1. Download **everything** from the release page into one folder: the installer or package, its `.sha256` and `.sig`
   files, `masterSafe-release.pub`, and the tool for your system
   (`MasterSafe-Cli-<version>-win-x64.exe` or `MasterSafe-Cli-<version>-linux-x64`).
2. Open a terminal in that folder and run:

```powershell
.\MasterSafe-Cli-<version>-win-x64.exe verify-release . masterSafe-release.pub        # Windows
./MasterSafe-Cli-<version>-linux-x64 verify-release . masterSafe-release.pub          # Linux (chmod +x first)
```

3. Every file must say `OK ... signature valid, checksum ok`, and the key fingerprint printed first must be:

```
SHA-256 fingerprint: 28ad8deb1624d6f04fe9100e25edb2666ad904e02824af14ef2fe6c8d2a74b8a
```

If any line says `FAIL`, do not install or run that file, and please report it (see [SECURITY.md](SECURITY.md)).

The tool cannot vouch for itself: a replaced tool could print anything. For the strongest check, build it from source
(`dotnet run --project src/MasterSafe.Cli -c Release -- verify-release <folder> signing/masterSafe-release.pub`) and
compare the fingerprint with the one printed here. Single files can also be checked with `verify <file> <pubkey>`, and
a key with `fingerprint <pubkey>`. After installing, `check-installed <program folder>` compares the installed files with
the list that came with them.

### Windows or Edge says the download is unsafe

Microsoft Edge and Windows SmartScreen judge downloads by **reputation**. MasterSafe Authenticator is new, has few
downloads and its installer is not yet signed with a Windows code-signing (Authenticode) certificate, so it is shown as
"not commonly downloaded". That is not a malware verdict. To install it:

1. In Edge, open the download list, choose **...** next to the file, then **Keep**, then **Show more**, then **Keep anyway**.
2. When Windows shows **Windows protected your PC**, choose **More info**, then **Run anyway**.

Before running it, check that the file is genuine, as described in [How to verify a download](#how-to-verify-a-download).
If a check fails, do not run the file and please report it (see [SECURITY.md](SECURITY.md)).
Windows code signing is on the [roadmap](docs/Roadmap.md); the warning fades as signed releases build reputation.
The [Microsoft Store](https://apps.microsoft.com/detail/9PBQMTB6GJT0) copy has no such warning, because the Store signs it.

**One scanner flags the installer.** On VirusTotal, Deep Instinct marks the 1.8.1 installer as malicious, and the other
scanners find nothing (1 of 67). The same program files in the portable zip get 0 of 64, Deep Instinct included, so the
detection comes from the Inno Setup installer wrapper, not from the app: it is a false positive. If you would rather
avoid it, use the portable zip. Results:
[installer](https://www.virustotal.com/gui/file/dfd37c5cbafc498684e9070772cfe1746e565c210543b69578a86a68b9468808),
[portable zip](https://www.virustotal.com/gui/file/6b97f554e3f49c0a206deeffcdb7b50ff920ba2ec72bb2f8cfd65032a572b146),
[verification tool](https://www.virustotal.com/gui/file/d76264fb5874d8062686065dad51904ddd58a9094d2cea5eeecbf82a3f987c84).

Your vault is stored in `%LocalAppData%\MasterSafe\vault.sauth` on Windows and `~/.local/share/MasterSafe/vault.sauth`
on Linux. Uninstalling never deletes it. [docs/FileLocations.md](docs/FileLocations.md) lists every file the app
creates and where.

## Build and test

Requires the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```bash
dotnet restore MasterSafe.slnx
dotnet build MasterSafe.slnx -c Release
dotnet test MasterSafe.slnx -c Release
dotnet run --project src/MasterSafe.App          # start the app
bash scripts/check-vulnerabilities.sh            # fail if any package has a known vulnerability
```

On Windows the build targets `net10.0-windows10.0.19041.0` (needed for Windows Hello). On other systems it
targets `net10.0`. To build for Linux from any machine pass `-p:MasterSafeTargetOs=linux`.

### Build the installers

| Target | Command | Output (`artifacts/`) |
| --- | --- | --- |
| Windows installer and portable zip | `./installer/build-windows.ps1 -Version 1.2.0 [-SigningKey key.file]` (needs [Inno Setup 6](https://jrsoftware.org/isinfo.php): `winget install JRSoftware.InnoSetup`) | `MasterSafe-Authenticator-<v>-win-x64-setup.exe`, `...-win-x64-portable.zip`, each + `.sha256` (+ `.sig`) |
| Microsoft Store package | `./installer/build-msix.ps1 -Version 1.2.0 -Source <portable zip>` (needs the Windows SDK) | `MasterSafe-Authenticator-<v>-win-x64.msix`, unsigned; the Store signs it |
| Linux x64 | `bash installer/linux/build-linux.sh 1.2.0 linux-x64` | `MasterSafe-Authenticator-<v>-linux-x64.tar.gz` + `.sha256` |
| Linux arm64 | `bash installer/linux/build-linux.sh 1.2.0 linux-arm64` | `MasterSafe-Authenticator-<v>-linux-arm64.tar.gz` + `.sha256` |
| Android test version | `./scripts/build-android.ps1 [-Emulator]`, or `-Sign` / `-Sign -Bundle` to publish (docs/ReleaseProcess.md, Android) (needs `dotnet workload install android` and the Android SDK) | `artifacts/android/io.github.gabrielvergara.mastersafe-Signed.apk` (debug-signed, for testing) |
| Linux .deb | `bash installer/linux/build-deb.sh artifacts/MasterSafe-Authenticator-<v>-linux-x64.tar.gz` (needs `dpkg-deb`; on Windows run it in a `debian` container) | `mastersafe-authenticator_<v>_amd64.deb` + `.sha256` |

All packages are self-contained, so users do not need to install .NET. The Linux script also runs on Windows
(Git Bash). Pushing a tag such as `v1.2.0` runs `.github/workflows/release.yml`, which tests on both systems,
builds, records a build attestation and creates a draft GitHub release. The workflow has no signing key: the
maintainer signs and publishes offline with `scripts/sign-release.ps1` (see [docs/ReleaseProcess.md](docs/ReleaseProcess.md)).

### Release signing keys

```bash
dotnet run --project src/MasterSafe.Cli -c Release -- keygen masterSafe-release   # writes .pub and .key
dotnet run --project src/MasterSafe.Cli -c Release -- sign <file> masterSafe-release.key
dotnet run --project src/MasterSafe.Cli -c Release -- verify <file> masterSafe-release.pub
```

Keep the `.key` file private and offline: never commit it, and never put it in a GitHub secret or a cloud-synced folder.

## Solution layout

```
MasterSafe.slnx
├─ src/MasterSafe.Core         # RFC6238 TOTP, RFC4226 HOTP, Base32, otpauth parser, account/password models
├─ src/MasterSafe.Crypto       # Argon2id, AES-256-GCM, vault format 3 with key slots, atomic file repository
├─ src/MasterSafe.PostQuantum  # ML-KEM-768, hybrid ECDH-P384+ML-KEM-768, ML-DSA-65 release signing
├─ src/MasterSafe.QR           # ZXing.Net + SkiaSharp QR decode/generate
├─ src/MasterSafe.Data         # EF Core SQLite persistence (not used by the app at present)
├─ src/MasterSafe.Backup       # Encrypted .sauth backups (password or recovery key), local + WebDAV
├─ src/MasterSafe.Platform     # System tray abstraction, Windows Hello and FIDO2 security-key unlock providers
├─ src/MasterSafe.App          # Avalonia 12 MVVM desktop UI
├─ src/MasterSafe.Mobile       # Phone screens and logic (Android test version): vaults, accounts, QR scan, passwords (add, change, generate), WebDAV sync, fingerprint unlock, autofill (passwords, codes, saving); tested on the PC
├─ src/MasterSafe.Android      # Android APK head: internet (sync), fingerprint and camera (QR) only, no backup, no screenshots
├─ src/MasterSafe.Cli          # Release tools: verify-release, verify, fingerprint, check-installed, keygen, sign, manifest
├─ tests/MasterSafe.Tests      # Unit tests (RFC vectors, vault security, view models)
├─ installer/                  # Windows (Inno Setup) and Linux (tar.gz) packaging
├─ packaging/                  # winget manifests and the Flathub (Flatpak) manifest and metainfo
└─ docs/                       # Architecture, security, threat model, formats
```

## Security model (summary)

- Vault contents are encrypted with a random 256-bit data key (AES-256-GCM).
- The data key is wrapped once per unlock method: master password (Argon2id), Windows Hello and a FIDO2 security key.
- Files read from disk or the network are treated as untrusted: Argon2 parameters, file sizes and
  decompressed sizes are limited before use.
- Secrets are never written to disk in plaintext. No software is unbreakable; read the
  [threat model](docs/ThreatModel.md) for what is and is not protected.

See [docs/Security.md](docs/Security.md), [docs/ThreatModel.md](docs/ThreatModel.md),
[docs/OwaspChecklist.md](docs/OwaspChecklist.md), [docs/FileLocations.md](docs/FileLocations.md),
[docs/Architecture.md](docs/Architecture.md), [docs/BackupFormat.md](docs/BackupFormat.md),
[docs/PQC.md](docs/PQC.md), [docs/Roadmap.md](docs/Roadmap.md), [docs/Documentation.md](docs/Documentation.md),
[docs/Comparison.md](docs/Comparison.md), [docs/SecurityReview.md](docs/SecurityReview.md) and [docs/SBOM.md](docs/SBOM.md).

### Patching and compliance

Every build checks all packages against the NuGet advisory database and fails if one has a known vulnerability.
CI repeats the check on Windows and Linux, weekly scans catch new advisories, Dependabot opens update pull requests,
and release builds bundle the newest patched .NET runtime. The self-assessment against the OWASP ASVS is in
[docs/OwaspChecklist.md](docs/OwaspChecklist.md); it is a self-assessment, not a certification.

## Packages

| Package | Purpose |
| --- | --- |
| Konscious.Security.Cryptography.Argon2 | Argon2id KDF |
| BouncyCastle.Cryptography | ML-DSA-65 signature checks on systems without ML-DSA (OpenSSL older than 3.5) |
| ZXing.Net + SkiaSharp | QR decode/generate |
| Microsoft.EntityFrameworkCore.Sqlite + SQLitePCLRaw | Persistence library |
| Avalonia 12 + CommunityToolkit.Mvvm | Desktop UI |
| xunit / FluentAssertions / Moq / coverlet | Testing |

Post-quantum algorithms (ML-KEM, ML-DSA) come from .NET 10 and the operating system's cryptography provider.
The Windows WebAuthn (FIDO2) bindings are generated at build time by Microsoft.Windows.CsWin32 (Windows builds only).

## Reporting a security problem

Please use the repository's **Security** tab on GitHub (Report a vulnerability) instead of a public issue.

## Contributing and help

Bug reports, ideas and translation reviews are welcome: see [CONTRIBUTING.md](CONTRIBUTING.md) and the
[Code of Conduct](CODE_OF_CONDUCT.md). For help using the program, see [SUPPORT.md](SUPPORT.md).

## Support the project

MasterSafe is free for personal use, with no ads, accounts or tracking. If it is useful to you, a donation helps pay
for a Windows code signing certificate and the time for security fixes:
[donate with PayPal](https://www.paypal.com/donate/?hosted_button_id=G5SZ7Z8U3EC3N) or read
[what donations pay for](https://www.gabriel-vergara.com/support-mastersafe/). Donations are voluntary and do not
grant a licence for commercial use.

## License

MasterSafe Authenticator is **freeware for personal, non-commercial use**, and it is **not open source**. See [LICENSE](LICENSE).
The source is published so its security can be reviewed. You may read it and build it for your own personal use, but you
may not publish or distribute it or a changed version, put it under an open source or any other licence, copy it into
another project, or use it to train AI models. Forks on GitHub may only be used to propose changes back. The approved
software repositories (the Windows Package Manager community repository and Flathub) may distribute the official signed
release files in their own package format (licence 1.2, section 3). Third-party components keep their own licenses; see [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

Copyright (c) 2026 Gabriel Vergara Ezcurdia.
