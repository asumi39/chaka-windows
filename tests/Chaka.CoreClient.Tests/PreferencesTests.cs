using Chaka.CoreClient;
using Xunit;

namespace Chaka.CoreClient.Tests;

public sealed class PreferencesTests
{
    [Fact]
    public void Defaults_EnableLaunchAtLoginSilentAndAutoInstall()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"chaka-prefs-{Guid.NewGuid():N}");
        try
        {
            var prefs = new AppPreferences(Path.Combine(dir, "ui_preferences.json"));
            Assert.True(prefs.Data.LaunchAtLogin);
            Assert.True(prefs.Data.SilentLaunch);
            Assert.True(prefs.Data.AutoInstallUpdates);
            Assert.Equal(AppLanguage.System, prefs.GetLanguage());

            prefs.SetLanguage(AppLanguage.ZhHant);
            prefs.Data.DismissedAnnouncements.Add("notice-1");
            prefs.Save();

            var reloaded = new AppPreferences(Path.Combine(dir, "ui_preferences.json"));
            Assert.Equal(AppLanguage.ZhHant, reloaded.GetLanguage());
            Assert.Contains("notice-1", reloaded.Data.DismissedAnnouncements);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void ShouldStartSilently_Matrix()
    {
        Assert.False(AppPreferences.ShouldStartSilently([], false, true));
        Assert.False(AppPreferences.ShouldStartSilently(["--silent"], false, true));
        Assert.False(AppPreferences.ShouldStartSilently([], true, false));
        Assert.True(AppPreferences.ShouldStartSilently([], true, true));
        Assert.True(AppPreferences.ShouldStartSilently(["--silent"], true, false));
    }
}
