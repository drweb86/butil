# Extra TLS roots

BUtil ships a small set of TLS root certificates that many operating-system stores still omit. Desktop loads them from `BUtil.Tls`. Android loads the same files from `certs/tls-roots/`. `certs/tls-roots/index.txt` is the catalog: one `region/file.pem` path per line.

These roots are release data. The app does not download or refresh them at runtime. A root is a trust anchor; fetching it from the network on each launch would let a man-in-the-middle replace the list. Update the files in the repository, then ship a new app version.

## Current bundle

Checked 2026-12-26.

| File | Subject | SHA-256 | Valid until |
|---|---|---|---|
| `russia/russian-trusted-root-ca.pem` | Russian Trusted Root CA | `D26D2D0231B7C39F92CC738512BA54103519E4405D68B5BD703E9788CA8ECF31` | 2032-02-27 |
| `russia/russian-trusted-root-ca-gost-2025.pem` | Минцифры России НУЦ корневой | `5B51DB721B7C34958ED7432AE917A91297DD37508B2CAE4F858FFBAC6BC525EF` | 2040-05-24 |
| `russia/tci-ecdsa-root-a1.pem` | TCI ECDSA ROOT A1 | `0A3C804ACF2E70223E222D6599EB788DCCA3EECCF7F2667CB371C178AD07DB51` | 2032-03-30 |
| `russia/tci-gost-root-a1.pem` | TCI GOST ROOT A1 | `664B2C6F7702EBF332098788BCFF73044EA839BC450648164FC48D7CF2564A9E` | 2032-03-30 |

SHA-256 is the hash of the DER certificate, the same value printed by `certutil` as the certificate hash and asserted in `ExtraRootTrustTests` / `ExtraRootTrustTest`.

Issuing (intermediate) certificates are not bundled. A correctly configured server sends them during the handshake.

## Coverage of the Ministry of Digital Development roots

These two official Windows downloads match the bundled Ministry roots byte for byte after decoding:

- [Сертификаты для Windows. Корневые.zip](https://mos.ru/upload/shared/Certificates/%D0%A1%D0%B5%D1%80%D1%82%D0%B8%D1%84%D0%B8%D0%BA%D0%B0%D1%82%D1%8B%20%D0%B4%D0%BB%D1%8F%20Windows.%20%D0%9A%D0%BE%D1%80%D0%BD%D0%B5%D0%B2%D1%8B%D0%B5.zip) contains `Russian_Trusted_Root_CA.cer` and `Минцифры России НУЦ корневой.cer`. Those are the RSA root and the GOST 2025 root.
- [Russian_Trusted_Root_CA.cer](https://gu-st.ru/content/downloads/Russian_Trusted_Root_CA.cer) is the RSA root only.

The same RSA and GOST 2025 roots are also in the Linux archive on Gosuslugi:

- https://www.gosuslugi.ru/crt
- https://gu-st.ru/content/lending/linux_russian_trusted_root_ca_pem.zip
- https://gu-st.ru/content/lending/russian_trusted_root_ca_pem.crt

TCI roots are published separately and are not in the mos.ru or gu-st.ru Ministry downloads:

- https://ca.cstls.ru/ecdsa-a1.crt
- https://ca.cstls.ru/gost-a1.crt
- directory listing: https://ca.cstls.ru/list/

## When to update

Do not refresh this list on every app start.

Check it:

1. Before a release, if the last check is older than a few months.
2. When Gosuslugi, mos.ru, or TCI publish a new root, or retire an old one.
3. About a year before a bundled root expires, so a replacement can ship first.

A new intermediate does not require an update. A new root does.

## How to update

1. Download roots only from the official pages above. Do not take certificates from mail, chat, or third-party mirrors.
2. Decode the file if it is DER, then write PEM (`-----BEGIN CERTIFICATE-----`).
3. Confirm the subject, dates, and SHA-256. For a replacement, keep the old root until it expires if servers still chain to it.
4. Put the PEM under `certs/tls-roots/<region>/` and add or edit the line in `index.txt`.
5. Update the fingerprint table in this file.
6. Update the expected fingerprints in:
   - `sources/BUtil.Tests/Tls/ExtraRootTrustTests.cs`
   - `sources/android/app/src/test/java/com/siarheikuchuk/butil/core/tls/ExtraRootTrustTest.kt`
7. Run those tests on desktop and Android.

To add another region later, for example China, create `certs/tls-roots/china/`, add the PEM files, list them in `index.txt`, and extend the fingerprint tests.

## GOST

The GOST roots are included so a GOST chain can be recognized when the platform can verify GOST signatures. Stock Windows, Linux, and Android TLS stacks usually cannot complete a GOST handshake. RSA and TCI ECDSA are the roots that make ordinary TLS and FTPS servers work.
