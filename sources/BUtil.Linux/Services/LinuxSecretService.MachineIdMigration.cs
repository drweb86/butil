using BUtil.Core.FileSystem;
using BUtil.Core.Services;
using System.Security.Cryptography;
using System.Text;

namespace BUtil.Linux.Services;

// =============================================================================
// TEMPORARY UNTIL 2027-06. DELETE THIS WHOLE FILE AFTER THE MIGRATION PERIOD.
//
// After 2027-06 also remove:
// 1. The TEMPORARY catch/fallback in LinuxSecretService.UnprotectBytes
//    and make UnprotectBytes call UnprotectGcm only.
// 2. LinuxSecretService.MigrateFromMachineId / MachineIdMigration.Run
// 3. LinuxExperience.MigrateSecrets
// 4. CrossPlatformExperience.MigrateSecrets
// 5. MigrationService RunOnce("LinuxUserSecretKey", ...)
//
// This file exists only so existing Linux installs can decrypt machine-id
// secrets once, rewrite them with the per-user key file, and keep working.
// =============================================================================
internal sealed partial class LinuxSecretService
{
    /// <summary>
    /// TEMPORARY until 2027-06. Delete with this file.
    /// </summary>
    internal static void MigrateFromMachineId(ILocalFileSystem fileSystem) =>
        MachineIdMigration.Run(fileSystem);

    /// <summary>
    /// TEMPORARY until 2027-06. Delete with this file.
    /// </summary>
    private static class MachineIdMigration
    {
        internal static void Run(ILocalFileSystem fileSystem)
        {
            // RunOnce already skips this method after the marker exists.
            // Create the new key when it is missing. Reencrypt when the old
            // machine-id store is present, including after an interrupted run
            // that already wrote the key.
            if (!File.Exists(KeyFilePath))
            {
                GetOrCreateUserKey();
                if (!LegacyMachineIdExists())
                    return;
            }

            var store = new TaskStore(fileSystem);
            foreach (var taskName in store.GetNames().ToList())
            {
                var task = store.Load(taskName);
                if (task != null)
                    store.Save(task);
            }

            // The previous key was derived from /etc/machine-id and was never
            // stored as a file. After reencryption it is discarded.
        }

        internal static byte[] UnprotectLegacyCbc(byte[] encryptedBytes)
        {
            using var aes = Aes.Create();
            aes.Key = DeriveLegacyKeyFromMachine();

            var iv = new byte[aes.BlockSize / 8];
            Buffer.BlockCopy(encryptedBytes, 0, iv, 0, iv.Length);
            aes.IV = iv;

            var ciphertext = new byte[encryptedBytes.Length - iv.Length];
            Buffer.BlockCopy(encryptedBytes, iv.Length, ciphertext, 0, ciphertext.Length);

            using var decryptor = aes.CreateDecryptor();
            return decryptor.TransformFinalBlock(ciphertext, 0, ciphertext.Length);
        }

        private static bool LegacyMachineIdExists()
        {
            return File.Exists("/etc/machine-id") || File.Exists("/var/lib/dbus/machine-id");
        }

        private static byte[] DeriveLegacyKeyFromMachine()
        {
            var machineId = GetMachineId();
            var salt = Encoding.UTF8.GetBytes("BUtil.Linux.SecretService.v1");

#pragma warning disable SYSLIB0060 // Type or member is obsolete
            using var pbkdf2 = new Rfc2898DeriveBytes(machineId, salt, 100000, HashAlgorithmName.SHA256);
#pragma warning restore SYSLIB0060 // Type or member is obsolete
            return pbkdf2.GetBytes(32);
        }

        private static byte[] GetMachineId()
        {
            const string machineIdPath = "/etc/machine-id";
            if (File.Exists(machineIdPath))
            {
                var content = File.ReadAllText(machineIdPath).Trim();
                if (!string.IsNullOrEmpty(content))
                    return Encoding.UTF8.GetBytes(content);
            }

            const string dbusIdPath = "/var/lib/dbus/machine-id";
            if (File.Exists(dbusIdPath))
            {
                var content = File.ReadAllText(dbusIdPath).Trim();
                if (!string.IsNullOrEmpty(content))
                    return Encoding.UTF8.GetBytes(content);
            }

            throw new InvalidOperationException(
                "Cannot find machine-id. Ensure /etc/machine-id or /var/lib/dbus/machine-id exists.");
        }
    }
}
