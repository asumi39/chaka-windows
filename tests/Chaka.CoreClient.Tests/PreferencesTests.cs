using Chaka.CoreClient;
using Xunit;

namespace Chaka.CoreClient.Tests;

public sealed class PreferencesTests
{
    [Fact]
    public void Defaults_StayDisabledBeforeSignInAndAutoEnableAfterSignIn()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"chaka-prefs-{Guid.NewGuid():N}");
        try
        {
            var path = Path.Combine(dir, "ui_preferences.json");
            var prefs = new AppPreferences(path);
            Assert.Null(prefs.Data.LaunchAtLogin);
            Assert.Null(prefs.Data.SilentLaunch);
            Assert.False(prefs.HasExplicitLaunchAtLogin);
            Assert.False(prefs.HasExplicitSilentLaunch);
            Assert.False(prefs.IsLaunchAtLoginEnabled(hasBoundAccount: false));
            Assert.False(prefs.IsSilentLaunchEnabled(hasBoundAccount: false));
            Assert.True(prefs.IsLaunchAtLoginEnabled(hasBoundAccount: true));
            Assert.True(prefs.IsSilentLaunchEnabled(hasBoundAccount: true));
            Assert.True(prefs.Data.AutoInstallUpdates);
            Assert.Equal(AppLanguage.System, prefs.GetLanguage());

            // Saving another preference before sign-in must keep startup flags unset.
            prefs.SetLanguage(AppLanguage.ZhHant);
            prefs.Data.DismissedAnnouncements.Add("notice-1");
            prefs.Save();

            var reloadedUnbound = new AppPreferences(path);
            Assert.Equal(AppLanguage.ZhHant, reloadedUnbound.GetLanguage());
            Assert.Contains("notice-1", reloadedUnbound.Data.DismissedAnnouncements);
            Assert.Null(reloadedUnbound.Data.LaunchAtLogin);
            Assert.Null(reloadedUnbound.Data.SilentLaunch);
            Assert.False(reloadedUnbound.IsLaunchAtLoginEnabled(hasBoundAccount: false));
            Assert.False(reloadedUnbound.IsSilentLaunchEnabled(hasBoundAccount: false));

            // Failure to write Windows Run entry only enables SilentLaunch.
            Assert.True(reloadedUnbound.EnablePostSignInDefaultsIfUnset(allowLaunchAtLogin: false));
            var afterPartial = new AppPreferences(path);
            Assert.Null(afterPartial.Data.LaunchAtLogin);
            Assert.Equal(true, afterPartial.Data.SilentLaunch);

            // Subsequent success enables LaunchAtLogin and persists both.
            Assert.True(afterPartial.EnablePostSignInDefaultsIfUnset(allowLaunchAtLogin: true));
            var afterSignIn = new AppPreferences(path);
            Assert.Equal(true, afterSignIn.Data.LaunchAtLogin);
            Assert.Equal(true, afterSignIn.Data.SilentLaunch);
            Assert.True(afterSignIn.IsLaunchAtLoginEnabled(hasBoundAccount: false));
            Assert.True(afterSignIn.IsSilentLaunchEnabled(hasBoundAccount: false));
            Assert.False(afterSignIn.EnablePostSignInDefaultsIfUnset(allowLaunchAtLogin: true));

            // Explicit user opt-out is never overwritten.
            afterSignIn.Data.LaunchAtLogin = false;
            afterSignIn.Data.SilentLaunch = false;
            afterSignIn.Save();
            var optedOut = new AppPreferences(path);
            Assert.False(optedOut.EnablePostSignInDefaultsIfUnset(allowLaunchAtLogin: true));
            Assert.Equal(false, optedOut.Data.LaunchAtLogin);
            Assert.Equal(false, optedOut.Data.SilentLaunch);
            Assert.False(optedOut.IsLaunchAtLoginEnabled(hasBoundAccount: true));
            Assert.False(optedOut.IsSilentLaunchEnabled(hasBoundAccount: true));

            // Legacy JSON files with explicit booleans continue to deserialize cleanly.
            File.WriteAllText(path, """{"language":"en","launchAtLogin":true,"silentLaunch":false,"autoInstallUpdates":true}""");
            var legacy = new AppPreferences(path);
            Assert.Equal(true, legacy.Data.LaunchAtLogin);
            Assert.Equal(false, legacy.Data.SilentLaunch);
            Assert.True(legacy.IsLaunchAtLoginEnabled(hasBoundAccount: false));
            Assert.False(legacy.IsSilentLaunchEnabled(hasBoundAccount: true));
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void ShouldStartSilently_Matrix()
    {
        foreach (var args in new string[][] { [], ["--silent"], ["--background"] })
        {
            Assert.False(AppPreferences.ShouldStartSilently(args, false, false));
            Assert.False(AppPreferences.ShouldStartSilently(args, false, true));
            Assert.False(AppPreferences.ShouldStartSilently(args, true, false));
            Assert.True(AppPreferences.ShouldStartSilently(args, true, true));
        }
    }
}
