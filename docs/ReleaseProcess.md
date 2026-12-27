# Release process

Releases are built by GitHub but **signed only on the maintainer's own computer**. The signing key is never on GitHub.
That way, someone who got into the repository or its workflows still could not produce a release that passes
verification.

## Steps

1. **Prepare.** Update `CHANGELOG.md` (a section `## <version> (<date>)`), the version in `Directory.Build.props`, the
   installer scripts and `docs/Documentation.md`. Run the build and tests. Push to `main` and wait for CI to be green.
2. **Tag.** `git tag v<version>` and `git push origin v<version>`. Only the owner can create `v*` tags.
3. **Build.** The `release` workflow builds the Windows installer and the Linux packages (x64 and arm64) on GitHub, runs
   the tests and the vulnerable-package gate, and records a signed **build attestation** for every file. It creates a
   **draft** release that is clearly marked "not signed yet".
4. **Sign and publish.** On the maintainer's computer:

   ```
   .\scripts\sign-release.ps1 -Tag v<version> -Publish
   ```

   The script downloads the draft's files, then refuses to continue unless **every file has a valid attestation from this
   repository's release workflow** (a file replaced after the build fails), **and every checksum matches**. Only then does
   it sign each installer, package and command-line tool with the offline ML-DSA-65 key, writes and signs
   `MasterSafe-release-manifest.json` (the version, and the name and SHA-256 of each file), verifies everything against
   `signing/masterSafe-release.pub`, uploads the `.sig` files and the manifest, and publishes the release with the changelog as notes.
   Without `-Publish` it signs and leaves the draft for review.
5. **Check.** Download the published files into a new folder and run `MasterSafe.Cli verify-release <folder> signing/masterSafe-release.pub`.
   Install the installer on a test computer.
6. **Stores.** Publishing triggers `.github/workflows/winget.yml`, which proposes the version to winget (needs the
   `WINGET_TOKEN` secret). For Flathub, add the `<release>` entry to the metainfo in step 1 (a test checks it) and merge
   the pull request that Flathub's data checker opens after checking it points at the signed release. See
   [Distribution.md](Distribution.md).

**Microsoft Store:** after publishing, download the release's `-win-x64-portable.zip` with the other files, check them with `verify-release`, run `.\installer\build-msix.ps1 -Version X.Y.Z -Source <the zip>` and upload the `.msix` in Partner Center (see [Distribution.md](Distribution.md#microsoft-store)).

**Scoop:** after publishing, run `.\scripts\update-scoop.ps1 -Version X.Y.Z`, test it with `scoop install .\bucket\mastersafe.json` and commit `bucket/mastersafe.json` (a test fails if it is stale). See [Distribution.md](Distribution.md).

## Why there is a signed manifest

A signature on an installer proves the file is genuine, but not which version it is. Someone who took over the GitHub release
could offer an old, signed installer as "the new version". From 1.6 the app downloads the manifest too and refuses an update
unless the signed version equals the version offered, is newer than the running version, and lists this installer with the same
SHA-256. The `.sig` file of each installer is still produced, so versions before 1.6 keep verifying updates as they did.

## The list of installed files

`installer/build-windows.ps1` and `installer/linux/build-linux.sh` run `MasterSafe.Cli installed-files`, which writes
`installed-files.txt` into the program folder (so it is installed with the app) and the same list as
`MasterSafe-Authenticator-<version>-<platform>-installed-files.txt` with a `.sha256` next to the release files. The release
workflow uploads it like any other file, so `sign-release.ps1` checks its attestation and checksum, signs it and lists it
in the signed manifest; nothing changes in the signing steps. The app compares its folder with the local list at start-up
and, when it may look for updates, the local list with the signed one. Anyone can check by hand with
`tail -n +2 installed-files.txt | sha256sum -c` in the program folder.

## The signing key

- It lives in `~/.masterSafe-signing/masterSafe-release.key` on the maintainer's computer, **not** in the repository, not in
  GitHub secrets and not in any cloud sync folder. Keep an encrypted copy offline (for example on a USB stick in a safe place):
  losing it means a new key and a new fingerprint, which users would have to trust again.
- The public key and its SHA-256 fingerprint are in `signing/`, in the README, in SECURITY.md, in the About window and on
  the author's web site, so a swapped key can be noticed.
- ML-DSA keys cannot be held in today's hardware security keys, so the key file is the best protection available. Put it
  on an encrypted drive and sign on a computer you trust.
- If the key is ever lost or exposed: publish a notice, create a new key pair (`MasterSafe.Cli keygen`), update the public key
  and fingerprint everywhere, and release a new version signed with it.

## Why the attestation check matters

Signing proves "the maintainer approved this file". The attestation proves "this file was built by the release workflow of
this repository from that tag". Checking it before signing means the maintainer never signs a file that was swapped or
built somewhere else, even if the draft release itself was tampered with.

## Android

The Android app has its own signing key, separate from the ML-DSA release key: Android checks every update against the
key of the app already installed, and refuses one signed with another.

1. **Once:** run `.\scripts\new-android-key.ps1` on the maintainer's computer. It asks for a password (at least 12
   characters, kept in the password manager), makes a 4096-bit RSA key valid for 30 years in
   `~/.masterSafe-signing/mastersafe-android.p12` (never in the repository or a cloud folder, never replaced), and writes the
   certificate's SHA-256 fingerprint to `signing/android-signing-cert.sha256`. Commit that file. Copy the keystore to the
   same offline place as the release key: without it the app can no longer be updated on phones that have it.
2. **Each build to publish:** raise `ApplicationVersion` (by one) and `ApplicationDisplayVersion` in
   `src/MasterSafe.Android/MasterSafe.Android.csproj`, then run `.\scripts\build-android.ps1 -Sign`. It asks for the
   password, passes it to the build only through an environment variable of that process, checks with `apksigner` that
   the APK carries the certificate in `signing/android-signing-cert.sha256`, and writes the `.sha256`.
3. **Release page:** a GitHub release tagged `android-<version>` (not `v*`, so the computer release workflow does not
   run), marked **Pre-release**, with `MasterSafe-Android-<version>.apk` and its `.sha256`. Pre-releases are never offered
   by the computer app's update check and never announced or sent to winget.
4. **Google Play:** `.\scripts\build-android.ps1 -Sign -Bundle` makes the `.aab`. In Play App Signing, choose to use this
   same key (export it with Google's PEPK tool as the Play Console explains), so the APK from the release page and the
   app from Play are one app and update each other. If Google makes its own app signing key instead, this key is only the
   upload key and phones cannot switch between the two without reinstalling.
