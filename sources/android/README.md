# Native Android BUtil (Kotlin)

The home screen is the tasks view. New can create the desktop tasks: incremental backup, import media, synchronization, share folder over FTPS, and upload folder to server. Restore reads an incremental backup version from storage. Each task keeps the desktop options and the desktop `.v3.json` shape. Incremental backup and synchronization use the desktop state file (`State.brotli.aes256v2`): file contents are AES-256 version 2, and the state is Brotli then AES-256. A temporary `State.brotli.aes256v1` file is also stored so older versions do not treat the folder as empty. Secrets are sealed with the Android keystore.

Compress Brotli, Decompress Brotli, Encrypt AES-256, and Decrypt AES-256 are implemented and use the same file formats as the desktop app. New AES-256 files use the desktop version-2 header (PBKDF2-HMAC-SHA512 with 210000 iterations, AES-GCM). Decrypt also reads the version-1 header (PBKDF2-HMAC-SHA512 with 1000 iterations, AES-CBC, PKCS7). Brotli streams can be read by the desktop app, and streams written by the desktop app can be decompressed here.

Application id: `com.siarheikuchuk.butil`

## Requirements

- minSdk 24 (Android 7.0)
- compileSdk 37.2, targetSdk 36
- JDK 21 (bytecode target stays 17)

## Local build

From the repository root:

```powershell
./build-android.ps1
./build-android.ps1 -Install
./build-android.ps1 -Release
./build-android.ps1 -Screenshots
```

The debug APK is `Output/butil_android_debug.apk`, built from the F-Droid flavor. `-Screenshots` writes `Output/butil_android_screenshots_debug.apk`. That build is English only, uses the package id `com.siarheikuchuk.butil.screenshots`, and is for store images. It is not a release. A release build reads the version from `CHANGELOG.md` and writes the standalone APK `Output/butil_<version>_android.apk` plus one bundle per store: `android_google.aab`, `android_rustore.aab`, and `android_huawei.aab`. The APK is the direct download and uses the F-Droid link. The bundles are uploaded to Google Play, RuStore, and Huawei AppGallery. Rate and share use only the link compiled into that flavor. The Google Play bundle is the only minified and obfuscated package. Its mapping file is `Output/butil_<version>_android_google.mapping.txt`. The APK and the RuStore and Huawei bundles stay unobfuscated. The Huawei bundle asks for the China PIPL privacy policy and license. It does not contain the project-page button, the project link, or the code that opens that link. F-Droid builds `assembleGeneralFdroidRelease`, the same flavor as the standalone APK.

Set `ANDROID_KEYSTORE_FILE`, `ANDROID_KEYSTORE_PASSWORD`, `ANDROID_KEY_ALIAS`, and `ANDROID_KEY_PASSWORD` before `-Release` to sign. Without them the release package is unsigned.

Privacy policies for this app are in [privacy/android](../../privacy/android/README.md). License texts are in [licenses](../../licenses/README.md). Both are copied into the APK. The China edition also appends [licenses/china-appendix](../../licenses/china-appendix/README.md). That edition asks for the privacy policy and then the license before the app can be used. Disagreeing, or withdrawing agreement later, deletes tasks, settings, and passwords stored by the app and closes it. Files in folders you selected are not deleted.

Third-party components are listed in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md). That file is English only and is not translated. The same file is shown from the Third-party notices menu item.

The drawer title `BUtil - Siarhei Kuchuk` is not translated.
