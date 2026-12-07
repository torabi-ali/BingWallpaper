using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using DaywardGallery.Infrastructure.Windows;
using DaywardGallery.Settings;

namespace DaywardGallery.Tests.Infrastructure.Windows;

[TestClass]
public class ReleaseUpdatesTests
{
    private const string AssetName = "DaywardGallery.exe";
    private static readonly Version InstalledVersion = new(2, 9, 2);
    private static readonly Uri AssetUri = new(
        $"https://github.com/torabi-ali/DaywardGallery/releases/download/v3.0.0/{AssetName}");
    private readonly TestWorkspace _workspace = new();

    [TestCleanup]
    public void DeleteTemporaryDirectory() => _workspace.Dispose();

    [TestMethod]
    [DataRow(AssetName)]
    public async Task CheckReturnsVersionAndVerifiedAssetMetadataForNewerRelease(string name)
    {
        var digest = SHA256.HashData([1, 2, 3]);
        using var client = CreateClient(request =>
        {
            Assert.AreEqual("https://api.github.com/repos/torabi-ali/DaywardGallery/releases/latest",
                request.RequestUri!.AbsoluteUri);
            return ReleaseResponse("v3.0.0", name, 3, $"sha256:{Convert.ToHexString(digest)}");
        });

        var check = await new ReleaseUpdates(client).CheckAsync(InstalledVersion);
        var update = check.Update;

        Assert.IsNotNull(update);
        Assert.AreEqual(update.Version, check.LatestVersion);
        Assert.AreEqual(new Version(3, 0, 0), update.Version);
        Assert.AreEqual(new Uri(AssetUri, name), update.Url);
        Assert.AreEqual(3L, update.Size);
        CollectionAssert.AreEqual(digest, update.Digest);
    }

    [TestMethod]
    [DataRow("v2.9.2", AssetName)]
    [DataRow("v2.9.1", AssetName)]
    [DataRow("v3.0.0", "legacy-setup.exe")]
    public async Task CheckReportsLatestVersionWhenThereIsNoUsableUpdate(string tag, string assetName)
    {
        using var client = CreateClient(_ => ReleaseResponse(tag, assetName, 0, null));

        var check = await new ReleaseUpdates(client).CheckAsync(InstalledVersion);

        Assert.AreEqual(Version.Parse(tag[1..]), check.LatestVersion);
        Assert.IsNull(check.Update);
    }

    [TestMethod]
    public async Task CheckReturnsNoUpdateWhenGitHubHasNoRelease()
    {
        using var client = CreateClient(_ => new HttpResponseMessage(HttpStatusCode.NotFound));

        var check = await new ReleaseUpdates(client).CheckAsync(InstalledVersion);

        Assert.IsNull(check.LatestVersion);
        Assert.IsNull(check.Update);
    }

    [TestMethod]
    [DataRow("""{"tag_name":"v3.0.0"}""")]
    [DataRow("""{"tag_name":"v3.0.0","assets":[null,{}]}""")]
    public async Task CheckReturnsNoUpdateWithoutUsableAssets(string release)
    {
        using var client = CreateClient(_ => new HttpResponseMessage
        {
            Content = new StringContent(release, Encoding.UTF8, "application/json")
        });

        var check = await new ReleaseUpdates(client).CheckAsync(InstalledVersion);

        Assert.AreEqual(new Version(3, 0, 0), check.LatestVersion);
        Assert.IsNull(check.Update);
    }

    [TestMethod]
    public async Task CheckReportsUnexpectedHttpFailure()
    {
        using var client = CreateClient(_ => new HttpResponseMessage(HttpStatusCode.BadGateway));

        var error = await Assert.ThrowsExactlyAsync<HttpRequestException>(() =>
            new ReleaseUpdates(client).CheckAsync(InstalledVersion));

        Assert.AreEqual(HttpStatusCode.BadGateway, error.StatusCode);
    }

    [TestMethod]
    [DataRow("v3.0.0.1", 1, null, "version tag")]
    [DataRow("v3.0", 1, null, "version tag")]
    [DataRow("v3.0.0", 0, "sha256:0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef", "SHA-256")]
    [DataRow("v3.0.0", 1, null, "SHA-256")]
    [DataRow("v3.0.0", 1, "sha256:invalid", "SHA-256")]
    public async Task CheckRejectsInvalidReleaseMetadata(string tag, int size, string? digest, string message)
    {
        using var client = CreateClient(_ => ReleaseResponse(tag, AssetName, size, digest));

        var error = await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
            new ReleaseUpdates(client).CheckAsync(InstalledVersion));

        StringAssert.Contains(error.Message, message);
    }

    [TestMethod]
    public async Task DownloadKeepsAssetWithMatchingSizeDigestAndFileVersion()
    {
        var executable = typeof(ApplicationSettings).Assembly.Location;
        var bytes = File.ReadAllBytes(executable);
        var update = new ReleaseUpdate(WindowsInstallation.ReadVersion(executable), AssetUri, bytes.Length,
            SHA256.HashData(bytes));
        using var client = CreateClient(request =>
        {
            Assert.AreEqual(AssetUri, request.RequestUri);
            return new HttpResponseMessage { Content = new ByteArrayContent(bytes) };
        });
        var destination = _workspace.GetPath("DaywardGallery.pending");

        await new ReleaseUpdates(client).DownloadAsync(update, destination);

        CollectionAssert.AreEqual(bytes, File.ReadAllBytes(destination));
    }

    [TestMethod]
    public async Task RestartVerificationRejectsAStagedAssetThatChangedAfterDownload()
    {
        var executable = typeof(ApplicationSettings).Assembly.Location;
        var bytes = File.ReadAllBytes(executable);
        var update = new ReleaseUpdate(WindowsInstallation.ReadVersion(executable), AssetUri, bytes.Length,
            SHA256.HashData(bytes));
        var destination = _workspace.GetPath("DaywardGallery.pending");
        File.WriteAllBytes(destination, bytes);

        await ReleaseUpdates.VerifyStagedUpdateAsync(destination, update);
        bytes[^1] ^= 1;
        File.WriteAllBytes(destination, bytes);

        var error = await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
            ReleaseUpdates.VerifyStagedUpdateAsync(destination, update));
        StringAssert.Contains(error.Message, "checksum");
    }

    [TestMethod]
    [DataRow(-1, false, false, "larger")]
    [DataRow(1, false, false, "checksum")]
    [DataRow(0, true, false, "checksum")]
    [DataRow(0, false, true, "version")]
    public async Task DownloadDeletesInvalidAsset(int sizeOffset, bool wrongDigest, bool wrongVersion, string message)
    {
        var executable = typeof(ApplicationSettings).Assembly.Location;
        var bytes = File.ReadAllBytes(executable);
        var version = wrongVersion ? new Version(100, 0, 0) : WindowsInstallation.ReadVersion(executable);
        var digest = wrongDigest ? new byte[32] : SHA256.HashData(bytes);
        var update = new ReleaseUpdate(version, AssetUri, bytes.Length + sizeOffset, digest);
        using var client = CreateClient(_ => new HttpResponseMessage { Content = new ByteArrayContent(bytes) });
        var destination = _workspace.GetPath("DaywardGallery.pending");

        var error = await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
            new ReleaseUpdates(client).DownloadAsync(update, destination));

        StringAssert.Contains(error.Message, message);
        Assert.IsFalse(File.Exists(destination));
    }

    [TestMethod]
    public async Task InterruptedDownloadDeletesPartialAssetAndAllowsRetry()
    {
        var executable = typeof(ApplicationSettings).Assembly.Location;
        var bytes = File.ReadAllBytes(executable);
        var update = new ReleaseUpdate(WindowsInstallation.ReadVersion(executable), AssetUri, bytes.Length,
            SHA256.HashData(bytes));
        var attempts = 0;
        using var client = CreateClient(_ => new HttpResponseMessage
        {
            Content = ++attempts == 1 ? new StreamContent(new InterruptedStream(bytes)) : new ByteArrayContent(bytes)
        });
        var destination = _workspace.GetPath("DaywardGallery.pending");
        var updater = new ReleaseUpdates(client);

        await Assert.ThrowsExactlyAsync<IOException>(() => updater.DownloadAsync(update, destination));
        Assert.IsFalse(File.Exists(destination));

        await updater.DownloadAsync(update, destination);

        CollectionAssert.AreEqual(bytes, File.ReadAllBytes(destination));
    }

    private static HttpClient CreateClient(Func<HttpRequestMessage, HttpResponseMessage> respond) =>
        new(new StubHttpMessageHandler(respond));

    private static HttpResponseMessage ReleaseResponse(string tag, string name, long size, string? digest) => new()
    {
        Content = JsonContent.Create(new { tag_name = tag, assets = new[] { new { name, size, digest } } })
    };

    private sealed class InterruptedStream(byte[] bytes) : MemoryStream(bytes)
    {
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            Position == 0 ? base.ReadAsync(buffer[..1], cancellationToken)
                : ValueTask.FromException<int>(new IOException("Interrupted."));
    }
}
