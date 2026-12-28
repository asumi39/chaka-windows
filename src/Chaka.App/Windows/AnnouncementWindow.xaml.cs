using System.Text.Json;
using Chaka.App.Services;
using Chaka.CoreClient;
using Microsoft.UI.Xaml;
using Microsoft.Web.WebView2.Core;

namespace Chaka.App.Windows;

/// <summary>
/// Native WebView2 H5 announcement popup with Obsidian Indigo dark canvas (zero white flash),
/// injected --chaka-* CSS tokens, window.chaka JS bridge, HTTPS-only & external link routing,
/// and stripped browser context menu clutter.
/// </summary>
public sealed partial class AnnouncementWindow : Window
{
    private readonly AppStore _store;
    private readonly AnnouncementInfo _announcement;
    private readonly Uri? _targetUri;
    private bool _initialized;
    private bool _isClosed;

    public AnnouncementWindow(AppStore store, AnnouncementInfo announcement)
    {
        _store = store;
        _announcement = announcement;
        _targetUri = announcement.ValidUrl;

        InitializeComponent();
        WindowsPlatform.ConfigureObsidianWindow(
            this,
            announcement.ResolvedWidth,
            announcement.ResolvedHeight,
            canResize: false,
            canMaximize: false);
        SetTitleBar(TitleBarDragRegion);

        var l10n = _store.L10n;
        var title = !string.IsNullOrWhiteSpace(announcement.Title)
            ? announcement.Title.Trim()
            : l10n.Text(L10nKey.AnnouncementDefaultTitle);
        Title = title;
        HeaderTitle.Text = title;
        GotItBtn.Content = l10n.Text(L10nKey.GotIt);
        FooterBorder.Visibility = announcement.Dismissible ? Visibility.Visible : Visibility.Collapsed;
        Microsoft.UI.Xaml.Controls.ToolTipService.SetToolTip(ReloadBtn, l10n.Text(L10nKey.ReloadPage));
        Microsoft.UI.Xaml.Controls.ToolTipService.SetToolTip(OpenExtBtn, l10n.Text(L10nKey.OpenInBrowser));
        ErrorTitle.Text = l10n.Text(L10nKey.FailedToLoadPage);
        RetryBtn.Content = l10n.Text(L10nKey.Retry);

        // Zero white flash: match Obsidian Indigo canvas background before WebView2 paints.
        NoticeWebView.DefaultBackgroundColor = Theme.ChakaColors.Canvas;

        Closed += (_, _) =>
        {
            _isClosed = true;
            _store.DismissAnnouncement(_announcement);
        };
        _ = InitWebViewAsync();
    }

    private async Task InitWebViewAsync()
    {
        if (_targetUri is null)
        {
            ShowError("Invalid HTTPS announcement URL.");
            return;
        }
        try
        {
            var userDataDir = Path.Combine(AppPreferences.DefaultDataDir, "WebView2");
            var env = await CoreWebView2Environment.CreateWithOptionsAsync(
                browserExecutableFolder: null,
                userDataFolder: userDataDir,
                options: null);
            if (_isClosed) return;
            await NoticeWebView.EnsureCoreWebView2Async(env);
            if (_isClosed) return;
            var core = NoticeWebView.CoreWebView2;

            core.Settings.AreDevToolsEnabled = false;
            core.Settings.AreDefaultContextMenusEnabled = true;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.IsZoomControlEnabled = false;
            core.Settings.UserAgent = $"{core.Settings.UserAgent} Chaka/{_store.AppVersion}";

            var verJson = JsonSerializer.Serialize(_store.AppVersion);
            var localeJson = JsonSerializer.Serialize(_store.Locale.ToLocaleTag());
            var bridgeJs = $$"""
                (function() {
                  try {
                    if (!document.querySelector('meta[name="color-scheme"]')) {
                      var meta = document.createElement('meta');
                      meta.name = 'color-scheme';
                      meta.content = 'dark';
                      (document.head || document.documentElement).appendChild(meta);
                    }
                    var root = document.documentElement.style;
                    root.setProperty('--chaka-canvas', '#0E1320');
                    root.setProperty('--chaka-surface', '#161D2E');
                    root.setProperty('--chaka-text', '#F4F7FC');
                    root.setProperty('--chaka-muted', '#ABB7CD');
                    root.setProperty('--chaka-accent', '#4E77CE');
                    window.chaka = Object.freeze({
                      version: {{verJson}},
                      locale: {{localeJson}},
                      close: function() {
                        window.chrome.webview.postMessage(JSON.stringify({ action: 'close' }));
                      },
                      openExternal: function(url) {
                        window.chrome.webview.postMessage(JSON.stringify({ action: 'openExternal', url: String(url || '') }));
                      }
                    });
                  } catch (e) {}
                })();
                """;
            await core.AddScriptToExecuteOnDocumentCreatedAsync(bridgeJs);
            if (_isClosed) return;

            core.WebMessageReceived += (_, e) =>
            {
                try
                {
                    using var doc = JsonDocument.Parse(e.TryGetWebMessageAsString());
                    var root = doc.RootElement;
                    var action = root.TryGetProperty("action", out var a) ? a.GetString() : null;
                    if (action == "close")
                    {
                        DispatcherQueue.TryEnqueue(DismissAndClose);
                    }
                    else if (action == "openExternal" && root.TryGetProperty("url", out var u))
                    {
                        var ext = u.GetString();
                        if (!string.IsNullOrEmpty(ext) && Uri.TryCreate(ext, UriKind.Absolute, out var extUri)
                            && extUri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase))
                        {
                            WindowsPlatform.OpenExternalHttps(extUri.ToString());
                        }
                    }
                }
                catch { }
            };

            core.NavigationStarting += (sender, e) =>
            {
                if (!Uri.TryCreate(e.Uri, UriKind.Absolute, out var navUri))
                {
                    e.Cancel = true;
                    return;
                }
                var scheme = navUri.Scheme.ToLowerInvariant();
                if (scheme is "chaka" or "asumi")
                {
                    e.Cancel = true;
                    _ = _store.HandleOpenUrlAsync(navUri.ToString());
                    return;
                }
                if (scheme == "about") return;
                if (scheme != "https")
                {
                    e.Cancel = true;
                    return;
                }
                if (e.IsUserInitiated && !string.Equals(navUri.Host, _targetUri.Host, StringComparison.OrdinalIgnoreCase))
                {
                    e.Cancel = true;
                    WindowsPlatform.OpenExternalHttps(navUri.ToString());
                }
            };

            core.NewWindowRequested += (_, e) =>
            {
                e.Handled = true;
                if (Uri.TryCreate(e.Uri, UriKind.Absolute, out var ext)
                    && ext.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase))
                    WindowsPlatform.OpenExternalHttps(ext.ToString());
            };

            core.NavigationCompleted += (_, e) =>
            {
                LoadBar.Visibility = Visibility.Collapsed;
                if (!e.IsSuccess)
                    ShowError($"Navigation failed ({e.WebErrorStatus}).");
                else
                {
                    ErrorOverlay.Visibility = Visibility.Collapsed;
                    if (string.IsNullOrWhiteSpace(_announcement.Title) && !string.IsNullOrWhiteSpace(core.DocumentTitle))
                        HeaderTitle.Text = core.DocumentTitle;
                }
            };

            core.ContextMenuRequested += (_, e) =>
            {
                // Strip browser clutter (Back, Forward, Print, Save, Inspect, etc.).
                var keep = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "copy", "selectAll", "copyLinkLocation" };
                for (int i = e.MenuItems.Count - 1; i >= 0; i--)
                {
                    var item = e.MenuItems[i];
                    if (item.Kind == CoreWebView2ContextMenuItemKind.Separator) continue;
                    if (!keep.Contains(item.Name))
                        e.MenuItems.RemoveAt(i);
                }
                // Collapse duplicate separators and remove leading/trailing separators.
                for (int i = e.MenuItems.Count - 1; i >= 0; i--)
                {
                    if (e.MenuItems[i].Kind != CoreWebView2ContextMenuItemKind.Separator) continue;
                    bool isTrailing = i == e.MenuItems.Count - 1;
                    bool isLeading = i == 0;
                    bool isDuplicate = i > 0 && e.MenuItems[i - 1].Kind == CoreWebView2ContextMenuItemKind.Separator;
                    if (isLeading || isTrailing || isDuplicate)
                        e.MenuItems.RemoveAt(i);
                }
            };

            if (_isClosed) return;
            _initialized = true;
            core.Navigate(_targetUri.ToString());
        }
        catch (Exception ex)
        {
            if (!_isClosed) ShowError(ex.Message);
        }
    }

    private void ShowError(string message)
    {
        LoadBar.Visibility = Visibility.Collapsed;
        ErrorDetail.Text = message;
        ErrorOverlay.Visibility = Visibility.Visible;
    }

    private void ReloadBtn_Click(object sender, RoutedEventArgs e)
    {
        ErrorOverlay.Visibility = Visibility.Collapsed;
        LoadBar.Visibility = Visibility.Visible;
        if (_initialized && NoticeWebView.CoreWebView2 is not null && _targetUri is not null)
            NoticeWebView.CoreWebView2.Navigate(_targetUri.ToString());
        else
            _ = InitWebViewAsync();
    }

    private void OpenExtBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_targetUri is not null)
            WindowsPlatform.OpenExternalHttps(_targetUri.ToString());
    }

    private void GotItBtn_Click(object sender, RoutedEventArgs e) => DismissAndClose();

    private void DismissAndClose()
    {
        _store.DismissAnnouncement(_announcement);
        Close();
    }
}
