# Extra TLS roots

BUtil ships a small set of TLS root certificates that many operating-system stores still omit. Desktop loads them from `BUtil.Tls`. Android loads the same files from `certs/tls-roots/`. `certs/tls-roots/index.txt` is the catalog: one `region/file.pem` path per line.

FTPS, WebDAV, S3, and Azure Blob Storage use these roots. Operating-system trust stays in place. Those storages also support FTPS-style certificate pinning: a saved leaf certificate is accepted even when the hostname does not match.

These roots are release data. The app does not download or refresh them at runtime. A root is a trust anchor; fetching it from the network on each launch would let a man-in-the-middle replace the list. Update the files in the repository, then ship a new app version.

## Current bundle

Checked 2026-12-26.

### Russia

| File | Subject | SHA-256 | Valid until |
|---|---|---|---|
| `russia/russian-trusted-root-ca.pem` | Russian Trusted Root CA | `D26D2D0231B7C39F92CC738512BA54103519E4405D68B5BD703E9788CA8ECF31` | 2032-02-27 |
| `russia/russian-trusted-root-ca-gost-2025.pem` | Минцифры России НУЦ корневой | `5B51DB721B7C34958ED7432AE917A91297DD37508B2CAE4F858FFBAC6BC525EF` | 2040-05-24 |
| `russia/tci-ecdsa-root-a1.pem` | TCI ECDSA ROOT A1 | `0A3C804ACF2E70223E222D6599EB788DCCA3EECCF7F2667CB371C178AD07DB51` | 2032-03-30 |
| `russia/tci-gost-root-a1.pem` | TCI GOST ROOT A1 | `664B2C6F7702EBF332098788BCFF73044EA839BC450648164FC48D7CF2564A9E` | 2032-03-30 |

### China

| File | Subject | SHA-256 | Valid until |
|---|---|---|---|
| `china/vtrus-root-ca.pem` | vTrus Root CA | `8A71DE6559336F426C26E53880D00D88A18DA4C6A91F0DCB6194E206C5C96387` | 2043-07-31 |
| `china/vtrus-ecc-root-ca.pem` | vTrus ECC Root CA | `30FBBA2C32238E2A98547AF97931E550428B9B3F1C8EEB6633DCFA86C5B27DD3` | 2043-07-31 |
| `china/bjca-global-root-ca1.pem` | BJCA Global Root CA1 | `F3896F88FE7C0A882766A7FA6AD2749FB57A7F3E98FB769C1FA7B09C2C44D5AE` | 2044-12-12 |
| `china/bjca-global-root-ca2.pem` | BJCA Global Root CA2 | `574DF6931E278039667B720AFDC1600FC27EB66DD3092979FB73856487212882` | 2044-12-12 |
| `china/trustasia-global-root-ca-g3.pem` | TrustAsia Global Root CA G3 | `E0D3226AEB1163C2E48FF9BE3B50B4C6431BE7BB1EACC5C36B5D5EC509039A08` | 2046-05-19 |
| `china/trustasia-global-root-ca-g4.pem` | TrustAsia Global Root CA G4 | `BE4B56CB5056C0136A526DF444508DAA36A0B54F42E4AC38F72AF470E479654C` | 2046-05-19 |
| `china/trustasia-tls-rsa-root-ca.pem` | TrustAsia TLS RSA Root CA | `06C08D7DAFD876971EB1124FE67F847EC0C7A158D3EA53CBE940E2EA9791F4C3` | 2044-05-15 |
| `china/trustasia-tls-ecc-root-ca.pem` | TrustAsia TLS ECC Root CA | `C0076B9EF0531FB1A656D67C4EBE97CD5DBAA41EF44598ACC2489878C92D8711` | 2044-05-15 |
| `china/beijing-sm2-ca.pem` | Beijing SM2 CA | `FF112D2CFCF312D74616939F92DC6CE6E5125C4FC6AB8E7134C3B8DADABDBACD` | 2033-01-11 |
| `china/sheca-sm2.pem` | SHECA SM2 | `D03F82E2DCFB65F883D9B549BD57989656A127246C1582979CE6BCB1F9AA1181` | 2033-09-08 |
| `china/gdca-trustauth-e1-ca.pem` | GDCA TrustAUTH E1 CA | `7DA12702A4B019EBB1EEDCB1F06D09D641722DE7C2018E481766543AD62E580D` | 2034-06-21 |
| `china/cfca-cs-sm2-ca-2015.pem` | CFCA CS SM2 CA | `1EC27345101A4D5F8EB4BD0828C73A589BB68E069DEF02841ED943C1E68B4A18` | 2035-07-05 |
| `china/itrus-sm2-root-ca.pem` | 天威诚信数字认证中心根CA | `2A3CAC9C7DE4019C43546C73FB5B00B7FDA1B92ADC8D85BA43E6A34898EB00D6` | 2033-05-04 |
| `china/cfca-cs-sm2-ca-2012.pem` | CFCA CS SM2 CA | `5FC09A7DB2B91E876CBEA87060A9FEDF0291698150977853BC4B5AA654989FBD` | 2042-08-24 |
| `china/bjca-global-root-ca4.pem` | BJCA Global Root CA4 | `AA486528A63D0017D2C7077B567FC2875B4BB266783CD8A58B726F9AC297201F` | 2045-08-20 |
| `china/uca-root-sm2.pem` | UCA Root SM2 | `307C77562B1532AE5FA6E63ED597CD54A0CBCC111F3598A7CCB2E19DD1351362` | 2038-12-31 |
| `china/unitrust-global-root-ca-r3.pem` | UniTrust Global Root CA R3 | `6A19BCC7FAD2A5664F779BF143A72A2B079AC476E56FACBA48C352635CB4718F` | 2045-04-28 |
| `china/gdca-gm-sm2-root.pem` | GDCA GM SM2 ROOT | `B57F25B3469D18984D8B77C1534AF005B884D7BFF6D56E95D538815966908004` | 2045-11-20 |
| `china/vtrus-sm2-root-ca-g1.pem` | vTrus SM2 Root CA G1 | `8ECEA3AEF6B76A2A96D22F558806224C7BDDA6C0F5163BBA91488DF0A1ECB4F8` | 2045-09-15 |
| `china/trustasia-global-sm2-root-ca-g2.pem` | TrustAsia Global SM2 Root CA G2 | `8C18BBBA690D957DE6A56AE919335F443431C1D58A8634B336EE239D381AC933` | 2041-05-20 |
| `china/cmca-sm2-root-ca.pem` | CMCA SM2 ROOT CA | `837DA2D7BC4C963F760B5F9C3020A5A6DEA072D866BDB9F7AE68B2B89EF37DF2` | 2040-11-18 |
| `china/huawei-tls-sm2-root-ca-s240.pem` | HUAWEI TLS SM2 Root CA S240 | `6A92AA802C87B9852F6BA11A3F912B4B02465E202AA388FEAD7E517DC7CA0227` | 2040-12-29 |
| `china/trustasia-sm2-root-ca.pem` | TrustAsia SM2 Root CA | `305AE8BFDE2FA59DBA25243E10C82237AA50516099F32579308E32C02CE10536` | 2040-12-23 |

SHA-256 is the hash of the DER certificate, the same value printed by `certutil` as the certificate hash and asserted in `ExtraRootTrustTests` / `ExtraRootTrustTest`. Some published SM2 lists print a different hash for the same certificate; the official CA file wins.

Issuing (intermediate) certificates are not bundled, except when a published SM2 list treats a CA issued by the national ROOTCA as a trust anchor. A correctly configured server sends ordinary intermediates during the handshake.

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

## Coverage of the Chinese roots

RSA and ECC roots:

- vTrus Root CA: http://wtca-cafiles.itrus.com.cn/ca/vTrusRootCA.cer
- vTrus ECC Root CA: http://wtca-cafiles.itrus.com.cn/ca/vTrusECCRootCA.cer
- BJCA Global Root CA1: http://repo.bjca.cn/global/cert/BJCA_Global_Root_CA1.crt
- BJCA Global Root CA2: http://repo.bjca.cn/global/cert/BJCA_Global_Root_CA2.crt
- TrustAsia Global Root CA G3: http://repository.trustasia.com/repo/certs/rsa-g3/TrustAsiaGlobalRootCAG3.cer
- TrustAsia Global Root CA G4: http://repository.trustasia.com/repo/certs/ecc-g4/TrustAsiaGlobalRootCAG4.cer
- TrustAsia TLS RSA Root CA: http://repository.trustasia.com/repo/certs/dedicated/TrustAsiaTLSRSARootCA.cer
- TrustAsia TLS ECC Root CA: http://repository.trustasia.com/repo/certs/dedicated/TrustAsiaTLSECCRootCA.cer

SM2 roots follow the current Huawei trusted SM root certificate list:

- https://www.huawei.com/en/root-certification-program/root-store/huawei-trusted-sm-root-certificate-20261030

Download each SM2 certificate from the issuing CA:

- Beijing SM2 CA: https://www.bjca.cn/u4d/SM2算法/files/BJCASM2CA.zip
- SHECA SM2: https://www.sheca.com/repository/certs/f8af2bd0ee614f90b46a69a73e303cfe
- GDCA TrustAUTH E1 CA: https://www.gdca.com.cn/customer_service/knowledge_universe/ca_cq/attachments/GDCA_TrustAUTH_E1_CA.p7b
- CFCA CS SM2 CA (2015): https://www.cfca.com.cn/file/gjzsl-sm2.rar (`cfca_gj_cs_sm2.p7b`)
- 天威诚信数字认证中心根CA: https://www.itrus.com.cn/certificate1.html
- CFCA CS SM2 CA (2012): https://www.cfca.com.cn/upload/生产证书链SM2（20260108）.zip (`CFCA_CS_SM2_CA.cer`)
- BJCA Global Root CA4: http://repo.bjca.cn/global/cert/BJCA_Global_Root_CA4.crt
- UCA Root SM2: https://www.sheca.com/repository/certs/uca-root-sm2.cer
- UniTrust Global Root CA R3: https://www.sheca.com/repository/certs/rcar3.cer
- GDCA GM SM2 ROOT: http://gm.gdca.com.cn/cert/GDCA_GM_SM2_ROOT.der
- vTrus SM2 Root CA G1: http://vtca-cafiles.itrus.com.cn/ca/vTrusSM2RootCAG1.cer
- TrustAsia Global SM2 Root CA G2: http://repository.trustasia.com/repo/certs/sm2-g2/TrustAsiaGlobalSM2RootCAG2.cer
- CMCA SM2 ROOT CA: http://www.cmca.net/images/download/CMCA_SM2_ROOT_CA证书链.zip
- HUAWEI TLS SM2 Root CA S240: http://download.ca.huaweicloud.com/SM2/TLS/HUAWEITLSRootCA.cer
- TrustAsia SM2 Root CA: https://res.trustasia.com/sm2resources/TrustAsiaSM2RootCA.cer

Beijing SM2 CA, SHECA SM2, GDCA TrustAUTH E1 CA, CFCA CS SM2 CA 2015, and 天威诚信数字认证中心根CA are issued by the national ROOTCA. They are bundled because the Huawei SM2 list treats them as trust anchors.

## When to update

Do not refresh this list on every app start.

Check it:

1. Before a release, if the last check is older than a few months.
2. When Gosuslugi, mos.ru, TCI, a Chinese CA, or the Huawei SM2 list publishes a new root, or retires an old one.
3. About a year before a bundled root expires, so a replacement can ship first.

A new intermediate does not require an update. A new root does.

## How to update

1. Download roots only from the official pages above. Do not take certificates from mail, chat, or third-party mirrors.
2. Decode the file if it is DER, PKCS#7, or a zip, then write PEM (`-----BEGIN CERTIFICATE-----`).
3. Confirm the subject, dates, and SHA-256. For a replacement, keep the old root until it expires if servers still chain to it.
4. Put the PEM under `certs/tls-roots/<region>/` and add or edit the line in `index.txt`.
5. Update the fingerprint table in this file.
6. Update the expected fingerprints in:
   - `sources/BUtil.Tests/Tls/ExtraRootTrustTests.cs`
   - `sources/android/app/src/test/java/com/siarheikuchuk/butil/core/tls/ExtraRootTrustTest.kt`
7. Run those tests on desktop and Android.

To add another region later, create `certs/tls-roots/<region>/`, add the PEM files, list them in `index.txt`, and extend the fingerprint tests.

## GOST and SM2

The GOST and SM2 roots are included so a GOST or SM2 chain can be recognized when the platform can verify those signatures. Stock Windows, Linux, and Android TLS stacks usually cannot complete a GOST or SM2 handshake. RSA and ECDSA roots are the ones that make ordinary TLS servers work for FTPS, WebDAV, S3, and Azure Blob Storage.
