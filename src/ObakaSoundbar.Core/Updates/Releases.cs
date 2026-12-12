using System.Text.Json;

namespace ObakaSoundbar.Core.Updates;

public sealed record ReleaseInfo(Version Version, string Tag, string PageUrl, string Notes,
    string? ExeUrl, long ExeSize, string? ShaUrl);

/// <summary>Pure parsing and comparison for GitHub releases (no I/O, unit-tested).</summary>
public static class Releases
{
    public const string ExeName = "ObakaSoundbar.exe";
    public const string ShaName = "ObakaSoundbar.exe.sha256";

    /// <summary>"v1.2.3", "1.2", "v0.4.0-beta" → version (suffix ignored); null if there is none.</summary>
    public static Version? ParseTag(string? tag)
    {
        if (string.IsNullOrWhiteSpace(tag)) return null;
        var t = tag.Trim().TrimStart('v', 'V');
        int cut = t.IndexOfAny(['-', '+', ' ']);
        if (cut >= 0) t = t[..cut];
        if (!Version.TryParse(t, out var v)) return null;
        return new Version(v.Major, v.Minor, Math.Max(0, v.Build));
    }

    /// <summary>Answer from /releases/latest; null for drafts, pre-releases and tags without a version.</summary>
    public static ReleaseInfo? Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var r = doc.RootElement;
        if (r.ValueKind != JsonValueKind.Object || Bool(r, "draft") || Bool(r, "prerelease")) return null;
        var tag = Str(r, "tag_name");
        if (ParseTag(tag) is not { } version) return null;
        string? exe = null, sha = null;
        long size = 0;
        if (r.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
        {
            foreach (var a in assets.EnumerateArray())
            {
                var name = Str(a, "name");
                var url = Str(a, "browser_download_url");
                if (string.Equals(name, ExeName, StringComparison.OrdinalIgnoreCase))
                {
                    exe = url;
                    size = a.TryGetProperty("size", out var s) && s.TryGetInt64(out var n) ? n : 0;
                }
                else if (string.Equals(name, ShaName, StringComparison.OrdinalIgnoreCase)) sha = url;
            }
        }
        return new ReleaseInfo(version, tag!, Str(r, "html_url") ?? "", Str(r, "body") ?? "", exe, size, sha);
    }

    /// <summary>"abc…  file.exe", "abc… *file.exe" or just the hash → hex in lower case.</summary>
    public static string? ParseChecksum(string text)
    {
        var first = text.Trim().Split([' ', '\t', '\r', '\n', '*'], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        return first is { Length: 64 } && first.All(Uri.IsHexDigit) ? first.ToLowerInvariant() : null;
    }

    /// <summary>Strictly newer, comparing major.minor.patch only (never offers a downgrade).</summary>
    public static bool IsNewer(Version candidate, Version current) =>
        new Version(candidate.Major, candidate.Minor, Math.Max(0, candidate.Build)) >
        new Version(current.Major, current.Minor, Math.Max(0, current.Build));

    /// <summary>Only links to github.com from the API answer are opened.</summary>
    public static bool IsGitHubUrl(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps && u.Host == "github.com";

    static string? Str(JsonElement e, string n) =>
        e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    static bool Bool(JsonElement e, string n) =>
        e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.True;
}
