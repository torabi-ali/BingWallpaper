using System.Text.RegularExpressions;
using BingWallpaper.Infrastructure.Windows;

namespace BingWallpaper.Wallpapers;

internal static partial class BingMarket
{
    private const string Global = "ROW";
    private const string GlobalMarket = "en-WW";

    private static readonly string[] KnownMarkets =
        ["en-US", "pt-BR", "en-CA", "fr-CA", "zh-CN", "fr-FR", "de-DE", "en-IN", "it-IT", "ja-JP", "es-ES", "en-GB"];

    internal static string? Normalize(string? market)
    {
        market = market?.Trim();
        return market is not null && MarketCode().IsMatch(market)
            ? $"{market[..^3].ToLowerInvariant()}-{market[^2..].ToUpperInvariant()}"
            : null;
    }

    internal static string GetWindowsMarket()
    {
        var (country, languages) = WindowsRegionPreferences.Read();
        return ResolveWindowsMarket(country, languages);
    }

    internal static string ResolveWindowsMarket(string? country, IReadOnlyList<string> languages)
    {
        if (country is not { Length: 2 } || country.Equals("XX", StringComparison.OrdinalIgnoreCase))
        {
            return GlobalMarket;
        }

        var countrySuffix = "-" + country;
        var markets = KnownMarkets.Where(market => market.EndsWith(countrySuffix, StringComparison.OrdinalIgnoreCase))
            .ToArray();
        var candidates = markets.Length == 0
            ? languages.OrderByDescending(tag => tag.EndsWith(countrySuffix, StringComparison.OrdinalIgnoreCase))
            : (IEnumerable<string>)languages;
        foreach (var languageTag in candidates)
        {
            var language = languageTag.Split('-', 2)[0];
            var market = Normalize($"{language}-{country}");
            if (market is not null && (markets.Length == 0 || markets.Contains(market)))
            {
                return market;
            }
        }

        return markets.FirstOrDefault() ?? Normalize($"en-{country}") ?? GlobalMarket;
    }

    internal static string? ReadEdition(string? imageUrl)
    {
        var edition = ImageEdition().Match(imageUrl ?? string.Empty).Groups["edition"].Value;
        return edition.Equals(Global, StringComparison.OrdinalIgnoreCase) ? Global : Normalize(edition);
    }

    internal static string EditionName(string market) => market == Global ? "Global" : market;

    [GeneratedRegex(@"\A[A-Za-z]{2,3}-[A-Za-z]{2}\z")]
    private static partial Regex MarketCode();

    [GeneratedRegex(@"[?&]id=OHR\.[^&#]+_(?<edition>ROW|[a-z]{2,3}-[a-z]{2})[0-9]+(?=[_&.#]|\z)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ImageEdition();
}
