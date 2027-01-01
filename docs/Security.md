# Security Model

This page describes what MasterSafe Authenticator protects, how, and where the limits are. It makes no
promise that the software cannot be attacked. See [ThreatModel.md](ThreatModel.md) for what is in and out of scope.

## Key hierarchy (vault format 3)

```mermaid
flowchart TD
    MP[Master password] -->|Argon2id + salt| KEK1[Password key]
    HELLO[Windows Hello] -->|signed challenge + HKDF| KEK2[Hello key]
    FIDO[FIDO2 security key] -->|hmac-secret + HKDF| KEK3[Key from the token]
    KEK1 -->|AES-256-GCM wrap| SLOT1[Password slot]
    KEK2 -->|AES-256-GCM wrap| SLOT2[Hello slot]
    KEK3 -->|AES-256-GCM wrap| SLOT3[Security key slot]
    SLOT1 --> DEK[Random 256-bit data key]
    SLOT2 --> DEK
    SLOT3 --> DEK
    DEK -->|AES-256-GCM| VAULT[Accounts and passwords]
```

The vault contents are encrypted with one random 256-bit **data key**. That key is stored once per unlock
method (a "slot"), wrapped under a key that only that method can produce. Consequences:

- Adding or removing Windows Hello or a security key never re-encrypts the contents. Changing the master password
  does: it makes a new data key, so Windows Hello and security keys are removed and must be added again. "Test and
  strengthen" keeps the password and the key, and so the other methods.
- Windows Hello and FIDO2 security keys are real additional ways to unlock. Nothing stored on disk can open
  the vault without the Hello prompt or the physical key (and its PIN), and the master password always keeps working.
- Every encryption binds the vault identifier as associated data, and every slot also binds its own id and
  type. Pieces of one vault cannot be swapped into another, and a slot cannot be relabelled.

## Primitives

| Concern | Choice | Notes |
| --- | --- | --- |
| Password KDF | Argon2id | Default 128 MiB, 3 iterations, 4 lanes, 32-byte salt. Read from the file but limited to 1 GiB, 20 iterations and 32 lanes |
| Symmetric | AES-256-GCM | 12-byte random nonce, 16-byte tag, authenticated |
| Windows Hello | RSA PKCS#1 signature of a stored challenge, then HKDF-SHA-256 | The private key stays in the TPM or Windows' protected store and needs the Hello prompt |
| FIDO2 security key | CTAP2 `hmac-secret` through the Windows WebAuthn API, then HKDF-SHA-256 | A secret inside the key is combined with a random salt. Needs the key, its PIN (user verification is required) and a touch. One key per vault; the credential is not stored on the key |
| Hybrid post-quantum KEM | ECDH P-384 + ML-KEM-768, HKDF-SHA-384 | Used for recovery-key backups, see [PQC.md](PQC.md) |
| Release signatures | ML-DSA-65 (FIPS 204) | `MasterSafe.Cli sign` and `verify` |
| OTP | RFC 6238 / RFC 4226 | SHA-1, SHA-256, SHA-512 |

## Protections in the code

- **Atomic saves.** The new vault is written and flushed to a temporary file and then swapped in, and the
  previous version is kept as `vault.sauth.bak`. A crash or power loss cannot leave half a vault.
- **Untrusted file input.** Argon2 parameters, file size (16 MiB vault, 32 MiB download) and decompressed size
  (64 MiB) are limited before any work is done, so a crafted file cannot exhaust memory or CPU.
- **Wrong key never overwrites.** A save first proves the key can open the existing vault.
- **Locking wipes memory.** Locking (manually or after the idle time set in Settings) zeroes the data key and
  removes accounts, passwords and typed secrets from the screens' models. Keys and password bytes are
  zeroed after use. Managed strings such as the master password the user typed cannot be zeroed by .NET;
  they remain until garbage collected.
- **Backups over https only.** WebDAV addresses must be `https://` (plain `http://` is allowed only on
  the same computer) and may not contain a user name or password.
- **Password policy.** New master passwords and recovery passphrases need at least 12 characters (OWASP ASVS 2.1.1).
- **Safe file names and image sizes.** Backup names must be plain file names, so a crafted name cannot reach outside
  the backup folder; QR images are limited to 20 MiB and 40 megapixels before they are decoded.
- **Scanning the screen for a QR code:** only when the person chooses "Scan the screen". The picture stays in memory,
  is never written to disk, is limited to 33 megapixels and is wiped once read; only `otpauth` and Google Authenticator
  export codes are kept, other QR codes are ignored. MasterSafe minimises itself for the half second it takes, and
  "Lock when minimised" does not lock for that. A pasted picture is limited to 64 MiB. On Wayland apps cannot read the
  screen, so only pasting works there.
- **Confirmation before deletion** of accounts, passwords and vaults.
- **No raw key stored.** The older "remember me" feature, which kept the vault key in Windows Credential
  Manager, was removed. Windows Hello replaces it.

## Forgotten master password and recovery

There is no backdoor, so a forgotten master password cannot be reset. These are the ways forward, in the order to try them:

1. **Another unlock method.** Windows Hello or a security key may still open the vault. Then change the master
   password in Settings.
2. **A recovery backup.** On the Recovery page you create a **recovery key** (a hybrid post-quantum key pair; the
   private half is saved in a file protected by a passphrase) and, now and then, a **recovery backup**: your accounts
   and passwords encrypted so only that key can open them. After a lost password, "Forgot your master password?" on the
   sign-in screen restores the backup into a new vault with a new master password.
3. **Start over, keeping the old vault.** The old vault is moved to the `archive` folder (not deleted). If the password
   is found later, open it from the Vaults page, or delete it for good after a confirmation.

The recovery key is only as safe as the place you keep the file and its passphrase. Keep them away from this computer.

## Several vaults

The app works with one vault file at a time (`Open a vault file` can switch). Switching, archiving or deleting a
vault locks the current session first. Vaults opened from outside the app folder are never moved or deleted by the app.
Deleting a vault also removes the Windows Hello credentials created for it.

## Older vaults

Vault formats 1 and 2 (a key derived directly from the password) can still be opened. They are upgraded to
format 3 the next time the vault is unlocked with the master password.

## Protections for everyday use (1.4)

- **Wrong passwords:** after 5 in a row, sign-in pauses (30 s, 1, 2, 5, then 15 min). The counter is kept in
  `settings.json`, so it survives a restart, but a person with access to your files can edit that file: the pause protects
  against guessing at your keyboard, not against attacks on a copy of the vault.
- **Locking:** after inactivity, when Windows locks or sleeps, and optionally on minimize. Locking wipes the data key and
  the decrypted screens, a shown recovery passphrase, the health report and pending reminders.
- **Screen and clipboard:** the window is excluded from screenshots and screen sharing (Windows); secret copies are marked so
  they stay out of the clipboard history and cloud clipboard, and are cleared after 30 seconds, 1 or 2 minutes.
- **Recycle bin and history:** deleted passwords and the last ten versions of an entry stay inside the encrypted vault
  (30 days for the bin). Delete for good or empty the bin to remove them.
- **Network use, only when you switch it on or start it:** the breach check (api.pwnedpasswords.com, only a 5-character hash
  prefix), the update check (github.com, public release information), a WebDAV server for backups or sync, and the website
  icon of one password at a time.

## Added in 1.6

- **Security settings in the vault:** see `VaultSecurity`. The settings file only serves the sign-in screen. Once a vault is
  open its own encrypted values win. A vault from before 1.6 takes its first values from the file, once.
- **Network paths:** a vault or automatic backup folder on a share is not touched until the user agrees for this run, and the
  agreement is never stored, because a stored one could be forged in the same file.
- **Older copies:** a counter inside the vault and a copy outside it. A warning only. It catches a swapped file, not a program
  that changes both.
- **Sync:** a random 256-bit key, not derived from any password, encrypts each file with AES-256-GCM. The key and the WebDAV
  password are stored inside the vault. Sync files never hold either. Anyone with the sync code and access to the files can
  read the data and add items. See [ThreatModel.md](ThreatModel.md).
- **Release manifest:** the version and file hashes are signed, so an update's version is proven, not only its contents.
- **Website icon:** the fixed rules are in [Roadmap.md](Roadmap.md). The connection goes to an address checked at connection
  time, so a site cannot aim the app at this computer or the local network by changing its DNS answer.

## Added in 1.8

- **Recovery key on paper or in 3 parts:** the paper holds the key file locked with its passphrase, as QR codes and text
  pieces, each with a check; the parts use Shamir's secret sharing over GF(2^8) with a fresh random line per byte, and the
  rebuilt file is checked against its SHA-256. Both protect the passphrase-locked file, so the passphrase is always needed.
- **Sign-in pause and automatic lock** are timed by `Environment.TickCount64`, so a changed clock does not shorten a pause or
  keep the vault open. A wrong-password total that only goes up is checked against the value the vault keeps per computer
  (a hash of a random install id), so a counter turned back in the settings file is reported.
- **Program files:** `installed-files.txt` lists every program file with its SHA-256; it is compared with the folder at
  start-up and, when the update check is allowed, with the copy in the signed release manifest. It warns, it never blocks.

## Added for the phone (test version)

- **Adding a phone by QR code:** Backup, Sync, Add a phone shows a QR code and a random 8-digit PIN. The QR code holds the
  WebDAV address, login and sync key, encrypted with AES-256-GCM under a key made from the PIN with Argon2id (128 MiB,
  3 passes), with its header bound in; a photo of the QR code alone opens nothing, as trying all 100 million PINs costs
  100 million Argon2id runs. The code says when it stops working (10 minutes, 3 minutes of clock difference allowed), the
  computer forgets it after that or when it locks, and the phone drops it after 5 wrong PINs. The QR code and the PIN
  together give the whole sync, so they should be shown only to one's own phone. A code that asks for Argon2id settings
  above 1 GiB, 10 passes or 16 lanes is refused.
- **Devices and a new sync code:** each device writes its name and dates inside the encrypted vault, so the list is only
  readable with the sync code. Removing a device from the list does not stop it: every device shares one sync key. Make a
  new sync code does, for everything sent after it (old files on the server stay readable with the old code until they
  are removed). Files in another code are then ignored, and they no longer stop this computer from sending.
- **Autofill on the phone:** the autofill service reads nothing from the vault when a sign-in screen asks; it only offers
  "Fill with MasterSafe". Choosing it opens MasterSafe's own screen (screenshots blocked), which opens the vault with the
  fingerprint or PIN key, wipes the key at once, and lists the passwords whose address has the same site as the page, or
  whose site name is part of the app's package name. Only the user name and password picked go back to Android, for the
  fields it named; nothing else leaves the vault. When nothing fits, all passwords are listed with a warning to check
  the site. Leaving the screen closes it and drops the list. Android tells the service which app asks; the web address
  comes from the browser, so a browser itself is trusted on that. A sign-in saved from an app is matched to that app
  only by its exact package (`androidapp://<package>`), first in the list.
- **Codes in autofill:** a field marked as a one-time code (Android's hint, `autocomplete="one-time-code"`, or words
  such as otp, 2fa or verification in its name) gets "Fill the code with MasterSafe". The same fingerprint or PIN opens
  the list; only the 6 to 8 digits of the code picked go back, for that field. The secret key never leaves the vault.
  Keyboard suggestions (Android 11+) carry only the offer's text; the long-press on one opens MasterSafe, nothing else.
- **Saving sign-ins from other apps:** Android shows its own "Save to MasterSafe?" only for a sign-in with a password,
  never for MasterSafe itself. Saying yes keeps the values in MasterSafe's memory only (never in an intent, which Android
  stores outside the app), for at most two minutes and handed over once, then opens MasterSafe's screen with the user
  name and the app's name and package or the site. Nothing is written until the person says Save and passes the
  fingerprint or PIN; the vault is locked first, so the key is used for this save alone and wiped. A saved password
  replaces the one for the same site and user name, which goes to its history.
- **Site icons on the phone** are only the icons saved with passwords on a computer (already redrawn there as a 32 by 32
  PNG). The phone reads only PNG pictures up to 512 pixels and fetches nothing.
- **Fingerprint or phone PIN unlock** keeps the vault key encrypted by an Android Keystore key that needs a strong
  fingerprint or the phone's PIN for each use and is deleted when a fingerprint is added. Each vault on the phone has
  its own Keystore key and its own folder, so turning the unlock on or off, or removing a vault, never touches another.
  The vault folders come only from MasterSafe's own names (`main` or 32 hex letters), so a changed settings file cannot
  point outside the app's storage, and bringing a vault file never replaces one already there.
- **Overlays (tapjacking) on the phone:** every MasterSafe screen (the app, the QR scanner and the autofill list) asks
  Android to hide other apps' overlay windows while it shows (`setHideOverlayWindows`, permission `HIDE_OVERLAY_WINDOWS`,
  Android 12 and newer, granted at install), and drops any tap Android marks as having come through another app's window
  (`FLAG_WINDOW_IS_OBSCURED`), with a short message saying why. On Android 8 to 11, which cannot hide overlays, the
  dropped taps are the protection. System windows such as the keyboard and the notification shade are not affected.
- **Clipboard on the phone:** a copy is marked as sensitive (left out of previews from Android 13) and removed after 30
  seconds, 1 or 2 minutes (Settings; 30 seconds at first), and at once when the vault locks. Samsung's One UI keeps its
  own clipboard history at system level, whatever the keyboard, and no app can empty it: on Samsung phones MasterSafe
  says so under the countdown and in Settings, and points to Fill with MasterSafe, which never uses the clipboard.

## Added in 1.11

- **New master passwords:** wherever one is chosen (a new vault, Change master password, a reset with the recovery key)
  it must pass the same length and strength rules. While the breach check is allowed, it is also looked up in Pwned
  Passwords (5 characters of its SHA-1 hash leave the computer) and refused when found; a failed lookup never blocks it.
- **Check-up:** reports the Argon2id cost of the master password and, on Linux, asks for hidden codes instead of a capture
  block. Codes are hidden at first on new Linux installs.
- **Clipboard:** a bar counts down to the clear, with Clear now; the end says whether the copy was removed or left alone.

## Recovery

Recovery requires the master password, a set-up unlock method, or a recovery-key backup with the recovery key (as a file, on paper or from 2 of its 3 parts) and its passphrase. There is no
backdoor. If you lose all of them, the vault cannot be decrypted. Keep an encrypted backup
(see [BackupFormat.md](BackupFormat.md)).

## Reporting a vulnerability

Please report security issues privately through the repository's Security tab on GitHub
(**Report a vulnerability**) instead of opening a public issue.
