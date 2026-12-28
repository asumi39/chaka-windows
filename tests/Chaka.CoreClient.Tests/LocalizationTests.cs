using Chaka.CoreClient;
using Xunit;

namespace Chaka.CoreClient.Tests;

public sealed class LocalizationTests
{
    [Fact]
    public void AllLocaleTables_HaveFullKeyParityAndNoEmEnDashes()
    {
        var allKeys = Enum.GetValues<L10nKey>();
        foreach (var locale in new[] { ResolvedLocale.En, ResolvedLocale.ZhHans, ResolvedLocale.ZhHant })
        {
            var table = L10n.TableFor(locale);
            foreach (var key in allKeys)
            {
                Assert.True(table.TryGetValue(key, out var text), $"Missing {key} in {locale}");
                Assert.False(string.IsNullOrWhiteSpace(text), $"Empty {key} in {locale}");
                Assert.DoesNotContain('\u2014', text);
                Assert.DoesNotContain('\u2013', text);
            }
        }
    }

    [Fact]
    public void LanguageResolution_MapsChineseSubtagsCorrectly()
    {
        Assert.Equal(ResolvedLocale.ZhHant, AppLanguage.System.Resolve("zh-TW"));
        Assert.Equal(ResolvedLocale.ZhHant, AppLanguage.System.Resolve("zh-HK"));
        Assert.Equal(ResolvedLocale.ZhHans, AppLanguage.System.Resolve("zh-CN"));
        Assert.Equal(ResolvedLocale.ZhHans, AppLanguage.System.Resolve("zh"));
        Assert.Equal(ResolvedLocale.En, AppLanguage.System.Resolve("en-US"));
        Assert.Equal(ResolvedLocale.En, AppLanguage.System.Resolve("ja-JP"));
    }
}
