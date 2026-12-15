using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AmbientTyper;

/// <summary>One pack in the Mechvibes community library (mechvibes.com/api/sound-packs).</summary>
sealed class LibraryPack
{
    public string Id { get; set; } = "";
    public string? Slug { get; set; }
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public string? Type { get; set; }
    public string? Category { get; set; }
    public string? License { get; set; }
    public string? Author { get; set; }
    public long Revision { get; set; }
    public string? Checksum { get; set; }
    public long ZipSize { get; set; }
    public string? IconUrl { get; set; }
    public long Downloads { get; set; }
    public bool BuiltIn { get; set; }
    public string[]? SoundProfiles { get; set; }

    [JsonIgnore] public PackKind Kind => Type == "mouse" ? PackKind.Mouse : PackKind.Keyboard;
    [JsonIgnore] public string PageUrl => LibraryClient.Base + "/sound-packs/" + Uri.EscapeDataString(Slug ?? Id);
}

sealed class LibraryPage
{
    public List<LibraryPack> Packs { get; set; } = new();
    public string? NextCursor { get; set; }
}

/// <summary>
/// Talks to the public Mechvibes library API. Only used while the "Get more packs" tab is open or a pack is being
/// installed; sends nothing about the user beyond an ordinary HTTP request.
/// </summary>
static class LibraryClient
{
    public const string Base = "https://mechvibes.com";
    const long MaxZipBytes = 50L * 1024 * 1024;  // same cap as the Mechvibes app
    const int MaxIconBytes = 2 * 1024 * 1024;

    static readonly HttpClient http = CreateClient();
    static readonly JsonSerializerOptions json = new() { PropertyNameCaseInsensitive = true };

    static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"AmbientTyper/{typeof(LibraryClient).Assembly.GetName().Version?.ToString(3) ?? "1"}");
        return client;
    }

    public static async Task<LibraryPage> ListAsync(string? query, PackKind kind, bool popular, bool officialOnly,
        string? cursor, CancellationToken ct)
    {
        var qs = new List<string> { "type=" + (kind == PackKind.Mouse ? "mouse" : "keyboard") };
        if (!string.IsNullOrWhiteSpace(query)) qs.Add("q=" + Uri.EscapeDataString(query.Trim()));
        if (popular) qs.Add("sort=downloads");
        if (officialOnly) qs.Add("source=default");
        if (!string.IsNullOrEmpty(cursor)) qs.Add("cursor=" + Uri.EscapeDataString(cursor));

        using var response = await http.GetAsync(Base + "/api/sound-packs?" + string.Join("&", qs), ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<LibraryPage>(json, ct) ?? new LibraryPage();
    }

    sealed class PackEnvelope { public LibraryPack? Pack { get; set; } }

    /// <summary>Looks up one pack by its library id.</summary>
    public static async Task<LibraryPack> GetAsync(string id, CancellationToken ct)
    {
        using var response = await http.GetAsync($"{Base}/api/sound-packs/{Uri.EscapeDataString(id)}", ct);
        response.EnsureSuccessStatusCode();
        var envelope = await response.Content.ReadFromJsonAsync<PackEnvelope>(json, ct);
        return envelope?.Pack ?? throw new InvalidDataException("The library didn't return that pack.");
    }

    /// <summary>Downloads a pack's zip to a temp file, checking its size and SHA-256. Returns the file path.</summary>
    public static async Task<string> DownloadAsync(LibraryPack pack, IProgress<double>? progress, CancellationToken ct)
    {
        if (pack.ZipSize > MaxZipBytes) throw new InvalidDataException("This pack is too large to install (over 50 MB).");

        string url = $"{Base}/api/sound-packs/{Uri.EscapeDataString(pack.Id)}/download";
        using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();
        long total = response.Content.Headers.ContentLength ?? pack.ZipSize;

        string path = Path.Combine(Path.GetTempPath(), $"AmbientTyper-{Guid.NewGuid():N}.zip");
        try
        {
            using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using (var source = await response.Content.ReadAsStreamAsync(ct))
            await using (var file = File.Create(path))
            {
                var buffer = new byte[81920];
                long done = 0;
                int n;
                while ((n = await source.ReadAsync(buffer, ct)) > 0)
                {
                    done += n;
                    if (done > MaxZipBytes) throw new InvalidDataException("This pack is too large to install (over 50 MB).");
                    sha.AppendData(buffer, 0, n);
                    await file.WriteAsync(buffer.AsMemory(0, n), ct);
                    if (total > 0) progress?.Report(Math.Min(1.0, (double)done / total));
                }
            }

            string hash = Convert.ToHexString(sha.GetHashAndReset());
            if (!string.IsNullOrEmpty(pack.Checksum) && !hash.Equals(pack.Checksum, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The download was damaged (checksum mismatch). Please try again.");
            return path;
        }
        catch
        {
            try { File.Delete(path); } catch { }
            throw;
        }
    }

    /// <summary>Downloads a pack's icon image. Only images hosted by Mechvibes are fetched.</summary>
    public static async Task<byte[]?> FetchIconBytesAsync(string? iconUrl, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(iconUrl)) return null;
        if (!Uri.TryCreate(new Uri(Base), iconUrl, out var uri) || uri.Scheme != Uri.UriSchemeHttps) return null;
        if (!(uri.Host == "mechvibes.com" || uri.Host.EndsWith(".mechvibes.com", StringComparison.OrdinalIgnoreCase))) return null;
        try
        {
            using var response = await http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength > MaxIconBytes) return null;
            byte[] bytes = await response.Content.ReadAsByteArrayAsync(ct);
            return bytes.Length > MaxIconBytes ? null : bytes;
        }
        catch
        {
            return null; // network hiccup: the row just shows a placeholder
        }
    }

#if !LINUX
    /// <summary>Loads a pack's icon. Only images hosted by Mechvibes are fetched.</summary>
    public static async Task<Image?> LoadIconAsync(string? iconUrl, CancellationToken ct)
    {
        byte[]? bytes = await FetchIconBytesAsync(iconUrl, ct);
        if (bytes == null) return null;
        try
        {
            using var ms = new MemoryStream(bytes);
            using var image = Image.FromStream(ms);
            return new Bitmap(image, 96, 96); // small copy: keeps memory down and frees the stream
        }
        catch
        {
            return null; // unsupported format: the row just shows a placeholder
        }
    }
#endif
}
