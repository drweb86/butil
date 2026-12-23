using BUtil.Core.Services;
using System.Security.Cryptography;
using System.Text;

namespace BUtil.Tests.Core.Services;

[TestClass]
public class EncryptionServiceSecurityTests
{
    [TestMethod]
    public void EncryptV2_RoundTrip_Works()
    {
        var service = new EncryptionService();
        var plain = Encoding.UTF8.GetBytes("hello-security");
        var password = "strong-password";

        var encrypted = service.EncryptAes256(plain, password);
        var decrypted = service.DecryptAes256(encrypted, password);

        CollectionAssert.AreEqual(plain, decrypted);
    }

    [TestMethod]
    public void Decrypt_LegacyV1Payload_IsSupported()
    {
        var service = new EncryptionService();
        var plain = Encoding.UTF8.GetBytes("legacy-content");
        var password = "legacy-password";

        var encrypted = EncryptLegacyV1(plain, password);
        var decrypted = service.DecryptAes256(encrypted, password);

        CollectionAssert.AreEqual(plain, decrypted);
    }

    [TestMethod]
    [Timeout(5000)]
    public void DecryptV1_TooLargeIterations_Throws()
    {
        var payload = CreateV1Header(iterations: 1_000_000_000);
        DecryptAndExpectInvalidHeader(payload);
    }

    [TestMethod]
    [Timeout(5000)]
    public void DecryptV1_ZeroIterations_Throws()
    {
        var payload = CreateV1Header(iterations: 0);
        DecryptAndExpectInvalidHeader(payload);
    }

    [TestMethod]
    [Timeout(5000)]
    public void DecryptV1_UnsupportedKeySize_Throws()
    {
        var payload = CreateV1Header(keySizeBits: 0x7FFFFFF0);
        DecryptAndExpectInvalidHeader(payload);
    }

    [TestMethod]
    [Timeout(5000)]
    public void DecryptV1_UnsupportedBlockSize_Throws()
    {
        var payload = CreateV1Header(blockSizeBits: 192);
        DecryptAndExpectInvalidHeader(payload);
    }

    [TestMethod]
    [Timeout(5000)]
    public void DecryptV1_OversizedHashAlgorithmName_Throws()
    {
        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, Encoding.ASCII, true))
        {
            writer.Write(1);
            writer.Write(256);
            writer.Write(128);
            writer.Write(1000);
            Write7BitEncodedInt(writer, int.MaxValue);
        }

        DecryptAndExpectInvalidHeader(stream.ToArray());
    }

    [TestMethod]
    [Timeout(5000)]
    public void DecryptV1_UnknownHashAlgorithm_Throws()
    {
        var payload = CreateV1Header(hashAlgorithm: "SHA256");
        DecryptAndExpectInvalidHeader(payload);
    }

    private static void DecryptAndExpectInvalidHeader(byte[] payload)
    {
        var service = new EncryptionService();
        using var input = new MemoryStream(payload);
        using var output = new MemoryStream();
        _ = ExpectThrows<InvalidOperationException>(() => service.DecryptAes256(input, output, "pw"));
    }

    private static byte[] CreateV1Header(
        int version = 1,
        int keySizeBits = 256,
        int blockSizeBits = 128,
        int iterations = 1000,
        string hashAlgorithm = "SHA512")
    {
        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, Encoding.ASCII, true))
        {
            writer.Write(version);
            writer.Write(keySizeBits);
            writer.Write(blockSizeBits);
            writer.Write(iterations);
            writer.Write(hashAlgorithm);
        }

        stream.Write(new byte[32], 0, 32);
        stream.Write(new byte[16], 0, 16);
        return stream.ToArray();
    }

    private static void Write7BitEncodedInt(BinaryWriter writer, int value)
    {
        var remaining = (uint)value;
        while (remaining > 0x7F)
        {
            writer.Write((byte)((remaining & 0x7F) | 0x80));
            remaining >>= 7;
        }

        writer.Write((byte)remaining);
    }

    private static byte[] EncryptLegacyV1(byte[] plain, string password)
    {
        const int version = 1;
        const int keySize = 256;
        const int createKeyIterations = 1000;
        const string hashAlgorithm = "SHA512";

        using var inputStream = new MemoryStream(plain);
        using var outputStream = new MemoryStream();
        using var aes = Aes.Create();
        aes.KeySize = keySize;

        var keySalt = RandomNumberGenerator.GetBytes(aes.KeySize / 8);
        var iv = RandomNumberGenerator.GetBytes(aes.BlockSize / 8);
        aes.Key = Rfc2898DeriveBytes.Pbkdf2(password, keySalt, createKeyIterations, HashAlgorithmName.SHA512, keySalt.Length);
        aes.IV = iv;

        using (var binaryWriter = new BinaryWriter(outputStream, Encoding.ASCII, true))
        {
            binaryWriter.Write(version);
            binaryWriter.Write(aes.KeySize);
            binaryWriter.Write(aes.BlockSize);
            binaryWriter.Write(createKeyIterations);
            binaryWriter.Write(hashAlgorithm);
        }

        outputStream.Write(keySalt, 0, keySalt.Length);
        outputStream.Write(iv, 0, iv.Length);
        using (var cryptoStream = new CryptoStream(outputStream, aes.CreateEncryptor(), CryptoStreamMode.Write, true))
        {
            inputStream.CopyTo(cryptoStream);
            cryptoStream.FlushFinalBlock();
        }

        return outputStream.ToArray();
    }

    private static TException ExpectThrows<TException>(Action action)
        where TException : Exception
    {
        try
        {
            action();
            Assert.Fail("Exception expected.");
        }
        catch (TException ex)
        {
            return ex;
        }

        throw new InvalidOperationException("Exception expected.");
    }
}
