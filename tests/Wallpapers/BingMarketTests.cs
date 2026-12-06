using BingWallpaper.Wallpapers;

namespace BingWallpaper.Tests.Wallpapers;

[TestClass]
public class BingMarketTests
{
    [TestMethod]
    public void ReadsTheCurrentWindowsRegionWithoutChangingIt() =>
        Assert.IsNotNull(BingMarket.Normalize(BingMarket.GetWindowsMarket()));

    [TestMethod]
    [DataRow("CA", "fr-FR", "en-US", "fr-CA")]
    [DataRow("ca", "en-GB", "fr-CA", "en-CA")]
    [DataRow("DE", "en-US", "fr-FR", "de-DE")]
    [DataRow("CN", "zh-Hans-CN", "en-US", "zh-CN")]
    [DataRow("HU", "hu-HU", "en-US", "hu-HU")]
    [DataRow("HU", "fr-FR", "hu-HU", "hu-HU")]
    [DataRow("001", "fr-CA", "en-US", "en-WW")]
    [DataRow("XX", "fr-CA", "en-US", "en-WW")]
    [DataRow(null, "fr-CA", "en-US", "en-WW")]
    public void ResolvesTheEditionFromTheWindowsCountryAndPreferredLanguages(string? country, string firstLanguage,
        string secondLanguage, string expected) =>
        Assert.AreEqual(expected, BingMarket.ResolveWindowsMarket(country, [firstLanguage, secondLanguage]));

    [TestMethod]
    [DataRow("/th?id=OHR.BlueDanube_JA-JP8580928336_1920x1080.jpg&pid=hp", "ja-JP")]
    [DataRow("/th?id=OHR.BlueDanube_ROW8580928336", "ROW")]
    [DataRow("/th?id=OHR.Region_US123.jpg", null)]
    [DataRow("/th?other=OHR.BlueDanube_EN-US1234", null)]
    public void ReadsTheBingEditionFromTheImageIdentifier(string url, string? expected) =>
        Assert.AreEqual(expected, BingMarket.ReadEdition(url));
}
