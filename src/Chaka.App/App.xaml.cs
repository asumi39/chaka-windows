using System.IO.Pipes;
using System.Text;
using Chaka.App.Services;
using Chaka.App.Windows;
using Chaka.CoreClient;
using Microsoft.UI.Xaml;
using Microsoft.Win32;

namespace Chaka.App;

public partial class App : Application
{
    private Mutex? _singleInstanceMutex;
    private CancellationTokenSource? _uiPipeCts;
    private AppStore? _store;
    private TrayIconManager? _tray;
    private MainWindow? _mainWindow;
    private SettingsWindow? _settingsWindow;
    private AddTailnetWindow? _addTailnetWindow;
    private AnnouncementWindow? _announcementWindow;
    private DebugConsoleWindow? _debugConsoleWindow;
    private bool _awaitingInitialSilent;
    private bool _isQuitting;

    public App()
    {
        InitializeComponent();
        UnhandledException += (_, e) => LogAppError("UnhandledException", e.Exception, e.Message);
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        WindowsPlatform.ApplyProcessAppUserModelId();
        var cmdArgs = Environment.GetCommandLineArgs().Skip(1).ToArray();
        _singleInstanceMutex = new Mutex(true, WindowsPlatform.SingleInstanceMutexName, out bool isFirst);
        if (!isFirst)
        {
            WindowsPlatform.ForwardArgsToPrimaryInstance(cmdArgs);
            Environment.Exit(0);
            return;
        }
        if (cmdArgs.Any(a => a.Equals("--quit", StringComparison.OrdinalIgnoreCase)))
        {
            _singleInstanceMutex.Dispose();
            Environment.Exit(0);
            return;
        }

        var prefs = new AppPreferences();
        var hasBoundAccount = AppPreferences.HasPersistedAccount();
        _awaitingInitialSilent = AppPreferences.ShouldStartSilently(
            cmdArgs,
            prefs.IsSilentLaunchEnabled(hasBoundAccount),
            hasBoundAccount);

        _store = new AppStore();
        _store.StateChanged += OnStoreStateChanged;
        _store.AnnouncementReady += OnAnnouncementReady;
        _store.RequestQuit += QuitApplication;
        SystemEvents.SessionEnding += OnSessionEnding;
        AppDomain.CurrentDomain.ProcessExit += OnProcessExit;

        _tray = new TrayIconManager(_store, ShowMainWindow, () => OpenSettings(null), QuitApplication, Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread());
        StartSingleInstancePipeListener();

        _mainWindow = new MainWindow(
            _store,
            onOpenSettings: OpenSettings,
            onOpenAddTailnet: OpenAddTailnet,
            onAllowClose: () => _isQuitting || !_store.SilentLaunch || !_store.IsBound,
            onOpenDebugConsole: OpenDebugConsole);
        _mainWindow.Closed += (_, _) =>
        {
            if (!_isQuitting)
                QuitApplication();
        };

        if (!_awaitingInitialSilent)
            _mainWindow.ShowAndFocus();

        _ = InitializeStoreAndArgsAsync(cmdArgs);
    }

    private async Task InitializeStoreAndArgsAsync(string[] cmdArgs)
    {
        if (_store is null) return;
        try
        {
            await _store.StartAsync();
            foreach (var a in cmdArgs)
            {
                if (a.StartsWith("chaka://", StringComparison.OrdinalIgnoreCase)
                    || a.StartsWith("asumi://", StringComparison.OrdinalIgnoreCase))
                    await _store.HandleOpenUrlAsync(a);
            }
        }
        catch (Exception ex)
        {
            LogAppError("Init", ex);
        }
    }

    private static void LogAppError(string source, Exception? ex, string? detail = null)
    {
        try
        {
            var dir = AppPreferences.DefaultDataDir;
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, "app-error.log");
            var suffix = string.IsNullOrWhiteSpace(detail) ? "" : $" | detail={detail}";
            var line = $"[{DateTimeOffset.UtcNow:O}] [{source}]{suffix} {ex}{Environment.NewLine}";
            File.AppendAllText(path, line, Encoding.UTF8);
        }
        catch
        {
            // Never throw from diagnostic logging.
        }
    }

    private void OnStoreStateChanged()
    {
        if (_store is null || _tray is null) return;
        _tray.Update(_store.TrayState, $"Chaka - {_store.StatusTitle}");
    }

    private void OnAnnouncementReady(AnnouncementInfo ann)
    {
        if (_awaitingInitialSilent || _store is null) return;
        var claimed = _store.ClaimPendingAnnouncement();
        if (claimed is null) return;

        if (_announcementWindow is not null)
        {
            _announcementWindow.Activate();
            return;
        }
        _announcementWindow = new AnnouncementWindow(_store, claimed);
        _announcementWindow.Closed += (_, _) => _announcementWindow = null;
        _announcementWindow.Activate();
    }

    public void ShowMainWindow()
    {
        _awaitingInitialSilent = false;
        _mainWindow?.ShowAndFocus();
        _store?.NotifyAnnouncementIfPending();
    }

    public void OpenSettings(SettingsTabId? tab)
    {
        if (_store is null) return;
        _awaitingInitialSilent = false;
        if (tab.HasValue) _store.SelectedSettingsTab = tab.Value;
        if (_settingsWindow is null)
        {
            _settingsWindow = new SettingsWindow(_store, OpenAddTailnet, ShowMainWindow, OpenDebugConsole);
            _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        }
        else
        {
            _settingsWindow.RefreshUI();
        }
        WindowsPlatform.BringWindowToFront(_settingsWindow);
    }

    public void OpenDebugConsole()
    {
        if (_store is null) return;
        _awaitingInitialSilent = false;
        if (_debugConsoleWindow is null)
        {
            _debugConsoleWindow = new DebugConsoleWindow(_store);
            _debugConsoleWindow.Closed += (_, _) => _debugConsoleWindow = null;
        }
        WindowsPlatform.BringWindowToFront(_debugConsoleWindow);
    }

    public void OpenAddTailnet()
    {
        if (_store is null) return;
        _awaitingInitialSilent = false;
        if (_addTailnetWindow is null)
        {
            _addTailnetWindow = new AddTailnetWindow(_store);
            _addTailnetWindow.Closed += (_, _) => _addTailnetWindow = null;
        }
        WindowsPlatform.BringWindowToFront(_addTailnetWindow);
    }

    private void OnSessionEnding(object sender, SessionEndingEventArgs e) => _store?.Shutdown();

    private void OnProcessExit(object? sender, EventArgs e) => _store?.Shutdown();

    public void QuitApplication()
    {
        if (_isQuitting) return;
        _isQuitting = true;
        _mainWindow?.HideWindow();
        _uiPipeCts?.Cancel();
        SystemEvents.SessionEnding -= OnSessionEnding;
        AppDomain.CurrentDomain.ProcessExit -= OnProcessExit;
        _store?.Shutdown();
        _tray?.Dispose();
        _singleInstanceMutex?.Dispose();
        SafeClose(_debugConsoleWindow);
        SafeClose(_announcementWindow);
        SafeClose(_addTailnetWindow);
        SafeClose(_settingsWindow);
        SafeClose(_mainWindow);
        Exit();
    }

    private static void SafeClose(Window? window)
    {
        try { window?.Close(); } catch { }
    }

    private void StartSingleInstancePipeListener()
    {
        var cts = new CancellationTokenSource();
        _uiPipeCts = cts;
        var dispatcher = _mainWindow?.DispatcherQueue ?? Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();
        _ = Task.Run(async () =>
        {
            while (!cts.IsCancellationRequested)
            {
                try
                {
                    await using var server = new NamedPipeServerStream(
                        WindowsPlatform.SingleInstancePipeName,
                        PipeDirection.In,
                        1,
                        PipeTransmissionMode.Byte,
                        PipeOptions.Asynchronous);
                    await server.WaitForConnectionAsync(cts.Token);
                    using var reader = new StreamReader(server, Encoding.UTF8);
                    var content = await reader.ReadToEndAsync(cts.Token);
                    var lines = content.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                    dispatcher?.TryEnqueue(() =>
                    {
                        if (lines.Any(l => l.Equals("--quit", StringComparison.OrdinalIgnoreCase)))
                        {
                            QuitApplication();
                            return;
                        }
                        foreach (var line in lines)
                        {
                            if (line.StartsWith("chaka://", StringComparison.OrdinalIgnoreCase)
                                || line.StartsWith("asumi://", StringComparison.OrdinalIgnoreCase))
                            {
                                if (_store is not null) _ = _store.HandleOpenUrlAsync(line);
                            }
                        }
                        ShowMainWindow();
                    });
                }
                catch
                {
                    if (cts.IsCancellationRequested) break;
                    await Task.Delay(200);
                }
            }
        });
    }
}
