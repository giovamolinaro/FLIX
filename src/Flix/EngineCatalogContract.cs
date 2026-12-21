using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Flix;

internal sealed class EngineCatalogDocument
{
    [JsonPropertyName("schemaVersion")]
    public int SchemaVersion { get; init; }

    [JsonPropertyName("engines")]
    public EngineCatalogEntry[] Engines { get; init; } = [];
}

internal sealed class EngineCatalogEntry
{
    [JsonPropertyName("id")]
    public string Id { get; init; } = "";

    [JsonPropertyName("displayName")]
    public string DisplayName { get; init; } = "";

    [JsonPropertyName("version")]
    public string Version { get; init; } = "";

    [JsonPropertyName("publisher")]
    public string Publisher { get; init; } = "";

    [JsonPropertyName("architecture")]
    public string Architecture { get; init; } = "";

    [JsonPropertyName("packageType")]
    public string PackageType { get; init; } = "";

    [JsonPropertyName("license")]
    public string License { get; init; } = "";

    [JsonPropertyName("acquisitionEnabled")]
    public bool AcquisitionEnabled { get; init; }

    [JsonPropertyName("installRelativePath")]
    public string? InstallRelativePath { get; init; }

    [JsonPropertyName("ownershipMarkerRelativePath")]
    public string? OwnershipMarkerRelativePath { get; init; }

    [JsonPropertyName("expectedHashes")]
    public Dictionary<string, string> ExpectedHashes { get; init; } = new(StringComparer.OrdinalIgnoreCase);

    [JsonPropertyName("downloadUrl")]
    public string? DownloadUrl { get; init; }

    [JsonPropertyName("allowedHosts")]
    public string[] AllowedHosts { get; init; } = [];
}

internal static class EngineCatalogContract
{
    internal static string DefaultCatalogPath
    {
        get
        {
            string bundled = Path.Combine(AppContext.BaseDirectory, "contracts", "engine-catalog.json");
            if (File.Exists(bundled)) return bundled;
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            {
                string candidate = Path.Combine(dir.FullName, "contracts", "engine-catalog.json");
                if (File.Exists(candidate)) return candidate;
                if (File.Exists(Path.Combine(dir.FullName, "Flix.csproj"))) break;
            }
            return bundled;
        }
    }

    internal static EngineCatalogDocument Load(string? path = null)
    {
        path ??= DefaultCatalogPath;
        if (!File.Exists(path)) throw new IOException("Catalogo motori assente: " + path);
        return JsonSerializer.Deserialize<EngineCatalogDocument>(File.ReadAllText(path), JsonReadOptions())
            ?? throw new IOException("Catalogo motori non valido: " + path);
    }

    internal static void Validate(EngineCatalogDocument document)
    {
        if (document.SchemaVersion != 1) throw new IOException("Schema catalogo motori non supportato: " + document.SchemaVersion);
        if (document.Engines.Length == 0) throw new IOException("Catalogo motori vuoto.");
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (EngineCatalogEntry entry in document.Engines)
        {
            if (string.IsNullOrWhiteSpace(entry.Id)) throw new IOException("Motore senza ID nel catalogo.");
            if (!ids.Add(entry.Id)) throw new IOException("ID motore duplicato: " + entry.Id);
            if (entry.AcquisitionEnabled && string.IsNullOrWhiteSpace(entry.DownloadUrl))
                throw new IOException("Acquisizione attiva senza URL qualificato: " + entry.Id);
            foreach (string host in entry.AllowedHosts)
            {
                if (host.Contains('*')) throw new IOException("Host wildcard non consentito: " + host);
            }
            if (!string.IsNullOrEmpty(entry.DownloadUrl))
            {
                if (!Uri.TryCreate(entry.DownloadUrl, UriKind.Absolute, out Uri? uri) || uri.Scheme != Uri.UriSchemeHttps)
                    throw new IOException("URL download non HTTPS: " + entry.Id);
                if (entry.AllowedHosts.Length == 0) throw new IOException("Host autorizzati mancanti per: " + entry.Id);
                string host = uri.Host;
                if (!entry.AllowedHosts.Any(allowed => host.Equals(allowed, StringComparison.OrdinalIgnoreCase)))
                    throw new IOException("Host download non elencato tra gli autorizzati: " + host);
            }
        }
        EngineCatalogEntry? pandoc = document.Engines.FirstOrDefault(e => e.Id.Equals("pandoc", StringComparison.OrdinalIgnoreCase));
        if (pandoc == null) throw new IOException("Pin Pandoc mancante nel catalogo.");
        if (!pandoc.ExpectedHashes.TryGetValue("archiveSha256", out string? archive)
            || !archive.Equals("6ef431cb20b2c24a0371fc19200dc49d452be54b1b5c9239f3462841ef53e587", StringComparison.OrdinalIgnoreCase))
            throw new IOException("Hash archivio Pandoc non allineato al pin M7.");
    }

    internal static bool ValidateRedirectChain(Uri initial, IEnumerable<Uri> hops, EngineCatalogEntry entry)
    {
        if (initial.Scheme != Uri.UriSchemeHttps) return false;
        foreach (Uri hop in hops)
        {
            if (hop.Scheme != Uri.UriSchemeHttps) return false;
            if (!entry.AllowedHosts.Any(host => hop.Host.Equals(host, StringComparison.OrdinalIgnoreCase))) return false;
        }
        return entry.AllowedHosts.Any(host => initial.Host.Equals(host, StringComparison.OrdinalIgnoreCase));
    }

    static JsonSerializerOptions JsonReadOptions() => new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };
}