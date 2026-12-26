using System;
using System.Buffers.Binary;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace BUtil.Core.Services;

/// <summary>
/// AES-256 version 2: PBKDF2-HMAC-SHA512 with 210000 iterations and AES-GCM.
/// Each chunk is authenticated. The last chunk is marked so truncation is rejected.
/// </summary>
internal static class EncryptionServiceV2
{
    internal const int Version = 2;
    internal const int CreateKeyIterations = 210_000;
    private const int KeySizeBits = 256;
    private const int ChunkSize = 1024 * 1024;
    private const int SaltSize = 32;
    private const int NoncePrefixSize = 8;
    private const int NonceSize = 12;
    private const int TagSize = 16;
    private const string HashAlgorithm = "SHA512";
    private const int MaxHashAlgorithmNameLength = 16;

    public static void Encrypt(Stream inputStream, Stream outputStream, string password)
    {
        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        var noncePrefix = RandomNumberGenerator.GetBytes(NoncePrefixSize);
        var header = BuildHeader(salt, noncePrefix);
        outputStream.Write(header);

        var key = CreateKey(password, salt);
        using var gcm = new AesGcm(key, TagSize);

        var chunk = new byte[ChunkSize];
        var pending = -1;
        var chunkIndex = 0;
        while (true)
        {
            var filled = FillChunk(inputStream, chunk, ref pending);
            var isLast = filled < ChunkSize || !TryReadByte(inputStream, out pending);
            EncryptChunk(gcm, outputStream, header, noncePrefix, chunkIndex, isLast, chunk.AsSpan(0, filled));
            chunkIndex++;
            if (isLast)
                break;
        }
    }

    public static void Decrypt(Stream inputStream, Stream outputStream, string password)
    {
        var version = ReadInt32(inputStream);
        if (version != Version)
            throw new InvalidOperationException("Unsupported version");

        var keySizeBits = ReadInt32(inputStream);
        var iterations = ReadInt32(inputStream);
        var chunkSize = ReadInt32(inputStream);
        var hashAlgorithm = ReadHashAlgorithmName(inputStream);

        if (keySizeBits != KeySizeBits || iterations != CreateKeyIterations || chunkSize != ChunkSize)
            throw new InvalidOperationException("Unsupported encrypted file header");
        if (hashAlgorithm != HashAlgorithm)
            throw new InvalidOperationException("Unsupported encrypted file header");

        var salt = new byte[SaltSize];
        inputStream.ReadExactly(salt);
        var noncePrefix = new byte[NoncePrefixSize];
        inputStream.ReadExactly(noncePrefix);

        var header = BuildHeader(salt, noncePrefix);
        var key = CreateKey(password, salt);
        using var gcm = new AesGcm(key, TagSize);

        var chunkIndex = 0;
        while (true)
        {
            var isLastByte = inputStream.ReadByte();
            if (isLastByte < 0)
                throw new EndOfStreamException();
            if (isLastByte is not (0 or 1))
                throw new InvalidOperationException("Unsupported encrypted file header");

            var plainLength = ReadInt32(inputStream);
            var isLast = isLastByte == 1;
            if (plainLength < 0 || plainLength > ChunkSize)
                throw new InvalidOperationException("Unsupported encrypted file header");
            if (!isLast && plainLength != ChunkSize)
                throw new InvalidOperationException("Unsupported encrypted file header");

            var ciphertext = new byte[plainLength];
            inputStream.ReadExactly(ciphertext);
            var tag = new byte[TagSize];
            inputStream.ReadExactly(tag);

            var plaintext = new byte[plainLength];
            var nonce = BuildNonce(noncePrefix, chunkIndex);
            var aad = BuildAad(header, chunkIndex, isLast, plainLength);
            gcm.Decrypt(nonce, ciphertext, tag, plaintext, aad);
            outputStream.Write(plaintext);

            chunkIndex++;
            if (isLast)
            {
                if (inputStream.ReadByte() >= 0)
                    throw new InvalidOperationException("Unsupported encrypted file header");
                break;
            }
        }
    }

    private static void EncryptChunk(
        AesGcm gcm,
        Stream outputStream,
        byte[] header,
        byte[] noncePrefix,
        int chunkIndex,
        bool isLast,
        ReadOnlySpan<byte> plaintext)
    {
        var ciphertext = new byte[plaintext.Length];
        var tag = new byte[TagSize];
        var nonce = BuildNonce(noncePrefix, chunkIndex);
        var aad = BuildAad(header, chunkIndex, isLast, plaintext.Length);
        gcm.Encrypt(nonce, plaintext, ciphertext, tag, aad);

        outputStream.WriteByte(isLast ? (byte)1 : (byte)0);
        Span<byte> lengthBytes = stackalloc byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(lengthBytes, plaintext.Length);
        outputStream.Write(lengthBytes);
        outputStream.Write(ciphertext);
        outputStream.Write(tag);
    }

    private static byte[] BuildHeader(byte[] salt, byte[] noncePrefix)
    {
        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, Encoding.ASCII, true))
        {
            writer.Write(Version);
            writer.Write(KeySizeBits);
            writer.Write(CreateKeyIterations);
            writer.Write(ChunkSize);
            writer.Write(HashAlgorithm);
        }

        stream.Write(salt);
        stream.Write(noncePrefix);
        return stream.ToArray();
    }

    private static byte[] BuildNonce(byte[] noncePrefix, int chunkIndex)
    {
        var nonce = new byte[NonceSize];
        noncePrefix.CopyTo(nonce, 0);
        BinaryPrimitives.WriteInt32BigEndian(nonce.AsSpan(NoncePrefixSize), chunkIndex);
        return nonce;
    }

    private static byte[] BuildAad(byte[] header, int chunkIndex, bool isLast, int plainLength)
    {
        var aad = new byte[header.Length + 4 + 1 + 4];
        header.CopyTo(aad, 0);
        BinaryPrimitives.WriteInt32LittleEndian(aad.AsSpan(header.Length), chunkIndex);
        aad[header.Length + 4] = isLast ? (byte)1 : (byte)0;
        BinaryPrimitives.WriteInt32LittleEndian(aad.AsSpan(header.Length + 5), plainLength);
        return aad;
    }

    private static int FillChunk(Stream inputStream, byte[] chunk, ref int pending)
    {
        var filled = 0;
        if (pending >= 0)
        {
            chunk[0] = (byte)pending;
            filled = 1;
            pending = -1;
        }

        while (filled < chunk.Length)
        {
            var read = inputStream.Read(chunk, filled, chunk.Length - filled);
            if (read == 0)
                break;
            filled += read;
        }

        return filled;
    }

    private static bool TryReadByte(Stream inputStream, out int value)
    {
        value = inputStream.ReadByte();
        return value >= 0;
    }

    private static int ReadInt32(Stream inputStream)
    {
        Span<byte> bytes = stackalloc byte[4];
        inputStream.ReadExactly(bytes);
        return BinaryPrimitives.ReadInt32LittleEndian(bytes);
    }

    private static string ReadHashAlgorithmName(Stream inputStream)
    {
        var length = Read7BitEncodedInt(inputStream);
        if (length < 0 || length > MaxHashAlgorithmNameLength)
            throw new InvalidOperationException("Unsupported encrypted file header");

        var bytes = new byte[length];
        inputStream.ReadExactly(bytes);
        return Encoding.ASCII.GetString(bytes);
    }

    private static int Read7BitEncodedInt(Stream inputStream)
    {
        var result = 0;
        var shift = 0;
        while (shift <= 28)
        {
            var current = inputStream.ReadByte();
            if (current < 0)
                throw new EndOfStreamException();
            result |= (current & 0x7F) << shift;
            if ((current & 0x80) == 0)
                return result;
            shift += 7;
        }

        throw new InvalidOperationException("Unsupported encrypted file header");
    }

    private static byte[] CreateKey(string password, byte[] salt)
    {
        return Rfc2898DeriveBytes.Pbkdf2(password, salt, CreateKeyIterations, HashAlgorithmName.SHA512, salt.Length);
    }
}
