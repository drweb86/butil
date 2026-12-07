# Prerequisites

- Windows 11 x64 Professional;
- Microsoft Visual Studio 2026;

# Automated Release (GitHub Actions)

The `.github/workflows/workflow.yml` workflow runs when a GitHub Release is published. It automatically:

1. **Builds Linux packages** (x64 + arm64: .deb, .rpm, pacman, and a tarball), uploads them to the Release, and updates the APT repository on `gh-pages` from the .deb packages
2. **Builds Windows installer** (NSIS .exe with x64 + arm64) and **7z archive**, uploads them to the Release
3. **Builds the Android release** as one standalone APK, `butil_<version>_android.apk`, and one bundle per store: `android_google.aab`, `android_rustore.aab`, and `android_huawei.aab`. The APK is the direct download. The bundles are what get uploaded to Google Play, RuStore, and Huawei AppGallery. Each file contains only that edition's listing link. The APK uses the F-Droid link and has no rate button. The Huawei bundle uses the China PIPL consent flow. The Google Play bundle is minified and has a mapping file, `butil_<version>_android_google.mapping.txt`. The APK and the RuStore and Huawei bundles are not minified. The packages are attached to the Release when the Android signing secrets are set. Without those secrets the workflow still builds and uploads unsigned packages as an Actions artifact. The Huawei edition asks for the privacy policy and then the license before the app can be used. Disagreeing, or withdrawing agreement later, deletes tasks and settings stored by the app and closes it. Files in folders the user selected are not deleted.
4. **Creates a branch** in the `drweb86/winget-pkgs` fork with the WinGet manifest for the new version

## One-time GitHub setup

### Repository Secrets

Go to repository **Settings > Secrets and variables > Actions > Repository secrets** and create:

| Secret | Value |
|--------|-------|
| `DEB_GPG_PRIVATE_KEY` | Full armored GPG private key (output of `gpg --armor --export-secret-keys YOUR_KEY_ID`) |
| `DEB_GPG_PASSPHRASE` | Passphrase for the GPG key (empty string if none) |
| `WINGET_FORK_PAT` | GitHub Personal Access Token with `repo` scope, for pushing to `drweb86/winget-pkgs` fork |
| `ANDROID_KEYSTORE_BASE64` | Base64 of the Android release keystore. Omit all four Android secrets until you are ready to sign; the workflow then uploads an unsigned APK and the store AABs as an Actions artifact and does not attach them to the Release. |
| `ANDROID_KEYSTORE_PASSWORD` | Password for that keystore. Required when `ANDROID_KEYSTORE_BASE64` is set. |
| `ANDROID_KEY_ALIAS` | Key alias inside the keystore. Required when `ANDROID_KEYSTORE_BASE64` is set. |
| `ANDROID_KEY_PASSWORD` | Password for that key. Required when `ANDROID_KEYSTORE_BASE64` is set. |

#### Generating the GPG key

```
gpg --full-generate-key
```

Choose RSA 4096, no expiration (or set one), and enter a name/email.

Export private key:

```
gpg --armor --export-secret-keys YOUR_KEY_ID
```

#### Generating the WinGet fork PAT

Go to https://github.com/settings/tokens and create a **Fine-grained token** (or classic token) with `repo` scope for the `drweb86/winget-pkgs` repository.

### GitHub Pages

1. Go to repository **Settings > Pages**
2. Set source to **Deploy from a branch**
3. Set branch to `gh-pages`, folder to `/ (root)`

### Initial gh-pages branch

The workflow creates it automatically if it doesn't exist. To create it manually:

```
git checkout --orphan gh-pages
git rm -rf .
git commit --allow-empty -m "Initialize gh-pages"
git push origin gh-pages
git checkout master
```

## Release process

1. Update version in `CHANGELOG.md`
2. Commit and push to `master`
3. Create a GitHub Release (tag matching the version, e.g. `2026.04.14`, title matching the version)

Take changes from changelog.

Prepend Ubuntu references from previous release.

4. The workflow automatically builds and uploads all artifacts
5. For WinGet: create a PR from the auto-generated `app-VERSION` branch in `drweb86/winget-pkgs` to `microsoft/winget-pkgs`
