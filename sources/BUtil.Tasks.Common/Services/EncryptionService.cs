using BUtil.Core.Misc;
using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace BUtil.Core.Services;

public interface IEncryptionService
{
    void EncryptAes256File(string inputFile, string outputFile, string password);
    void DecryptAes256File(string inputFile, string outputFile, string password);

    string EncryptTextAes256Base64(string text, string password);
    string DecryptTextAes256Base64(string text, string password);

    void DecryptAes256(Stream inputStream, Stream outputStream, string password);
    void EncryptAes256(Stream inputStream, Stream outputStream, string password);
    byte[] EncryptAes256(byte[] data, string password);
    byte[] DecryptAes256(byte[] data, string password);
}

class EncryptionService: IEncryptionService
{
    private const int Version = 1;
    private const int KeySizeBits = 256;
    private const int BlockSizeBits = 128;
    private const int MinCreateKeyIterations = 1;
    private const int CreateKeyIterations = 1000;
    private const string HashAlgorithm = "SHA512";
    private const int MaxHashAlgorithmNameLength = 16;
    internal const string DecryptionFailedMessage = "Decryption failed.";

    public byte[] EncryptAes256(byte[] data, string password)
    {
        using var inputStream = new MemoryStream(data);
        inputStream.Position = 0;
        using var outputStream = new MemoryStream();
        EncryptAes256(inputStream, outputStream, password);
        return outputStream.ToArray();
    }

    public string EncryptTextAes256Base64(string text, string password)
    {
        using var inputStream = StringHelper.StringToMemoryStream(text);
        using var outputStream = new MemoryStream();
        EncryptAes256(inputStream, outputStream, password);
        return StringHelper.MemoryStreamToBase64(outputStream);
    }

    public void EncryptAes256File(string inputFile, string outputFile, string password)
    {
        using var inputStream = new FileStream(inputFile, FileMode.Open, FileAccess.Read);
        using var outputStream = new FileStream(outputFile, FileMode.Create, FileAccess.Write);
        EncryptAes256(inputStream, outputStream, password);
    }

    public void EncryptAes256(Stream inputStream, Stream outputStream, string password)
    {
        using var aes = Aes.Create();
        aes.KeySize = KeySizeBits;
        aes.BlockSize = BlockSizeBits;
        var keySalt = CreateRandomBytes(aes.KeySize / 8);
        var iv = CreateRandomBytes(aes.BlockSize / 8);

        using (var binaryWriter = new BinaryWriter(outputStream, Encoding.ASCII, true))
        {
            aes.Key = CreateKey(password, keySalt, CreateKeyIterations, HashAlgorithm);
            aes.IV = iv;

            binaryWriter.Write(Version);
            binaryWriter.Write(aes.KeySize);
            binaryWriter.Write(aes.BlockSize);
            binaryWriter.Write(CreateKeyIterations);
            binaryWriter.Write(HashAlgorithm);
        }

        outputStream.Write(keySalt);
        outputStream.Write(iv);
        using var cryptoStream = new CryptoStream(outputStream, aes.CreateEncryptor(), CryptoStreamMode.Write, true);
        inputStream.CopyTo(cryptoStream);
        cryptoStream.Flush();
    }


    public string DecryptTextAes256Base64(string text, string password)
    {
        var inputStream = StringHelper.MemoryStreamFromBase64(text);
        var outputStream = new MemoryStream();
        DecryptAes256(inputStream, outputStream, password);
        return StringHelper.StringFromMemoryStream(outputStream);
    }

    public byte[] DecryptAes256(byte[] data, string password)
    {
        var inputStream = new MemoryStream(data);
        inputStream.Position = 0;
        var outputStream = new MemoryStream();
        DecryptAes256(inputStream, outputStream, password);
        return outputStream.ToArray();
    }

    public void DecryptAes256(Stream inputStream, Stream outputStream, string password)
    {
        try
        {
            DecryptAes256Core(inputStream, outputStream, password);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            throw new InvalidOperationException(DecryptionFailedMessage);
        }
    }

    public void DecryptAes256File(string inputFile, string outputFile, string password)
    {
        var fullOutput = Path.GetFullPath(outputFile);
        var outputDirectory = Path.GetDirectoryName(fullOutput);
        if (string.IsNullOrEmpty(outputDirectory))
            throw new InvalidOperationException(DecryptionFailedMessage);

        var tempFile = Path.Combine(outputDirectory, ".butil-decrypt-" + Guid.NewGuid().ToString("N") + ".part");
        try
        {
            using (var fsInput = new FileStream(inputFile, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var fsOutput = CreatePrivateTempFile(tempFile))
            {
                DecryptAes256(fsInput, fsOutput, password);
            }

            File.Move(tempFile, fullOutput, overwrite: true);
            tempFile = string.Empty;
        }
        finally
        {
            if (!string.IsNullOrEmpty(tempFile))
                TryDeleteFile(tempFile);
        }
    }

    private static void DecryptAes256Core(Stream inputStream, Stream outputStream, string password)
    {
        using var binaryReader = new BinaryReader(inputStream, Encoding.ASCII, true);
        var version = binaryReader.ReadInt32();

        if (version != Version)
            throw new InvalidOperationException("Unsupported version");

        var keySizeBits = binaryReader.ReadInt32();
        var blockSizeBits = binaryReader.ReadInt32();
        var iterations = binaryReader.ReadInt32();
        var hashAlgorithm = ReadHashAlgorithmName(binaryReader);

        if (keySizeBits != KeySizeBits || blockSizeBits != BlockSizeBits)
            throw new InvalidOperationException("Unsupported encrypted file header");
        if (iterations < MinCreateKeyIterations || iterations > CreateKeyIterations)
            throw new InvalidOperationException("Unsupported encrypted file header");
        if (hashAlgorithm != HashAlgorithm)
            throw new InvalidOperationException("Unsupported encrypted file header");

        using var aes = Aes.Create();
        aes.KeySize = KeySizeBits;
        aes.BlockSize = BlockSizeBits;

        var keySalt = new byte[KeySizeBits / 8];
        inputStream.ReadExactly(keySalt);
        aes.Key = CreateKey(password, keySalt, iterations, hashAlgorithm);

        var iv = new byte[BlockSizeBits / 8];
        inputStream.ReadExactly(iv);
        aes.IV = iv;

        using var cryptoStream = new CryptoStream(outputStream, aes.CreateDecryptor(), CryptoStreamMode.Write, true);
        inputStream.CopyTo(cryptoStream);
        cryptoStream.Flush();
    }

    private static FileStream CreatePrivateTempFile(string path)
    {
        var options = new FileStreamOptions
        {
            Mode = FileMode.CreateNew,
            Access = FileAccess.Write,
            Share = FileShare.None,
        };

        if (!OperatingSystem.IsWindows())
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;

        return new FileStream(path, options);
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch
        {
            // Best effort after a failed decrypt.
        }
    }

    private static byte[] CreateRandomBytes(int bytesLength)
    {
        return RandomNumberGenerator.GetBytes(bytesLength);
    }

    private static string ReadHashAlgorithmName(BinaryReader binaryReader)
    {
        var length = binaryReader.Read7BitEncodedInt();
        if (length < 0 || length > MaxHashAlgorithmNameLength)
            throw new InvalidOperationException("Unsupported encrypted file header");

        var bytes = binaryReader.ReadBytes(length);
        if (bytes.Length != length)
            throw new EndOfStreamException();

        return Encoding.ASCII.GetString(bytes);
    }

    private static byte[] CreateKey(string password, byte[] salt, int iterations, string hashAlgorithm)
    {
        if (iterations < MinCreateKeyIterations || iterations > CreateKeyIterations)
            throw new ArgumentOutOfRangeException(nameof(iterations));

        var algorithm = hashAlgorithm switch
        {
            HashAlgorithm => HashAlgorithmName.SHA512,
            // Compatibility: https://learn.microsoft.com/en-us/dotnet/standard/security/cross-platform-cryptography#sha-3
            _ => throw new ArgumentOutOfRangeException(nameof(hashAlgorithm)),
        };
        return Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, algorithm, salt.Length);
    }
}
