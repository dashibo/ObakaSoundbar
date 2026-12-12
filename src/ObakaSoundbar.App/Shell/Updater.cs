using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using ObakaSoundbar.Core.Updates;

namespace ObakaSoundbar.App.Shell;

/// <summary>
/// Update check and self-update via GitHub Releases. Sends nothing about the user: a fixed
/// User-Agent, no ID, no token. Installs only a single-file build and only if the download
/// matches the release's SHA-256 checksum.
/// </summary>
internal static class Updater
{
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };

    static Updater()
    {
        Http.DefaultRequestHeaders.UserAgent.ParseAdd("ObakaSoundbar-Updater");
        Http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
    }

    public static string? Repo { get; } = Assembly.GetExecutingAssembly()
        .GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == "UpdateRepo")?.Value
        is { Length: > 0 } r && r.Contains('/') ? r.Trim() : null;

    public static Version Current { get; } = Assembly.GetExecutingAssembly().GetName().Version ?? new(0, 0, 0);

#pragma warning disable IL3000 // Location is empty in a single-file build: that is exactly what we test for.
    public static bool IsSingleFile => string.IsNullOrEmpty(typeof(Updater).Assembly.Location);
#pragma warning restore IL3000

    /// <returns>The latest published release, or null when there is none yet.</returns>
    public static async Task<ReleaseInfo?> LatestAsync()
    {
        if (Repo is null) throw new InvalidOperationException("Kein GitHub-Repository hinterlegt.");
        using var res = await Http.GetAsync($"https://api.github.com/repos/{Repo}/releases/latest");
        if (res.StatusCode == System.Net.HttpStatusCode.NotFound) return null;
        res.EnsureSuccessStatusCode();
        return Releases.Parse(await res.Content.ReadAsStringAsync());
    }

    /// <summary>Downloads, verifies and swaps the EXE. Returns the path of the EXE to start.</summary>
    public static async Task<string> DownloadAndReplaceAsync(ReleaseInfo release, IProgress<int>? progress = null)
    {
        if (release.ExeUrl is null) throw new InvalidOperationException($"Version {release.Tag} enthält keine {Releases.ExeName}.");
        if (release.ShaUrl is null) throw new InvalidOperationException($"Version {release.Tag} hat keine Prüfsumme – kein Update.");
        if (!IsSingleFile) throw new InvalidOperationException("Updates funktionieren nur mit der fertigen EXE, nicht im Entwicklungs-Build.");

        var target = Environment.ProcessPath!;
        var expected = Releases.ParseChecksum(await Http.GetStringAsync(release.ShaUrl))
                       ?? throw new InvalidDataException("Prüfsummen-Datei nicht lesbar.");
        var temp = Path.Combine(Path.GetDirectoryName(target)!, $"ObakaSoundbar.{release.Version}.download");
        try
        {
            using (var res = await Http.GetAsync(release.ExeUrl, HttpCompletionOption.ResponseHeadersRead))
            {
                res.EnsureSuccessStatusCode();
                long total = res.Content.Headers.ContentLength ?? release.ExeSize, done = 0;
                await using var input = await res.Content.ReadAsStreamAsync();
                await using var output = File.Create(temp);
                var buffer = new byte[81920];
                int n;
                while ((n = await input.ReadAsync(buffer)) > 0)
                {
                    await output.WriteAsync(buffer.AsMemory(0, n));
                    done += n;
                    if (total > 0) progress?.Report((int)(done * 100 / total));
                }
            }

            string actual;
            await using (var file = File.OpenRead(temp))
                actual = Convert.ToHexString(await SHA256.HashDataAsync(file)).ToLowerInvariant();
            if (actual != expected) throw new InvalidDataException("Der Download passt nicht zur Prüfsumme und wurde verworfen.");

            // The running EXE can be renamed (not overwritten); move the new one into its place.
            var old = target + ".old";
            if (File.Exists(old)) File.Delete(old);
            File.Move(target, old);
            try { File.Move(temp, target); }
            catch { File.Move(old, target); throw; }
            return target;
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    /// <summary>Started by the old version with --wait-pid: wait until it has exited, then tidy up.</summary>
    public static void HandleStartupArgs(string[] args)
    {
        int i = Array.IndexOf(args, "--wait-pid");
        if (i >= 0 && i + 1 < args.Length && int.TryParse(args[i + 1], out var pid))
        {
            try
            {
                using var old = System.Diagnostics.Process.GetProcessById(pid);
                old.WaitForExit(30_000);
            }
            catch (ArgumentException) { /* already gone */ }
        }
        try
        {
            var leftover = Environment.ProcessPath + ".old";
            if (File.Exists(leftover)) File.Delete(leftover);
        }
        catch (Exception) { /* still in use: next start */ }
    }
}
