# Changelog

All notable changes to MasterSafe Authenticator. The newest version is first. Dates are when the version was built.

## Unreleased

### Android (test version)
- 0.1.0-preview.23 (version code 23): the next build for Google Play's closed test, with the phone's part of 1.11,
  also published on GitHub as a pre-release with the APK.
  - A bar at the bottom counts down until a copy leaves the clipboard, with Clear now; the time can be chosen in
    Settings (30 seconds, 1 or 2 minutes). On Samsung phones it says that the system keeps its own clipboard history,
    which MasterSafe cannot empty, and points to Fill with MasterSafe.
  - The search boxes on Codes and Passwords have an x that empties them.
  - Protection against overlays (tapjacking): other apps' overlays are hidden on Android 12 and newer, and a tap that
    comes through another app's window is ignored. New permission HIDE_OVERLAY_WINDOWS, granted at install without a
    prompt.
  - Locking no longer leaves the last message, which could name an account, on the unlock screen.
  - The help on Locking explains the clipboard history of keyboards and of Samsung phones.

## 1.11.0 (2026-12-31)

### Security
- When the breach check is allowed in Settings, a new master password (a new vault, Change master password, or a
  reset with the recovery key) is looked up the same way as other passwords (only 5 characters of its SHA-1 hash are
  sent) and refused if it is in known breaches. A service that cannot be reached never holds up the new password.
- The Security check-up says how much each guess at the master password costs (Argon2id memory and passes) and points
  to Test and strengthen when it is below the default, for example in a vault made on a phone or by an old version.
- Change master password and the reset with the recovery key checked only the length of the new master password; they
  now refuse one that is too easy to guess, as creating a vault always did.
- Linux: codes are hidden until clicked on a new install, because no window can be kept out of screenshots there, and
  the check-up asks for hidden codes instead of a screen capture block Linux cannot have.
- Android: protection against overlays (tapjacking). On Android 12 and newer, other apps' overlay windows are hidden
  while MasterSafe, its QR scanner or its autofill list shows; on every version, a tap that comes through another app's
  window is ignored, with a message saying why. A new permission, HIDE_OVERLAY_WINDOWS, is granted at install without a
  prompt. In English, Spanish and Finnish.
- Android: locking no longer leaves the last message on the unlock screen, such as "Copied the GitHub code", which
  named an account and said the clipboard would be cleared after it already was.

### Added
- A bar at the bottom of the window, and of the phone's screen, counts down the seconds until a copied password or code
  leaves the clipboard, with Clear now to remove it at once. At the end the computer says whether the clipboard was
  cleared or left alone because it holds something else; screen readers hear only that, not every second. Windows,
  Linux and Android, in English, Spanish and Finnish, with the help updated.
- Every search box (codes, passwords and help on the computer; codes and passwords on the phone) has an x that empties
  it, and Esc empties it too. In an empty box Esc still goes back or closes as before.
- Android: choose how long a copy stays on the clipboard in Settings: 30 seconds (as before), 1 minute or 2 minutes, as
  on the computer. On Samsung phones, whose system keeps its own clipboard history that no app can empty, whatever the
  keyboard, the countdown and Settings say so and point to Fill with MasterSafe. In English, Spanish and Finnish, with
  the help updated.
- Desktop: counter-based (HOTP) accounts have a Next code button on the codes page, and show their counter. Use it after
  the code shown was used: the counter goes up by one and the vault is saved. It never goes back, here or in sync, so a
  used code is not shown again. In English, Spanish and Finnish, with the help topic updated. Before, the counter could
  only be changed by adding the account again with another otpauth link.

### Changed
- About, on the computer and on the phone: the main button opens the new MasterSafe page on the author's site, in the
  language the app shows (what it does, how to install it, common questions). The list on the computer starts with
  the technical article (how MasterSafe came to be and how it is built). The help's About topic links both. Before,
  the button opened the article, in English.

### Fixed
- Two texts said the opposite of what the program does. The Recovery page now says to keep the recovery key's
  passphrase in a different place from its file, as the rest of the program does. Change master password now says that
  Windows Hello and security keys are removed and need to be added again; it said that Windows Hello keeps working.
  The README and docs/Security.md said the same and are corrected too.
- The screenshots tool built again: it asked for Avalonia 12.1.6 while the app uses 12.2.2.
- Sync: a file that another program (Syncthing, Dropbox, a slow server) was still copying when MasterSafe read it was
  marked as read and never opened again, so the changes in it could be missed until another device sent a newer file.
  It is now read again later, at the next sync and then less and less often for about 11 days, and never holds up new files.
  The message after a sync says so, in English, Spanish and Finnish.

### Documentation
- The threat model no longer lists the Windows clipboard history both as covered and as out of scope: secret copies are
  kept out of it; other programs that read the clipboard are what is out of scope.
- The comparison with other apps mentions the Android test version in its summary too.
- docs/Translating.md and CONTRIBUTING.md now say that new languages and outside language files are not accepted for
  now, because every security text must be checked and kept right by the author. The languages are built into the
  signed program on purpose. The steps for adding a language are kept, for the maintainer and for personal builds.
  Native-speaker reviews of the Spanish and Finnish are still welcome. CONTRIBUTING.md now names the CHANGELOG section
  "Unreleased", as it is called.

### Help
- Desktop: the sync topic is now "Sync between computers and phones": Add a phone, the list of devices, Remove and
  Make a new sync code. A new topic, "Key file", explains how to turn it on, sign in with it, replace it or stop using
  it, and what happens if every copy is lost. In English, Spanish and Finnish.
- Android: a new help topic, "Key file", on signing in to a vault that uses one.
- Android: the help says that a keyboard with its own clipboard history (such as Gboard) may keep a copy, and how to
  avoid it, and that Samsung phones keep one in the system whatever the keyboard, which no app can empty.

### Android (test version)
- 0.1.0-preview.22 (version code 22): the next build for Google Play's closed test, also published on GitHub as a pre-release with the APK.
  - Counter-based (HOTP) accounts show their code and counter, with a Next code button, as on the computer: after the
    code shown was used, it moves the counter up by one, saves the vault and syncs. Before, the phone only said "Use
    the computer". Filling in other apps still offers time-based codes only. In English, Spanish and Finnish, with the
    help topic "Add a sign-in code" updated, and tests (RFC 4226 codes 755224, 287082, 359152).
- 0.1.0-preview.21 (version code 21): the build for Google Play's closed test, with the fixes below.
  - In Spanish the phone now says tú everywhere, as its help already did, and names the computer's Backup page
    "Copias" as the computer does. A test keeps it that way.
  - A screen reader reads the hint of each field in the phone's language: the hints were translated on screen, but
    Android read the English ones aloud as the fields' names.
  - The scroll bar sits beside the text in the page margin, so it no longer covers the end of a line (the closing
    quote of 'Add a phone' on Sync was hidden). A test checks every page.
- 0.1.0-preview.20 (version code 20): the first build for the closed test in Google Play, as an app bundle signed with
  the same key as the APK, so a phone with the APK from GitHub can later update from Play without losing the vault.
- 0.1.0-preview.19: the list of devices that sync shows a phone set up again only once, as on the computer.

### Build
- The fuzz tests count "this vault needs its key file" as a clean refusal of a damaged vault file (the nightly run
  found a damaged file that gained a key file check), with a test for that case.
- A test now checks that every text on the phone's screens has a Spanish and a Finnish translation, as on the desktop.
- Removed the `MasterSafe.Data` project (SQLite through Entity Framework Core), which the app never used, and its packages.
  Vaults are not affected: they never went through it.
- Avalonia 12.2.2 on every project, Avalonia.Android too: Dependabot does not see the Android project, so its lock
  file workflow now keeps Avalonia.Android at the Avalonia version, and a test checks that they match.
- `scripts/build-android.ps1` builds from clean `bin` and `obj` folders, so a file from an earlier build (such as a bundle
  signed with another key) can no longer end up among the files to publish.

## 1.10.0 (2026-12-27)

### Security
- Key file: Settings, Key file creates a `.mskey` file, replaces it or stops using it (the master password is asked
  each time). The sign-in screen then asks for the file and remembers where it is on this computer. A vault can need a small `.mskey` file together with the master
  password, so a stolen vault cannot be opened by guessing the password alone. Windows Hello, the security key and the
  recovery key still open it without the file. Turning it on, changing it or the password forgets the old copies of the
  vault file, which open without it. Versions 1.9 and older report a wrong password for such a vault.

### Added
- Android: the first APK signed with MasterSafe's own key, 0.1.0-preview.18, is a pre-release on GitHub, and
  [docs/Android.md](docs/Android.md) explains how to install, check and update it without Google Play. Installing it over a
  test build needs an uninstall first, which removes the phone's vault, so sync or back it up before.
- Import, **Scan the screen**: reads the QR code of a site's set-up page straight from the screen, so it no longer has to
  be saved as a picture first. MasterSafe steps aside for half a second, reads the screen in memory (Windows, and Linux
  with X11), keeps only authenticator codes and wipes the picture. **Paste a QR image** reads a screenshot from the
  clipboard, which is the way on Wayland. MasterSafe comes back in front with the result, also when it minimises to the
  tray. Several codes on one screen are all added. The phone already scans with its
  camera.
- Backup, Sync, **Add a phone** (WebDAV sync only): shows a QR code and a one-time 8-digit PIN for MasterSafe on the
  phone, for 10 minutes. The phone scans the code, asks for the PIN and joins the sync with nothing else to type. The code
  is encrypted under the PIN with Argon2id, so a photo of it alone opens nothing; the computer forgets it when it is done,
  when it runs out or when the vault locks.
- Backup, Sync lists the **devices that sync the vault** (name, computer or phone, when added and last seen). Each device
  adds itself when it syncs, and writes its line again only when it sends a change, or once a month, so the server does
  not fill up. A device can be removed from the list, and **Make a new sync code** shuts all the others out: files sent
  after that need the new code, so each kept computer joins again and a phone is added again.
  A phone set up again, or a computer whose line an older MasterSafe dropped, shows once: the old line of the same name and
  kind, not seen since the new one joined, is hidden (not removed, so a second device of that name shows again once it
  syncs).
- Settings, **Colour**: MasterSafe's teal or **blue**. Blue, with orange for warnings, is easier to tell apart for people
  with red-green or blue-yellow colour blindness. It works with light, dark and "Follow the system"; high contrast keeps
  its own colours. Its contrast is checked by a test, as for the other themes. The phone has the same.
- Passwords: a password whose site also has a sign-in code shows the live code under it, with Copy code, so both are
  in one place. The phone does the same.
- Codes show the site's icon when a password of the same site has one (by its name or address), on the computer and on
  the phone. Nothing is fetched for this.

### Changed
- Settings is split into tabs, so each part fits on the screen without scrolling. "Open Settings" in the update notice
  opens the Updates tab.
- About shows the Vergara family crest next to the author's name, turning slowly as on the author's site (still when the
  system asks for less motion).

### Android (test version)
- MasterSafe's own Android signing key: `scripts/new-android-key.ps1` makes it once on the maintainer's computer (the
  keystore stays offline), and `scripts/build-android.ps1 -Sign` signs the APK with it, or `-Sign -Bundle` the app bundle
  for Google Play, and checks the certificate against `signing/android-signing-cert.sha256`. Signed APKs are published as
  pre-releases on the release page until Google Play. The version code now goes up with each published build (18).
- New `MasterSafe.Android` app, built with `scripts/build-android.ps1`. The phone keeps its own vault in the app's private
  folder: made on the phone with a master password, or a vault file brought once through the system file picker (with
  its key file when it has one). It shows and copies codes, and accounts can be added (an `otpauth://` link or the
  secret key) and deleted.
- Sync through WebDAV, the same sync as between computers: join with the sync code from a computer, or start a new sync
  from the phone and type its code on the computers. The phone syncs after unlocking and after each change. The address,
  login and sync key are kept inside the encrypted vault.
- Join a computer's sync by its QR code: Sync, Scan the computer's QR code, then type the 8-digit PIN the computer shows.
  The address, login and sync code are filled in and the phone joins. After 5 wrong PINs the scanned code is dropped.
- Scan a QR code to add an account: the camera reads the site's QR code on the phone itself, with ZXing.Net and no
  Google services, and adds the account; a Google Authenticator export QR code brings all its accounts. Accounts that
  are already there are skipped. The camera is asked for the first time it is used; leaving the app from the scanner
  locks it.
- New look: a top bar with scan, add, lock and close; tabs at the bottom (Codes, Passwords, Sync, More); each account
  with a round coloured letter, a large code and a countdown ring; MasterSafe's teal in light and dark, with readable
  text on the main buttons.
- A close button locks the vault and closes the app.
- A start screen with the name, author and version, as on the computer; the sign-in screen shows "MasterSafe
  Authenticator by Gabriel Vergara Ezcurdia".
- Sync lists the devices that sync the vault, this phone marked; the phone adds itself with its own name.
- Passwords and codes show the site icons saved on the computer.
- **Fill passwords in other apps** with Android's autofill (More, Fill passwords in other apps, Turn on): a sign-in
  screen offers "Fill with MasterSafe"; after the fingerprint or PIN the passwords for that site or app come first, and
  the one picked is filled in. Passwords no longer need the clipboard, which Samsung phones keep in a history. It needs
  fingerprint or PIN unlock.
- **Sign-in codes in autofill**: a field for a verification code offers "Fill the code with MasterSafe". After the
  fingerprint or PIN it lists the codes, those for that site or app first, with the live number and the seconds left;
  the one picked is filled in without spaces. The number stays readable on the list, for typing it on a computer.
- On keyboards that support it (Android 11 or newer), the offers also show in the keyboard's suggestion bar.
- **Save new sign-ins**: after signing in somewhere new, Android asks "Save to MasterSafe?". MasterSafe then shows the
  user name and the app or site (the app's name and its package, so a look-alike is easy to spot) and asks for the
  fingerprint or PIN before anything is written. The same site and user name updates that password and keeps the old
  one in its history. A sign-in from an app is kept as `androidapp://<package>` and offered first for that app only. The
  password waits only in the app's memory, for at most two minutes.
- **More is a menu**: Settings (look, colour, language, locking, fingerprint unlock, autofill), Vaults, Help and About.
  Help and More are also on the start and sign-in screens.
- **Help on the phone**: eleven short topics, step by step: what the vault keeps, the master password, adding codes,
  passwords, filling in other apps, MasterSafe in Chrome (Chrome needs "Autofill using another service"), using the computer's vault, several vaults, locking, a lost phone, colours.
- **Themes on the phone**: the phone's setting, light, dark or high contrast, in MasterSafe's teal or in blue (easier
  with colour blindness), as on the computer.
- The "Fill with MasterSafe" offer, the keyboard suggestion and the list of passwords show MasterSafe's icon, so it is
  clear where the password comes from.
- **Add and change passwords on the phone**: Passwords, + adds one; an open password has Change and Delete (deleted
  ones go to the recycle bin, as on the computer). The generator makes a strong password. Changes sync like any other.
- Starting the app shows only MasterSafe's colour, then its own start screen, without the system's icon screen first.
- **In Spanish and Finnish**: the phone follows its own language, or the one chosen under More, Language (phone
  language, English, Español, Suomi). The Finnish texts still need a native speaker's review. The fill screens and the fingerprint prompt are translated too; names, codes and notes are never changed.
- **Several vaults on one phone** (Vaults, on the sign-in screen and under More): add one by making it or bringing a
  vault file, open another (the open one locks first), rename or remove. Each has its own master password, key file,
  sync and fingerprint unlock. The vault the phone had stays as the Main vault. Autofill fills from the vault chosen last.
- Changing the language takes effect at once.
- **Lock after leaving the app** (More): at once (as before), or after 30 seconds, 1 minute or 5 minutes, so a code
  can be pasted in another app. Turning the screen off always locks at once; the clipboard is emptied when it locks. The
  computer app already locks after a chosen idle time.
- Autofill no longer stops on a field that another app leaves half described.
- The "Fill with MasterSafe" offer has its own colours, so its text no longer disappears on some Samsung phones.
- Passwords: the passwords from the vault are listed, with search, and each one opens to show and copy its user name,
  password, website, notes and extra fields. Secret fields stay hidden until shown. A password whose site has a code
  shows that code under it, with Copy.
- Unlock with a fingerprint or the phone's PIN (Android 11 or newer), turned on under More. The vault key is encrypted
  with an AES-256-GCM key in the Android Keystore (StrongBox when the phone has it) that works only right after a
  strong fingerprint or the phone's PIN, only while the phone is unlocked, and is deleted by Android when a fingerprint
  is added; then the master password is needed again. The master password is never stored.
- More also shows About: version, the turning Vergara crest, the author, and links to the article, support, the source
  code and the author's site.
- Its permissions are the internet, for sync (https only), the fingerprint, for the optional unlock, and the camera,
  only for scanning. It keeps no backup, blocks screenshots, locks and empties
  the clipboard when it goes to the background, and removes a copied code after 30 seconds. Counter-based (HOTP) codes
  stay on the computer.
- Fixed: syncing closed the app. Release trimming removed parameter names that the vault's JSON reader needs; they are
  kept now. An error that nothing catches is shown and kept, with a button to copy it, instead of closing the app.
- Fixed: opening the app again while Android still held its old screen stopped the app; there is only one screen now.

### Build
- Dependabot NuGet pull requests now run their own required checks after the lock files are refreshed. Before, the
  build ran separately and the pull request did not count it, so it could not be merged without bypassing the rules.
- GitHub Actions updated: action-gh-release 3.0.6, sbom-action 0.24.4, codeql-action 4.39.7, dependency-review-action 5.0.1.

## 1.9.0 (2026-12-12)

### Security
- First step to keep secrets out of .NET strings: `SecretText` holds a secret encrypted under a random key for this run of
  the program, decrypts it only into a wiped buffer while it is used, and becomes unreadable when the key is wiped on lock.
  It reads and writes the vault JSON without making a string, so the vault format stays the same.
- Passwords, their earlier versions, entry fields and authenticator keys are now held as `SecretText`: the vault is read
  without turning them into strings, and locking wipes the key, so no readable copy outlives the lock. Authenticator codes,
  the breach check, KeePass export and duplicate detection on import work from wiped buffers.
- The editors show a stored password, hidden field or authenticator key as dots without holding its text: the text is
  only put into the box when you click into it or reveal it. Saving without touching it keeps the stored secret.
- Copying on Windows puts the secret on the clipboard straight from a wiped buffer, still kept out of the clipboard
  history. The clipboard is cleared by a salted hash of the copy, so the text is not kept meanwhile and the clear still
  works after a lock. On Linux the clipboard only takes a string, so one is made for the copy.
- The password strength check (editor and Password health) works on the characters directly, without making a string.
- The master password, the recovery key passphrase and the passwords of backups and KeePass files go to the key
  derivation as `SecretText`, and their UTF-8 bytes sit in a pinned buffer that is wiped straight after. The only string
  left is the one in the box while you type, and it is cleared after unlocking and on lock.

## 1.8.3 (2026-12-09)

### Security
- Built with .NET 10.0.16 (published 2026-12-08), the security release that fixes 23 vulnerabilities in the runtime
  that 1.8.2 carried inside its installer and packages (.NET 10.0.15). No package in the lock files has a known
  vulnerability.
- CodeQL now also checks the GitHub workflows, for example for script injection. A one-off Semgrep scan
  (2026-11-29, 288 files) found nothing in the app code; it led to the fixes below and now reports 0 findings.
- The Dependabot lock-file workflow passes the branch name to its commands through an environment variable.
- Dependabot waits seven days after a version is published before proposing it (security updates are not delayed).
- The announcement script only posts over https, through `http.client` with the default certificate checks (urllib also
  opens `file://` addresses), and stops on an error status.
- Five `Path.Combine` calls that Semgrep flagged join a folder with a fixed name or a `Path.GetFileName` result, so they
  cannot leave the folder; they are marked `nosemgrep` with the reason.

## 1.8.2 (2026-11-23)

### Added
- **Move folders:** a password folder can be moved into another folder or to the top level, with its passwords,
  subfolders, empty subfolders and icons. Use the "Move the selected folder into" box under the folder list, the
  folder's right-click menu (Move to...), or drag the folder onto another one, or onto All passwords for the top level.
  A move into the folder itself or one of its subfolders, onto a name that already exists there, or deeper than
  8 levels is refused and changes nothing.

## 1.8.1 (2026-11-22)

### Added
- **Portable Windows copy:** `MasterSafe-Authenticator-<version>-win-x64-portable.zip`, the program folder without an
  installer. Unpack it and run `MasterSafe.App.exe`; the vault stays in `%LocalAppData%\MasterSafe`. It is signed and
  listed in the signed manifest like every release file. A portable copy downloads the zip, not the installer, when
  it updates.
- **Microsoft Store package:** `installer/build-msix.ps1` packs the release's portable zip as an MSIX for the Store.
  Inside the Store package MasterSafe never looks for updates itself; the Store updates it. The package keeps the
  vault in `%LocalAppData%\MasterSafe`, outside the package, so uninstalling it does not delete the vault.

### Fixed
- The `.sha256` files of the Windows installer and command-line tool end their line with LF, so `sha256sum -c` on Linux
  and macOS reads them (1.8.0 and earlier wrote CRLF).

## 1.8.0 (2026-11-22)

### Added
- **Restore a daily copy from the app.** The Vaults page lists the 7 daily copies of the main vault, each with a
  **Restore...** button. Restoring waits for any save, locks, copies the vault in use to the archive (`...-before-restore.sauth`)
  and swaps the copy in atomically. A copy is checked to be a readable vault first, and only real files in the snapshots
  folder named after the main vault are accepted.
- **Recovery key on paper.** On the Recovery page, **Print the recovery key...** saves a page with the recovery key file as
  4 QR codes and as text in short groups. The key stays locked with its passphrase, which is never printed. To restore,
  **Read a printed key...** on the "Forgot your master password?" panel reads photos or scans of the pages; a code that
  cannot be read can be typed in, and each piece has a check that says which piece has a typing mistake.
- **Recovery key in 3 parts.** **Split the recovery key...** on the Recovery page saves 3 `.msrkpart` files: any 2
  rebuild the key file, 1 alone tells nothing about it (Shamir's secret sharing, 2 of 3). The key still needs its
  passphrase. **Add a key part...** on the "Forgot your master password?" panel takes them; a damaged part or parts of
  different keys are named.
- Printing or splitting the recovery key first asks to open the saved `.msrk` file; the picker now says so and starts
  in the folder where the key was saved.
- **Help on the sign-in screen.** **Help (F1)** at the bottom left and **About** at the bottom right; F1 opens the help
  without unlocking (it holds no vault data) and F1 again, or **Back to sign in**, returns.
- **Folders can be closed.** An arrow in front of a folder with subfolders hides or shows them, and **Hide** / **Show folders**
  gives the passwords the whole width.
- **Pages use the window width.** Cards grow with the window up to a readable width (1200), instead of stopping at a
  fixed narrow column.
- "Forgot your master password?": the **Add a key part...** button wraps instead of being cut off, and a message about
  restoring shows under **Restore my data**, where it is seen.
- **Program files are checked.** Each release lists its program files with their SHA-256 (`installed-files.txt`, in the
  format of `sha256sum`). At start-up MasterSafe compares its own files with that list and shows a notice for a changed,
  missing or added program file (such as a planted `.dll`). When it may look for updates, it also compares the list with
  the copy in the signed release. About shows the result.
  `MasterSafe.Cli check-installed <program folder>` runs the same check from the command line. The Windows installer
  now removes the `.dll` and `.pdb` files of earlier versions first, so no leftover file is reported.
- **Sign-in pause and automatic lock ignore clock changes.** Both are timed by the system tick count, so moving the clock
  forward does not end a pause after wrong passwords and moving it back does not keep the vault open longer.
- **A turned-back sign-in counter is noticed.** The vault keeps, per computer, how many wrong master passwords there were
  when it was last opened. If the settings file shows fewer, the next sign-in says so and the security log records it;
  wrong passwords are counted from that record, so resetting the visible counter no longer hides them.
- **Buttons follow the theme.** Secondary buttons have the accent border and text (green) instead of plain grey, in
  light and dark; high contrast is unchanged.

### Security
- Deleting a vault no longer removes Windows Hello or security-key credentials that another listed vault still uses (for
  example the copy kept before a restore).
- On Linux the archive folder is created readable by its owner only, like the snapshots folder.

### Maintenance
- **Patch watch.** The release workflow fails unless the bundled .NET 10 runtime is the newest one
  (`scripts/check-dotnet-patch.sh`). A daily `patch-watch` workflow opens an issue when Microsoft publishes a newer .NET 10
  security release, or a package of the published release gets a known vulnerability, so a rebuild is never missed.
- **Dependencies:** Entity Framework Core 10.0.15 and coverlet 10.1.1. Dependabot now opens one NuGet pull request a week, and a
  workflow refreshes its lock files and starts the build, so these updates no longer fail in CI.
- **Finnish reviewed by a native speaker:** corrections to the secret key wording, the language, zoom and recovery messages and the
  help text. Rewording only; no key or placeholder changed.
- **README with pictures:** an animated six-step tour and four screenshots, a corrected "Planned" line and links to the guided tour,
  the snapshots article and the authenticator guide on the author's site. The roadmap now shows winget in review, Scoop and the `.deb` done, and Flathub on hold.
- **The screenshot tool** has a `tour` scene (first start, sign-in, add account, import, codes, add password) and a `snapshots` scene that draws the Vaults, Backup and "older copy" pages, and performs the snapshot restore with
  real file copies as a check. A `--data-folder` option shows a made-up path instead of a temporary folder.
- **Documentation:** the `snapshots` folder (7 daily copies of the vault) is now listed in `docs/FileLocations.md`, with how to restore one.
- **Install with Scoop** (Windows): `scoop bucket add mastersafe https://github.com/GabrielVergara/MasterSafeAuthenticator`, then
  `scoop install mastersafe`. The manifest is in `bucket/`; `scripts/update-scoop.ps1` points it at each new release.
- **Release announcements** on Bluesky and Mastodon through a workflow that does nothing until its secrets exist, a social preview
  image and repository topics.
- **The winget workflow checks every day.** Once the first package is accepted it proposes the newest signed release by
  itself (if winget lacks it and no pull request is open) and opens an issue to say so.
- **SkiaSharp 4.156.1** (drawing and QR codes) and its Linux native library. They must change together, so the two
  separate Dependabot updates failed; the lock files are refreshed. Tests pass on Windows and Linux.

## 1.7.2 (2026-11-15)

### Linux
- **A `.deb` package for Debian, Ubuntu and Linux Mint**, for x64 and arm64:
  `mastersafe-authenticator_<version>_<arch>.deb`. Install it with a double click or
  `sudo apt install ./mastersafe-authenticator_<version>_amd64.deb`; remove it with
  `sudo apt remove mastersafe-authenticator`. The package manager checks the processor and the dependencies, and removing it
  keeps your vault. It holds the same files as the `.tar.gz`, is signed like the other files, and installs in `/opt`.
  To update, install the newer `.deb`; the in-app update still downloads and verifies the `.tar.gz`.
- **The installer checks the processor.** An arm64 package on an x86_64 computer (or the reverse) installed without
  complaint and then could not start ("Exec format error"), so clicking the menu entry did nothing. `install.sh` now
  says which package to download instead.

### Stores
- **The winget workflow waits for the first package.** It warns instead of failing while `GabrielVergara.MasterSafeAuthenticator` is not yet in winget-pkgs; run it by hand for 1.7.2 once the 1.7.1 pull request is merged.
- **Flathub is on hold.** Its rules ask for a build from source, a longer history and a person-written manifest, so the
  submission waits (see [docs/Distribution.md](docs/Distribution.md)). The winget package is under review.

## 1.7.1 (2026-11-15)

Fixes found on Linux Mint 22, and the packages for winget and Flathub.

### Linux
- **Signatures are checked on every Linux.** Linux Mint 22, Ubuntu 24.04 and other systems with OpenSSL older than 3.5
  have no ML-DSA, so "Download and verify" refused every update and the command-line tool could not verify a download.
  Verifying now falls back to the managed ML-DSA-65 of BouncyCastle (MIT licence); signing still needs the system's.
  Versions 1.7.0 and older cannot verify on these systems, so download 1.7.1 once by hand and check it on another
  computer, or compare its SHA-256 with the release page.
- **Installing while MasterSafe runs is refused.** Replacing the files under a running copy (often hidden in the tray)
  left the old copy in charge, so the new version seemed not to start. `install.sh` now asks you to choose Exit first.
- **An uninstaller stays installed:** `masterSafe-authenticator-uninstall` removes the program, the launcher and the
  menu entry, and keeps your vault. It also refuses while MasterSafe runs.

### Stores
- **winget and Flathub packages.** Manifests for the Windows Package Manager (`winget install mastersafe`) and a Flatpak
  for Flathub, both built from the signed release files. A workflow proposes each new signed release to winget. See
  [docs/Distribution.md](docs/Distribution.md).
- **Updates inside a Flatpak come from Flathub.** The app no longer looks for or downloads updates there, and Settings
  says how to update instead.
- **Licence 1.2.** Approved software repositories (winget and Flathub) may distribute the official signed release files
  in their own package format.
- The Linux archive also contains the Flathub desktop entry, metainfo and launcher, in `flatpak/`.

## 1.7.0 (2026-11-15)

A release about deeper protection and an easier move from KeePass.

### Security
- **A new encryption key with every new master password.** Changing the master password now also replaces the vault's
  random data key and encrypts everything again. Anyone who copied the old key, or an old vault file and the old password,
  cannot read anything saved afterwards. Windows Hello and security keys hold the old key, so they are removed and
  Settings asks you to add them again. "Test and strengthen" keeps the same password and key, and so keeps them.
- **Spare security keys.** Up to 5 security keys per vault. Unlocking asks Windows once for all of them, so you touch
  whichever key you have.
- **Security events.** Settings lists recent unlocks (and with what), wrong passwords before an unlock, master password
  changes, unlock methods added or removed, exports and attached files saved to disk. They are kept inside the encrypted
  vault, never in a log file, stay on this computer (sync does not copy them) and leave memory when the vault locks.
- **Copying many secrets pauses.** After 20 secrets copied within a minute, copying pauses for 30 seconds and the pause
  is recorded as a security event. A person never copies that fast; a script or an AI agent driving the open program
  could empty the vault in a minute. This slows it to hours and leaves a trace.
- The new KeePass reader is part of the fuzz tests, and limits the memory and time a database may ask for before any work.
- Packages updated: Avalonia 12.1.6, SkiaSharp 4.156 (image decoding), CsWin32 0.3.371. No known vulnerable packages.

### KeePass
- **Open KeePass databases (.kdbx) directly**, with their password and key file: KeePass 2 and KeePassXC, format 3.1 and
  4.x, AES-256 or ChaCha20, AES-KDF, Argon2d or Argon2id. The database is only read and goes through the same preview as
  an export. No unencrypted export file is needed any more. Twofish is not supported.
- **Extra fields come along.** A KeePass field such as a PIN becomes an extra field, hidden when KeePass protected it.

### Backup page
- **Export to KeePass always says what happened.** A short or empty file password, a cancelled dialog or any error is
  shown right under the buttons, instead of the button seeming to do nothing. The save dialog opens in the backup folder.
- **Choose the backup folder in the folder dialog** with "Choose folder...", instead of typing the path.

### Codes
- **A countdown ring** beside each code, drawn like the logo: it empties clockwise and turns red in the last 5 seconds.
  The seconds stay as text in its middle, and screen readers read "N seconds until the next code".

## 1.6.2 (2026-11-08)

### Logo
- **The logo draws itself on the start screen.** The amber ring sweeps clockwise into the logo and the keyhole fades in,
  once, in 1.6 seconds, ending on the usual logo. It replaces the separate progress bar. When animation effects are turned
  off in Windows, the finished logo shows at once.

### Licence
- **Licence version 1.1.** MasterSafe is not open source, and the licence now says so plainly. The code is published for
  security review and personal builds only: it may not be published or shared, changed or not, put under an open source or
  any other licence, copied into another project, or used to train AI models. A fork on GitHub may only be used to propose
  changes back. Contributions and donations are covered too. It applies from 8 November 2026 and to every release from 1.6.2.

### Support the project
- **Support MasterSafe** button in the About window. It opens the donation page on the author's site, which links to PayPal.
  The program itself never handles a payment, and the only pages it opens are still the author's own.
- The Help topic "About, licence and support" explains the licence and donations in English, Spanish and Finnish.
- The repository has a Sponsor button, a code of conduct, a contributing guide, a support page, issue forms and a
  pull request template.

## 1.6.1 (2026-11-04)

### Fixes
- **Changing the kind of a new item now changes its fields.** Choosing Payment card and then Identity or Secure note kept the card fields. Now the fields of the new kind replace the empty ones of the old kind, and anything already typed into a field stays.
- **The About window fits its content.** It is as tall as what it shows, so the signing key fingerprint is no longer hidden below the edge. It also follows the text size setting like the main window, and only scrolls when the screen is too small.
- **The sign-in screen shows the version**, for example "MasterSafe Authenticator 1.6.1", so you can tell which version you are unlocking.

## 1.6.0 (2026-11-03)

A release about being harder to attack and easier to use, with sync between your own computers. Vaults from older versions open
as before. See [docs/SecurityReview.md](docs/SecurityReview.md) for what is still weak.

### Security
- **One running copy.** A second start brings the first window forward and ends, so two copies can never overwrite each other's saves. The lock goes away with the program, even after a crash.
- **Security settings are inside the vault.** Automatic lock time, lock on computer lock, lock on minimize, clipboard wait, screen capture block, breach check, hidden codes and website icons are stored in the encrypted vault, and its values win after unlocking. Editing `settings.json` can no longer turn them off once the vault is open. An older vault takes its first values from the settings file, once.
- **Network shares are refused until you agree.** A vault path on a share in the settings file is not touched, and the sign-in screen asks you, because Windows sends a form of your network password as soon as it looks at the file. The agreement lasts for one run and cannot be stored. The list of known vaults and the automatic backup folder follow the same rule.
- **An older copy of the vault is noticed.** A save counter is kept in the vault, and a copy of it outside. If the vault is older, the codes page says so in plain words. This never blocks you, because restoring a backup is normal. It catches a swapped file, not malware that also changes the copy.
- **The version is bound into the release signature.** A signed manifest lists the version and the SHA-256 of each file, and the app refuses an update whose signed version differs from the one offered or is not newer. Each file keeps its own signature, so older versions still verify updates.
- **Linux:** on an account without `~/.local/share` yet, the data folder was made inside whatever folder the program was started from, so each place had its own vault. It is now always `~/.local/share/MasterSafe`. A vault made that way is not lost: open it once from the Vaults page.
- **Revealed passwords hide when the window loses focus** (on by default).
- **Hide codes until clicked** (optional), so nobody can read them over your shoulder.
- Found by reviewing the new code the way an attacker would:
  - A WebDAV server can no longer redirect the login elsewhere, and a large download no longer fills memory before the size limit applies.
  - A backup is checked for absurd key-derivation settings before any work is done.
  - A sync that finishes after the vault locked no longer puts decrypted data back on the screens.
  - A stored icon goes through the same image check as a download before it reaches the screen.
  - A damaged or hostile counter file is harmless.
  - The sync code leaves the screen when you move to another page.

### Sync
- **Sync between your computers** through a folder or a WebDAV server of your own, off until you set it up. Only encrypted files go there, locked with a random sync code that does not depend on your master password, so a stolen file gives nothing to guess at. Each computer keeps its own master password.
- A merge keeps every item that exists on only one computer. When an item changed on both, the newer one is used and the older one stays in its history. An item is only removed if it was deleted for good and not changed after that.
- Sync only adds files. It never overwrites or deletes anything on a server, so it works with a server that refuses both, and a stolen server password cannot destroy what is there. Old files must be removed with the server's own tools.
- Optional automatic sync after unlocking and a little after each change, at most every 15 minutes.

### Backups and moving your data
- **A backup now holds everything.** The Backup page used to save authenticator accounts only, and Import selected did not add what it read. It now writes accounts, passwords and attached files, and importing merges them into the vault, replacing nothing. You choose the password for each file. Older backups still open.
- **Export to KeePass (`.kdbx`)**, so you can always leave. Checked with KeePassXC.
- **Import from Bitwarden, 1Password, Proton Pass, Aegis, 2FAS and Google Authenticator**, and lists of otpauth links, with the same preview. An encrypted export is refused with a message saying what to do.
- **Printed emergency sheet** on the Recovery page: a large-print page with no secrets in the file.

### Added
- **Letter icons** for passwords and authenticator accounts. Nothing is downloaded and no logo is copied.
- **Website icon** for a password (optional, off by default), one at a time on request, with a preview. It asks only for `https://<site>/favicon.ico`, directly, and refuses private addresses. Only a 32 by 32 picture made by the app is kept.
- **Secure notes, payment cards and identities**, and **extra fields** on any item, hidden if you want.
- **Tags** can filter the password list.
- **Your own order and groups** for authenticator accounts.
- **More health checks**, each with a simple fix: entries that look like copies, `http://` addresses, and expiry dates.
- **Expiry dates** on items, with a reminder 30 days before.

### Faster with many entries
- Searching no longer waits on every letter. Long lists only build what is on screen, a search no longer rebuilds the folder list, and the search waits for a short pause in typing. The codes page also opens much faster.

### Testing
- A vault written by 1.5.1 is part of the tests. 1.5.1 itself was also run against a 1.6 vault: it opens and saves it, and 1.6 restores the kinds, fields and dates from what it left. Sync settings, security settings, the counter, groups and icons do not survive an older version saving the vault.
- Fuzz tests now cover the exports of other apps, Google links, zip files, the image check, sync files, manifests and the notes block.

## 1.5.1 (2026-11-01)

### Security
Found by reviewing the code the way an attacker would:

- **The recovery key can no longer be swapped.** It was only in the settings file, which is not protected, so anyone able to edit that file could have received every later recovery backup. The vault now keeps the fingerprint of the key it trusts. If the key in the settings differs, no backup is written and the app asks for a new recovery key.
- **Changing the master password keeps the protection you chose.** A vault strengthened with "Test and strengthen" dropped back to the default settings at the next password change.
- **A copied secret no longer outlives the program.** Exit left it on the clipboard for good, because nothing remained to clear it. Exiting and every kind of lock now clear it straight away, also a lock caused by minimizing, and a busy clipboard is tried again. Closing the window with the tray setting off also locks properly.
- **Other programs cannot simply read MasterSafe's memory.** Windows: other programs of your account can no longer open the process to read it. Linux: core dumps and attaching are turned off. This stops ordinary reads, not an administrator.
  The Windows Hello prompt belongs to Windows, so the block is lifted only while that prompt is open.
- A file name from a release can no longer lead outside the download folder.

### Other
- Closing the window to the tray now locks the vault when "Lock when minimized" is on, as minimizing does.
- The Windows Hello prompt now comes to the front instead of opening behind the program.
- The article link in About, Help and the README now opens the live site, not the test copy.
- Documentation: the roadmap, threat model, OWASP checklist and signing notes now match 1.5.0.

## 1.5.0 (2026-11-01)

### Accessibility
- **Screen readers:** every input, button, list and progress bar now has an accessible name, headings carry their level, status messages are announced, and the automatic-lock warning is announced at once. A test opens every page and fails if a control has no name.
- **Text and window size** 100 to 200% in Settings, and Ctrl and plus / minus / 0 anywhere. The layout reflows.
- **High contrast theme**, also chosen automatically when Windows high contrast is on and the theme is "Follow the system".
- **Keyboard:** access keys on the navigation (Alt and the underlined letter), F1 for help, Ctrl+L to lock.
- **Time:** a warning with "Keep unlocked" 30 seconds before the automatic lock.
- **Easier reading** in Settings: more space between letters, words and lines.
- New [accessibility statement](docs/Accessibility.md).

### Getting started
- **Exit button** in the sidebar and on the sign-in screen: locks the vault and closes the program, whatever the tray setting.
- **First-run guide:** after a new vault is created, one page lists the steps that matter (recovery key, quicker unlock, first account, passwords), shows what is done and goes to the right page. Every step can be skipped.

### Languages
- **Spanish (Español) and Finnish (Suomi)** besides English: every screen, the Help, the tray menu and the app's messages. System error texts stay in the language they come in. The language follows the computer and can be chosen in Settings; a change applies fully after a restart. See [docs/Translating.md](docs/Translating.md) for how texts are translated and how to add a language. A test fails when a text on a screen has no translation.

### Security
- **Security check-up** at the top of the Health page: looks at the lock time, lock on computer lock, screen capture block, clipboard clearing, recovery key, recovery backup, second unlock method and breach check, and says what to change. Nothing is changed for you.
- **Test and strengthen** in Settings: measures this computer and moves the vault to the strongest Argon2id setting (up to 512 MiB) that still unlocks in about a second. The master password does not change; the page also shows the current setting.
- **Quick lock:** "Lock vault" in the tray menu and, if you turn it on in Settings, Ctrl+Alt+L from any program (Windows).
- **Revealed passwords hide again** by themselves after 20 seconds.
- **Review fixes:**
  - Changing the master password, strengthening the protection or removing an unlock method now removes `vault.sauth.bak` and the daily snapshots. Those copies still opened with the old password and hold the same data key as the current vault.
  - Password boxes no longer give their plain text to accessibility tools; they report dots, so a screen reader cannot speak a master password.
  - Moving a vault to the archive removes its snapshots, so "delete forever" really is the end of it.
  - The password typed for "Test and strengthen" is cleared when the vault locks or the step fails.
  - Translation no longer touches your own text (an entry called "Password" keeps that name).
  - A WebDAV server can no longer send DTDs or an unlimited folder listing.
  - GitHub workflows have read-only default permissions, and the release tag is no longer placed directly in a script.
- Removed "Copy recent code" from the tray menu. It did nothing, and it would have put a code on the clipboard without showing which account it belongs to.
- **Signing is now offline.** The release workflow no longer has the signing key: it builds, tests, records a build attestation and drafts the release. `scripts/sign-release.ps1` signs on the maintainer's computer after checking the attestation and checksums of every file. See [docs/ReleaseProcess.md](docs/ReleaseProcess.md).
- All GitHub Actions are pinned to exact commits.
- **NuGet lock files:** CI fails when a package differs from the recorded version and hash.
- **Fuzzing:** every reader of outside data (setup links, Base32 keys, KeePass exports, vault contents, vault files) is fed randomly damaged input on each build, with a long run every week. Damaged input must be refused cleanly and a damaged vault must never open with changed contents.
- **Daily vault snapshots:** the first save of each day keeps a copy of the vault as it was, and the last 7 are kept (only for vaults in the app's own folder).
- **Process hardening (Windows):** DLLs are not loaded from remote or low-integrity places, system folders come first, legacy extension points are off, Windows Error Reporting does not collect memory dumps, and the data folder is limited to your account and the system.
- Fixed: changing the theme from a background thread could throw.
- Fixed: the automatic lock could be held off by the mouse resting on the window, because the code refresh counted as mouse movement.

## 1.4.0 (2026-11-01)

A release about safety and everyday comfort. Nothing changes in how existing vaults are stored: they open as before.

### Security
- **Sign-in pause after wrong master passwords.** After 5 wrong passwords in a row the sign-in screen pauses for 30 seconds, then 1, 2, 5 and 15 minutes with each further mistake. The counter survives restarting the app, a correct password resets it, and the next unlock tells you how many wrong passwords were entered. Nothing is ever deleted because of wrong passwords.
- **The vault locks when Windows locks or the computer goes to sleep** (on by default), and optionally when the window is minimized.
- **The window can be kept out of screenshots and screen sharing** (Windows, on by default; turn it off in Settings if you need a screenshot).
- **A weak master password is refused when you create a vault.** New master passwords are checked for length, variety, repeats, common passwords and patterns, with a live hint.
- **Recycle bin, 30 days.** Deleting a password moves it to the recycle bin, with its files, where it can be restored. Entries are removed for good after 30 days, or when you empty the bin.
- **Linux:** the data folder is now readable by its owner only (the vault file already was).
- **Signed update check.** Settings can look for a newer version, and "Download and verify" checks the installer's ML-DSA-65 signature and checksum against the project key built into the app, deleting a download that does not verify. Nothing is installed automatically. Looking for updates after you unlock is optional and off by default.
- The About window shows the fingerprint of the release signing key.

### Added
- **Password health** page: weak, reused and old passwords, with an Open button for each. An optional check against known data breaches (Have I Been Pwned, off by default) sends only the first 5 characters of a password's SHA-1 hash.
- **Password strength meter** while you type, and **entry history**: the last ten versions of an entry, so an overwritten password can be found again.
- **Automatic recovery backups**: a minute after a change, a new recovery backup is saved to a folder you choose, and the newest five are kept. It never writes while the vault is locked or empty.
- **Reminders on the codes page** for a missing recovery key, an old recovery backup, an available update, and unlock methods you could add. Each has "Not now", and all can be switched off in Settings.
- Codes page: **search**, **sort** and **rename** (issuer and label only; the secret is untouched).
- Passwords page: **sort** (title, recently changed, folder), **Open site** (http and https only), **keyboard shortcuts** (Ctrl+F, Ctrl+N, Ctrl+B, Ctrl+C, Ctrl+U, Delete), **right-click menus**, **double-click to copy a password**, and **dragging entries onto folders**.
- The folder list **fits the folder names** and can be resized with a divider; its width is remembered.
- **Help** rewritten as a task-based guide with search, and a redesigned **About** window with links to the article, website, source code, releases, security policy, licence and third-party notices.

### Changed
- Copied passwords, codes and the recovery passphrase stay on the clipboard for 30 seconds, 1 minute or 2 minutes (your choice, 2 minutes at first); copying another secret restarts the wait.
- Updated libraries: ZXing.Net 0.16.11, Microsoft.Win32.SystemEvents 10.0, and the GitHub Actions used by the build and release workflows.

### Repository
- Only the owner can change `main` or the `v*` release tags (rulesets), force-pushes are blocked, secret scanning with push protection is on, and the release workflow signs the Linux packages on a Windows runner. See SECURITY.md.

## 1.3.2 (2026-11-01)

### Security
- **Copied secrets are kept out of the Windows clipboard history and the cloud clipboard.** Before, a copied password could stay in Windows' clipboard history (Win+V) and be synced to your other devices even after MasterSafe cleared the clipboard. Copies now carry the markers that tell Windows not to remember them (and, on Linux, that they come from a password manager, which KDE's clipboard manager respects).
- The repository now has rulesets so that only the owner can change `main` or create, move or delete `v*` release tags, and force-pushes to `main` are blocked. Workflows from outside contributors always need approval, and secret scanning push protection is on. See SECURITY.md.

### Changed
- Updated libraries: ZXing.Net 0.16.11, and the GitHub Actions used by the build and release workflows (checkout 7, download-artifact 8, dependency-review 5).
- New setting "Clear the clipboard after copying a password or code": **30 seconds, 1 minute or 2 minutes**. Copied passwords, codes and recovery passphrases now stay on the clipboard for 2 minutes unless you choose otherwise (it was 30 seconds). Copying another secret restarts the wait, so the newest copy always gets the full time, and the clipboard is only cleared if it still holds the secret, so anything else you copied is left alone.

## 1.3.1 (2026-11-01)

### Added
- Recovery: "Create recovery key automatically". MasterSafe chooses a strong random passphrase (30 characters, no look-alike letters), asks where to save the key file, and shows the passphrase once with a Copy button so it can be written down. Nothing is set up if the file is not saved. Choosing your own passphrase still works.

### Fixed
- Choosing an icon for a folder did nothing: the picker closed before the choice was applied. It now changes the icon and then closes.
- Attached file names use the same strict rules on every system (no `:`, `*`, `?` and so on), so a name is safe wherever the vault is opened.
- The release workflow signs the Linux packages on a Windows runner, because the Ubuntu runner cannot create ML-DSA signatures.

## 1.3.0 (2026-11-01)

### Added
- **Attached files** on password entries, like KeePass: attach a file in the entry form (up to 5 MB each, 50 MB in the vault), save it back out, remove it. The files are stored encrypted inside the vault and are included in recovery backups. KeePass XML exports with attachments are imported with them. Vaults that have no attachments keep the old file layout, so older versions can still open them.
- **Folder icons**: pick an icon for each password folder from a set of 24. The icons come from Material Design Icons (Apache License 2.0); see THIRD-PARTY-NOTICES.md. They are shown in the folder list and in the folder pickers, and they follow a folder when it is renamed.
- Password folders: a folder tree on the Passwords page, with new, rename and delete (deleting keeps the passwords and moves them up), a Folder choice in the entry form, and "Move selected to" for several entries at once. Search also matches the folder. Folders are for passwords only; authenticator accounts stay separate. KeePass and KeePassXC groups are imported as folders. Existing vaults open as before, with every password at the top level.
- Passwords: tick several entries (or "Select all shown") and delete them together, after one confirmation. Changing the search clears the ticks so hidden entries are never deleted.
- The About window links to the author's web site, <https://www.gabriel-vergara.com/>, and the installer lists it as the publisher.
- **Import from KeePass and KeePassXC** (Import page, or drop the file onto the window): KeePass XML (2.x) and KeePassXC CSV or XML exports. Passwords keep their title, user name, URL and notes, and the group becomes a tag. One-time-password fields become authenticator accounts. A summary is shown first, entries already in the vault are skipped, and nothing is added until you confirm. Recycle bin entries, old versions and attachments are not imported. The files are read safely (no DTDs or external entities, size and entry limits). Opening `.kdbx` files directly is still planned.

## 1.2.1 (2026-10-31)

### Fixed
- "Copy code" on the dashboard only showed a message and never put the code on the clipboard. It now copies it (and clears it after 30 seconds, like passwords). A busy clipboard is retried, and a failure is reported instead of ignored.
- Linux: the package shipped an older SkiaSharp native library that did not match the new SkiaSharp 4, so QR codes and drawing would fail. The matching native library is now included.
- Backup names containing a backslash or colon are now refused on every platform, not only Windows.
- The SBOM workflow uses the current CycloneDX option names.
- Dragging a QR code image onto the window now imports it (it did nothing before). The Import page also has a "Choose an image..." button, accepts several images at once, explains why a file was refused, and no longer adds the same account twice.
- The system tray icon did not appear after the Avalonia 12 update. It is now attached to the application so Windows shows it.
- Minimizing the window now also sends it to the tray when "Keep running in the system tray" is on.

### Added
- `MasterSafe-Cli` standalone verification tool, attached to releases (Windows and Linux, no .NET needed). Its
  `verify-release` command checks every installer and package in a folder against its checksum and signature in one step.
- Clear one-line error messages from the command-line tool instead of stack traces.
- The installer and the Linux package no longer include native debug-symbol files (about 110 MB), which SkiaSharp 4 ships.

### Changed
- Updated libraries: **Avalonia 12.1.4** (the UI toolkit), SkiaSharp 4.154, CommunityToolkit.Mvvm 8.4.2, Entity Framework 10
  and SQLitePCLRaw 3.x (data project), test packages. The separate Tmds.DBus.Protocol security pin is gone because Avalonia 12
  already requires the fixed version.
- Updated the GitHub Actions used by the build and release workflows (setup-dotnet 6, upload-artifact 7, CodeQL 4, gitleaks 3,
  action-gh-release 3).

## 1.2.0 (2026-10-31)

### Added
- **Recovery.** A recovery key (a passphrase-protected `.msrk` file) and recovery backups of your accounts and
  passwords, encrypted with a hybrid post-quantum scheme (ECDH P-384 + ML-KEM-768).
- **Forgot your master password.** Restore from a recovery backup, or start a new vault. The old vault is moved to an
  archive, never deleted, and can be opened again later.
- **Vaults page.** Shows where your files are stored, opens any vault file (for example from a USB stick),
  opens archived vaults and deletes old ones after a confirmation.
- **FIDO2 security keys** and **Windows Hello** as ways to unlock besides the master password (Windows).
- **Vault format 3** with separate unlock slots. Changing the master password no longer re-encrypts the vault.
- Settings (theme, tray, auto-lock) are remembered between runs. Auto-lock after inactivity now works.
- New sidebar layout, field labels, empty states, show/hide password buttons, splash window and logo.
- Windows installer and Linux package. Release files carry SHA-256 checksums and ML-DSA-65 signatures; the public key is
  in `signing/`.
- Documentation: file locations, roadmap (KeePass import plan, patch process), OWASP self-assessment.

### Changed
- New master passwords and recovery passphrases need at least 12 characters.
- The product is now called **MasterSafe Authenticator** (formerly SafeAuthenticator).
- Argon2id defaults raised to 128 MiB memory, 3 passes, 4 lanes. Existing vaults keep working and are upgraded when
  unlocked with the master password.
- Licence: freeware for personal, non-commercial use.

### Security
- Vault files are saved atomically and a `.bak` copy of the previous version is kept.
- Vault headers and slots are authenticated; file sizes, Argon2 parameters, decompressed sizes and QR image sizes are
  limited before any work is done.
- Locking wipes the encryption key and decrypted data from memory.
- Backup names can no longer point outside the backup folder; WebDAV addresses must use https.
- The old "remember me" feature, which stored the vault key in Windows Credential Manager, was removed.
- Every build now fails on known vulnerable packages; the patched Tmds.DBus.Protocol is used on Linux.

### Known limits
- Hardware unlock (Windows Hello, security keys) is Windows only for now. One security key per vault.
- The Windows installer is not Authenticode-signed, so Edge and Windows SmartScreen show an "unsafe download" warning.
  Steps to continue and how to verify the file are in the README.
- No KeePass import yet. See [docs/Roadmap.md](docs/Roadmap.md).

## 1.1.0

- Real vault login with a vault file, password entries, a password generator, change master password,
  clipboard auto-clear and a quick-unlock option (replaced in 1.2.0).

## 1.0.0

- First release: TOTP and HOTP codes, QR and `otpauth://` import, encrypted vault, encrypted backups.
