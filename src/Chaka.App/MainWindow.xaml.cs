using Chaka.App.Services;
using Chaka.App.Theme;
using Chaka.CoreClient;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;

namespace Chaka.App;

public sealed partial class MainWindow : Window
{
    private readonly AppStore _store;
    private readonly Action<SettingsTabId?> _onOpenSettings;
    private readonly Action _onOpenAddTailnet;
    private readonly Func<bool> _onAllowClose;
    private readonly Action? _onOpenDebugConsole;
    private readonly AppWindow _appWindow;

    public MainWindow(
        AppStore store,
        Action<SettingsTabId?> onOpenSettings,
        Action onOpenAddTailnet,
        Func<bool> onAllowClose,
        Action? onOpenDebugConsole = null)
    {
        _store = store;
        _onOpenSettings = onOpenSettings;
        _onOpenAddTailnet = onOpenAddTailnet;
        _onAllowClose = onAllowClose;
        _onOpenDebugConsole = onOpenDebugConsole;

        InitializeComponent();
        _appWindow = WindowsPlatform.ConfigureObsidianWindow(this, 396, 640, canResize: true, canMaximize: false);
        SetTitleBar(TitleBarDragRegion);
        RegisterKeyboardAccelerators();

        _appWindow.Closing += (_, e) =>
        {
            if (!_onAllowClose())
            {
                e.Cancel = true;
                _appWindow.Hide();
            }
        };

        _store.StateChanged += Render;
        Closed += (_, _) => _store.StateChanged -= Render;
        QuotaBarContainer.SizeChanged += (_, _) => UpdateQuotaBarWidth();
        Render();
    }

    public void ShowAndFocus() => WindowsPlatform.BringWindowToFront(this, _appWindow);

    public void HideWindow() => _appWindow.Hide();

    private void RegisterKeyboardAccelerators()
    {
        AddAccelerator(VirtualKey.Number1, () =>
        {
            if (_store.IsBound && !_store.IsBusy) _ = _store.SetModeAsync(ProtocolV1.ModeRule);
        });
        AddAccelerator(VirtualKey.Number2, () =>
        {
            if (_store.IsBound && !_store.IsBusy) _ = _store.SetModeAsync(ProtocolV1.ModeGlobal);
        });
        AddAccelerator(VirtualKey.R, () =>
        {
            if (_store.IsBound && !_store.IsBusy) _ = _store.RefreshAccountAsync();
        });
        AddAccelerator((VirtualKey)188, () => _onOpenSettings(null)); // Ctrl+,
        if (_onOpenDebugConsole is not null)
        {
            var debugAccel = new KeyboardAccelerator
            {
                Key = VirtualKey.D,
                Modifiers = VirtualKeyModifiers.Control | VirtualKeyModifiers.Shift,
            };
            debugAccel.Invoked += (_, e) =>
            {
                e.Handled = true;
                _onOpenDebugConsole();
            };
            RootGrid.KeyboardAccelerators.Add(debugAccel);
        }
    }

    private void AddAccelerator(VirtualKey key, Action handler)
    {
        var accel = new KeyboardAccelerator { Key = key, Modifiers = VirtualKeyModifiers.Control };
        accel.Invoked += (_, e) =>
        {
            e.Handled = true;
            handler();
        };
        RootGrid.KeyboardAccelerators.Add(accel);
    }

    private void Render()
    {
        var l10n = _store.L10n;
        TopEmblem.SetTrayState(_store.TrayState);
        UpdateDot.Visibility = _store.HasUpdateAttention ? Visibility.Visible : Visibility.Collapsed;
        UpdateDot.Fill = ChakaColors.Brush(_store.UpdateInfo?.Status == ProtocolV1.UpdateRequired ? ChakaColors.Danger : ChakaColors.CobaltBright);

        ToolTipService.SetToolTip(LangBtn, l10n.Text(L10nKey.Language));
        ToolTipService.SetToolTip(SettingsBtn, l10n.Text(L10nKey.Settings));

        LoadingPanel.Visibility = Visibility.Collapsed;
        ErrorPanel.Visibility = Visibility.Collapsed;
        SignInPanel.Visibility = Visibility.Collapsed;
        DashboardPanel.Visibility = Visibility.Collapsed;

        if (_store.Phase == BootstrapPhase.Loading && _store.State is null)
        {
            LoadingText.Text = l10n.Text(L10nKey.StartingChaka);
            LoadingPanel.Visibility = Visibility.Visible;
            return;
        }
        if (_store.Phase == BootstrapPhase.Failed && _store.State is null)
        {
            ErrorTitleText.Text = l10n.Text(L10nKey.CouldNotReachService);
            ErrorDetailText.Text = _store.BootstrapError ?? "";
            RetryBootBtn.Content = l10n.Text(L10nKey.Retry);
            ErrorPanel.Visibility = Visibility.Visible;
            return;
        }
        if (!_store.IsBound)
        {
            RenderSignIn(l10n);
            SignInPanel.Visibility = Visibility.Visible;
            return;
        }
        RenderDashboard(l10n);
        DashboardPanel.Visibility = Visibility.Visible;
    }

    private void RenderSignIn(L10n l10n)
    {
        SignInBanner.UpdateFrom(_store);
        SignInSubtitleText.Text = l10n.Text(L10nKey.SignInSubtitle);
        SignInFieldLabelText.Text = l10n.Text(L10nKey.SignInFieldLabel);
        SignInInput.PlaceholderText = l10n.Text(L10nKey.SignInPlaceholder);
        PasteBtn.Content = l10n.Text(L10nKey.Paste);
        SignInSubmitBtn.Content = l10n.Text(L10nKey.ContinueAction);
        SignInSubmitBtn.IsEnabled = !_store.IsBusy && !string.IsNullOrWhiteSpace(SignInInput.Text);
        SignInHintText.Text = l10n.Text(L10nKey.SignInInviteHint);

        if (!string.IsNullOrEmpty(_store.ErrorMessage))
        {
            SignInErrorText.Text = _store.ErrorMessage;
            SignInErrorText.Visibility = Visibility.Visible;
        }
        else
        {
            SignInErrorText.Visibility = Visibility.Collapsed;
        }
    }

    private void RenderDashboard(L10n l10n)
    {
        var state = _store.State!;
        bool busy = _store.IsBusy || _store.IsBootstrapping;

        // Hero Deck
        HeroEmblem.Visibility = busy ? Visibility.Collapsed : Visibility.Visible;
        HeroEmblem.SetTrayState(_store.TrayState);
        HeroSpinner.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        HeroSpinner.IsActive = busy;
        var heroCountry = _store.ActiveLineCountryCode;
        HeroFlagBadge.SetCountryCode(heroCountry);
        HeroFlagBadge.Visibility = !string.IsNullOrEmpty(heroCountry) ? Visibility.Visible : Visibility.Collapsed;
        HeroTitle.Text = _store.StatusTitle;
        HeroSubtitle.Text = _store.StatusSubtitle;

        var activeTs = state.ActiveTailnet?.Name;
        if (_store.IsConnected && !string.IsNullOrEmpty(activeTs))
        {
            HeroTailnetText.Text = activeTs;
            HeroTailnetBadge.Visibility = Visibility.Visible;
        }
        else
        {
            HeroTailnetBadge.Visibility = Visibility.Collapsed;
        }

        if (_store.IsConnected && _store.ActiveLineDelay is int hd && hd != 0)
        {
            HeroDelay.Text = hd < 0 ? l10n.Text(L10nKey.Timeout) : $"{hd} ms";
            HeroDelay.Foreground = ChakaColors.LatencyBrush(hd);
            HeroDelay.Visibility = Visibility.Visible;
        }
        else
        {
            HeroDelay.Visibility = Visibility.Collapsed;
        }

        HeroToggleBtn.Content = _store.IsConnected ? l10n.Text(L10nKey.Disconnect) : l10n.Text(L10nKey.Connect);
        HeroToggleBtn.Style = (Style)Application.Current.Resources[_store.IsConnected ? "ChakaSecondaryButton" : "ChakaPrimaryButton"];
        HeroToggleBtn.IsEnabled = !busy;

        // Priority Banner
        bool hasBanner = DashboardBanner.UpdateFrom(_store);
        DashboardBanner.Margin = new Thickness(16, hasBanner ? 8 : 0, 16, 0);

        // Usage & 14-day telemetry
        var q = state.Account.SafeQuota;
        QuotaUsedText.Text = q.UsedLabel;
        QuotaUsedText.Foreground = ChakaColors.Brush(q.IsOverQuota ? ChakaColors.Danger : ChakaColors.Porcelain);
        QuotaTotalText.Text = $"/ {(q.IsUnlimited ? l10n.Text(L10nKey.Unlimited) : q.TotalLabel)}";
        QuotaPctText.Text = q.IsUnlimited ? "" : q.PercentLabel;
        QuotaPctText.Foreground = ChakaColors.Brush(q.IsOverQuota ? ChakaColors.Danger : ChakaColors.Faint);
        QuotaBarContainer.Visibility = q.IsUnlimited ? Visibility.Collapsed : Visibility.Visible;
        QuotaBarFill.Background = ChakaColors.Brush(q.IsOverQuota ? ChakaColors.Danger : (q.Fraction >= 0.85 ? ChakaColors.Warning : ChakaColors.Cobalt));
        UpdateQuotaBarWidth();
        RefreshQuotaBtn.IsEnabled = !_store.IsBusy;
        ToolTipService.SetToolTip(RefreshQuotaBtn, l10n.Text(L10nKey.RefreshUsage));
        ActivityStrip.Update(l10n, state.Account.DailyTraffic, state.Account.ExpiresAt, q.IsOverQuota);

        // Tailnet switcher strip
        TailnetLabel.Text = l10n.Text(L10nKey.Tailnet);
        RenderTailnetChips(l10n, state);

        // Lines list
        LinesLabel.Text = l10n.Text(L10nKey.Lines);
        PingText.Text = l10n.Text(L10nKey.Ping);
        PingSpinner.Visibility = _store.IsTestingDelays ? Visibility.Visible : Visibility.Collapsed;
        PingSpinner.IsActive = _store.IsTestingDelays;
        PingIcon.Visibility = _store.IsTestingDelays ? Visibility.Collapsed : Visibility.Visible;
        PingBtn.IsEnabled = _store.IsConnected && !_store.IsTestingDelays;
        ToolTipService.SetToolTip(PingBtn, l10n.Text(L10nKey.PingHelp));
        RenderNodeGroups(l10n, state);

        // Footer controls
        bool smartActive = state.Mode == ProtocolV1.ModeRule;
        SmartModeBtn.Content = l10n.Text(L10nKey.Smart);
        GlobalModeBtn.Content = l10n.Text(L10nKey.Global);
        StyleModeChip(SmartModeBtn, smartActive);
        StyleModeChip(GlobalModeBtn, !smartActive);
        SmartModeBtn.IsEnabled = !_store.IsBusy;
        GlobalModeBtn.IsEnabled = !_store.IsBusy;
        ToolTipService.SetToolTip(SmartModeBtn, l10n.Text(L10nKey.SmartModeHelp));
        ToolTipService.SetToolTip(GlobalModeBtn, l10n.Text(L10nKey.GlobalModeHelp));

        bool isTun = state.TunnelMode == ProtocolV1.TunnelTun;
        bool isPriv = state.IsTunPrivileged;
        TunnelIcon.Glyph = isTun ? "\uE83D" : (isPriv ? "\uE968" : "\uE72E");
        TunnelIcon.Foreground = ChakaColors.Brush(isTun ? ChakaColors.CobaltBright : ChakaColors.Muted);
        TunnelText.Text = isTun ? l10n.Text(L10nKey.Tun) : l10n.Text(L10nKey.SystemProxy);
        TunnelText.Foreground = ChakaColors.Brush(isTun ? ChakaColors.Porcelain : ChakaColors.Muted);
        TunnelModeBtn.BorderBrush = ChakaColors.Brush(isTun ? ChakaColors.Cobalt : ChakaColors.HairlineStrong);
        TunnelModeBtn.IsEnabled = !_store.IsBusy;
        ToolTipService.SetToolTip(TunnelModeBtn, isTun
            ? l10n.Text(L10nKey.TunSwitchToSystemHelp)
            : (isPriv ? l10n.Text(L10nKey.TunSwitchToTunHelp) : l10n.Text(L10nKey.TunEnableAdminHelp)));
    }

    private void UpdateQuotaBarWidth()
    {
        var q = _store.State?.Account.SafeQuota;
        if (q is null || q.IsUnlimited || QuotaBarContainer.ActualWidth <= 0)
        {
            QuotaBarFill.Width = 0;
            return;
        }
        QuotaBarFill.Width = q.UsedBytes == 0 ? 0 : Math.Max(3, QuotaBarContainer.ActualWidth * q.Fraction);
    }

    private void RenderTailnetChips(L10n l10n, StateSnapshot state)
    {
        TailnetChipsPanel.Children.Clear();
        if (state.Tailnets.Count == 0)
        {
            TailnetChipsPanel.Children.Add(new TextBlock
            {
                Text = l10n.Text(L10nKey.TailnetNoneConnected),
                FontSize = 11.5,
                Foreground = ChakaColors.Brush(ChakaColors.Faint),
                VerticalAlignment = VerticalAlignment.Center,
            });
            ManageTailnetBtn.Visibility = Visibility.Collapsed;
            return;
        }
        ManageTailnetBtn.Visibility = Visibility.Visible;

        TailnetChipsPanel.Children.Add(MakeChip(
            l10n.Text(L10nKey.Off),
            active: string.IsNullOrEmpty(state.ActiveTailnetId),
            isPending: false,
            onClick: () => _ = _store.SwitchTailnetAsync(null)));

        foreach (var ts in state.Tailnets)
        {
            bool pending = ts.Status is "starting" or "needs_auth";
            var chip = MakeChip(ts.Name, ts.Active || pending, pending, () =>
            {
                if (ts.Status == "needs_auth" && !string.IsNullOrEmpty(ts.AuthUrl))
                    WindowsPlatform.OpenExternalHttps(ts.AuthUrl);
                else if (ts.Status != "starting")
                    _ = _store.SwitchTailnetAsync(ts.Id);
            });

            var flyout = new MenuFlyout();
            if (ts.Status == "needs_auth" && !string.IsNullOrEmpty(ts.AuthUrl))
            {
                var authItem = new MenuFlyoutItem { Text = l10n.Text(L10nKey.AuthorizeInBrowser) };
                authItem.Click += (_, _) => WindowsPlatform.OpenExternalHttps(ts.AuthUrl);
                flyout.Items.Add(authItem);
            }
            if (ts.Ips?.Count > 0)
            {
                var ip = ts.Ips[0];
                var copyItem = new MenuFlyoutItem { Text = l10n.Format(L10nKey.CopyIPFormat, ip) };
                copyItem.Click += (_, _) => WindowsPlatform.CopyToClipboard(ip);
                flyout.Items.Add(copyItem);
            }
            if (pending)
            {
                var cancelItem = new MenuFlyoutItem { Text = l10n.Text(L10nKey.CancelSignIn) };
                cancelItem.Click += (_, _) => _ = _store.CancelTailnetLoginAsync(ts.Id);
                flyout.Items.Add(cancelItem);
            }
            else if (ts.Driver == ProtocolV1.DriverEmbedded)
            {
                var remItem = new MenuFlyoutItem { Text = l10n.Text(L10nKey.RemoveEllipsis) };
                remItem.Click += (_, _) => _onOpenSettings(SettingsTabId.Network);
                flyout.Items.Add(remItem);
            }
            if (flyout.Items.Count > 0) chip.ContextFlyout = flyout;
            TailnetChipsPanel.Children.Add(chip);
        }
    }

    private Button MakeChip(string label, bool active, bool isPending, Action onClick)
    {
        var accent = isPending ? ChakaColors.Warning : ChakaColors.Glacier;
        var soft = isPending
            ? global::Windows.UI.Color.FromArgb(0x24, ChakaColors.Warning.R, ChakaColors.Warning.G, ChakaColors.Warning.B)
            : ChakaColors.GlacierSoft;

        var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5 };
        if (active && label != _store.L10n.Text(L10nKey.Off))
        {
            content.Children.Add(new Microsoft.UI.Xaml.Shapes.Ellipse
            {
                Width = 5,
                Height = 5,
                Fill = ChakaColors.Brush(accent),
                VerticalAlignment = VerticalAlignment.Center,
            });
        }
        content.Children.Add(new TextBlock
        {
            Text = label,
            FontSize = 11.5,
            FontWeight = active ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal,
            Foreground = ChakaColors.Brush(active ? ChakaColors.Porcelain : ChakaColors.Muted),
        });

        var btn = new Button
        {
            Content = content,
            Height = 24,
            Padding = new Thickness(9, 0, 9, 0),
            CornerRadius = new CornerRadius(12),
            BorderThickness = new Thickness(1),
            Background = ChakaColors.Brush(active ? soft : ChakaColors.Surface),
            BorderBrush = ChakaColors.Brush(active ? global::Windows.UI.Color.FromArgb(0x55, accent.R, accent.G, accent.B) : ChakaColors.Hairline),
            IsEnabled = !_store.IsBusy,
        };
        btn.Click += (_, _) => onClick();
        return btn;
    }

    private void RenderNodeGroups(L10n l10n, StateSnapshot state)
    {
        GroupsPanel.Children.Clear();
        if (state.Groups.Count == 0)
        {
            GroupsPanel.Children.Add(new StackPanel
            {
                Padding = new Thickness(16, 20, 16, 20),
                Spacing = 4,
                HorizontalAlignment = HorizontalAlignment.Center,
                Children =
                {
                    new TextBlock { Text = l10n.Text(L10nKey.NoLinesAvailable), FontSize = 12.5, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = ChakaColors.Brush(ChakaColors.Muted), HorizontalAlignment = HorizontalAlignment.Center },
                    new TextBlock { Text = l10n.Text(L10nKey.RefreshToSyncLines), FontSize = 11, Foreground = ChakaColors.Brush(ChakaColors.Faint), HorizontalAlignment = HorizontalAlignment.Center },
                },
            });
            return;
        }

        foreach (var group in state.Groups)
        {
            var groupLabel = l10n.GroupLabel(group.Id, group.Label);
            var groupPanel = new StackPanel { Spacing = 1 };
            groupPanel.Children.Add(new TextBlock
            {
                Text = groupLabel,
                FontSize = 10.5,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                Foreground = ChakaColors.Brush(ChakaColors.Faint),
                Margin = new Thickness(16, 0, 16, 2),
            });

            foreach (var node in group.Nodes)
            {
                bool selected = state.SelectedNode == node.Name;
                int? delay = _store.Delays.TryGetValue(node.Name, out var cached) ? cached : node.DelayMs;
                int? displayDelay = (delay ?? 0) != 0 ? delay : null;
                var localizedTag = l10n.CompactTag(node.CompactTag);
                bool showTag = !string.IsNullOrEmpty(localizedTag)
                    && !group.Label.Contains(node.CompactTag ?? "", StringComparison.OrdinalIgnoreCase)
                    && !groupLabel.Contains(localizedTag, StringComparison.OrdinalIgnoreCase);

                groupPanel.Children.Add(MakeNodeRow(l10n, node, showTag ? localizedTag : null, displayDelay, selected));
            }
            GroupsPanel.Children.Add(groupPanel);
        }
    }

    private Button MakeNodeRow(L10n l10n, NodeItem node, string? tagLabel, int? delayMs, bool selected)
    {
        var inner = new Grid { ColumnSpacing = 8 };
        inner.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
        inner.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        inner.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        inner.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });

        var flagBadge = new Controls.CountryFlagBadge
        {
            Width = 18,
            Height = 12,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        flagBadge.SetCountryCode(node.CountryCode);
        Grid.SetColumn(flagBadge, 0);
        inner.Children.Add(flagBadge);

        var titleStack = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, VerticalAlignment = VerticalAlignment.Center };
        titleStack.Children.Add(new TextBlock
        {
            Text = node.DisplayTitle,
            FontSize = 12.5,
            FontWeight = selected ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Medium,
            Foreground = ChakaColors.Brush(ChakaColors.Porcelain),
            TextTrimming = TextTrimming.CharacterEllipsis,
        });
        if (node.IsEncrypted)
        {
            var shield = new FontIcon
            {
                Glyph = "\uE72E",
                FontSize = 10,
                Foreground = ChakaColors.Brush(ChakaColors.Faint),
                VerticalAlignment = VerticalAlignment.Center,
            };
            ToolTipService.SetToolTip(shield, l10n.Text(L10nKey.EnhancedEncryption));
            titleStack.Children.Add(shield);
        }
        else if (!string.IsNullOrEmpty(tagLabel))
        {
            titleStack.Children.Add(new TextBlock
            {
                Text = tagLabel,
                FontSize = 10.5,
                Foreground = ChakaColors.Brush(ChakaColors.Faint),
                VerticalAlignment = VerticalAlignment.Center,
            });
        }
        Grid.SetColumn(titleStack, 1);
        inner.Children.Add(titleStack);

        if (delayMs is int d)
        {
            var delayText = new TextBlock
            {
                Text = d < 0 ? l10n.Text(L10nKey.Timeout) : $"{d} ms",
                FontSize = 11,
                Foreground = ChakaColors.LatencyBrush(d),
                VerticalAlignment = VerticalAlignment.Center,
            };
            Grid.SetColumn(delayText, 2);
            inner.Children.Add(delayText);
        }

        if (selected)
        {
            var check = new FontIcon
            {
                Glyph = "\uE73E",
                FontSize = 11,
                Foreground = ChakaColors.Brush(ChakaColors.CobaltBright),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
            Grid.SetColumn(check, 3);
            inner.Children.Add(check);
        }

        // Wrap row with a 2.5px leading cobalt bar when selected (DESIGN-SYSTEM.md §4).
        var wrapper = new Grid();
        if (selected)
        {
            wrapper.Children.Add(new Border
            {
                Width = 2.5,
                Height = 16,
                CornerRadius = new CornerRadius(1.25),
                Background = ChakaColors.Brush(ChakaColors.Cobalt),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
            });
        }
        inner.Margin = new Thickness(8, 0, 8, 0);
        wrapper.Children.Add(inner);

        var rowBtn = new Button
        {
            Content = wrapper,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Height = 30,
            Margin = new Thickness(8, 0, 8, 0),
            Padding = new Thickness(0),
            CornerRadius = new CornerRadius(7),
            BorderThickness = new Thickness(0),
            Background = ChakaColors.Brush(selected ? ChakaColors.CobaltSoft : global::Windows.UI.Color.FromArgb(0, 0, 0, 0)),
            IsEnabled = !_store.IsBusy,
        };
        rowBtn.Click += (_, _) => _ = _store.SelectNodeAsync(node.Name);

        var ctx = new MenuFlyout();
        var copy = new MenuFlyoutItem { Text = l10n.Text(L10nKey.CopyLineName) };
        copy.Click += (_, _) => WindowsPlatform.CopyToClipboard(node.Name);
        ctx.Items.Add(copy);
        rowBtn.ContextFlyout = ctx;
        return rowBtn;
    }

    private static void StyleModeChip(Button btn, bool active)
    {
        btn.Background = ChakaColors.Brush(active ? ChakaColors.SurfaceHover : global::Windows.UI.Color.FromArgb(0, 0, 0, 0));
        btn.BorderBrush = ChakaColors.Brush(active ? ChakaColors.HairlineStrong : global::Windows.UI.Color.FromArgb(0, 0, 0, 0));
        btn.Foreground = ChakaColors.Brush(active ? ChakaColors.Porcelain : ChakaColors.Muted);
        btn.FontWeight = active ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Medium;
    }

    private void LangBtn_Click(object sender, RoutedEventArgs e)
    {
        var flyout = new MenuFlyout();
        foreach (var lang in Enum.GetValues<AppLanguage>())
        {
            var item = new ToggleMenuFlyoutItem
            {
                Text = lang.NativeLabel(_store.Locale),
                IsChecked = _store.Language == lang,
            };
            item.Click += (_, _) => _store.Language = lang;
            flyout.Items.Add(item);
        }
        flyout.ShowAt(LangBtn);
    }

    private void SettingsBtn_Click(object sender, RoutedEventArgs e) => _onOpenSettings(null);
    private void RetryBootBtn_Click(object sender, RoutedEventArgs e) => _ = _store.StartAsync(force: true);
    private void HeroToggleBtn_Click(object sender, RoutedEventArgs e) => _ = _store.ToggleConnectionAsync();
    private void RefreshQuotaBtn_Click(object sender, RoutedEventArgs e) => _ = _store.RefreshAccountAsync();
    private void AddTailnetBtn_Click(object sender, RoutedEventArgs e) => _onOpenAddTailnet();
    private void ManageTailnetBtn_Click(object sender, RoutedEventArgs e) => _onOpenSettings(SettingsTabId.Network);
    private void PingBtn_Click(object sender, RoutedEventArgs e) => _ = _store.TestDelaysAsync();
    private void SmartModeBtn_Click(object sender, RoutedEventArgs e) => _ = _store.SetModeAsync(ProtocolV1.ModeRule);
    private void GlobalModeBtn_Click(object sender, RoutedEventArgs e) => _ = _store.SetModeAsync(ProtocolV1.ModeGlobal);
    private void TunnelModeBtn_Click(object sender, RoutedEventArgs e)
    {
        bool isTun = _store.State?.TunnelMode == ProtocolV1.TunnelTun;
        _ = _store.SetTunnelModeAsync(isTun ? ProtocolV1.TunnelSystemProxy : ProtocolV1.TunnelTun);
    }

    private void SignInInput_TextChanged(object sender, TextChangedEventArgs e)
    {
        SignInSubmitBtn.IsEnabled = !_store.IsBusy && !string.IsNullOrWhiteSpace(SignInInput.Text);
    }

    private void SignInInput_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter) SubmitSignIn();
    }

    private async void PasteBtn_Click(object sender, RoutedEventArgs e)
    {
        var clip = await WindowsPlatform.ReadClipboardTextAsync();
        if (!string.IsNullOrEmpty(clip)) SignInInput.Text = clip;
    }

    private void SignInSubmitBtn_Click(object sender, RoutedEventArgs e) => SubmitSignIn();

    private async void SubmitSignIn()
    {
        var val = SignInInput.Text.Trim();
        if (string.IsNullOrEmpty(val) || _store.IsBusy) return;
        if (await _store.BindAccountAsync(val)) SignInInput.Text = "";
    }
}
