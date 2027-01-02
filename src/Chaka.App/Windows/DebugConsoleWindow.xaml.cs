using System.Text;
using Chaka.App.Services;
using Chaka.CoreClient;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Chaka.App.Windows;

public sealed partial class DebugConsoleWindow : Window
{
    private const int MaxDisplayEntries = 1500;

    private static readonly string[] LevelFilters = ["all", "debug", "info", "warn", "error"];
    private static readonly string[] SourceFilters = ["all", "core", "mihomo", "helper", "sub", "tailscale", "sysproxy", "updater", "ipc", "client"];
    private static readonly string[] CoreLevels = ["error", "warn", "info", "debug"];

    private readonly AppStore _store;
    private readonly DispatcherQueueTimer _timer;
    private readonly List<LogEntry> _coreEntries = [];
    private readonly HashSet<string> _coreKeys = new(StringComparer.Ordinal);
    private List<LogEntry> _mergedEntries = [];
    private RuntimeStats? _stats;
    private ulong _lastCoreSeq;
    private bool _isLive = true;
    private bool _isClosed;
    private bool _suppressCoreLevel;
    private bool _daemonOffline;
    private string _coreLevel = "info";

    public DebugConsoleWindow(AppStore store)
    {
        _store = store;
        InitializeComponent();
        WindowsPlatform.ConfigureObsidianWindow(this, 780, 540, canResize: true, canMaximize: true);
        SetTitleBar(TitleBarGrid);

        PopulateCombos();
        ApplyLocalization();

        _timer = DispatcherQueue.CreateTimer();
        _timer.Interval = TimeSpan.FromSeconds(1);
        _timer.Tick += async (_, _) =>
        {
            if (_isLive && !_isClosed)
                await PollOnceAsync();
        };

        Closed += (_, _) =>
        {
            _isClosed = true;
            _timer.Stop();
        };

        _timer.Start();
        _ = PollOnceAsync();
    }

    private void PopulateCombos()
    {
        var l10n = _store.L10n;
        LevelCombo.Items.Clear();
        foreach (var lvl in LevelFilters)
            LevelCombo.Items.Add(lvl == "all" ? l10n.Text(L10nKey.DebugAllLevels) : lvl.ToUpperInvariant());
        LevelCombo.SelectedIndex = 0;

        SourceCombo.Items.Clear();
        foreach (var src in SourceFilters)
            SourceCombo.Items.Add(src == "all" ? l10n.Text(L10nKey.DebugAllSources) : src);
        SourceCombo.SelectedIndex = 0;

        _suppressCoreLevel = true;
        CoreLevelCombo.Items.Clear();
        foreach (var lvl in CoreLevels)
            CoreLevelCombo.Items.Add(lvl.ToUpperInvariant());
        CoreLevelCombo.SelectedIndex = Array.IndexOf(CoreLevels, _coreLevel);
        _suppressCoreLevel = false;
    }

    private void ApplyLocalization()
    {
        var l10n = _store.L10n;
        Title = l10n.Text(L10nKey.DebugConsoleTitle);
        HeaderTitle.Text = l10n.Text(L10nKey.DebugConsoleTitle);
        StatusPillText.Text = _isLive ? l10n.Text(L10nKey.DebugLive) : l10n.Text(L10nKey.DebugPaused);
        PauseBtn.Content = _isLive ? l10n.Text(L10nKey.DebugPause) : l10n.Text(L10nKey.DebugResume);
        CopyBtn.Content = l10n.Text(L10nKey.DebugCopyLogs);
        ClearBtn.Content = l10n.Text(L10nKey.DebugClear);
        SearchBox.PlaceholderText = l10n.Text(L10nKey.DebugSearchPlaceholder);
        CoreLevelLabel.Text = l10n.Text(L10nKey.DebugLogLevel);
    }

    private async Task PollOnceAsync()
    {
        var localSnapshot = _store.ClientLogs.Snapshot();
        var res = await _store.TailLogsAsync(_lastCoreSeq, 200);
        if (_isClosed) return;

        if (res is not null)
        {
            _daemonOffline = false;
            _stats = res.Stats;
            if (!string.IsNullOrWhiteSpace(res.LogLevel) && res.LogLevel != _coreLevel)
            {
                _coreLevel = res.LogLevel.ToLowerInvariant();
                var idx = Array.IndexOf(CoreLevels, _coreLevel);
                if (idx >= 0)
                {
                    _suppressCoreLevel = true;
                    CoreLevelCombo.SelectedIndex = idx;
                    _suppressCoreLevel = false;
                }
            }
            if (res.NextSeq > _lastCoreSeq)
                _lastCoreSeq = res.NextSeq;
            if (res.Entries is not null)
            {
                foreach (var e in res.Entries)
                {
                    var key = $"{e.Source}-{e.Seq}-{e.Time}";
                    if (_coreKeys.Add(key))
                        _coreEntries.Add(e);
                }
                if (_coreEntries.Count > MaxDisplayEntries)
                {
                    var drop = _coreEntries.Count - MaxDisplayEntries;
                    for (int i = 0; i < drop; i++)
                        _coreKeys.Remove($"{_coreEntries[i].Source}-{_coreEntries[i].Seq}-{_coreEntries[i].Time}");
                    _coreEntries.RemoveRange(0, drop);
                }
            }
        }
        else
        {
            _daemonOffline = true;
        }

        var combined = new List<LogEntry>(_coreEntries.Count + localSnapshot.Count);
        combined.AddRange(_coreEntries);
        combined.AddRange(localSnapshot);
        combined.Sort((a, b) =>
        {
            var cmp = string.Compare(a.Time, b.Time, StringComparison.Ordinal);
            return cmp != 0 ? cmp : a.Seq.CompareTo(b.Seq);
        });
        if (combined.Count > MaxDisplayEntries)
            combined.RemoveRange(0, combined.Count - MaxDisplayEntries);
        _mergedEntries = combined;

        RenderStats();
        RenderLogs();
    }

    private void RenderStats()
    {
        if (_stats is RuntimeStats s)
        {
            StatsText.Text =
                $"Core v{s.CoreVersion}  |  PID {s.Pid}  |  Up {FormatUptime(s.UptimeSeconds)}  |  " +
                $"Heap {ByteFormat.Human(s.HeapAllocBytes)} / {ByteFormat.Human(s.HeapSysBytes)}  |  " +
                $"GC {s.NumGC}  |  GR {s.Goroutines}  |  Conn {s.Connections}  |  " +
                $"↑{ByteFormat.Human(s.UploadBytes)} ↓{ByteFormat.Human(s.DownloadBytes)}";
        }
        else
        {
            StatsText.Text = _daemonOffline ? _store.L10n.Text(L10nKey.Offline) : "—";
        }
    }

    private IEnumerable<LogEntry> FilteredEntries()
    {
        var lvlIdx = LevelCombo.SelectedIndex;
        var wantLevel = lvlIdx > 0 && lvlIdx < LevelFilters.Length ? LevelFilters[lvlIdx] : "all";
        var srcIdx = SourceCombo.SelectedIndex;
        var wantSource = srcIdx > 0 && srcIdx < SourceFilters.Length ? SourceFilters[srcIdx] : "all";
        var query = SearchBox.Text?.Trim().ToLowerInvariant() ?? "";

        foreach (var e in _mergedEntries)
        {
            if (wantLevel != "all" && !e.Level.Equals(wantLevel, StringComparison.OrdinalIgnoreCase))
                continue;
            if (wantSource != "all" && !e.Source.Equals(wantSource, StringComparison.OrdinalIgnoreCase))
                continue;
            if (query.Length > 0 && !$"{e.Source} {e.Level} {e.Message}".ToLowerInvariant().Contains(query, StringComparison.Ordinal))
                continue;
            yield return e;
        }
    }

    private void RenderLogs()
    {
        var sb = new StringBuilder();
        int count = 0;
        foreach (var e in FilteredEntries())
        {
            sb.Append(ShortTime(e.Time))
              .Append(" [")
              .Append(e.Level.ToUpperInvariant().PadRight(5))
              .Append("] [")
              .Append(e.Source)
              .Append("] ")
              .AppendLine(e.Message);
            count++;
        }
        LogTextBox.Text = count == 0 ? _store.L10n.Text(L10nKey.DebugNoLogs) : sb.ToString();
        if (_isLive && count > 0)
        {
            LogTextBox.SelectionStart = LogTextBox.Text.Length;
            LogTextBox.SelectionLength = 0;
        }
    }

    private void PauseBtn_Click(object sender, RoutedEventArgs e)
    {
        _isLive = !_isLive;
        ApplyLocalization();
    }

    private async void CopyBtn_Click(object sender, RoutedEventArgs e)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Chaka v{_store.AppVersion} Debug Log");
        if (_stats is RuntimeStats s)
        {
            sb.AppendLine($"core=v{s.CoreVersion} pid={s.Pid} os={s.Goos}/{s.Goarch} up={s.UptimeSeconds}s heap={ByteFormat.Human(s.HeapAllocBytes)}/{ByteFormat.Human(s.HeapSysBytes)} gc={s.NumGC} gr={s.Goroutines} conn={s.Connections} upBytes={s.UploadBytes} downBytes={s.DownloadBytes}");
        }
        foreach (var entry in FilteredEntries())
            sb.AppendLine($"{entry.Time} [{entry.Level.ToUpperInvariant()}] [{entry.Source}] {entry.Message}");

        WindowsPlatform.CopyToClipboard(sb.ToString());
        CopyBtn.Content = _store.L10n.Text(L10nKey.DebugCopied);
        await Task.Delay(1500);
        if (!_isClosed)
            CopyBtn.Content = _store.L10n.Text(L10nKey.DebugCopyLogs);
    }

    private async void ClearBtn_Click(object sender, RoutedEventArgs e)
    {
        _coreEntries.Clear();
        _coreKeys.Clear();
        _mergedEntries = [];
        await _store.ClearAllLogsAsync();
        RenderLogs();
    }

    private void Filter_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!_isClosed && IsLoaded())
            RenderLogs();
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!_isClosed)
            RenderLogs();
    }

    private async void CoreLevelCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressCoreLevel || _isClosed) return;
        var idx = CoreLevelCombo.SelectedIndex;
        if (idx < 0 || idx >= CoreLevels.Length) return;
        var applied = await _store.SetCoreLogLevelAsync(CoreLevels[idx]);
        if (applied is not null)
            _coreLevel = applied;
    }

    private bool IsLoaded() => Content is FrameworkElement fe && fe.IsLoaded;

    private static string ShortTime(string iso)
    {
        var tIdx = iso.IndexOf('T');
        if (tIdx >= 0 && tIdx + 1 < iso.Length)
        {
            var rest = iso[(tIdx + 1)..].Replace("Z", "");
            return rest.Length > 12 ? rest[..12] : rest;
        }
        return iso.Length > 12 ? iso[..12] : iso;
    }

    private static string FormatUptime(long secs)
    {
        var s = Math.Max(0, secs);
        if (s < 60) return $"{s}s";
        if (s < 3600) return $"{s / 60}m{s % 60}s";
        return $"{s / 3600}h{(s % 3600) / 60}m";
    }
}
