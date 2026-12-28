using BUtil.Tasks.BUtilServer;
using BUtil.Interop.Tasks.Events;
using BUtil.Core.Localization;
using BUtil.Interop.Tasks.Core;
using FtpsServerLibrary;
using System;
using System.Security.Cryptography;

namespace BUtil.Core.TasksTree.BUtilServer.Server;

internal class FtpsServerStartTask(FtpsServerIoc ioc, TaskEvents events, BUtilServerModelOptionsV2 options) : BuTaskV2(ioc.Common.Log, events, Resources.FtpsServerStartTask_Name)
{
    protected override void ExecuteInternal()
    {
        LogDebug("Starting the machinery.");
        ioc.Server = new FtpsServer(
            new FtpsServerLog(ioc.Common.Log),
            new FtpsServerConfiguration
            {
                ServerSettings = new FtpsServerSettings
                {
                    Ip = "0.0.0.0",
                    Port = options.Port,
                    MaxConnections = 10,
                },
                Users =
                [
                    new FtpsServerUserAccount
                    {
                        Login = string.IsNullOrWhiteSpace(options.Username) ? BUtilServerModelOptionsV2.DefaultUsername: options.Username, // backward compatibility
                        Password = options.Password,
                        Folder = options.Folder,
                        Read = true,
                        Write = options.FolderAccess == BUtilServerFolderAccess.ReadWrite
                    }
                ]
            },
            new FtpsServerFileSystemProvider());

        ioc.Server.StartAsync().GetAwaiter().GetResult();
        PublishShareableInformation();
    }

    private void PublishShareableInformation()
    {
        var certificate = ioc.Server.LoadedCertificate;
        var login = string.IsNullOrWhiteSpace(options.Username) ? BUtilServerModelOptionsV2.DefaultUsername : options.Username;
        var text = ConnectionDetailsText.Build(new ConnectionDetailsInput
        {
            Hosts = ConnectionDetailsText.CollectHostValues(Environment.MachineName, "0.0.0.0"),
            Port = options.Port.ToString(),
            Accounts =
            [
                new ConnectionDetailsAccount
                {
                    Login = login,
                    Password = options.Password,
                    Folder = options.Folder,
                    ReadOnly = options.FolderAccess == BUtilServerFolderAccess.ReadOnly,
                }
            ],
            IsSelfSigned = certificate != null && certificate.Subject == certificate.Issuer,
            Sha256 = certificate == null ? null : ConnectionDetailsText.FormatFingerprint(certificate, HashAlgorithmName.SHA256),
            Sha1 = certificate == null ? null : ConnectionDetailsText.FormatFingerprint(certificate, HashAlgorithmName.SHA1),
        });

        Events.ShareableInformation(Resources.ConnectionInstructionTitle, text);
    }
}
