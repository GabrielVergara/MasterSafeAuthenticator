# Threat Model

## Assets

- OTP shared secrets and stored passwords (highest value).
- The master password and any hardware-bound unlock credential.
- Vault metadata (issuers, labels, titles).

## Trust boundaries

```mermaid
flowchart TD
    User -->|master password / Windows Hello| App
    App -->|ciphertext only| Disk[(Disk and backups)]
    App -->|https, encrypted backups and sync files only| Cloud[(WebDAV server or sync folder)]
    App -.->|only on request, one icon| Site[(A site the user names)]
```

## Attackers and outcomes

| Attacker | Can they read the vault? | Why |
| --- | --- | --- |
| Steals the vault or a backup file | Only by guessing the master password | AES-256-GCM, Argon2id (128 MiB). Strength depends on a long passphrase |
| Edits the vault file | No, they can only break it | Everything is authenticated, headers and slots included. A damaged file fails closed and `.bak` holds the previous version |
| Crafts a hostile file | No | Parameters, sizes and decompression are limited before use |
| Has a future quantum computer | Not by attacking the encryption | AES-256 and Argon2id are not broken by Shor's algorithm. Grover only halves AES-256 to about 128 bits. Recovery-key backups use a hybrid post-quantum scheme |
| Runs malware as you while the vault is **locked** | No | Nothing on disk opens the vault without the password or the Hello prompt. The data key is not stored |
| Runs malware as you while the vault is **unlocked** | Yes | See below |
| Has your computer and your Windows PIN | Yes, via Windows Hello | Hello is as strong as your PIN or biometrics |
| Has your security key but not its PIN | No | The vault asks the key for a secret, and the key requires its PIN and a touch. Too many wrong PINs lock the key |
| Gets a file you saved out of an entry ("Save as...") | Yes, that file | A saved attachment is a normal file on disk and is no longer protected by the vault. The app says so when it saves one; delete it when you are done |
| Guesses the master password at your keyboard | Slowed | After 5 wrong passwords, sign-in pauses 30 s to 15 min. This cannot stop guessing on a copy of the vault file; see the first row |
| Shows a harmful QR code on a web page you scan | No | Only otpauth and Google Authenticator export codes are read, as from an image; anything else is ignored and the screen picture is wiped |
| Walks up to a computer you left unlocked | Limited | The vault locks after inactivity, when Windows locks or sleeps, and optionally on minimize |
| Records the screen, shares the screen or takes screenshots | No (Windows) | The window is kept out of captures while the setting is on |
| Reads the Windows clipboard history or cloud clipboard | No | Secret copies carry the markers that exclude them; they are cleared after the chosen time |
| Moves the computer's clock | Cannot end a sign-in pause or delay the automatic lock | Both are timed by the system tick count; the automatic lock also counts by the clock, whichever is longer |
| Lowers the wrong-password counter in `settings.json` | It is noticed at the next sign-in | The vault keeps, per computer, the total it last saw. Putting back an exact earlier copy of the file is not noticed |
| Replaces or plants a program file (for example a `.dll` next to the program) | It is noticed at start-up | The program folder holds a list of its files with SHA-256; when MasterSafe may go online the list is compared with the signed release. Malware that can rewrite the program can also change the code that checks |
| Serves a fake update | No | Updates are never installed by the app; a download is checked against the built-in ML-DSA-65 key and deleted if it fails |
| Reads old passwords from the recycle bin or history | Only with the unlocked vault | They are inside the encrypted vault; they are removed for good when you empty the bin or delete the entry |
| Watches the network | No | Only ciphertext leaves the computer, and WebDAV needs https. A website icon request shows that this computer asked that site |
| Edits `settings.json` | Cannot turn off protections while a vault is open | The security settings are in the vault. Before a vault's first unlock on 1.6 they still come from this file, once. Other settings, such as the theme, are not protected |
| Points the settings at a network share | No login is sent | The path is not touched until the user agrees, for this run only |
| Puts back an older copy of the vault | It opens, and the user is warned | Restoring a backup is normal, so this never blocks. A program that also changes the counter copy is not noticed |
| Starts a second copy | It cannot save | A second start only brings the first window forward |
| Offers an old signed installer as new | No | The signed manifest binds the version |
| Steals the sync files or the WebDAV password | No, not to read them | They are encrypted with a random 256-bit code. With the server password alone nothing can be deleted on a server that refuses deletion, which the author's own server does. A general server may allow it |
| Runs a hostile sync server | Cannot read or change anything | Every file is authenticated, and the file name is bound in. It can withhold files, so a computer can miss changes without knowing |
| Photographs the computer's "Add a phone" QR code | No, not without the PIN | It is encrypted under an 8-digit PIN through Argon2id (128 MiB), so guessing costs up to 100 million Argon2id runs; it also stops working after 10 minutes. With the PIN too, it gives the whole sync |
| Has the sync code and access to the files | Yes | Treat the code like a password. Old files stay readable until they are removed. Backup, Sync, Make a new sync code replaces it: what is sent after that needs the new code. Remove the old files with the server's own tools |
| Two vaults on one phone mix | Kept apart | Each has its own folder, master password, key file, sync settings (inside the vault) and Keystore key; only one is open at a time, and opening another locks it first. Autofill uses the vault chosen last |
| An app on the phone asks autofill for a password | Only with the person, and only the one picked | Nothing is offered until the fingerprint or PIN; the list puts the same site or app first, and a password goes only where the person chooses. A browser that lies about the page address is not caught |
| An app gets a sign-in code through autofill | Only the code picked, for that field | Same fingerprint or PIN as for a password; only the current digits go back, never the secret key |
| An app tricks the person into saving a sign-in | Only after the person says yes twice | Android's prompt, then MasterSafe's own screen with the app's name and package, then the fingerprint or PIN. The password waits only in memory, two minutes at most; a look-alike app can only save into its own `androidapp://` entry or replace the same site and user name, whose old password stays in history |
| Has a lost or stolen phone or computer that syncs | Yes, until the code is changed | Make a new sync code on a computer; the lost device can no longer read what is sent after that. Its vault still needs its master password |
| Runs a hostile web site with a password entry in the vault | Cannot reach this computer or the network | Only `/favicon.ico` over https, public addresses only, one same-site redirect, 256 KiB, 5 seconds, PNG or ICO, and only a picture redrawn by the app is kept. An icon proves nothing about a site |

## Recovery and old vaults

| Risk | Position |
| --- | --- |
| Someone finds your recovery key file | They also need its passphrase. The key file holds the private key encrypted with Argon2id and AES-256-GCM. Keep file and passphrase apart |
| Someone finds a recovery backup | It is encrypted to the recovery public key (hybrid, post-quantum). Without the private key it is unreadable |
| Someone photographs the printed recovery key | Same as finding the key file: they also need the passphrase, which is not printed |
| Someone finds one of the 3 key parts | Nothing: one part tells nothing about the key. Two parts rebuild the key file, which still needs its passphrase |
| Someone gets both the key file and its passphrase | They can read every recovery backup you made. Treat them like the master password |
| An archived old vault | Still encrypted under its old password. It stays on disk until you delete it, so an old password that leaked still protects only that old data |
| `settings.json` | Holds no secrets: theme, paths and the recovery **public** key. It is not protected, so nothing in it is trusted once a vault is open |
| A recovery backup | It holds the sync code and WebDAV password, so a recovery restores sync too. Protected by the recovery key. Password-protected backups and `.kdbx` exports leave them out |
| A vault saved by a version before 1.6 | Kinds, fields and dates survive in the notes. Sync settings, security settings, the counter, groups and icons are lost, so sync must be joined again |
| A recovery backup that is out of date | Restoring gives the data as of the backup. The Recovery page shows when the last one was made |

## Mitigations for the unlocked state

An unlocked application can always be read by software running as the same user. To shorten the window, the
vault locks after a period of inactivity (set in Settings), wipes the data key and decrypted data when it
locks, and clears copied passwords from the clipboard after 30 seconds, 1 or 2 minutes (your choice; 2 minutes at first), and keeps them out of the Windows clipboard history and cloud clipboard (a new copy restarts the wait; text that is no longer a copied secret is not touched). Every lock, and closing the program, clears a copied secret at once.

## Out of scope

- A compromised operating system, malicious drivers, or malware with memory access while the vault is unlocked.
- Keyloggers capturing the master password or Windows PIN.
- Screen capture of codes while they are displayed.
- Another program that reads the clipboard, or a clipboard manager that ignores the markers that keep secrets out of clipboard history, before a copied value is cleared.
- Physical attacks on the TPM.
- A program running as you while the vault is unlocked. It can log keystrokes and read the screen. MasterSafe blocks ordinary memory reads, except while a Windows Hello prompt is open, but a program that rewrites that permission, or one running as an administrator, gets past it. No password manager can fully stop this.
- Weak master passwords. The application requires at least 12 characters and refuses very weak passwords; a longer passphrase is much safer.

## Known gaps (planned)

- Linux has no hardware unlock method yet (Windows Hello and the FIDO2 integration use Windows APIs); the master
  password works everywhere. A Linux FIDO2 backend (libfido2) is planned.
- A security key must support the CTAP2 `hmac-secret` extension. Older U2F-only keys do not.
