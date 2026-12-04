using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json.Serialization;

namespace BingWallpaper.Infrastructure.Windows;

internal sealed class ReleaseUpdates(HttpClient client)
{
    private const string Repository = "torabi-ali/BingWallpaper";
    private const string AssetName = "BingWallpaper.exe";
    private const string LegacyAssetName = "BingWallpaper-win-x64.exe";

    public async Task<ReleaseUpdate?> CheckAsync(Version currentVersion)
    {
        using var response = await client.GetAsync($"https://api.github.com/repos/{Repository}/releases/latest")
            .ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();
        var release = await response.Content.ReadFromJsonAsync<Release>().ConfigureAwait(false)
            ?? throw new InvalidDataException("GitHub did not return release information.");
        var tag = release.Tag ?? "";
        var versionText = tag.StartsWith('v') ? tag[1..] : tag;
        if (!Version.TryParse(versionText, out var version) || version.Build < 0 || version.Revision >= 0)
        {
            throw new InvalidDataException("The latest release has an invalid version tag.");
        }

        if (version <= currentVersion)
        {
            return null;
        }

        var asset = release.Assets?.FirstOrDefault(asset => asset?.Name == AssetName)
            ?? release.Assets?.FirstOrDefault(asset => asset?.Name == LegacyAssetName);
        if (asset is null)
        {
            return null;
        }

        const string digestPrefix = "sha256:";
        if (asset.Size <= 0 || asset.Digest is null || !asset.Digest.StartsWith(digestPrefix, StringComparison.Ordinal)
            || asset.Digest.Length != digestPrefix.Length + 64 || !asset.Digest[digestPrefix.Length..].All(Uri.IsHexDigit))
        {
            throw new InvalidDataException("GitHub did not provide a valid SHA-256 checksum for the update.");
        }

        var url = new Uri($"https://github.com/{Repository}/releases/download/{Uri.EscapeDataString(tag)}/{asset.Name}");
        return new ReleaseUpdate(version, url, asset.Size, Convert.FromHexString(asset.Digest[digestPrefix.Length..]));
    }

    public async Task DownloadAsync(ReleaseUpdate update, string destination)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(10));
        using var response = await client.GetAsync(update.Url, HttpCompletionOption.ResponseHeadersRead, timeout.Token)
            .ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        try
        {
            using (var source = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false))
            using (var file = new FileStream(destination, FileMode.Create, FileAccess.ReadWrite, FileShare.None,
                bufferSize: 64 * 1024, useAsync: true))
            {
                var buffer = new byte[64 * 1024];
                int bytesRead;
                while ((bytesRead = await source.ReadAsync(buffer, timeout.Token).ConfigureAwait(false)) > 0)
                {
                    if (file.Position + bytesRead > update.Size)
                    {
                        throw new InvalidDataException("The download is larger than the GitHub release asset.");
                    }

                    await file.WriteAsync(buffer.AsMemory(0, bytesRead), timeout.Token).ConfigureAwait(false);
                }

                file.Position = 0;
                if (file.Length != update.Size || !CryptographicOperations.FixedTimeEquals(
                    await SHA256.HashDataAsync(file, timeout.Token).ConfigureAwait(false), update.Digest))
                {
                    throw new InvalidDataException("The download did not match the GitHub release checksum.");
                }
            }

            if (WindowsInstallation.ReadVersion(destination) != update.Version)
            {
                throw new InvalidDataException("The downloaded app version did not match the GitHub release tag.");
            }
        }
        catch
        {
            File.Delete(destination);
            throw;
        }
    }

    private sealed record Release(
        [property: JsonPropertyName("tag_name")] string? Tag,
        [property: JsonPropertyName("assets")] ReleaseAsset?[]? Assets);

    private sealed record ReleaseAsset(string? Name, long Size, string? Digest);
}

internal sealed record ReleaseUpdate(Version Version, Uri Url, long Size, byte[] Digest);
