# Security review pack

This page is for an independent reviewer, paid or volunteer. It should be enough to start from. **MasterSafe has not had an
independent review.** Everything so far is the author's own work, a self-assessment against OWASP ASVS and AI-assisted
reviews, none of which replace one. Please report findings privately as described in [SECURITY.md](../SECURITY.md).

## What MasterSafe is

An offline desktop password manager and authenticator for Windows and Linux, written in C# on .NET 10 with Avalonia. One
person maintains it. It has no account and no server. It holds everything in one encrypted file on the user's computer.

## Scope

**In scope, most important first**

| Area | What to look at | Main code |
| --- | --- | --- |
| Vault encryption and key slots | Format 3, associated data, slot handling, wiping | `src/MasterSafe.Crypto/VaultService.cs`, `AesGcmEncryptionService.cs`, `MasterPasswordService.cs` |
| Reading hostile files | Vault files, backups, sync files, exports of other apps | `VaultContentsCodec.cs`, `BoundedGzip.cs`, `FileVaultRepository.cs`, `src/MasterSafe.Core/Import/` |
| Sync and merge | The sync code, sync files, whether a merge can lose or resurrect data | `src/MasterSafe.Backup/SyncService.cs`, `src/MasterSafe.Crypto/VaultMerger.cs` |
| Recovery | Hybrid ECDH-P384 + ML-KEM-768 backups, recovery key file | `src/MasterSafe.Backup/RecipientBackupService.cs`, `RecoveryKeyService.cs`, `src/MasterSafe.PostQuantum/` |
| Hardware unlock | Windows Hello and FIDO2 hmac-secret | `src/MasterSafe.Platform/` |
| Update path | ML-DSA-65 signatures, the signed manifest, version binding | `src/MasterSafe.App/Services/UpdateChecker.cs`, `src/MasterSafe.PostQuantum/ReleaseVerifier.cs`, `scripts/sign-release.ps1` |
| The only feature that talks to a site the user names | Address rules, redirects, image handling | `src/MasterSafe.App/Services/WebsiteIconFetcher.cs` |
| Hostile settings file | Everything read from `settings.json`, network paths | `SettingsStore.cs`, `VaultPathSafety.cs`, `VaultCatalog.cs`, `MainWindowViewModel.Vault.cs` |
| Process and same-user protection | Memory access, DLL planting, one running copy, clipboard | `ProcessHardening.cs`, `SingleInstance.cs`, `ClipboardClearScheduler.cs`, `SecretClipboard.cs` |

**Out of scope:** the `src/MasterSafe.Data` project, which the app does not use for the vault; the author's web site; and
the attackers listed as out of scope in [ThreatModel.md](ThreatModel.md), such as an administrator or malware reading
memory while the vault is unlocked.

## Questions worth a reviewer's time

1. Can anyone with the vault file alone learn anything beyond its size, or change it without being noticed?
2. Can a crafted vault, backup, sync file, export or settings file run code, exhaust memory, hang the program or lose data?
3. Can a merge be made to lose an entry, or bring back one the user deleted for good, without the sync code?
4. Does the sync code's use as a long-lived AES-GCM key hold up (random 96-bit nonces, file name as associated data)?
5. Does `WebsiteIconFetcher` really connect only to public addresses? Is there a way round `ConnectCallback`?
6. Can an old signed installer be installed as an update?
7. Do decrypted secrets stay in memory after locking in a way that the design could avoid? They are known to stay in .NET strings.
8. Is the Windows process protection (`ProcessHardening.cs`) doing what its comments say?

## How to build and test

You need the .NET 10 SDK. Docker is only needed for the Linux check.

```
dotnet build MasterSafe.slnx -c Release
dotnet test MasterSafe.slnx -c Release
docker run --rm -v "${PWD}:/src:ro" mcr.microsoft.com/dotnet/sdk:10.0 bash /src/scripts/linux-check.sh
```

Longer fuzzing: set `MASTERSAFE_FUZZ_ITERATIONS` (for example `200000`) and run the tests with the filter
`Category=Fuzz`. `MASTERSAFE_FUZZ_SEED` repeats a failing run. `tests/MasterSafe.Tests/Fixtures/vault-1.5.1.sauth` is a real
vault written by version 1.5.1; its password is in `Release16Tests.cs`.

CodeQL (C# and the workflows), secret scanning, dependency review and a weekly long fuzz run are in `.github/workflows`. Packages are pinned by
lock files with hashes. See [OwaspChecklist.md](OwaspChecklist.md) for the requirement-by-requirement status.

Warning for anyone running the app: the data folder is the real one (`%LocalAppData%\MasterSafe`), and a second copy of the
same version only brings the first one forward. Test on a separate user account or in the Docker check.

## Known limits

These are known and need no report, though better ideas are welcome.

- Passwords, their old versions, fields and authenticator keys are held as `SecretText` (encrypted in memory, unreadable
  after lock) since 1.9. A string that cannot be wiped is still made only when a secret is edited or revealed in a box,
  for a field that is not hidden, for an `otpauth` link (export), and when copying on Linux, where the clipboard only
  takes a string. On Windows a copy goes from a wiped buffer straight to the clipboard. The master password, the
  recovery passphrase and backup or KeePass file passwords go to Argon2id as `SecretText`, through a pinned UTF-8 buffer
  that is wiped; the text box itself holds a string while you type (cleared after unlock and on lock), and the WebDAV
  password is a string because the HTTP client takes one.
- Software running as the user while the vault is unlocked can read the screen and log keys. Process protection stops ordinary
  memory reads, not an administrator, and is lifted during a Windows Hello prompt.
- The sign-in pause and the idle lock are timed by `Environment.TickCount64`, so changing the clock does not end them. The
  count of wrong passwords is in `settings.json` and checked against a copy inside the vault, but putting back an exact
  earlier copy of the settings file is not noticed.
- The save counter copy can be changed by any program of the same user, so it notices a swapped file only.
- On the first unlock of a vault from before 1.6 its security settings come from the settings file, once.
- A vault copy made before a password change (`.bak`, a snapshot, an old backup) still opens with the old password and shows
  what it held then. Since 1.7 a new password also brings a new data key, so nothing saved afterwards opens that way.
- Old sync files stay on a server that refuses deletion, and the sync code still opens them. A hostile server can withhold files
  or show an older set, so a computer can miss changes without knowing. It cannot change or forge a file.
- Anyone with the sync code and access to the place can add items to the vault. Items are data; nothing in them runs.
- A vault saved by a version before 1.6 loses its sync settings, security settings, counter, groups and icons. Kinds, fields
  and expiry dates survive in a block in the notes.
- Recovery backups include the sync code and WebDAV password, protected by the recovery key. Password-protected backups,
  `.kdbx` exports and sync files do not.
- A `.kdbx` export is only as strong as the password chosen, and leaves the vault's own protections behind.
- Installers are signed with ML-DSA-65 only. There is no Authenticode signature, so Windows warns about them.
- The pause after many quick copies slows a program driving the open app; it does not stop one. Such a program can also
  read what is on screen unless capture blocking and hidden codes are on.
- The KeePass reader uses its own ChaCha20 and Salsa20 (checked against RFC 8439 and an independent implementation) only to
  read KeePass files. A hostile `.kdbx` can make an import use up to 1 GiB of memory or 30 million AES rounds, after the user
  chose the file and typed its password.
- Linux has only been run in a container, not on a real desktop. There is no hardware unlock on Linux.

## Past findings

Full detail is in [CHANGELOG.md](../CHANGELOG.md).

| Version | Found by | Finding | Fix |
| --- | --- | --- | --- |
| 1.5.0 | Self-review | `.bak` and snapshots survived a password change | Removed on password change |
| 1.5.0 | Self-review | Password boxes gave plain text to accessibility tools | They report dots |
| 1.5.0 | Self-review | A WebDAV server could send DTDs or an unlimited listing | Refused and limited |
| 1.5.1 | Attacker-style review | The recovery key could be swapped in `settings.json` | Fingerprint kept in the vault |
| 1.5.1 | Attacker-style review | A strengthened vault fell back to default settings on a password change | The stronger settings are kept |
| 1.5.1 | Attacker-style review | Exit left a copied secret on the clipboard | Every lock and exit clears it |
| 1.5.1 | Attacker-style review | A release file name could lead outside the download folder | Plain names only |
| 1.6.0 | Attacker-style review | `settings.json` could turn off auto-lock and other protections | Those settings live in the vault |
| 1.6.0 | Attacker-style review | Listing a vault on a share made Windows send a network login hash | Network paths are not touched until the user agrees |
| 1.6.0 | Attacker-style review | The same applied to the automatic backup folder | Refused unless picked by hand in this run |
| 1.6.0 | Attacker-style review | An old signed installer could be offered as new | Signed manifest with the version |
| 1.6.0 | Attacker-style review | A WebDAV download was buffered before its size limit applied | Read as it arrives |
| 1.6.0 | Attacker-style review | A WebDAV server could redirect the login elsewhere | Redirects are not followed |
| 1.6.0 | Attacker-style review | Backup Import read a key-derivation setting without checking it, and threw the result away | Checked first; the result is merged |
| 1.6.0 | Attacker-style review | A sync finishing after a lock could put decrypted data back on the screens | The result is dropped |
| 1.6.0 | Attacker-style review | A hostile counter file could wrap the save counter around | Impossible values are ignored |
| 1.6.0 | Repeated test runs | A wrong last letter of a sync code could decode to the same key | Only the exact code is accepted |
| 1.6.0 | Linux check in Docker | On Linux the data folder could depend on the folder the program was started from | Always the standard folder; a test checks it |
| 1.8.0 | Self-review | Deleting a vault removed hardware-unlock credentials that another vault (a copy kept before a restore) still used | Credentials still used by a listed vault are kept; a test checks it |
| 1.8.0 | Self-review | Snapshot restore could be pointed at any file, a link, or a damaged copy, or race a save | Only real files in the snapshot folder named after the main vault; read as a vault first; saves finish and the vault locks before the swap |
| 1.8.0 | Self-review | On Linux the archive folder took the default permissions | Created readable by its owner only |
| 1.8.0 | Self-review | A printed recovery key and the text read back from photos | Only the passphrase-locked key file is printed, never the passphrase; the page loads nothing; read-back text, its decompression and the photos are size-limited; each piece and the whole key are checked |
| 1.8.0 | Self-review | Splitting the recovery key into parts | Shamir 2 of 3 over GF(2^8) with a fresh random line per byte, multiplication without tables or data-dependent branches; the parts split the passphrase-locked file, so 2 parts still need the passphrase; the rebuilt key is checked against its SHA-256 and a third part must agree |
| 1.8.0 | Self-review | Sign-in pause, automatic lock and the counter of wrong passwords | The pause and the idle lock use `Environment.TickCount64` (idle takes the longer of tick count and clock, so a sleeping Linux computer still locks); a never-decreasing total in the settings is checked against the value stored per computer (hashed random install id) inside the authenticated vault, so turning it back is reported. Limit: putting back an exact earlier copy of the settings file is not noticed |
| 1.8.0 | Self-review | Check of the installed program files | The list is parsed with limits (1 MiB, 64-hex hashes, no rooted or `..` paths, no backslashes); unexpected code files (`.dll`, `.exe`, `.so`, `.dylib`) are reported; the online comparison only builds the GitHub address from a parsed version and a `[a-z0-9-]` platform, only downloads from the project's release URLs with size limits, verifies the ML-DSA-65 signature of the manifest, the version, the list's SHA-256 in the manifest and byte equality with the local list. It never blocks the app. Limit: malware that can rewrite the program folder can also change the checking code; the signed comparison catches a changed list only while MasterSafe may go online |
| 1.8.3 | Semgrep 1.186 (one-off scan, 288 files) | The Dependabot lock-file workflow put the branch name straight into shell commands | Passed through an environment variable; CodeQL now also checks the workflows |
| 1.8.3 | Semgrep 1.186 | Dependabot proposed a version on the day it was published | 7-day cooldown (security updates are not delayed) |
| 1.8.3 | Semgrep 1.186 | The announcement script sent requests with urllib, which also opens `file://` addresses | https only through `http.client` with the default certificate checks; error statuses stop the script |
| 1.8.3 | Semgrep 1.186 | Five `Path.Combine` calls with a folder parameter (false positive: fixed names or `Path.GetFileName`) | Marked `nosemgrep` with the reason |
| 1.9.0 | Self-review | Decrypted passwords, old versions, fields and authenticator keys stayed in memory as .NET strings after lock | `SecretText`: AES-GCM under a random per-run key in pinned memory, decrypted only into wiped buffers; lock wipes the key, so leftovers cannot be read |
| 1.9.0 | Self-review | Copying and the strength check made strings of the secret | Windows clipboard written from a wiped buffer (still kept out of history and cloud); clipboard clear by salted hash; strength check on spans |
| 1.9.0 | Self-review | The master password and file passwords went to Argon2id as strings, and their UTF-8 bytes in a movable array | Passed as `SecretText`; UTF-8 in a pinned buffer wiped after key derivation. Limits: the text box while typing, and the WebDAV password for the HTTP client |
