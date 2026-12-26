using System.Security.Cryptography.X509Certificates;

namespace BUtil.Tls;

/// <summary>
/// Extra TLS trust anchors that are missing from many operating-system stores.
/// Certificates are grouped by region so later transports and regions can reuse the same bundle.
/// </summary>
public static class ExtraRootCertificates
{
    private static readonly Lazy<IReadOnlyDictionary<string, IReadOnlyList<X509Certificate2>>> Regions = new(LoadRegions);

    public static IReadOnlyList<X509Certificate2> All =>
        Regions.Value.Values.SelectMany(static certificates => certificates).ToArray();

    public static IReadOnlyList<X509Certificate2> ForRegion(string region)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(region);
        return Regions.Value.TryGetValue(region, out var certificates)
            ? certificates
            : [];
    }

    public static IReadOnlyCollection<string> RegionNames => Regions.Value.Keys.ToArray();

    private static IReadOnlyDictionary<string, IReadOnlyList<X509Certificate2>> LoadRegions()
    {
        var assembly = typeof(ExtraRootCertificates).Assembly;
        var grouped = new Dictionary<string, List<X509Certificate2>>(StringComparer.OrdinalIgnoreCase);

        foreach (var entry in ReadIndex(assembly))
        {
            var separator = entry.IndexOf('/');
            if (separator <= 0 || separator == entry.Length - 1 || !entry.EndsWith(".pem", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"Invalid TLS root index entry '{entry}'.");

            var region = entry[..separator];
            var resourceName = "BUtil.Tls.Roots." + entry.Replace('/', '.');
            using var stream = assembly.GetManifestResourceStream(resourceName)
                ?? throw new InvalidOperationException($"Missing TLS root resource '{resourceName}'.");
            using var reader = new StreamReader(stream);
            var pem = reader.ReadToEnd();
            var certificates = new X509Certificate2Collection();
            certificates.ImportFromPem(pem);
            if (certificates.Count == 0)
                throw new InvalidOperationException($"TLS root resource '{resourceName}' contains no certificates.");

            if (!grouped.TryGetValue(region, out var list))
            {
                list = [];
                grouped[region] = list;
            }

            foreach (var certificate in certificates)
                list.Add(certificate);
        }

        if (grouped.Count == 0)
            throw new InvalidOperationException("No bundled TLS roots were found.");

        return grouped.ToDictionary(
            static pair => pair.Key,
            static pair => (IReadOnlyList<X509Certificate2>)pair.Value,
            StringComparer.OrdinalIgnoreCase);
    }

    private static IReadOnlyList<string> ReadIndex(System.Reflection.Assembly assembly)
    {
        using var stream = assembly.GetManifestResourceStream("BUtil.Tls.Roots.index.txt")
            ?? throw new InvalidOperationException("Missing TLS root index.");
        using var reader = new StreamReader(stream);
        var entries = reader.ReadToEnd()
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(static line => !line.StartsWith('#'))
            .ToArray();
        if (entries.Length == 0)
            throw new InvalidOperationException("TLS root index is empty.");
        return entries;
    }
}
