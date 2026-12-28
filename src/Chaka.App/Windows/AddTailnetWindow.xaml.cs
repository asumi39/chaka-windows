using Chaka.App.Services;
using Chaka.CoreClient;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Chaka.App.Windows;

public sealed partial class AddTailnetWindow : Window
{
    private readonly AppStore _store;
    private string? _pendingProfileId;
    private string? _pendingAuthUrl;
    private string? _localError;
    private bool _didComplete;
    private bool _isClosed;

    public AddTailnetWindow(AppStore store)
    {
        _store = store;
        InitializeComponent();
        WindowsPlatform.ConfigureObsidianWindow(this, 400, 420, canResize: false, canMaximize: false);
        SetTitleBar(TitleBarGrid);

        _store.StateChanged += OnStateChanged;
        Closed += (_, _) =>
        {
            _isClosed = true;
            _store.StateChanged -= OnStateChanged;
            if (!string.IsNullOrEmpty(_pendingProfileId) && !_didComplete)
                _ = _store.CancelTailnetLoginAsync(_pendingProfileId);
        };
        Render();
    }

    private void OnStateChanged()
    {
        if (!string.IsNullOrEmpty(_pendingProfileId))
        {
            var prof = _store.State?.Tailnets.FirstOrDefault(t => t.Id == _pendingProfileId);
            if (prof is not null)
            {
                if (!string.IsNullOrEmpty(prof.AuthUrl))
                    _pendingAuthUrl = prof.AuthUrl;
                if (prof.Status == "error" && !string.IsNullOrEmpty(prof.Error))
                    _localError = prof.Error;
                else if (prof.Active || prof.Status is "connected" or "idle")
                {
                    _didComplete = true;
                    Close();
                    return;
                }
            }
        }
        Render();
    }

    private void Render()
    {
        var l10n = _store.L10n;
        Title = l10n.Text(L10nKey.AddTailnetTitle);
        HeaderTitle.Text = l10n.Text(L10nKey.AddTailnetTitle);
        SubtitleText.Text = l10n.Text(L10nKey.TailnetOAuthSubtitle);

        NameLabel.Text = l10n.Text(L10nKey.FieldName);
        NameInput.PlaceholderText = l10n.Text(L10nKey.FieldNameOptionalPlaceholder);
        AdvancedExpander.Header = l10n.Text(L10nKey.AdvancedOptions);
        HostnameLabel.Text = l10n.Text(L10nKey.FieldHostname);
        HostnameInput.PlaceholderText = l10n.Text(L10nKey.FieldHostnamePlaceholder);
        AuthKeyLabel.Text = l10n.Text(L10nKey.FieldAuthKey);
        AuthKeyInput.PlaceholderText = l10n.Text(L10nKey.FieldAuthKeyPlaceholder);
        ExitNodeLabel.Text = l10n.Text(L10nKey.FieldExitNode);
        ExitNodeInput.PlaceholderText = l10n.Text(L10nKey.FieldExitNodePlaceholder);
        AcceptRoutesCheck.Content = l10n.Text(L10nKey.AcceptSubnetRoutes);

        WaitingTitle.Text = l10n.Text(L10nKey.WaitingForTailscaleSignIn);
        WaitingBody.Text = l10n.Text(L10nKey.WaitingForTailscaleSignInBody);
        OpenBrowserBtn.Content = l10n.Text(L10nKey.OpenBrowser);
        OpenBrowserBtn.IsEnabled = !string.IsNullOrEmpty(_pendingAuthUrl);
        CopyLinkBtn.Content = l10n.Text(L10nKey.CopyLink);
        CopyLinkBtn.IsEnabled = !string.IsNullOrEmpty(_pendingAuthUrl);

        bool waiting = !string.IsNullOrEmpty(_pendingProfileId);
        WaitingCard.Visibility = waiting ? Visibility.Visible : Visibility.Collapsed;
        FormCard.Visibility = waiting ? Visibility.Collapsed : Visibility.Visible;
        SubmitBtn.Visibility = waiting ? Visibility.Collapsed : Visibility.Visible;

        CancelBtn.Content = l10n.Text(L10nKey.Cancel);
        bool usingKey = !string.IsNullOrWhiteSpace(AuthKeyInput.Text);
        SubmitBtn.Content = usingKey ? l10n.Text(L10nKey.Add) : l10n.Text(L10nKey.SignInWithTailscale);
        SubmitBtn.IsEnabled = !_store.IsBusy && (!usingKey || !string.IsNullOrWhiteSpace(NameInput.Text));

        var err = _localError ?? _store.ErrorMessage;
        ErrorText.Visibility = !string.IsNullOrEmpty(err) ? Visibility.Visible : Visibility.Collapsed;
        ErrorText.Text = err ?? "";
    }

    private void FormInput_Changed(object sender, TextChangedEventArgs e) => Render();

    private void OpenBrowserBtn_Click(object sender, RoutedEventArgs e) => WindowsPlatform.OpenExternalHttps(_pendingAuthUrl);

    private async void CopyLinkBtn_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(_pendingAuthUrl)) return;
        WindowsPlatform.CopyToClipboard(_pendingAuthUrl);
        CopyLinkBtn.Content = _store.L10n.Text(L10nKey.Copied);
        await Task.Delay(1800);
        if (!_isClosed)
            CopyLinkBtn.Content = _store.L10n.Text(L10nKey.CopyLink);
    }

    private async void SubmitBtn_Click(object sender, RoutedEventArgs e)
    {
        _localError = null;
        string? Opt(string raw) => string.IsNullOrWhiteSpace(raw) ? null : raw.Trim();
        bool acceptRoutes = AcceptRoutesCheck.IsChecked ?? true;

        if (!string.IsNullOrWhiteSpace(AuthKeyInput.Text))
        {
            if (string.IsNullOrWhiteSpace(NameInput.Text))
            {
                _localError = _store.L10n.Text(L10nKey.TailnetNameRequiredForKey);
                Render();
                return;
            }
            var ok = await _store.AddEmbeddedTailnetAsync(new AddEmbeddedTailnetParams(
                Name: NameInput.Text.Trim(),
                Hostname: Opt(HostnameInput.Text),
                AuthKey: Opt(AuthKeyInput.Text),
                AcceptRoutes: acceptRoutes,
                ExitNode: Opt(ExitNodeInput.Text)));
            if (ok)
            {
                _didComplete = true;
                Close();
            }
            return;
        }

        var prof = await _store.StartTailnetLoginAsync(new StartTailnetLoginParams(
            Name: Opt(NameInput.Text),
            Hostname: Opt(HostnameInput.Text),
            AcceptRoutes: acceptRoutes,
            ExitNode: Opt(ExitNodeInput.Text)));
        if (prof is not null)
        {
            _pendingProfileId = prof.Id;
            _pendingAuthUrl = prof.AuthUrl;
            if (prof.Active || prof.Status is "connected" or "idle")
            {
                _didComplete = true;
                Close();
                return;
            }
            Render();
        }
    }

    private async void CancelBtn_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrEmpty(_pendingProfileId) && !_didComplete)
        {
            var id = _pendingProfileId;
            _pendingProfileId = null;
            await _store.CancelTailnetLoginAsync(id);
        }
        Close();
    }
}
