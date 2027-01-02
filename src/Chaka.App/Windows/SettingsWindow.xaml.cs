using Chaka.App.Services;
using Chaka.App.Theme;
using Chaka.CoreClient;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Chaka.App.Windows;

public sealed partial class SettingsWindow : Window
{
    private readonly AppStore _store;
    private readonly Action _onOpenAddTailnet;
    private readonly Action _onOpenSignIn;
    private readonly Action? _onOpenDebugConsole;
    private readonly List<DateTimeOffset> _versionTapTimes = [];
    private bool _suppressToggles;
    private bool _isDialogOpen;
    private bool _isClosed;

    public SettingsWindow(AppStore store, Action onOpenAddTailnet, Action onOpenSignIn, Action? onOpenDebugConsole = null)
    {
        _store = store;
        _onOpenAddTailnet = onOpenAddTailnet;
        _onOpenSignIn = onOpenSignIn;
        _onOpenDebugConsole = onOpenDebugConsole;

        InitializeComponent();
        WindowsPlatform.ConfigureObsidianWindow(this, 480, 500, canResize: true, canMaximize: false);
        SetTitleBar(TitleBarGrid);

        if (_onOpenDebugConsole is not null && Content is UIElement root)
        {
            var debugAccel = new Microsoft.UI.Xaml.Input.KeyboardAccelerator
            {
                Key = global::Windows.System.VirtualKey.D,
                Modifiers = global::Windows.System.VirtualKeyModifiers.Control | global::Windows.System.VirtualKeyModifiers.Shift,
            };
            debugAccel.Invoked += (_, e) =>
            {
                e.Handled = true;
                _onOpenDebugConsole();
            };
            root.KeyboardAccelerators.Add(debugAccel);
        }

        _store.StateChanged += RefreshUI;
        Closed += (_, _) =>
        {
            _isClosed = true;
            _store.StateChanged -= RefreshUI;
        };
        RefreshUI();
    }

    public void RefreshUI()
    {
        var l10n = _store.L10n;
        Title = l10n.Text(L10nKey.Settings);
        HeaderTitle.Text = l10n.Text(L10nKey.Settings);

        var tab = _store.SelectedSettingsTab;
        StyleTab(TabGeneralBtn, l10n.Text(L10nKey.SettingsTabGeneral), tab == SettingsTabId.General);
        StyleTab(TabNetworkBtn, l10n.Text(L10nKey.SettingsTabNetwork), tab == SettingsTabId.Network);
        StyleTab(TabUpdatesBtn, l10n.Text(L10nKey.SettingsTabUpdates), tab == SettingsTabId.Updates);
        StyleTab(TabAccountBtn, l10n.Text(L10nKey.SettingsTabAccount), tab == SettingsTabId.Account);

        GeneralPanel.Visibility = tab == SettingsTabId.General ? Visibility.Visible : Visibility.Collapsed;
        NetworkPanel.Visibility = tab == SettingsTabId.Network ? Visibility.Visible : Visibility.Collapsed;
        UpdatesPanel.Visibility = tab == SettingsTabId.Updates ? Visibility.Visible : Visibility.Collapsed;
        AccountPanel.Visibility = tab == SettingsTabId.Account ? Visibility.Visible : Visibility.Collapsed;

        _suppressToggles = true;
        try
        {
            RenderGeneral(l10n);
            RenderNetwork(l10n);
            RenderUpdates(l10n);
            RenderAccount(l10n);
        }
        finally
        {
            _suppressToggles = false;
        }
    }

    private void RenderGeneral(L10n l10n)
    {
        AppearanceHeader.Text = l10n.Text(L10nKey.AppearanceSection);
        LanguageLabel.Text = l10n.Text(L10nKey.Language);
        LangPickerText.Text = _store.Language.NativeLabel(_store.Locale);

        StartupHeader.Text = l10n.Text(L10nKey.StartupSection);
        LaunchAtLoginTitle.Text = l10n.Text(L10nKey.LaunchAtLogin);
        LaunchAtLoginSub.Text = l10n.Text(L10nKey.LaunchAtLoginSubtitle);
        LaunchAtLoginToggle.IsOn = _store.LaunchAtLogin;

        SilentLaunchTitle.Text = l10n.Text(L10nKey.SilentLaunch);
        SilentLaunchSub.Text = l10n.Text(L10nKey.SilentLaunchSubtitle);
        SilentLaunchToggle.IsOn = _store.SilentLaunch;

        if (!string.IsNullOrEmpty(_store.LaunchAtLoginError))
        {
            LaunchErrorText.Text = _store.LaunchAtLoginError;
            LaunchErrorText.Visibility = Visibility.Visible;
        }
        else
        {
            LaunchErrorText.Visibility = Visibility.Collapsed;
        }
    }

    private void RenderNetwork(L10n l10n)
    {
        var helper = _store.HelperInfo;
        bool installed = helper?.Installed ?? (_store.State?.IsTunPrivileged ?? false);
        bool needsUpgrade = helper?.NeedsUpgrade ?? false;

        TunTitle.Text = l10n.Text(L10nKey.AllAppRouting);
        var (pillText, pillColor, subText) = helper?.Status switch
        {
            ProtocolV1.HelperReady => (l10n.Text(L10nKey.Active), ChakaColors.Positive,
                !string.IsNullOrEmpty(helper.MihomoVersion) ? l10n.Format(L10nKey.HelperCoreLabel, helper.MihomoVersion) : l10n.Text(L10nKey.TunModeActiveA11y)),
            ProtocolV1.HelperOutdated => (l10n.Text(L10nKey.HelperUpdateAvailable), ChakaColors.Warning, l10n.Text(L10nKey.HelperOutdatedBanner)),
            ProtocolV1.HelperLegacy => (l10n.Text(L10nKey.HelperUpgradeNeeded), ChakaColors.Danger, l10n.Text(L10nKey.HelperLegacyBanner)),
            ProtocolV1.HelperIncompatible => (l10n.Text(L10nKey.HelperUpgradeNeeded), ChakaColors.Danger, l10n.Text(L10nKey.HelperIncompatibleBanner)),
            _ => (l10n.Text(L10nKey.SystemProxy), ChakaColors.Faint, l10n.Text(L10nKey.NeedsAdminApproval)),
        };
        SetPill(TunPill, TunPillText, pillText, pillColor);
        TunSubtitle.Text = subText;

        TunUpdateBtn.Content = l10n.Text(L10nKey.UpdateService);
        TunEnableBtn.Content = l10n.Text(L10nKey.Enable);
        TunRemoveBtn.Content = l10n.Text(L10nKey.RemoveEllipsis);
        TunUpdateBtn.Visibility = needsUpgrade ? Visibility.Visible : Visibility.Collapsed;
        TunEnableBtn.Visibility = !installed && !needsUpgrade ? Visibility.Visible : Visibility.Collapsed;
        TunRemoveBtn.Visibility = installed || needsUpgrade ? Visibility.Visible : Visibility.Collapsed;
        TunUpdateBtn.IsEnabled = !_store.IsBusy && !_store.IsUpgradingHelper;
        TunEnableBtn.IsEnabled = !_store.IsBusy;
        TunRemoveBtn.IsEnabled = !_store.IsBusy;

        DiagTitle.Text = l10n.Text(L10nKey.ConnectionCheck);
        DiagCheckBtn.Content = l10n.Text(L10nKey.Check);
        DiagCheckBtn.IsEnabled = _store.IsBound && !_store.IsBusy;

        if (_store.LastDiag is DiagResult d)
        {
            DiagResultBox.Visibility = Visibility.Visible;
            if (d.Ok)
            {
                DiagStatusText.Text = $"{(d.IsExitIp ? l10n.Text(L10nKey.Protected) : l10n.Text(L10nKey.Direct))}  {d.RttMs} ms";
                DiagStatusText.Foreground = ChakaColors.Brush(d.IsExitIp ? ChakaColors.Positive : ChakaColors.Warning);
                DiagIpText.Text = d.ClientIp ?? l10n.Text(L10nKey.Unknown);
                DiagCopyBtn.Visibility = !string.IsNullOrEmpty(d.ClientIp) ? Visibility.Visible : Visibility.Collapsed;
            }
            else
            {
                DiagStatusText.Text = l10n.Text(L10nKey.CheckFailed);
                DiagStatusText.Foreground = ChakaColors.Brush(ChakaColors.Danger);
                DiagIpText.Text = d.ErrorMessage ?? "";
                DiagCopyBtn.Visibility = Visibility.Collapsed;
            }
        }
        else
        {
            DiagResultBox.Visibility = Visibility.Collapsed;
        }

        ManageTailnetsTitle.Text = l10n.Text(L10nKey.ManageTailnets);
        NetAddTailnetBtn.Content = $"+ {l10n.Text(L10nKey.Add)}";
        NetTailnetsList.Children.Clear();
        var profiles = _store.State?.Tailnets ?? [];
        if (profiles.Count == 0)
        {
            NetTailnetsList.Children.Add(new TextBlock
            {
                Text = l10n.Text(L10nKey.TailnetEmptySettings),
                FontSize = 11,
                Foreground = ChakaColors.Brush(ChakaColors.Faint),
            });
        }
        else
        {
            foreach (var ts in profiles)
                NetTailnetsList.Children.Add(BuildTailnetRow(l10n, ts));
        }
    }

    private Border BuildTailnetRow(L10n l10n, TailnetProfile ts)
    {
        bool pending = ts.Status is "starting" or "needs_auth";
        var grid = new Grid { ColumnSpacing = 8 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var dot = new Microsoft.UI.Xaml.Shapes.Ellipse
        {
            Width = 6,
            Height = 6,
            VerticalAlignment = VerticalAlignment.Center,
            Fill = ChakaColors.Brush(ts.Active ? ChakaColors.Glacier : (pending ? ChakaColors.Warning : ChakaColors.Faint)),
        };
        Grid.SetColumn(dot, 0);
        grid.Children.Add(dot);

        var info = new StackPanel { Spacing = 1 };
        info.Children.Add(new TextBlock { Text = ts.Name, FontSize = 12, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = ChakaColors.Brush(ChakaColors.Porcelain) });
        if (ts.Ips?.Count > 0)
            info.Children.Add(new TextBlock { Text = ts.Ips[0], FontSize = 10.5, Foreground = ChakaColors.Brush(ChakaColors.Faint), IsTextSelectionEnabled = true });
        Grid.SetColumn(info, 1);
        grid.Children.Add(info);

        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        if (ts.Status == "needs_auth" && !string.IsNullOrEmpty(ts.AuthUrl))
        {
            var auth = new Button { Content = l10n.Text(L10nKey.AuthorizeInBrowser), Style = (Style)Application.Current.Resources["ChakaTextButton"] };
            auth.Click += (_, _) => WindowsPlatform.OpenExternalHttps(ts.AuthUrl);
            actions.Children.Add(auth);
        }
        if (pending)
        {
            var cancel = new Button { Content = l10n.Text(L10nKey.Cancel), Style = (Style)Application.Current.Resources["ChakaDestructiveTextButton"] };
            cancel.Click += (_, _) => _ = _store.CancelTailnetLoginAsync(ts.Id);
            actions.Children.Add(cancel);
        }
        else if (ts.Driver == ProtocolV1.DriverEmbedded)
        {
            var rem = new Button { Content = l10n.Text(L10nKey.Remove), Style = (Style)Application.Current.Resources["ChakaDestructiveTextButton"] };
            rem.Click += async (_, _) =>
            {
                if (await ConfirmAsync(l10n.Format(L10nKey.RemoveTailnetConfirmTitle, ts.Name), l10n.Text(L10nKey.RemoveTailnetConfirmBody), l10n.Text(L10nKey.Remove), l10n.Text(L10nKey.Cancel)))
                    await _store.RemoveTailnetAsync(ts.Id);
            };
            actions.Children.Add(rem);
        }
        Grid.SetColumn(actions, 2);
        grid.Children.Add(actions);

        return new Border
        {
            CornerRadius = new CornerRadius(8),
            Background = ChakaColors.Brush(ChakaColors.Canvas),
            BorderBrush = ChakaColors.Brush(ChakaColors.Hairline),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(10, 7, 10, 7),
            Child = grid,
        };
    }

    private void RenderUpdates(L10n l10n)
    {
        var info = _store.UpdateInfo;
        UpdVersionText.Text = $"Chaka v{_store.AppVersion}";
        var (badge, color) = info?.Status switch
        {
            ProtocolV1.UpdateUpToDate => (l10n.Text(L10nKey.UpToDate), ChakaColors.Positive),
            ProtocolV1.UpdateAvailable => (l10n.Format(L10nKey.UpdateAvailableBadge, info.DisplayLatestVersion), ChakaColors.CobaltBright),
            ProtocolV1.UpdateRequired => (l10n.Format(L10nKey.UpdateRequiredBadge, !string.IsNullOrEmpty(info.DisplayMinVersion) ? info.DisplayMinVersion : info.DisplayLatestVersion), ChakaColors.Danger),
            ProtocolV1.UpdateError => (l10n.Text(L10nKey.CheckFailed), ChakaColors.Danger),
            _ => (l10n.Text(L10nKey.UpdateNotConfigured), ChakaColors.Faint),
        };
        SetPill(UpdPill, UpdPillText, badge, color);

        CheckUpdatesBtn.Content = _store.IsCheckingUpdate ? l10n.Text(L10nKey.Checking) : l10n.Text(L10nKey.CheckForUpdates);
        CheckUpdatesBtn.IsEnabled = !_store.IsCheckingUpdate && !_store.UpdatePhase.IsTransferring;

        bool hasUpdate = info?.Status is ProtocolV1.UpdateAvailable or ProtocolV1.UpdateRequired;
        UpdDetailsPanel.Visibility = hasUpdate ? Visibility.Visible : Visibility.Collapsed;
        if (hasUpdate && info is not null)
        {
            UpdNotesText.Text = info.ReleaseNotes?.Trim() ?? "";
            UpdNotesText.Visibility = string.IsNullOrWhiteSpace(info.ReleaseNotes) ? Visibility.Collapsed : Visibility.Visible;

            var phase = _store.UpdatePhase;
            UpdProgressBar.Visibility = phase.Stage == AppUpdateStage.Downloading ? Visibility.Visible : Visibility.Collapsed;
            UpdProgressBar.Value = phase.Progress;

            UpdPhaseText.Visibility = phase.Stage == AppUpdateStage.Idle ? Visibility.Collapsed : Visibility.Visible;
            UpdPhaseText.Text = phase.Stage switch
            {
                AppUpdateStage.Downloading => l10n.Format(L10nKey.DownloadingUpdate, $"{(int)Math.Round(phase.Progress * 100)}%"),
                AppUpdateStage.Verifying => l10n.Text(L10nKey.VerifyingUpdate),
                AppUpdateStage.Installing => l10n.Text(L10nKey.InstallingUpdate),
                AppUpdateStage.ReadyToRestart => l10n.Format(L10nKey.UpdateReadyToRestart, $"v{phase.Version}"),
                AppUpdateStage.Failed => phase.Error ?? "",
                _ => "",
            };
            UpdPhaseText.Foreground = ChakaColors.Brush(phase.Stage == AppUpdateStage.ReadyToRestart
                ? ChakaColors.Positive
                : (phase.Stage == AppUpdateStage.Failed ? ChakaColors.Danger : ChakaColors.Muted));

            UpdActionBtn.Visibility = phase.IsTransferring ? Visibility.Collapsed : Visibility.Visible;
            UpdActionBtn.Content = phase.Stage == AppUpdateStage.ReadyToRestart
                ? l10n.Text(L10nKey.RestartToUpdate)
                : (_store.CanSelfUpdateCurrentOffer ? l10n.Text(L10nKey.UpdateNow) : l10n.Text(L10nKey.DownloadUpdate));

            bool showNotes = !string.IsNullOrEmpty(info.NotesUrl) && info.NotesUrl != info.ActionUrl?.ToString();
            UpdReleaseNotesBtn.Visibility = showNotes ? Visibility.Visible : Visibility.Collapsed;
            UpdReleaseNotesBtn.Content = l10n.Text(L10nKey.ReleaseNotes);
        }

        AutoCheckTitle.Text = l10n.Text(L10nKey.AutoCheckUpdates);
        AutoCheckToggle.IsOn = info?.AutoCheck ?? true;
        AutoInstallTitle.Text = l10n.Text(L10nKey.AutoInstallUpdates);
        AutoInstallSub.Text = l10n.Text(L10nKey.AutoInstallUpdatesSubtitle);
        AutoInstallToggle.IsOn = _store.AutoInstallUpdates;

        var err = _store.UpdateError ?? (info?.Status == ProtocolV1.UpdateError ? info.Error : null);
        UpdErrorText.Visibility = !string.IsNullOrEmpty(err) ? Visibility.Visible : Visibility.Collapsed;
        UpdErrorText.Text = err ?? "";
    }

    private void RenderAccount(L10n l10n)
    {
        if (_store.IsBound && _store.State?.Account is AccountInfo acct)
        {
            AcctNameText.Text = acct.DisplayName;
            AcctSubText.Text = acct.ServiceHost ?? "";
            AcctExpText.Visibility = !string.IsNullOrEmpty(acct.ExpiresAt) ? Visibility.Visible : Visibility.Collapsed;
            AcctExpText.Text = l10n.Format(L10nKey.ExpiresPrefix, acct.ExpiresAt ?? "");
            AcctActionBtn.Content = l10n.Text(L10nKey.SignOutEllipsis);
            AcctActionBtn.Style = (Style)Application.Current.Resources["ChakaDestructiveTextButton"];
        }
        else
        {
            AcctNameText.Text = l10n.Text(L10nKey.SignedOut);
            AcctSubText.Text = l10n.Text(L10nKey.SignedOutSettingsPrompt);
            AcctExpText.Visibility = Visibility.Collapsed;
            AcctActionBtn.Content = l10n.Text(L10nKey.OpenSignIn);
            AcctActionBtn.Style = (Style)Application.Current.Resources["ChakaPrimaryButton"];
        }

        DetailsTitle.Text = l10n.Text(L10nKey.Details);
        CopyInfoBtn.Content = l10n.Text(L10nKey.CopyInfo);
        DetailsRowsPanel.Children.Clear();
        AddDetailRow(l10n.Text(L10nKey.Service), _store.State?.Account.ServiceHost ?? "Chaka");
        AddDetailRow(l10n.Text(L10nKey.AutoSync), _store.AutoSyncIntervalLabel);
        AddDetailRow(l10n.Text(L10nKey.AppVersionLabel), $"v{_store.AppVersion}");
        if (_store.VersionInfo is VersionInfo v)
        {
            AddDetailRow(l10n.Text(L10nKey.Core), v.CoreVersion);
            AddDetailRow(l10n.Text(L10nKey.Mode), v.KernelMode);
            AddDetailRow(l10n.Text(L10nKey.ProtocolLabel), $"v{v.ProtocolVersion}");
        }
    }

    private void AddDetailRow(string label, string value)
    {
        var grid = new Grid { ColumnSpacing = 12 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var left = new TextBlock { Text = label, FontSize = 11.5, Foreground = ChakaColors.Brush(ChakaColors.Faint) };
        var right = new TextBlock
        {
            Text = value,
            FontSize = 11.5,
            Foreground = ChakaColors.Brush(ChakaColors.Muted),
            HorizontalAlignment = HorizontalAlignment.Right,
            TextAlignment = TextAlignment.Right,
            IsTextSelectionEnabled = true,
        };
        Grid.SetColumn(left, 0);
        Grid.SetColumn(right, 1);
        grid.Children.Add(left);
        grid.Children.Add(right);
        DetailsRowsPanel.Children.Add(grid);
    }

    private static void StyleTab(Button btn, string text, bool active)
    {
        btn.Content = text;
        btn.FontSize = 11.5;
        btn.FontWeight = active ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Medium;
        btn.Foreground = ChakaColors.Brush(active ? ChakaColors.Porcelain : ChakaColors.Muted);
        btn.Background = ChakaColors.Brush(active ? ChakaColors.SurfaceHover : global::Windows.UI.Color.FromArgb(0, 0, 0, 0));
        btn.BorderBrush = ChakaColors.Brush(active ? ChakaColors.HairlineStrong : global::Windows.UI.Color.FromArgb(0, 0, 0, 0));
    }

    private static void SetPill(Border pill, TextBlock text, string label, global::Windows.UI.Color color)
    {
        pill.Background = ChakaColors.Brush(global::Windows.UI.Color.FromArgb(0x22, color.R, color.G, color.B));
        text.Text = label;
        text.Foreground = ChakaColors.Brush(color);
    }

    private async Task<bool> ConfirmAsync(string title, string body, string primary, string cancel)
    {
        if (_isDialogOpen || _isClosed) return false;
        _isDialogOpen = true;
        try
        {
            var dlg = new ContentDialog
            {
                Title = title,
                Content = body,
                PrimaryButtonText = primary,
                CloseButtonText = cancel,
                DefaultButton = ContentDialogButton.Close,
                XamlRoot = Content.XamlRoot,
                RequestedTheme = ElementTheme.Dark,
            };
            return await dlg.ShowAsync() == ContentDialogResult.Primary;
        }
        finally
        {
            _isDialogOpen = false;
        }
    }

    private void TabGeneral_Click(object sender, RoutedEventArgs e) { _store.SelectedSettingsTab = SettingsTabId.General; RefreshUI(); }
    private void TabNetwork_Click(object sender, RoutedEventArgs e) { _store.SelectedSettingsTab = SettingsTabId.Network; RefreshUI(); }
    private void TabUpdates_Click(object sender, RoutedEventArgs e) { _store.SelectedSettingsTab = SettingsTabId.Updates; RefreshUI(); }
    private void TabAccount_Click(object sender, RoutedEventArgs e) { _store.SelectedSettingsTab = SettingsTabId.Account; RefreshUI(); }

    private void LangPickerBtn_Click(object sender, RoutedEventArgs e)
    {
        var flyout = new MenuFlyout();
        foreach (var lang in Enum.GetValues<AppLanguage>())
        {
            var item = new ToggleMenuFlyoutItem { Text = lang.NativeLabel(_store.Locale), IsChecked = _store.Language == lang };
            item.Click += (_, _) => _store.Language = lang;
            flyout.Items.Add(item);
        }
        flyout.ShowAt(LangPickerBtn);
    }

    private void LaunchAtLoginToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_suppressToggles) return;
        _store.SetLaunchAtLogin(LaunchAtLoginToggle.IsOn);
    }

    private void SilentLaunchToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_suppressToggles) return;
        _store.SilentLaunch = SilentLaunchToggle.IsOn;
    }

    private void TunActionBtn_Click(object sender, RoutedEventArgs e) => _ = _store.InstallOrUpgradeTunServiceAsync();

    private async void TunRemoveBtn_Click(object sender, RoutedEventArgs e)
    {
        var l10n = _store.L10n;
        if (await ConfirmAsync(l10n.Text(L10nKey.RemoveTunConfirmTitle), l10n.Text(L10nKey.RemoveTunConfirmBody), l10n.Text(L10nKey.Remove), l10n.Text(L10nKey.Cancel)))
            await _store.UninstallTunServiceAsync();
    }

    private void DiagCheckBtn_Click(object sender, RoutedEventArgs e) => _ = _store.RunDiagAsync();
    private void DiagCopyBtn_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrEmpty(_store.LastDiag?.ClientIp))
            WindowsPlatform.CopyToClipboard(_store.LastDiag.ClientIp);
    }
    private void NetAddTailnetBtn_Click(object sender, RoutedEventArgs e) => _onOpenAddTailnet();
    private void CheckUpdatesBtn_Click(object sender, RoutedEventArgs e) => _ = _store.CheckForUpdatesAsync(force: true);
    private void UpdActionBtn_Click(object sender, RoutedEventArgs e) => _store.InstallOrApplyAppUpdate();
    private void UpdReleaseNotesBtn_Click(object sender, RoutedEventArgs e) => WindowsPlatform.OpenExternalHttps(_store.UpdateInfo?.NotesUrl);

    private void AutoCheckToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_suppressToggles) return;
        _ = _store.SetAutoCheckUpdatesAsync(AutoCheckToggle.IsOn);
    }

    private void AutoInstallToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_suppressToggles) return;
        _store.AutoInstallUpdates = AutoInstallToggle.IsOn;
    }

    private async void AcctActionBtn_Click(object sender, RoutedEventArgs e)
    {
        var l10n = _store.L10n;
        if (_store.IsBound && _store.State?.Account is AccountInfo acct)
        {
            if (await ConfirmAsync(l10n.Format(L10nKey.SignOutConfirmTitle, acct.DisplayName), l10n.Text(L10nKey.SignOutConfirmBody), l10n.Text(L10nKey.SignOut), l10n.Text(L10nKey.Cancel)))
                await _store.UnbindAccountAsync();
        }
        else
        {
            _onOpenSignIn();
            Close();
        }
    }

    private async void CopyInfoBtn_Click(object sender, RoutedEventArgs e)
    {
        var lines = new List<string>
        {
            $"App: v{_store.AppVersion}",
            $"Service: {_store.State?.Account.ServiceHost ?? "none"}",
            $"Auto-sync: {_store.AutoSyncIntervalLabel}",
        };
        if (_store.VersionInfo is VersionInfo v)
        {
            lines.Add($"Core: {v.CoreVersion}");
            lines.Add($"Mode: {v.KernelMode}");
            lines.Add($"Protocol: v{v.ProtocolVersion}");
        }
        WindowsPlatform.CopyToClipboard(string.Join(Environment.NewLine, lines));
        CopyInfoBtn.Content = _store.L10n.Text(L10nKey.Copied);
        await Task.Delay(1800);
        if (!_isClosed)
            CopyInfoBtn.Content = _store.L10n.Text(L10nKey.CopyInfo);
    }

    private void UpdVersionText_Tapped(object sender, Microsoft.UI.Xaml.Input.TappedRoutedEventArgs e)
    {
        if (_onOpenDebugConsole is null) return;
        var now = DateTimeOffset.UtcNow;
        _versionTapTimes.RemoveAll(t => (now - t).TotalSeconds > 3);
        _versionTapTimes.Add(now);
        if (_versionTapTimes.Count >= 5)
        {
            _versionTapTimes.Clear();
            _onOpenDebugConsole();
        }
    }
}
