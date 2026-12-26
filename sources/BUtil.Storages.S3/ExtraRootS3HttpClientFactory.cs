using Amazon.Runtime;
using BUtil.Tls;
using System.Net;
using System.Net.Http;
using System.Net.Security;
using System.Security.Cryptography.X509Certificates;

namespace BUtil.Storages.S3;

/// <summary>
/// Keeps the AWS SDK HTTP defaults, and accepts the bundled extra TLS roots
/// when the operating-system store does not trust the server certificate.
/// </summary>
internal sealed class ExtraRootS3HttpClientFactory : HttpClientFactory
{
    public override HttpClient CreateHttpClient(IClientConfig clientConfig)
    {
        var handler = new SocketsHttpHandler
        {
            EnableMultipleHttp2Connections = true,
            AllowAutoRedirect = clientConfig.AllowAutoRedirect,
            AutomaticDecompression = DecompressionMethods.None,
        };

        if (clientConfig.ConnectTimeout.HasValue)
            handler.ConnectTimeout = clientConfig.ConnectTimeout.Value;
        if (clientConfig.MaxConnectionsPerServer.HasValue)
            handler.MaxConnectionsPerServer = clientConfig.MaxConnectionsPerServer.Value;

        var proxy = clientConfig.GetWebProxy();
        if (proxy != null)
            handler.Proxy = proxy;
        if (handler.Proxy != null && clientConfig.ProxyCredentials != null)
            handler.Proxy.Credentials = clientConfig.ProxyCredentials;

        handler.SslOptions.RemoteCertificateValidationCallback = Validate;

        var client = new HttpClient(handler);
        if (clientConfig.Timeout.HasValue)
            client.Timeout = clientConfig.Timeout.Value;
        return client;
    }

    private static bool Validate(
        object sender,
        X509Certificate? certificate,
        X509Chain? chain,
        SslPolicyErrors errors)
    {
        if (ServerCertificateTrust.IsTrustedByOperatingSystem(errors))
            return true;

        var host = sender is SslStream ssl ? ssl.TargetHostName : null;
        return ServerCertificateTrust.IsTrustedByExtraRoots(certificate, chain, host);
    }
}
