using BUtil.Core.Misc;
using System;
using System.IO;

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

class EncryptionService : IEncryptionService
{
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
        EncryptionServiceV2.Encrypt(inputStream, outputStream, password);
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
        Span<byte> versionBytes = stackalloc byte[4];
        inputStream.ReadExactly(versionBytes);
        var version = BitConverter.ToInt32(versionBytes);
        var replay = new PrefixStream(versionBytes.ToArray(), inputStream);

        if (version == EncryptionServiceV1.Version)
            EncryptionServiceV1.Decrypt(replay, outputStream, password);
        else if (version == EncryptionServiceV2.Version)
            EncryptionServiceV2.Decrypt(replay, outputStream, password);
        else
            throw new InvalidOperationException("Unsupported version");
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

    private sealed class PrefixStream(byte[] prefix, Stream inner) : Stream
    {
        private int _prefixOffset;

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        public override int Read(Span<byte> buffer)
        {
            if (buffer.Length == 0)
                return 0;

            var written = 0;
            if (_prefixOffset < prefix.Length)
            {
                var take = Math.Min(buffer.Length, prefix.Length - _prefixOffset);
                prefix.AsSpan(_prefixOffset, take).CopyTo(buffer);
                _prefixOffset += take;
                written += take;
                if (written == buffer.Length)
                    return written;
                buffer = buffer[written..];
            }

            return written + inner.Read(buffer);
        }

        public override int ReadByte()
        {
            if (_prefixOffset < prefix.Length)
                return prefix[_prefixOffset++];
            return inner.ReadByte();
        }

        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
