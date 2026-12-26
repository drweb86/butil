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
        Assert.AreEqual(2, BitConverter.ToInt32(encrypted, 0));
        Assert.AreEqual(210_000, BitConverter.ToInt32(encrypted, 8));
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

    [TestMethod]
    public void DecryptFile_RoundTrip_Works()
    {
        using var dir = new TempDirectory();
        var service = new EncryptionService();
        var plainPath = Path.Combine(dir.Path, "plain.txt");
        var encryptedPath = Path.Combine(dir.Path, "plain.txt.aes256");
        var outputPath = Path.Combine(dir.Path, "plain-out.txt");
        var plain = Encoding.UTF8.GetBytes("file-roundtrip-content");

        File.WriteAllBytes(plainPath, plain);
        service.EncryptAes256File(plainPath, encryptedPath, "correct-password");
        service.DecryptAes256File(encryptedPath, outputPath, "correct-password");

        CollectionAssert.AreEqual(plain, File.ReadAllBytes(outputPath));
        AssertNoDecryptTempFiles(dir.Path);
    }

    [TestMethod]
    public void DecryptFile_WrongPassword_DoesNotLeavePlaintextOrOverwriteDestination()
    {
        using var dir = new TempDirectory();
        var service = new EncryptionService();
        var plainPath = Path.Combine(dir.Path, "plain.txt");
        var encryptedPath = Path.Combine(dir.Path, "plain.txt.aes256");
        var missingOutput = Path.Combine(dir.Path, "missing-out.txt");
        var existingOutput = Path.Combine(dir.Path, "existing-out.txt");
        File.WriteAllBytes(plainPath, Encoding.UTF8.GetBytes(new string('A', 200) + "SECRET-PLAINTEXT-MARKER"));
        service.EncryptAes256File(plainPath, encryptedPath, "correct-password");
        File.WriteAllText(existingOutput, "PREVIOUS-DESTINATION-CONTENT");

        var missing = ExpectThrows<InvalidOperationException>(
            () => service.DecryptAes256File(encryptedPath, missingOutput, "wrong-password"));
        var existing = ExpectThrows<InvalidOperationException>(
            () => service.DecryptAes256File(encryptedPath, existingOutput, "wrong-password"));

        Assert.AreEqual(EncryptionService.DecryptionFailedMessage, missing.Message);
        Assert.AreEqual(EncryptionService.DecryptionFailedMessage, existing.Message);
        Assert.IsFalse(File.Exists(missingOutput));
        Assert.AreEqual("PREVIOUS-DESTINATION-CONTENT", File.ReadAllText(existingOutput));
        AssertNoDecryptTempFiles(dir.Path);
    }

    [TestMethod]
    public void DecryptFile_TamperedOrTruncatedCiphertext_DoesNotLeavePartialPlaintext()
    {
        using var dir = new TempDirectory();
        var service = new EncryptionService();
        var plainPath = Path.Combine(dir.Path, "plain.txt");
        var encryptedPath = Path.Combine(dir.Path, "plain.txt.aes256");
        var tamperedPath = Path.Combine(dir.Path, "tampered.aes256");
        var truncatedPath = Path.Combine(dir.Path, "truncated.aes256");
        var tamperedOutput = Path.Combine(dir.Path, "tampered-out.txt");
        var truncatedOutput = Path.Combine(dir.Path, "truncated-out.txt");
        var plain = Encoding.UTF8.GetBytes(new string('A', 200) + "SECRET-PLAINTEXT-MARKER");

        File.WriteAllBytes(plainPath, plain);
        service.EncryptAes256File(plainPath, encryptedPath, "correct-password");

        var tampered = File.ReadAllBytes(encryptedPath);
        tampered[^1] ^= 0x01;
        File.WriteAllBytes(tamperedPath, tampered);

        var truncated = File.ReadAllBytes(encryptedPath);
        Array.Resize(ref truncated, truncated.Length - 3);
        File.WriteAllBytes(truncatedPath, truncated);

        var tamperError = ExpectThrows<InvalidOperationException>(
            () => service.DecryptAes256File(tamperedPath, tamperedOutput, "correct-password"));
        var truncateError = ExpectThrows<InvalidOperationException>(
            () => service.DecryptAes256File(truncatedPath, truncatedOutput, "correct-password"));
        var headerError = ExpectThrows<InvalidOperationException>(
            () => service.DecryptAes256File(WriteInvalidHeader(dir.Path), Path.Combine(dir.Path, "header-out.txt"), "correct-password"));

        Assert.AreEqual(EncryptionService.DecryptionFailedMessage, tamperError.Message);
        Assert.AreEqual(tamperError.Message, truncateError.Message);
        Assert.AreEqual(tamperError.Message, headerError.Message);
        Assert.IsFalse(File.Exists(tamperedOutput));
        Assert.IsFalse(File.Exists(truncatedOutput));
        Assert.IsFalse(File.Exists(Path.Combine(dir.Path, "header-out.txt")));
        AssertNoDecryptTempFiles(dir.Path);
    }

    [TestMethod]
    public void Decrypt_WrongPasswordAndTamperedCiphertext_UseSameError()
    {
        var service = new EncryptionService();
        var plain = Encoding.UTF8.GetBytes(new string('B', 64));
        var encrypted = service.EncryptAes256(plain, "correct-password");
        var tampered = (byte[])encrypted.Clone();
        tampered[^1] ^= 0x01;

        using var wrongInput = new MemoryStream(encrypted);
        using var wrongOutput = new MemoryStream();
        using var tamperInput = new MemoryStream(tampered);
        using var tamperOutput = new MemoryStream();

        var wrong = ExpectThrows<InvalidOperationException>(
            () => service.DecryptAes256(wrongInput, wrongOutput, "wrong-password"));
        var tamper = ExpectThrows<InvalidOperationException>(
            () => service.DecryptAes256(tamperInput, tamperOutput, "correct-password"));

        Assert.AreEqual(EncryptionService.DecryptionFailedMessage, wrong.Message);
        Assert.AreEqual(wrong.Message, tamper.Message);
        Assert.IsNull(wrong.InnerException);
        Assert.IsNull(tamper.InnerException);
    }

    private static void DecryptAndExpectInvalidHeader(byte[] payload)
    {
        var service = new EncryptionService();
        using var input = new MemoryStream(payload);
        using var output = new MemoryStream();
        var error = ExpectThrows<InvalidOperationException>(() => service.DecryptAes256(input, output, "pw"));
        Assert.AreEqual(EncryptionService.DecryptionFailedMessage, error.Message);
    }

    private static string WriteInvalidHeader(string directory)
    {
        var path = Path.Combine(directory, "header.aes256");
        File.WriteAllBytes(path, [0, 0, 0, 0]);
        return path;
    }

    private static void AssertNoDecryptTempFiles(string directory)
    {
        Assert.AreEqual(0, Directory.GetFiles(directory, ".butil-decrypt-*.part").Length);
    }

    private sealed class TempDirectory : IDisposable
    {
        public TempDirectory()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "butil-enc-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose()
        {
            if (Directory.Exists(Path))
                Directory.Delete(Path, true);
        }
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
