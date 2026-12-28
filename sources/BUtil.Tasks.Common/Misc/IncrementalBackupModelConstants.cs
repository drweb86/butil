using System;

namespace BUtil.Core.Misc;

public static class IncrementalBackupModelConstants
{
    public const string BrotliAes256V1StateFile = "State.brotli." + SourceItemHelper.AES256V1Extension;
    public const string BrotliAes256V2StateFile = "State.brotli." + SourceItemHelper.AES256V2Extension;
}
