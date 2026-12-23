using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace BUtil.Storages.S3;

public static class S3EndpointValidator
{
    private static readonly Regex _bucketName = new(@"^[a-z0-9][a-z0-9.-]{1,61}[a-z0-9]$", RegexOptions.CultureInvariant | RegexOptions.Compiled);
    private static readonly Regex _region = new(@"^[a-z0-9][a-z0-9-]{0,62}$", RegexOptions.CultureInvariant | RegexOptions.Compiled);
    private static readonly Regex _hostName = new(@"^[a-z0-9](?:[a-z0-9.-]*[a-z0-9])?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);
    private static readonly Regex _ipv6Host = new(@"^\[[0-9a-f:.]+\]$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    public static void Validate(S3StorageSettingsV2 settings)
    {
        if (!IsValidBucketName(settings.BucketName))
            throw new InvalidDataException("Bucket name is invalid.");
        if (!string.IsNullOrWhiteSpace(settings.Region) && !_region.IsMatch(settings.Region))
            throw new InvalidDataException("Region is invalid.");
        if (!string.IsNullOrWhiteSpace(settings.ServiceUrl))
            ValidateServiceUrl(settings.ServiceUrl);
    }

    private static bool IsValidBucketName(string bucketName) =>
        _bucketName.IsMatch(bucketName) &&
        !bucketName.Contains("..", StringComparison.Ordinal) &&
        !bucketName.Split('.').Any(label => label.StartsWith('-') || label.EndsWith('-'));

    private static void ValidateServiceUrl(string serviceUrl)
    {
        if (!Uri.TryCreate(serviceUrl.TrimEnd('/'), UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp) ||
            !string.IsNullOrEmpty(uri.UserInfo) ||
            !string.IsNullOrEmpty(uri.Query) ||
            !string.IsNullOrEmpty(uri.Fragment) ||
            uri.AbsolutePath.Trim('/').Length != 0 ||
            uri.Port is < 1 or > 65535 ||
            !IsValidHost(uri.Host))
            throw new InvalidDataException("Service URL is invalid.");
    }

    private static bool IsValidHost(string host)
    {
        if (string.IsNullOrEmpty(host))
            return false;
        if (host.StartsWith('[') && host.EndsWith(']'))
            return _ipv6Host.IsMatch(host);
        return _hostName.IsMatch(host) && !host.Contains("..", StringComparison.Ordinal);
    }
}
