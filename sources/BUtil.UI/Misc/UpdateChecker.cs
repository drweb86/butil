using BUtil.Core;
using BUtil.Core.Misc;
using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace BUtil.UI.Misc;

public static class UpdateChecker
{
    private const int MaxResponseBytes = 1024 * 1024;

    private static async Task<string> GetResponse(string url)
    {
        using var handler = new HttpClientHandler
        {
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
            CheckCertificateRevocationList = true,
        };
        using HttpClient client = new(handler)
        {
            Timeout = TimeSpan.FromSeconds(30),
        };
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(url));
        request.Headers.TryAddWithoutValidation("Accept", "text/html,application/xhtml+xml,application/xml;q=0.9,image/avif,image/webp,image/apng,*/*");
        request.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/159.0.0.0 Safari/537.36 Edg/159.0.0.0");
        request.Headers.TryAddWithoutValidation("Accept-Charset", "ISO-8859-1");

        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength is long contentLength && contentLength > MaxResponseBytes)
            throw new InvalidDataException("Update response is too large.");

        await using var responseStream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
        using var limited = new MemoryStream();
        var buffer = new byte[8192];
        var total = 0;
        while (true)
        {
            var read = await responseStream.ReadAsync(buffer).ConfigureAwait(false);
            if (read == 0)
                break;
            total += read;
            if (total > MaxResponseBytes)
                throw new InvalidDataException("Update response is too large.");
            limited.Write(buffer, 0, read);
        }

        limited.Position = 0;
        using var streamReader = new StreamReader(limited);
        return await streamReader.ReadToEndAsync().ConfigureAwait(false);
    }

    private static readonly string[] _separator = ["\r\n", "\r", "\n"];

    public static Task<AppUpdateInfo> CheckForUpdateGithub()
    {
        if (PlatformSpecificExperience.Instance.IsSandboxed)
            return Task.FromResult(new AppUpdateInfo(false, null, null));

        return CheckForUpdateGithubUnpacked();
    }

    private static async Task<AppUpdateInfo> CheckForUpdateGithubUnpacked()
    {
        try
        {
            var apiResponse = await GetResponse(ApplicationLinks.ApiLatestRelease);
            var release = JsonSerializer.Deserialize<GithubRelease>(apiResponse);
            var noUpdate = new AppUpdateInfo(false, null, null);

            if (release == null || !Version.TryParse(release.Version, out var version))
                return noUpdate;

            var body = release.Body
                .Replace("\\r", "\r")
                .Replace("\\n", "\n")
                .Replace("#", "");

            var bodyLines = body
                .Split(_separator, StringSplitOptions.None)
                .Where(line => !line.StartsWith('<') && !line.StartsWith('['))
                .ToList();
            // Remove leading empty lines
            while (bodyLines.Count > 0 && string.IsNullOrWhiteSpace(bodyLines[0]))
                bodyLines.RemoveAt(0);
            // Remove trailing empty lines
            while (bodyLines.Count > 0 && string.IsNullOrWhiteSpace(bodyLines[^1]))
                bodyLines.RemoveAt(bodyLines.Count - 1);
            body = string.Join(Environment.NewLine, bodyLines);

            return new AppUpdateInfo(CopyrightInfo.Version < version, release.Version, body
                .Replace("\\r", "\r")
                .Replace("\\n", "\n")
                .Replace("#", ""));
        }
        catch
        {
            return new AppUpdateInfo(false, null, null);
        }
    }
}

class GithubRelease
{
    [JsonPropertyName("tag_name")]
    public string Version { get; set; } = null!;

    [JsonPropertyName("body")]
    public string Body { get; set; } = null!;
}

internal record class AppRelease(
    string Version,
    string Changes
);

public record class AppUpdateInfo(
    bool HasUpdate,
    string? Version,
    string? Changes
);