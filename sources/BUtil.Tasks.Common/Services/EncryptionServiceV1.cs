using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace BUtil.Core.Services;

/// <summary>
/// AES-256 version 1: PBKDF2-HMAC-SHA512 with 1000 iterations and AES-CBC.
/// Kept so existing files can still be decrypted, and so the compatibility state file can be written.
/// </summary>
internal static class EncryptionServiceV1
{
    internal const int Version = 1;
    private const int KeySizeBits = 256;
    private const int BlockSizeBits = 128;
    private const int MinCreateKeyIterations = 1;
    private const int CreateKeyIterations = 1000;
    private const string HashAlgorithm = "SHA512";
    private const int MaxHashAlgorithmNameLength = 16;

    public static void Encrypt(Stream inputStream, Stream outputStream, string password)
    {
        using var aes = Aes.Create();
        aes.KeySize = KeySizeBits;
        aes.BlockSize = BlockSizeBits;
        var keySalt = RandomNumberGenerator.GetBytes(aes.KeySize / 8);
        var iv = RandomNumberGenerator.GetBytes(aes.BlockSize / 8);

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

    public static void EncryptFile(string inputFile, string outputFile, string password)
    {
        using var inputStream = new FileStream(inputFile, FileMode.Open, FileAccess.Read);
        using var outputStream = new FileStream(outputFile, FileMode.Create, FileAccess.Write);
        Encrypt(inputStream, outputStream, password);
    }

    public static void Decrypt(Stream inputStream, Stream outputStream, string password)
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
            _ => throw new ArgumentOutOfRangeException(nameof(hashAlgorithm)),
        };
        return Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, algorithm, salt.Length);
    }
}
