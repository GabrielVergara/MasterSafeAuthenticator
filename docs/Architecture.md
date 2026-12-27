# Architecture

```mermaid
flowchart LR
    subgraph Presentation
        UI[Avalonia UI]
        Tray[System tray]
    end
    subgraph Application
        VM[MainWindowViewModel<br/>session, auto-lock, unlock methods]
        VS[VaultService]
        BS[BackupService / RecipientBackupService]
    end
    subgraph Domain
        Core[Core: TOTP/HOTP/otpauth/accounts/passwords]
    end
    subgraph Infrastructure
        Crypto[Crypto: Argon2id + AES-GCM + key slots]
        Repo[FileVaultRepository<br/>atomic save + .bak]
        PQ[PostQuantum: ML-KEM, hybrid KEM, ML-DSA]
        Plat[Platform: tray, Windows Hello, FIDO2 key]
        Cloud[(Local folder / WebDAV)]
    end

    UI --> VM
    Tray --> VM
    VM --> VS
    VM --> BS
    VM --> Plat
    VS --> Core
    VS --> Crypto
    VS --> Repo
    BS --> Crypto
    BS --> PQ
    BS --> Cloud
    Plat -.implements.-> Crypto
```

## Projects

| Project | Role | Targets |
| --- | --- | --- |
| **MasterSafe.Core** | Pure OTP and account domain logic, no dependencies | net10.0 |
| **MasterSafe.Crypto** | Argon2id, AES-256-GCM, vault format 3 and key slots, `ISecretProvider`, atomic repository, bounded GZip | net10.0 |
| **MasterSafe.PostQuantum** | ML-KEM-768, hybrid ECDH-P384+ML-KEM-768, ML-DSA-65 signer and verifier, the signed release manifest, the list of installed files (`InstalledFiles`) | net10.0 |
| **MasterSafe.Backup** | Password and recovery-key `.sauth` backups; local folder and WebDAV (https only) providers; sync; KeePass export; the recovery key on paper (`PaperKey`) and in 3 parts (`KeySplitter`, Shamir 2 of 3) | net10.0 |
| **MasterSafe.QR** | QR decode (several codes in one photo) and generation, including large print codes for the paper key | net10.0 |
| **MasterSafe.Data** | EF Core SQLite persistence; not used by the app at present | net10.0 |
| **MasterSafe.Platform** | Tray abstraction; `WindowsHelloProvider`, `Fido2HmacSecretProvider` (Windows WebAuthn) and `PlatformServices` | net10.0 (Linux) or net10.0-windows10.0.19041.0 (Windows) |
| **MasterSafe.App** | Avalonia desktop app: sidebar, screens, splash, view models | same as Platform |
| **MasterSafe.Cli** | Release tools: `verify-release`, `verify`, `fingerprint`, `check-installed`; for maintainers `keygen`, `sign`, `manifest`, `installed-files` | net10.0 |
| **MasterSafe.Tests** | xUnit tests | same as Platform |

The Windows target framework is selected by the `MasterSafeWindowsTarget` MSBuild property in
`Directory.Build.props`: true on Windows hosts, or with `-p:MasterSafeTargetOs=windows`; build for Linux from
any host with `-p:MasterSafeTargetOs=linux`. Windows-only code sits behind `#if WINDOWS`.

## Application services

`MasterSafe.App/Services` holds the pieces that are not screens, so they can be tested without a window:

| Type | Role |
| --- | --- |
| `AppPaths` | Where files live (`%LocalAppData%\MasterSafe` or `~/.local/share/MasterSafe`), see [FileLocations.md](FileLocations.md) |
| `SettingsStore`, `AppSettings` | Settings saved as JSON, written atomically; no secrets |
| `VaultCatalog` | Lists vault files, archives the old vault, switches the active vault, deletes only inside the app folder |
| `SingleInstance` | One running copy: a lock file held open, and a pipe a second start uses to bring the first forward |
| `VaultPathSafety` | Recognises network paths without touching the network |
| `SaveCounterStore` | The copy of each vault's save counter, outside the vault file |
| `WebsiteIconFetcher`, `IconImageCheck` | The optional website icon, with its fixed rules |
| `EmergencySheet` | The printable page |
| `VaultMerger`, `EntryExtras` (Crypto) | Joins two copies of a vault; keeps new fields safe from older versions |
| `SyncService`, `SyncPackage`, `SyncCode`, `KdbxWriter` (Backup) | Sync through a folder or WebDAV; KeePass export |
| `AppExportImporter`, `GoogleMigration` (Core) | Exports of other apps |
| `SwitchableVaultRepository` (Crypto) | A vault repository whose file can change at run time |
| `IFileDialogs`, `WindowFileDialogs` | File and folder pickers behind an interface |
| `AppServices` | The bundle passed to the view models; absent in design and test mode |
| `MainViewModel` (Mobile) | The Android test version: its own vault in the app's private folder (made on the phone or brought once as a file), unlocks with the master password and key file, shows and copies codes, adds and deletes accounts (`MainViewModel.Accounts.cs`), shows and copies passwords (`MainViewModel.Passwords.cs`), syncs through WebDAV with `SyncService` (`MainViewModel.Sync.cs`), and unlocks with a fingerprint or the phone's PIN through `IQuickUnlock` plus About (`MainViewModel.More.cs`); locks on background |
| `PairingCode` (Backup) | The "Add a phone" QR code: WebDAV address, login, sync key and a device id, encrypted with AES-256-GCM under an 8-digit PIN through Argon2id, valid for 10 minutes; made by `SyncViewModel` on the computer, opened by `MainViewModel.Pairing.cs` on the phone |
| `SyncDevices` (Crypto) | The list of devices in the vault (`VaultContents.Devices`): joins two lists the same whichever comes first, writes this device's line when it sends a change or once a month, marks a removed one; `SyncService` calls it with a `SyncSelf`, `SyncViewModel.Devices.cs` shows it with Remove and Make a new sync code |
| `SiteIcon` (Core) | Finds the icon saved with a password for an authenticator account, by name or by the site's main name (github for github.com); used for codes on the computer and the phone |
| `MasterSafeAutofillService`, `AutofillActivity`, `AutofillFields` (Android); `Autofill` (Mobile) | Android autofill: the service finds the user name and password fields and offers "Fill with MasterSafe" (needing the person); the activity opens the vault with the fingerprint or PIN through `Autofill.OpenAsync`, ranks passwords with `Autofill.Matches` (an app's own `androidapp://` entry, the same site, or the site name in the app's package) and sends back the one picked, or a code for a code field. `OnSaveRequest` keeps a new sign-in in `PendingSave` (memory only, two minutes, taken once) and opens the activity, which saves it with `Autofill.SaveAsync` after the person agrees |
| `SiteCodes` (Core) | The time-based codes for a password's site or an app (`ForEntry`, `ForSite`), matched like `SiteIcon`; shown under a password on the computer and the phone, and offered in autofill code fields |
| `PasswordEntry.WithSignIn`, `PasswordEntry.HistoryFor` (Core) | A password with a new title, user name, password, address or notes, its old password kept in its history; shared by the computer, the phone's editor and autofill saving |
| `MobileTheme` (Mobile) | The phone's look: the phone's setting, light, dark or high contrast, in teal or blue, as Avalonia theme variants (`BlueLight`, `BlueDark`, `HighContrast`); follows the phone when it switches between light and dark. The computer has the same in `App.ApplyTheme` and `AppColour` |
| `Loc` (Mobile) | The phone's texts in Spanish and Finnish: as on the computer, the English text is the key and `Languages/es.txt` and `fi.txt` hold `English => translation` lines; text marked `Tag="data"` (names, codes, notes) is never translated. The choice is kept in `mobile-settings.json` and read at process start, so autofill uses it too |
| `PhoneVault`, `MainViewModel.Vaults` (Mobile) | Several vaults on the phone: the list and the chosen one are in `mobile-settings.json`; the first vault keeps the data folder itself, the others use `vaults/<32 hex>/`. Each has its own `vault.sauth`, `quick-unlock.bin` and Keystore alias (`IQuickUnlock` takes the vault id as its slot) |
| `ScanActivity` (Android) | Reads one QR code with the camera (old camera API preview frames, decoded with ZXing.Net on the phone); answers when it closes, so the app is back on screen first |
| `AndroidQuickUnlock` (Android) | Encrypts the vault key with an Android Keystore AES-GCM key that needs a strong fingerprint or the phone's PIN for each use (`BiometricPrompt`), is lost when a fingerprint is added, and works only while the phone is unlocked |
| `KeyFile` (Crypto) | Optional key file needed with the master password: 32 random bytes mixed into the Argon2id key with HKDF; a check value in the password slot reports a wrong file before Argon2id; held for the session and wiped on lock |
| `RecoveryKeyService`, `RecipientBackupService` (Backup) | Recovery key files and recovery backups |
| `ScreenCapture`, `ScreenQr` (App) | "Scan the screen" and "Paste a QR image" on Import: the whole screen in BGRA through GDI (Windows) or X11 `XGetImage` (Linux; not on Wayland), or the clipboard picture as PNG; decoded with `QrCodeImporter.DecodeAllTexts`, then `ImportViewModel.ImportTexts` keeps only authenticator codes |
| `PaperKey`, `RecoveryKeySheet` | The recovery key as QR codes and text pieces, and the printable page that holds them |
| `KeySplitter` (Backup) | Splits the passphrase-locked key file into 3 parts, any 2 of which rebuild it |
| `UnlockThrottle`, `ElapsedClock` | The pause after wrong master passwords, timed by the tick count, and a total that only goes up |
| `CopyGuard` | Pauses copying after many secrets were copied in a short time |
| `UpdateChecker`, `ReleaseKey` | The signed update check, and the comparison of the installed-files list with the signed release |
| `ProgramFiles`, `InstalledFiles` (PostQuantum) | The start-up check of the program's own files |

View models added for these: `VaultsViewModel` (with the daily copies), `RecoveryViewModel`, `ForgotPasswordViewModel` (key file, paper key or key parts), `SyncViewModel`, `SecurityEventsViewModel`, `UpdatesViewModel`.

## Unlocking, step by step

```mermaid
sequenceDiagram
    participant U as User
    participant L as Sign-in screen
    participant T as UnlockThrottle
    participant V as VaultService
    participant S as Settings and vault
    U->>L: master password
    L->>T: paused?
    T-->>L: no
    L->>V: derive key (Argon2id) and open slot
    alt wrong password
        V-->>L: InvalidPassword
        L->>T: record failure (counter and total)
    else right password
        V-->>L: data key, contents
        L->>S: compare total with the vault's record for this computer
        L-->>U: codes page, with a notice about wrong passwords or a turned-back counter
    end
```

## Principles

- Offline-first: no network dependency to generate codes.
- Dependency direction: Core has no outward dependencies; Crypto depends on Core; Backup depends on Crypto and PostQuantum;
  Platform depends on Crypto; the app depends on all of them.
- Hardware and OS unlock methods implement `ISecretProvider` (Windows Hello and FIDO2 security keys; Linux backends later), so the vault format
  and view models do not depend on a platform.
- Interfaces (`IVaultService`, `IVaultRepository`, `IEncryptionService`, `IMasterPasswordService`,
  `ISecretProvider`) enable dependency injection and testing.
- Anything read from a file or the network is validated and size-limited before use.
- Secrets in memory: `SecretText` (Core) keeps a secret encrypted under a random key for this run of the program and
  decrypts it only inside `Use`, into a pinned buffer that is wiped afterwards. `SecretText.ForgetAll()` wipes the key on
  lock (through `AppServices.ForgetSecrets`), so secrets left in memory after a lock cannot be read. Passwords, earlier
  versions, entry fields and authenticator keys are `SecretText`, and so are the passwords given to `DeriveKey`, the vault, backup, recovery key and KDBX APIs (`ToUtf8()` gives a pinned buffer to wipe). `SecretTextBox.StoredSecret` shows a stored secret as
  dots and loads it into the box only on focus or reveal; `WindowsSecretClipboard` (Platform) copies from a wiped buffer. It serialises as an ordinary JSON string, so the vault format
  does not change. `Reveal()` makes a string and is kept for text boxes being edited and the clipboard.

## Packaging

`installer/build-windows.ps1` publishes a self-contained win-x64 build, writes `installed-files.txt` and runs Inno Setup.
`installer/linux/build-linux.sh` publishes self-contained linux-x64 or linux-arm64 and creates a tar.gz with an
install script, with `installed-files.txt` in the program folder; `installer/linux/build-deb.sh` turns that archive into a `.deb`. `.github/workflows/release.yml` builds everything on a version tag, and `scripts/sign-release.ps1` signs it offline. See [README.md](../README.md) and [ReleaseProcess.md](ReleaseProcess.md).
