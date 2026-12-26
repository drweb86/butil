using System;

namespace BUtil.Core.Misc;

public static class IncrementalBackupModelConstants
{
    [Obsolete]
    public const string StorageIncrementedNonEncryptedNonCompressedStateFile = "Incremental Non-Encrypted Non-Compressed Backup State.json";
    [Obsolete]
    public const string StorageIncrementalEncryptedCompressedStateFile = "Incremental Encrypted Compressed Backup State.7z";

    public const string BrotliAes256V1StateFile = "State.brotli." + SourceItemHelper.AES256V1Extension;
    public const string BrotliAes256V2StateFile = "State.brotli." + SourceItemHelper.AES256V2Extension;

    public const string Aes256V1CompatibilityStateExplanation =
        "This file is temporary. The backup state is stored in State.brotli.aes256v2. Older BUtil versions look for State.brotli.aes256v1 and, if that file is missing, may treat the storage as empty and remove the version folders. Keep this file while older versions may still use this storage.";
}
