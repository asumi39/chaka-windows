using Chaka.App.Services;
using Chaka.App.Theme;
using Chaka.CoreClient;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.UI;

namespace Chaka.App.Controls;

/// <summary>
/// Renders at most ONE inline banner in strict priority order:
/// Required Update > Helper Upgrade/Migration > Error > Optional Update.
/// </summary>
public sealed partial class PriorityBannerControl : UserControl
{
    private Action? _onAction;
    private Action? _onDismiss;

    public PriorityBannerControl()
    {
        InitializeComponent();
    }

    public bool UpdateFrom(AppStore store)
    {
        var l10n = store.L10n;
        var update = store.VisibleUpdateBanner;
        _onAction = null;
        _onDismiss = null;
        DetailText.Visibility = Visibility.Collapsed;
        ActionBtn.Visibility = Visibility.Collapsed;
        DismissBtn.Visibility = Visibility.Collapsed;

        if (update is not null && update.Status == ProtocolV1.UpdateRequired)
        {
            ApplyStyle(ChakaColors.Danger, "\uE7BA");
            MessageText.Text = FormatUpdateMessage(store, update, required: true);
            DetailText.Text = l10n.Text(L10nKey.UpdateRequiredBody);
            DetailText.Visibility = Visibility.Visible;
            SetAction(GetUpdateActionTitle(store, update), () => store.InstallOrApplyAppUpdate());
            RootBorder.Visibility = Visibility.Visible;
            return true;
        }

        if (store.HelperNeedsUpgrade && store.HelperInfo is not null)
        {
            ApplyStyle(ChakaColors.Warning, "\uE90F");
            MessageText.Text = store.HelperInfo.Status switch
            {
                ProtocolV1.HelperLegacy => l10n.Text(L10nKey.HelperLegacyBanner),
                ProtocolV1.HelperIncompatible => l10n.Text(L10nKey.HelperIncompatibleBanner),
                _ => l10n.Text(L10nKey.HelperOutdatedBanner),
            };
            if (!store.IsUpgradingHelper)
                SetAction(l10n.Text(L10nKey.UpdateService), () => _ = store.InstallOrUpgradeTunServiceAsync());
            RootBorder.Visibility = Visibility.Visible;
            return true;
        }

        if (!string.IsNullOrEmpty(store.VisibleError))
        {
            ApplyStyle(ChakaColors.Danger, "\uEA39");
            MessageText.Text = store.VisibleError;
            if (store.HasRetryAction)
                SetAction(l10n.Text(L10nKey.Retry), () => _ = store.RetryLastActionAsync());
            if (!string.IsNullOrEmpty(store.ErrorMessage))
            {
                DismissBtn.Visibility = Visibility.Visible;
                _onDismiss = store.DismissError;
            }
            RootBorder.Visibility = Visibility.Visible;
            return true;
        }

        if (update is not null && update.Status == ProtocolV1.UpdateAvailable)
        {
            ApplyStyle(ChakaColors.CobaltBright, "\uE896");
            MessageText.Text = FormatUpdateMessage(store, update, required: false);
            SetAction(GetUpdateActionTitle(store, update), () => store.InstallOrApplyAppUpdate());
            DismissBtn.Visibility = Visibility.Visible;
            _onDismiss = store.DismissOptionalUpdate;
            RootBorder.Visibility = Visibility.Visible;
            return true;
        }

        RootBorder.Visibility = Visibility.Collapsed;
        return false;
    }

    private void ApplyStyle(Color accent, string glyph)
    {
        RootBorder.Background = ChakaColors.Brush(Color.FromArgb(0x1C, accent.R, accent.G, accent.B));
        RootBorder.BorderBrush = ChakaColors.Brush(Color.FromArgb(0x40, accent.R, accent.G, accent.B));
        IconEl.Glyph = glyph;
        IconEl.Foreground = ChakaColors.Brush(accent);
    }

    private void SetAction(string? title, Action action)
    {
        if (string.IsNullOrEmpty(title)) return;
        ActionBtn.Content = title;
        ActionBtn.Visibility = Visibility.Visible;
        _onAction = action;
    }

    private static string FormatUpdateMessage(AppStore store, UpdateInfo update, bool required)
    {
        var l10n = store.L10n;
        return store.UpdatePhase.Stage switch
        {
            AppUpdateStage.Downloading => l10n.Format(L10nKey.DownloadingUpdate, $"{(int)Math.Round(store.UpdatePhase.Progress * 100)}%"),
            AppUpdateStage.Verifying => l10n.Text(L10nKey.VerifyingUpdate),
            AppUpdateStage.Installing => l10n.Text(L10nKey.InstallingUpdate),
            AppUpdateStage.ReadyToRestart => l10n.Format(L10nKey.UpdateReadyToRestart, $"v{store.UpdatePhase.Version}"),
            _ => required
                ? l10n.Format(L10nKey.UpdateRequiredTitle, !string.IsNullOrEmpty(update.DisplayMinVersion) ? update.DisplayMinVersion : update.DisplayLatestVersion)
                : l10n.Format(L10nKey.UpdateAvailableTitle, update.DisplayLatestVersion),
        };
    }

    private static string? GetUpdateActionTitle(AppStore store, UpdateInfo update)
    {
        var l10n = store.L10n;
        return store.UpdatePhase.Stage switch
        {
            AppUpdateStage.ReadyToRestart => l10n.Text(L10nKey.RestartToUpdate),
            AppUpdateStage.Downloading or AppUpdateStage.Verifying or AppUpdateStage.Installing => null,
            _ => store.CanSelfUpdateCurrentOffer
                ? l10n.Text(L10nKey.UpdateNow)
                : (update.ActionUrl is not null ? l10n.Text(L10nKey.DownloadUpdate) : null),
        };
    }

    private void ActionBtn_Click(object sender, RoutedEventArgs e) => _onAction?.Invoke();
    private void DismissBtn_Click(object sender, RoutedEventArgs e) => _onDismiss?.Invoke();
}
