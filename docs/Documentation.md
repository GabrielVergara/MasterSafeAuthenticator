# MasterSafe Authenticator Documentation

**Version:** 1.7.0  
**Author:** Gabriel Vergara Ezcurdia

MasterSafe Authenticator is a privacy-first, offline-first authenticator (TOTP/HOTP) with an encrypted
vault that also stores KeePass-style password entries. It runs on Windows and Linux.

## 1. Solution layout

```mermaid
flowchart TD
    App[MasterSafe.App<br/>Avalonia MVVM UI] --> Core[MasterSafe.Core<br/>OTP + PasswordEntry]
    App --> Crypto[MasterSafe.Crypto<br/>Argon2id + AES-GCM + key slots]
    App --> Platform[MasterSafe.Platform<br/>Tray + Windows Hello]
    App --> Backup[MasterSafe.Backup<br/>Local + WebDAV, recovery keys]
    App --> QR[MasterSafe.QR]
    Crypto --> Core
    Platform --> Crypto
    Backup --> Crypto
    Backup --> PQ[MasterSafe.PostQuantum<br/>ML-KEM, hybrid KEM, ML-DSA]
    Data[MasterSafe.Data<br/>EF Core SQLite, unused by the app] --> Core
    Cli[MasterSafe.Cli<br/>release signing] --> PQ
    Mobile[MasterSafe.Mobile<br/>phone screens, own vault, passwords, sync] --> Backup
    Android[MasterSafe.Android<br/>APK, internet, fingerprint, camera] --> Mobile
    Tests[MasterSafe.Tests] -.-> App
    Tests -.-> Mobile
```

## 2. Unlocking the vault

```mermaid
sequenceDiagram
    actor U as User
    participant L as LoginViewModel
    participant M as MainWindowViewModel
    participant V as VaultService
    participant P as ISecretProvider (Hello or security key)
    U->>L: Master password
    L->>M: UnlockRequested(password)
    M->>V: DeriveKeyAsync(password)
    V->>V: Argon2id (then HKDF with the key file, if the vault has one), unwrap data key from the password slot
    V-->>M: data key
    M->>V: OpenWithKeyAsync(data key)
    V-->>M: accounts and passwords
    U->>L: Unlock with Windows Hello or security key
    L->>M: MethodUnlockRequested(provider)
    M->>V: UnlockWithProviderAsync(provider)
    V->>P: DeriveAsync(slot id, challenge)
    P-->>V: key after the Hello prompt or key touch + PIN
    V-->>M: data key
```

A wrong password or a changed file raises `InvalidPasswordException` and the login screen shows an error.
Locking (button or auto-lock) zeroes the data key and clears decrypted data from the view models.

## 3. Vault file format 3

```mermaid
flowchart LR
    MP[Master password] -->|Argon2id + salt| KEK1[Password key]
    KF[Key file, optional] -.->|HKDF| KEK1
    HE[Windows Hello] -->|signed challenge, HKDF| KEK2[Hello key]
    FK[FIDO2 key] -->|hmac-secret, HKDF| KEK3[Key-token key]
    KEK1 -->|AES-GCM wrap| S1[Password slot]
    KEK2 -->|AES-GCM wrap| S2[Hello slot]
    KEK3 -->|AES-GCM wrap| S3[Security key slot]
    S1 --> DEK[Random 256-bit data key]
    S2 --> DEK
    S3 --> DEK
    C[VaultContents JSON<br/>Accounts + Passwords] -->|GZip| Z[Compressed bytes]
    Z -->|AES-256-GCM with data key| E[Nonce + Ciphertext + Tag]
    DEK --> E
    E --> VF[(vault.sauth<br/>Version 3, atomic save, .bak)]
```

Versions 1 and 2 (a key derived straight from the password) are still readable and are upgraded to version 3
the next time the vault is unlocked with the master password. Details: [Security.md](Security.md).

## 4. Unlock methods

Settings lists the unlock methods. The master password is always present and cannot be removed. Windows
Hello and a FIDO2 security key can be added or removed. A security key must support the CTAP2 `hmac-secret`
extension; adding it takes a PIN and a touch twice and unlocking takes them once. Up to 5 keys can be set up per vault
(`ISecretProvider.AllowsSeveral`); unlocking sends one WebAuthn request listing every enrolled credential, each with its
own salt, and the key answers for itself (`DeriveAnyAsync`).
Changing the master password (1.7) also creates a new random data key and re-encrypts the contents
(`RotateMasterPasswordAsync(..., newDataKey: true)`); the hardware slots wrap the old key, so they are removed and the
app asks to add them again. "Test and strengthen" keeps the password and the key, and so the other methods.

## 5. Vault contents model

```mermaid
classDiagram
    class VaultContents {
        +IReadOnlyList~OtpAccount~ Accounts
        +IReadOnlyList~PasswordEntry~ Passwords
    }
    class OtpAccount {
        +string Issuer
        +string Label
        +string Secret
    }
    class PasswordEntry {
        +Guid Id
        +string Title
        +string UserName
        +string Password
        +string Url
        +string Notes
        +IReadOnlyList~string~ Tags
    }
    VaultContents o-- OtpAccount
    VaultContents o-- PasswordEntry
```

### Entries, bin and history (1.4)

A password entry also carries `DeletedUtc` (set while it is in the recycle bin; entries older than 30 days are removed
when the vault opens) and `History` (up to ten earlier versions, newest first). Both are inside the encrypted contents.
Older versions of the app ignore these fields, so a vault that was used with 1.4 still opens, but the bin and history
are not shown there.

### Added in 1.7.2

`installer/linux/build-deb.sh` repackages the Linux archive as `mastersafe-authenticator_<version>_<amd64|arm64>.deb`
(`/opt/masterSafe-authenticator`, `/usr/bin/masterSafe-authenticator`, menu entry, icon); the release workflow builds and
uploads it, and `sign-release.ps1` signs it with the rest. The in-app update still offers the `.tar.gz`.

### Added in 1.7.1

`AppInfo.UpdatedBy` is "Flathub" when `FLATPAK_ID` is set; `UpdatesViewModel` then gets no `UpdateChecker`, the
start-up check and its notice are skipped, and Settings shows `StoreText`. winget installs need no change.
`ReleaseSigner.Verify` falls back to `VerifyManaged` (BouncyCastle ML-DSA-65, pure mode, empty context) when
`MLDsa.IsSupported` is false, for example OpenSSL 3.0 on Ubuntu 24.04 and Linux Mint 22; signing still needs the system's
ML-DSA. `installer/linux/install.sh` refuses to install or uninstall while a copy runs (found by its command line) and
installs `masterSafe-authenticator-uninstall`.

### Added in 1.7

`VaultContents.Events` holds up to 200 `SecurityEvent`s (time, kind, short detail, never a secret), shown in Settings.
They are not merged by sync. `KdbxReader` (Backup) opens KeePass 3.1 and 4.x databases and hands readable XML to
`KeePassImporter.ParseXml`; `StreamCipher` provides ChaCha20 and Salsa20 for it. `CopyGuard` pauses copying after 20
secrets in a minute.

### Added in 1.6

`VaultContents` also holds `Security`, `SaveCounter`, `Tombstones` and `Sync`. Entries also hold `Kind`, `Fields`, `ExpiresUtc`,
`IconPng` and `StateChangedUtc`; accounts hold `Group` and `ModifiedUtc`. All are optional. [BackupFormat.md](BackupFormat.md)
says what happens when an older version saves the vault. `VaultMerger` joins two copies, and `DataOnly()` gives what may
leave the vault in a backup or sync file.

## 6. Start-up and screens

On start a rounded splash window shows the logo, product name, author and version for about two seconds, then the
main window opens. A left sidebar switches between Authenticator codes, Passwords, Add account, Import, Backup,
Recovery, Vaults, Settings and Help; Lock vault and About are at the bottom. Every input field has a label above it.
The sign-in screen has "Forgot your master password?", and the first-run screen has "I already have a vault file".
The sign-in screen shows the version under its title. The About window is as tall as its content and follows the text size setting.
Its **Support MasterSafe** button opens the donation page on the author's site; a donation is voluntary and unlocks nothing.
Where every file is kept: [FileLocations.md](FileLocations.md).

## 7. Building, testing and packaging

| Task | Windows | Linux |
| --- | --- | --- |
| Build and test | `dotnet build MasterSafe.slnx -c Release` then `dotnet test MasterSafe.slnx -c Release` | same commands |
| Test on Linux with Docker | `docker run --rm -v "${PWD}:/src:ro" mcr.microsoft.com/dotnet/sdk:10.0 bash /src/scripts/linux-check.sh`. Runs the tests and starts the real app as an ordinary user. It does not replace a test on a real desktop | n/a |
| Run | `dotnet run --project src/MasterSafe.App` | same command |
| Android test version (APK); installing it from GitHub: [Android.md](Android.md) | `./scripts/build-android.ps1 [-Emulator]`; to publish, `-Sign` (APK with MasterSafe's own key, made once with `scripts/new-android-key.ps1`) or `-Sign -Bundle` (`.aab` for Google Play), see docs/ReleaseProcess.md, Android (needs `dotnet workload install android` and the Android SDK in `%LOCALAPPDATA%\Android\Sdk`). Install with `adb install -r artifacts/android/io.github.gabrielvergara.mastersafe-Signed.apk`. `MasterSafe.Android` is not in `MasterSafe.slnx`; `MasterSafe.Mobile` is, and its tests run in CI | the same `dotnet publish src/MasterSafe.Android -c Release` with the workload and SDK installed |
| Installer | `./installer/build-windows.ps1 -Version <v>` (needs Inno Setup 6) | `bash installer/linux/build-linux.sh <v> linux-x64` (or `linux-arm64`) |
| Cross-build for Linux from Windows | `dotnet publish src/MasterSafe.App -c Release -r linux-x64 --self-contained -p:MasterSafeTargetOs=linux` | n/a |
| Sign a release file | `dotnet run --project src/MasterSafe.Cli -c Release -- sign <file> <key>` | same command |
| Verify a whole downloaded release folder | `MasterSafe-Cli-<v>-win-x64.exe verify-release <folder> masterSafe-release.pub` | `./MasterSafe-Cli-<v>-linux-x64 verify-release <folder> masterSafe-release.pub` |
| Verify one file | `MasterSafe.Cli verify <file> <pubkey>` | same command |
| Show a public key fingerprint | `MasterSafe.Cli fingerprint <pubkey>` | same command |
| Package lock files | after changing a package: `pwsh scripts/update-lock-files.ps1` and commit the `packages.*.lock.json` files. CI restores in locked mode. On Dependabot NuGet pull requests (one a week, all packages together) the `dependabot lock files` workflow refreshes them and commits them to the branch. The build of Dependabot's own commit fails until then. For the new commit, press **Approve and run** on the pull request so its checks run, then approve the pull request (the ruleset asks for a review of changes made by a bot) | same |
| Fuzzing | `dotnet test --filter Category=Fuzz`; `MASTERSAFE_FUZZ_ITERATIONS` sets the rounds, `MASTERSAFE_FUZZ_SEED` repeats a failed run. `.github/workflows/fuzz.yml` runs 2 million rounds per reader each week | same |
| winget manifests | `winget validate --manifest packaging\winget\<v>`; later versions go out through `.github/workflows/winget.yml` (see [Distribution.md](Distribution.md)) | n/a |
| Flatpak | n/a | `cd packaging/flatpak && flatpak-builder --user --install --force-clean build io.github.GabrielVergara.MasterSafeAuthenticator.yml` |
| Release | push a tag `v<version>`; `.github/workflows/release.yml` builds and tests Windows and Linux, attests the files and drafts a release. The maintainer then signs offline with `scripts/sign-release.ps1 -Tag v<version> -Publish` (see [ReleaseProcess.md](ReleaseProcess.md)) | |

Continuous integration (`.github/workflows/build.yml`) builds and tests on Ubuntu and Windows for every push and pull
request, and checks packages for known vulnerabilities. CodeQL, SBOM generation and release signing are separate
workflows. `patch-watch` runs daily on the published release: it opens an issue when a newer .NET 10 security release
or a newly known package vulnerability means it should be rebuilt. Before building a release on your own computer, run
`bash scripts/check-dotnet-patch.sh` to check the SDK carries the newest .NET 10 runtime. An Android test version is built from `src/MasterSafe.Android` (see the table); macOS is not built yet. the core libraries are plain `net10.0` and the
Windows-only code is isolated in `MasterSafe.Platform`.

## 8. Manual hardware checks

Windows Hello and security keys cannot be tested in CI, so run this list on a real PC before a release.
Unit tests cover the vault logic with a fake provider; these steps cover the real devices.

| Step | Expected |
| --- | --- |
| Settings, Add Windows Hello, then Lock vault | Hello prompt; login shows "Unlock with Windows Hello" and it opens the vault |
| Settings, Add Security key (key plugged in) | Windows asks for the key PIN and a touch twice; "Security key" appears in the list |
| Lock vault, Unlock with Security key | PIN and touch once; the vault opens with the same accounts |
| Unlock with Security key, then cancel the prompt | A "cancelled" message; the master password still works |
| Remove the security key in Settings | The login button disappears; the master password still works |
| Add a second security key, lock, unlock with either key | One prompt; whichever key is touched opens the vault; Settings lists "Security key 2" |
| Change the master password | Settings says Hello and the security keys were removed; add them again and they unlock |
| Settings, Security events after the steps above | Unlocks with each method, the password change and the methods added and removed are listed |
| Recovery, Create and save recovery key, then Create recovery backup | A `.msrk` key file and a `recovery-*.sauth` file are written where you chose |
| Sign in screen, Forgot your master password, Restore from a recovery backup | The data returns in a new vault with the new password; the old vault is in the archive folder |
| Recovery, Print the recovery key..., open the page in a browser and print it | Instructions, a page of 4 QR codes and pages of text; no passphrase anywhere |
| Forgot your master password, Restore, Read a printed key... with a phone photo of the codes page | "The whole recovery key was read"; with the passphrase and a backup the data returns |
| Recovery, Split the recovery key..., then Forgot your master password, Add a key part... with 2 of the 3 files | 3 `.msrkpart` files are saved; with 2 of them, the passphrase and a backup the data returns |
| Installed app: About | "Program files: unchanged..."; after a test copy of `version.dll` into the program folder, a notice names it |
| Sign-in screen: Help (F1), About; F1 again | The help opens without unlocking; F1 or Back to sign in returns |
| Five wrong passwords, then move the clock forward an hour | The pause keeps counting down; it does not end |
| Passwords: arrow in front of a folder; Hide / Show folders | Subfolders close and open; the list hides and comes back |
| Export a KeePass or KeePassXC database to XML or CSV, then Import, Choose an export file | A summary of passwords and accounts to add; nothing is added until Import is clicked; importing the same file again adds nothing |
| Settings, Clear the clipboard after, choose 30 seconds, then copy a password and wait | The clipboard is cleared after 30 seconds; the choice is still set after restarting the app |
| Copy a password, then press Win+V (clipboard history) | The password is not listed in the history; after the wait it is also gone from the clipboard itself |
| Copy a password, wait 2 minutes, paste somewhere | Nothing is pasted: the clipboard was cleared |
| Copy a password, then 1 minute later copy a code, then wait 1.5 minutes | The code is still on the clipboard (the wait restarted); 2 minutes after the code was copied it is gone |
| Copy a password, then copy some other text yourself, wait 2 minutes | Your own text is still on the clipboard |
| Type a wrong master password 5 times | After the 5th, sign-in pauses with a countdown (30 s); closing and reopening the app keeps the pause; a later correct password works and the dashboard says "5 wrong passwords were entered" |
| Lock Windows (Win+L) while MasterSafe is unlocked, then sign in to Windows | MasterSafe is locked and asks for the password |
| Settings, turn on "Lock when the window is minimized", minimize | The vault is locked |
| Take a screenshot (Win+Shift+S) or share the screen while MasterSafe is open | The MasterSafe window is black; after turning "Keep this window out of screenshots" off it is visible |
| Create a new vault with the master password `aaaaaaaaaaaa` or `password123456` | Refused as too easy to guess; a phrase of several words is accepted |
| Delete a password, open Recycle bin, Restore | It is back in its folder with its attached files; Delete for good asks first |
| Edit a password twice | "Earlier versions" lists the old ones; "Copy its password" works |
| Health page, Security check-up at the top | Eight settings are listed, each "Good" or "Improve" with advice; changing a setting and reopening the page updates it |
| Settings, Strength of the password protection, type the master password, Test and strengthen | After a few seconds the vault uses more memory (or says it already uses the most this computer can handle); the password still unlocks it |
| Settings, Key file, type the master password, Create a key file, save it on a USB stick; lock | The sign-in screen shows the key file; the password unlocks with it, says "needs its key file" without it and "not the key file" with another `.mskey`; Windows Hello still unlocks without it; Stop using a key file lets the password alone unlock again |
| Reveal a password with the eye button and wait 20 seconds | It is hidden again |
| Password health with a weak and a reused password | Both are listed; with the breach check off the button says why it is off |
| Settings, allow the breach check, run it with a known leaked password such as `Password123!` | The entry appears under "Found in known data breaches" |
| Settings, Check for updates | A message about the newest version; with a newer release "Download and verify" saves a verified installer |
| Recovery, switch on automatic backup, choose a folder, edit a password, wait a minute | A new `recovery-*.sauth` file appears; after more than five, the oldest are removed |
| Press Ctrl+B, Ctrl+C, Ctrl+U, Ctrl+F, Ctrl+N and Delete on the Passwords page after clicking an entry | Copies user name, copies password, opens the site, focuses search, starts a new entry, asks to delete |
| Drag an entry onto a folder, and onto Recycle bin | It moves; dropping on the bin asks nothing but can be restored |
| Move a folder with subfolders into another with the box under the list, then drag it onto All passwords; try to drag it into its own subfolder | It moves with its passwords, subfolders and icons each time; the move into its own subfolder is refused and nothing changes |
| Help, search "clipboard"; About, Open the Article button | Matching topics; the browser opens https://www.gabriel-vergara.com/articles/mastersafe-authenticator/ |
| Settings, Language, choose Suomi or Español, restart | Every screen, the Help and the messages are in that language; "Follow the system" uses the computer's language |
| Tray menu, Lock vault; Settings, turn on Ctrl+Alt+L, then press it from another program | The vault locks both ways, also with the window hidden |
| Settings, Text size 150%, then About | The About window is larger in the same proportion, nothing is cut off; it scrolls only if the screen is too small |
| Start MasterSafe | The start screen draws the logo once, ring first, then the keyhole; with Windows "Animation effects" off the logo is shown finished |
| About, Support MasterSafe | The browser opens https://www.gabriel-vergara.com/support-mastersafe/ |
| Lock the vault | The sign-in screen shows "MasterSafe Authenticator" and the version |
| Passwords, New, switch the kind Login, Secure note, Payment card, Identity | Each kind shows its own fields; a value typed in a field stays when switching |
| Settings, Easier reading | Letters and lines have more space on every page, nothing is cut off |
| Exit button in the sidebar, and on the sign-in screen, with "Keep running in the system tray" on | The program closes completely and the tray icon goes away |
| Copy a password, then press Exit | The clipboard is empty after the program closes |
| Copy a password, then press Lock | The clipboard is emptied at once |
| With "Lock when minimized" on, copy a password and minimize | The vault locks and the clipboard is emptied at once |
| With the tray and "Lock when minimized" settings on, copy a password and close the window | The program stays in the tray, the vault locks and the clipboard is emptied at once |
| With the tray setting on and "Lock when minimized" off, copy a password and close the window | The vault stays unlocked in the tray until its lock time, and the password can be pasted until its normal wait ends |
| With the tray setting off, copy a password and close the window | The program closes and the clipboard is empty |
| Unlock with Windows Hello and with a security key | Both still work with the memory protection on |
| Use a screen reader on the sign-in screen | It still works with the memory protection on |
| Change a value in `RecoveryPublicKey` in `settings.json`, then unlock | Recovery says the key does not match, and no backup is written, by hand or automatically |
| Create a new vault | The first-run guide opens with four steps; each button goes to its page; "Go to my codes" leaves it; the next unlock goes straight to the codes |
| Settings, Text and window size 150%, then Ctrl+0 | Everything is larger and reflows without clipping; Ctrl+0 returns to 100% |
| Windows Settings, Accessibility, Contrast themes, switch one on, theme "Follow the system" | The app uses the High contrast theme |
| Leave the app idle until 30 s before the auto-lock | A warning with "Keep unlocked" appears; pressing it keeps the vault open |
| Narrator or NVDA: tab through Passwords, Settings and the sign-in screen | Every control is announced with a name; status messages are read; page titles are headings |
| Use only the keyboard to create an entry, move it to a folder, restore it from the bin and lock | Everything is reachable; Alt+letter changes pages; F1 opens Help |
| Install for all users (Program Files) from the installer's dialog, then update with a per-user installer | The installer asks which kind; the app starts either way |
| Passwords, Edit an entry, Attach a file (a PDF under 5 MB), Save, then Lock and unlock | The entry shows "1 attached file"; Edit, then Save as writes an identical copy |
| Attach a file over 5 MB | A message names the file and the limit; nothing is attached |
| Select a folder, Change icon, click an icon | The picker closes, the icon shows in the folder list and the folder pickers, and stays after Lock and unlock |
| Recovery, Create recovery key automatically, choose where to save | The key file is written and the passphrase is shown once; "I have written it down" hides it; the saved key opens with that passphrase |
| Import a real KeePass 2 `.kdbx` and a KeePassXC `.kdbx` (one with a key file) | The page asks for the password; the preview lists entries, codes and files; a protected custom field arrives hidden |
| Copy 21 codes or passwords quickly | The 21st says copying is paused; Security events lists it; copying works again after 30 seconds |
| Import a KeePass XML export that has attachments | The preview lists the attached files to add; they appear on the entries |
| Passwords, type a folder name, New folder, then tick two entries and Move selected to that folder | The entries show "Folder: name" and appear under the folder; after Lock and unlock the folder is still there |
| Delete a folder that holds passwords | The passwords are still listed, one level up |
| Passwords, tick two entries, Delete selected, Yes | Only the ticked entries are removed and the vault is saved once; typing in Search first clears the ticks |
| Drag a QR code PNG from Explorer onto the unlocked window | The account appears on the dashboard; dropping it again says it is already in the vault; while locked the drop is refused |
| Vaults, Start a new vault, then Open the archived vault | The old vault opens again with its old password |
| Vaults, Delete on an archived vault | Asks first; the file is gone afterwards and the other vaults are untouched |
| Vaults, Daily copies, Restore... on a copy | Asks first; the vault locks, the copy opens with its password, and a `-before-restore` vault is in the archive |
| Close and reopen the app | Theme, tray and auto-lock choices are remembered |
| Start MasterSafe twice, also with the window hidden in the tray | One copy runs; the window comes to the front; the task manager shows one process |
| Close it to the tray, end it in the task manager, start it again | It starts normally: no lock is left behind |
| Set auto-lock to 3 minutes, Exit, edit `AutoLockMinutes` in `settings.json` to 120, start and unlock | Settings shows 3 again |
| Put `\\\\some-server\\share\\v.sauth` as `ActiveVaultPath` in `settings.json`, start | The sign-in screen explains and asks; Wireshark or the event log shows no connection before you agree |
| Vaults, Open a vault file on a share | Asks before opening |
| Copy `vault.sauth` aside, change something, Exit, put the copy back, unlock | It opens, and the codes page warns about an older copy; I understand removes the warning |
| Settings, Hide authenticator codes; open the codes page | Codes show as dots; Show code reveals one for 20 seconds; Copy code works without showing it |
| Reveal a password with the eye, then click another program | The password hides |
| Codes page: Up and Down with My own order; Rename, set a group | The order stays after a restart; a group list appears and filters |
| Passwords, Type of item, Payment card, fill in, Save, Lock, unlock, Edit | The fields are back; a hidden field shows dots and Copy clears the clipboard later |
| Set an expiry date 10 days ahead | The codes page shows a reminder and Show them opens the health page |
| Health page with an `http://` entry and two copies | Use https changes the address and keeps the old one in history; Move to the recycle bin moves one copy |
| Settings, allow website icons; Passwords, Use the site's icon on a real site | A preview appears; the entry shows it only after Use it and Save |
| Same, on an address such as `https://192.168.1.1` | Refused with a message; no connection is made |
| Backup, Export backup, then Import selected | Items you deleted since come back; nothing else changes |
| Backup, Export to KeePass, open the file in KeePass or KeePassXC | Folders, passwords, fields, files and codes are there |
| Import a real export from each of Bitwarden, 1Password, Proton Pass, Aegis, 2FAS | The preview counts are right; cards and notes keep their fields |
| Scan or paste a Google Authenticator export link | All accounts in it are added |
| Recovery, Create emergency sheet, open it, print | Large print, no secrets, empty boxes; fits the page |
| Sync on two computers with a folder: start on one, type the code on the other | Items from both end up on both |
| Change the same entry on both, sync both | The newer value shows; the other is in Earlier versions |
| Delete an item for good on one, sync both | It is gone from both |
| Sync through the real WebDAV server | Works; a new file appears only when something changed; nothing is overwritten or deleted there |
| Fill the server to its limit | The message says it is full; nothing is lost here |
| Sync by itself, with a screen reader on the Backup page | Controls are named; status is announced |
| All new screens at 200% text size and in high contrast | Nothing is cut off; icons have a visible border |

Tested on Windows 11 build 26100 (WebAuthn API version 9) with a Thales SafeNet eToken FIDO key.
A key must support the CTAP2 `hmac-secret` extension and have a PIN (Windows offers to set one).

## 9. Conventions

- Every source file starts with a header naming the project and author.
- Public types and members carry XML documentation comments.
- Build settings (version, authors, target selection) live in `Directory.Build.props`.
- Documentation is updated in the same change as the code it describes.
