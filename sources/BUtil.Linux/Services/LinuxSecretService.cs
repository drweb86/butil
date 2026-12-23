using BUtil.Core.FileSystem;
using BUtil.Core.Options;
using System.Security.Cryptography;

namespace BUtil.Linux.Services;

/// <summary>
/// Linux secret service using AES-GCM with a per-user key file readable only by the owner.
/// Cron jobs run as that user, so scheduled tasks can decrypt without a desktop keyring.
/// </summary>
internal sealed partial class LinuxSecretService : SecretServiceBase
{
    private const int KeySize = 32;
    private const int NonceSize = 12;
    private const int TagSize = 16;
    internal const byte FormatV2 = 2;

    internal static string KeyFilePath =>
        Path.Combine(Directories.UserDataFolder, "Secrets", "linux-user.key");

    protected override byte[] ProtectBytes(byte[] plainBytes)
    {
        var key = GetOrCreateUserKey();
        var nonce = RandomNumberGenerator.GetBytes(NonceSize);
        var cipher = new byte[plainBytes.Length];
        var tag = new byte[TagSize];
        using var gcm = new AesGcm(key, TagSize);
        gcm.Encrypt(nonce, plainBytes, cipher, tag);

        var result = new byte[1 + NonceSize + TagSize + cipher.Length];
        result[0] = FormatV2;
        Buffer.BlockCopy(nonce, 0, result, 1, NonceSize);
        Buffer.BlockCopy(tag, 0, result, 1 + NonceSize, TagSize);
        Buffer.BlockCopy(cipher, 0, result, 1 + NonceSize + TagSize, cipher.Length);
        return result;
    }

    protected override byte[] UnprotectBytes(byte[] encryptedBytes)
    {
        if (encryptedBytes.Length > 0 && encryptedBytes[0] == FormatV2)
        {
            try
            {
                return UnprotectGcm(encryptedBytes);
            }
            catch (CryptographicException)
            {
                // TEMPORARY until 2027-06: a v1 machine-id blob can start with 0x02.
                // After 2027-06 delete LinuxSecretService.MachineIdMigration.cs and
                // replace this catch with a rethrow.
            }
        }

        // TEMPORARY until 2027-06: delete this call with LinuxSecretService.MachineIdMigration.cs.
        return MachineIdMigration.UnprotectLegacyCbc(encryptedBytes);
    }

    private static byte[] UnprotectGcm(byte[] encryptedBytes)
    {
        if (encryptedBytes.Length < 1 + NonceSize + TagSize)
            throw new CryptographicException("Secret blob is truncated.");

        var nonce = encryptedBytes.AsSpan(1, NonceSize);
        var tag = encryptedBytes.AsSpan(1 + NonceSize, TagSize);
        var cipher = encryptedBytes.AsSpan(1 + NonceSize + TagSize);
        var plain = new byte[cipher.Length];
        using var gcm = new AesGcm(ReadUserKey(), TagSize);
        gcm.Decrypt(nonce, cipher, tag, plain);
        return plain;
    }

    private static byte[] ReadUserKey()
    {
        var path = KeyFilePath;
        if (!File.Exists(path))
            throw new InvalidOperationException("Linux secret key file is missing.");

        RestrictOwnerOnly(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        var existing = File.ReadAllBytes(path);
        if (existing.Length != KeySize)
            throw new InvalidOperationException("Linux secret key file is invalid.");
        return existing;
    }

    internal static byte[] GetOrCreateUserKey()
    {
        var path = KeyFilePath;
        if (File.Exists(path))
            return ReadUserKey();

        var folder = Path.GetDirectoryName(path)!;
        Directory.CreateDirectory(folder);
        RestrictOwnerOnly(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

        var key = RandomNumberGenerator.GetBytes(KeySize);
        try
        {
            using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            stream.Write(key, 0, key.Length);
        }
        catch (IOException) when (File.Exists(path))
        {
            return ReadUserKey();
        }

        RestrictOwnerOnly(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        return key;
    }

    private static void RestrictOwnerOnly(string path, UnixFileMode mode)
    {
        if (OperatingSystem.IsLinux())
            File.SetUnixFileMode(path, mode);
    }
}
