using System.Reflection;
using Chaka.CoreClient;
using Microsoft.UI.Dispatching;
using Microsoft.Win32;

namespace Chaka.App.Services;

public enum BootstrapPhase
{
    Loading,
    Failed,
    Ready,
}

/// <summary>
/// Centralized observable store shared 1:1 across MainWindow, SettingsWindow,
/// AddTailnetWindow, AnnouncementWindow, and the system tray icon.
/// </summary>
public sealed class AppStore
{
    private readonly DispatcherQueue? _dispatcher;
    private readonly AppPreferences _prefs = new();
    private readonly NamedPipeTransport _transport = new();
    private readonly DaemonManager _daemonManager = new();
    private readonly HashSet<string> _sessionDismissedAnnouncements = new(StringComparer.Ordinal);

    private CancellationTokenSource? _pollCts;
    private CancellationTokenSource? _updateStageCts;
    private int _consecutivePollFailures;
    private string? _autoStagedVersion;
    private bool _didShutdown;
    private bool _observersStarted;
    private bool _launchAtLoginAutoEnableFailed;
    private DateTimeOffset _lastReconcileAt = DateTimeOffset.MinValue;
    private Func<Task>? _retryAction;

    public event Action? StateChanged;
    public event Action<AnnouncementInfo>? AnnouncementReady;
    public event Action? RequestQuit;

    public BootstrapPhase Phase { get; private set; } = BootstrapPhase.Loading;
    public string? BootstrapError { get; private set; }
    public StateSnapshot? State { get; private set; }
    public VersionInfo? VersionInfo { get; private set; }
    public Dictionary<string, int> Delays { get; } = new();
    public bool IsBootstrapping { get; private set; }
    public bool IsBusy { get; private set; }
    public bool IsTestingDelays { get; private set; }
    public bool IsCheckingUpdate { get; private set; }
    public bool IsUpgradingHelper { get; private set; }
    public string? ErrorMessage { get; private set; }
    public string? UpdateError { get; private set; }
    public string? LaunchAtLoginError { get; private set; }
    public DiagResult? LastDiag { get; private set; }
    public AppUpdatePhase UpdatePhase { get; private set; } = AppUpdatePhase.Idle;
    public AnnouncementInfo? ActiveAnnouncement { get; private set; }
    public ClientLogBuffer ClientLogs { get; } = new();
    public SettingsTabId SelectedSettingsTab { get; set; } = SettingsTabId.General;
    public bool HasRetryAction => _retryAction is not null;

    public AppStore(DispatcherQueue? dispatcher = null)
    {
        _dispatcher = dispatcher ?? DispatcherQueue.GetForCurrentThread();
    }

    public AppLanguage Language
    {
        get => _prefs.GetLanguage();
        set
        {
            _prefs.SetLanguage(value);
            RaiseChanged();
        }
    }

    private bool HasEffectiveBoundAccount => State is not null ? IsBound : AppPreferences.HasPersistedAccount();

    public bool LaunchAtLogin => _prefs.IsLaunchAtLoginEnabled(HasEffectiveBoundAccount && !_launchAtLoginAutoEnableFailed);

    public bool SilentLaunch
    {
        get => _prefs.IsSilentLaunchEnabled(HasEffectiveBoundAccount);
        set
        {
            _prefs.Data.SilentLaunch = value;
            _prefs.Save();
            RaiseChanged();
        }
    }

    public bool AutoInstallUpdates
    {
        get => _prefs.Data.AutoInstallUpdates;
        set
        {
            _prefs.Data.AutoInstallUpdates = value;
            _prefs.Save();
            RaiseChanged();
        }
    }

    public ResolvedLocale Locale => Language.Resolve();
    public L10n L10n => L10n.For(Locale);

    public string AppVersion
    {
        get
        {
            var info = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
            if (!string.IsNullOrWhiteSpace(info))
                return info.Split('+')[0];
            return "0.2.0";
        }
    }

    public string TrayState => State?.TrayState ?? ProtocolV1.TrayOff;
    public bool IsConnected => State?.Connected ?? false;
    public bool IsBound => State?.Account.Bound ?? false;
    public HelperInfo? HelperInfo => State?.Helper;
    public bool HelperNeedsUpgrade => HelperInfo?.NeedsUpgrade ?? false;
    public UpdateInfo? UpdateInfo => State?.Update;
    public bool CanSelfUpdateCurrentOffer => UpdateInfo is not null && WindowsAppUpdater.Shared.CanInteractiveInstall(UpdateInfo);

    public bool HasUpdateAttention => UpdateInfo?.Status is ProtocolV1.UpdateAvailable or ProtocolV1.UpdateRequired;
    public bool HasPendingTailnetAuth => State?.Tailnets.Any(t => t.Status is "starting" or "needs_auth") ?? false;
    public string? VisibleError => !string.IsNullOrEmpty(ErrorMessage) ? ErrorMessage : State?.LastError;

    public UpdateInfo? VisibleUpdateBanner
    {
        get
        {
            var info = State?.Update;
            if (info is null) return null;
            if (info.Status == ProtocolV1.UpdateRequired) return info;
            if (info.Status == ProtocolV1.UpdateAvailable)
                return info.LatestVersion == _prefs.Data.DismissedUpdateVersion ? null : info;
            return null;
        }
    }

    public string StatusTitle
    {
        get
        {
            if (IsBootstrapping && State is null) return L10n.Text(L10nKey.Connecting);
            if (State is null) return L10n.Text(L10nKey.Offline);
            return State.Connected ? L10n.Text(L10nKey.Connected) : L10n.Text(L10nKey.Disconnected);
        }
    }

    public string? ActiveLineCountryCode => State?.SelectedNodeItem?.CountryCode;

    public string StatusSubtitle
    {
        get
        {
            if (State is null) return L10n.Text(L10nKey.WaitingForService);
            var item = State.SelectedNodeItem;
            if (item is not null)
                return item.DisplayTitle;
            if (!State.Connected) return L10n.Text(L10nKey.ClickToConnect);
            return string.IsNullOrEmpty(State.SelectedNode) ? L10n.Text(L10nKey.Protected) : State.SelectedNode;
        }
    }

    public int? ActiveLineDelay
    {
        get
        {
            var item = State?.SelectedNodeItem;
            if (item is null) return null;
            int? d = Delays.TryGetValue(item.Name, out var cached) ? cached : item.DelayMs;
            return (d ?? 0) != 0 ? d : null;
        }
    }

    public string AutoSyncIntervalLabel
    {
        get
        {
            int secs = State?.Account.UpdateIntervalSecs ?? 0;
            int effective = secs > 0 ? secs : 3600;
            if (effective >= 3600 && effective % 3600 == 0)
                return L10n.Format(L10nKey.SyncEveryHours, (effective / 3600).ToString());
            return L10n.Format(L10nKey.SyncEveryMinutes, Math.Max(5, effective / 60).ToString());
        }
    }

    public AnnouncementInfo? PendingAnnouncement
    {
        get
        {
            var ann = State?.Announcement;
            if (ann is null || ann.ValidUrl is null || ann.IsExpired()) return null;
            if (_sessionDismissedAnnouncements.Contains(ann.Id)) return null;
            if (ann.Once && _prefs.Data.DismissedAnnouncements.Contains(ann.Id)) return null;
            return ann;
        }
    }

    public AnnouncementInfo? ClaimPendingAnnouncement()
    {
        var pending = PendingAnnouncement;
        if (pending is null) return null;
        if (ActiveAnnouncement?.Id == pending.Id) return null;
        ActiveAnnouncement = pending;
        return pending;
    }

    public void DismissAnnouncement(AnnouncementInfo ann)
    {
        _sessionDismissedAnnouncements.Add(ann.Id);
        if (ann.Once && !_prefs.Data.DismissedAnnouncements.Contains(ann.Id))
        {
            _prefs.Data.DismissedAnnouncements.Add(ann.Id);
            _prefs.Save();
        }
        if (ActiveAnnouncement?.Id == ann.Id)
            ActiveAnnouncement = null;
        RaiseChanged();
    }

    public void SetLaunchAtLogin(bool enabled)
    {
        LaunchAtLoginError = null;
        _launchAtLoginAutoEnableFailed = false;
        try
        {
            WindowsPlatform.SetLaunchAtLoginOrThrow(enabled);
            _prefs.Data.LaunchAtLogin = enabled;
            _prefs.Save();
        }
        catch (Exception ex)
        {
            LaunchAtLoginError = ex.Message;
        }
        RaiseChanged();
    }

    private void ReconcileStartupPreferences(bool isBound)
    {
        if (isBound)
        {
            ApplyPostSignInStartupDefaultsIfNeeded();
        }
        else
        {
            _launchAtLoginAutoEnableFailed = false;
            WindowsPlatform.SyncLaunchAtLogin(_prefs.IsLaunchAtLoginEnabled(hasBoundAccount: false));
        }
    }

    private void ApplyPostSignInStartupDefaultsIfNeeded()
    {
        bool launchAtLoginAllowed = true;
        if (!_prefs.HasExplicitLaunchAtLogin)
        {
            LaunchAtLoginError = null;
            _launchAtLoginAutoEnableFailed = false;
            try
            {
                WindowsPlatform.SetLaunchAtLoginOrThrow(true);
            }
            catch (Exception ex)
            {
                LaunchAtLoginError = ex.Message;
                _launchAtLoginAutoEnableFailed = true;
                launchAtLoginAllowed = false;
            }
        }
        else
        {
            _launchAtLoginAutoEnableFailed = false;
            WindowsPlatform.SyncLaunchAtLogin(_prefs.Data.LaunchAtLogin!.Value);
        }

        _prefs.EnablePostSignInDefaultsIfUnset(allowLaunchAtLogin: launchAtLoginAllowed);
    }

    public void DismissError()
    {
        ErrorMessage = null;
        _retryAction = null;
        RaiseChanged();
    }

    public void DismissOptionalUpdate()
    {
        var info = State?.Update;
        if (info?.Status == ProtocolV1.UpdateAvailable && !string.IsNullOrEmpty(info.LatestVersion))
        {
            _prefs.Data.DismissedUpdateVersion = info.LatestVersion;
            _prefs.Save();
            RaiseChanged();
        }
    }

    public async Task RetryLastActionAsync()
    {
        if (_retryAction is not null)
            await _retryAction();
    }

    public async Task StartAsync(bool force = false)
    {
        if (!force && Phase == BootstrapPhase.Ready && State is not null && _pollCts is not null)
            return;
        if (IsBootstrapping) return;

        IsBootstrapping = true;
        if (State is null) Phase = BootstrapPhase.Loading;
        ErrorMessage = null;
        BootstrapError = null;
        RaiseChanged();

        try
        {
            WindowsPlatform.RegisterUriSchemes();
            VersionInfo = await _daemonManager.EnsureRunningAsync(_transport);
            State = await _transport.FetchStateAsync();
            ReconcileStartupPreferences(State.Account.Bound);
            _consecutivePollFailures = 0;
            Phase = BootstrapPhase.Ready;
            ClientLogs.Append("info", $"Ready (core {VersionInfo?.CoreVersion ?? "unknown"}, mode {VersionInfo?.KernelMode ?? "unknown"})");
            StartPolling();
            StartSystemObservers();
            NotifyAnnouncementIfPending();

            if (State.Update?.AutoCheck ?? true)
                _ = CheckForUpdatesAsync(force: false);
        }
        catch (Exception ex)
        {
            ClientLogs.Append("error", $"Bootstrap failed: {ex.Message}");
            ErrorMessage = ex.Message;
            BootstrapError = ex.Message;
            if (State is null)
                Phase = BootstrapPhase.Failed;
        }
        finally
        {
            IsBootstrapping = false;
            RaiseChanged();
        }
    }

    public void NotifyAnnouncementIfPending()
    {
        RunOnUI(() =>
        {
            var pending = PendingAnnouncement;
            if (pending is not null && ActiveAnnouncement?.Id != pending.Id)
                AnnouncementReady?.Invoke(pending);
        });
    }

    public void Shutdown()
    {
        if (_didShutdown) return;
        _didShutdown = true;
        _pollCts?.Cancel();
        _updateStageCts?.Cancel();
        StopSystemObservers();
        _daemonManager.ShutdownDaemonSync(_transport.PipeName);
    }

    private void StartPolling()
    {
        _pollCts?.Cancel();
        var cts = new CancellationTokenSource();
        _pollCts = cts;
        _ = Task.Run(async () =>
        {
            while (!cts.IsCancellationRequested)
            {
                var delay = HasPendingTailnetAuth ? 1500 : 5000;
                try { await Task.Delay(delay, cts.Token); }
                catch { break; }
                await RefreshStateSilentlyAsync();
            }
        });
    }

    private void StartSystemObservers()
    {
        if (_observersStarted) return;
        _observersStarted = true;
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
    }

    private void StopSystemObservers()
    {
        if (!_observersStarted) return;
        _observersStarted = false;
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
    }

    private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode != PowerModes.Resume || !IsConnected) return;
        if ((DateTimeOffset.UtcNow - _lastReconcileAt).TotalSeconds < 15) return;
        _lastReconcileAt = DateTimeOffset.UtcNow;
        _ = Task.Run(async () =>
        {
            await Task.Delay(2000);
            if (!IsConnected) return;
            try
            {
                var snap = await _transport.ReconcileNetworkAsync();
                RunOnUI(() => ApplyStateIfChanged(snap));
            }
            catch { }
        });
    }

    public async Task RefreshStateSilentlyAsync()
    {
        try
        {
            var snap = await _transport.FetchStateAsync();
            _consecutivePollFailures = 0;
            RunOnUI(() => ApplyStateIfChanged(snap));
        }
        catch
        {
            _consecutivePollFailures++;
            if (_consecutivePollFailures >= 2)
            {
                _consecutivePollFailures = 0;
                try
                {
                    var ver = await _daemonManager.EnsureRunningAsync(_transport);
                    var snap = await _transport.FetchStateAsync();
                    RunOnUI(() =>
                    {
                        VersionInfo = ver;
                        ApplyStateIfChanged(snap);
                    });
                }
                catch { }
            }
        }
    }

    private void ApplyStateIfChanged(StateSnapshot snap)
    {
        if (State is not null && State.IsSemanticallyEqual(snap))
            return;
        bool wasBound = IsBound;
        State = snap;
        if (!wasBound && snap.Account.Bound)
            ApplyPostSignInStartupDefaultsIfNeeded();
        RaiseChanged();
        NotifyAnnouncementIfPending();
    }

    public Task<bool> BindAccountAsync(string input)
    {
        var trimmed = input.Trim();
        if (trimmed.Length == 0) return Task.FromResult(false);
        return RunActionAsync(async () =>
        {
            State = await _transport.BindAccountAsync(trimmed);
            if (State.Account.Bound)
                ApplyPostSignInStartupDefaultsIfNeeded();
            NotifyAnnouncementIfPending();
        });
    }

    public Task RefreshAccountAsync() => RunActionAsync(async () =>
    {
        State = await _transport.RefreshAccountAsync();
        NotifyAnnouncementIfPending();
    }, RefreshAccountAsync);

    public Task UnbindAccountAsync() => RunActionAsync(async () =>
    {
        State = await _transport.UnbindAccountAsync();
        Delays.Clear();
        LastDiag = null;
    });

    public Task ToggleConnectionAsync() => RunActionAsync(async () =>
    {
        if (IsConnected)
        {
            State = await _transport.DisconnectAsync();
        }
        else
        {
            if (State?.TunnelMode == ProtocolV1.TunnelTun && (!(State?.IsTunPrivileged ?? false) || HelperNeedsUpgrade))
            {
                IsUpgradingHelper = true;
                RaiseChanged();
                try { State = await _daemonManager.InstallPrivilegedServiceAsync(_transport); }
                finally { IsUpgradingHelper = false; }
            }
            State = await _transport.ConnectAsync();
        }
    }, ToggleConnectionAsync);

    public Task SetModeAsync(string mode) => RunActionAsync(async () =>
    {
        State = await _transport.SetModeAsync(mode: mode);
    });

    public Task SetTunnelModeAsync(string tunnelMode) => RunActionAsync(async () =>
    {
        if (tunnelMode == ProtocolV1.TunnelTun && (!(State?.IsTunPrivileged ?? false) || HelperNeedsUpgrade))
        {
            IsUpgradingHelper = true;
            RaiseChanged();
            try { State = await _daemonManager.InstallPrivilegedServiceAsync(_transport); }
            finally { IsUpgradingHelper = false; }
        }
        State = await _transport.SetModeAsync(tunnelMode: tunnelMode);
    }, () => SetTunnelModeAsync(tunnelMode));

    public Task InstallOrUpgradeTunServiceAsync() => RunActionAsync(async () =>
    {
        IsUpgradingHelper = true;
        RaiseChanged();
        try { State = await _daemonManager.InstallPrivilegedServiceAsync(_transport); }
        finally { IsUpgradingHelper = false; }
    });

    public Task UninstallTunServiceAsync() => RunActionAsync(async () =>
    {
        if (State?.TunnelMode == ProtocolV1.TunnelTun)
            State = await _transport.SetModeAsync(tunnelMode: ProtocolV1.TunnelSystemProxy);
        await _daemonManager.UninstallPrivilegedServiceAsync();
        VersionInfo = await _transport.GetVersionAsync();
        State = await _transport.FetchStateAsync();
    });

    public Task SelectNodeAsync(string nodeName) => RunActionAsync(async () =>
    {
        State = await _transport.SelectNodeAsync(nodeName);
    });

    public async Task TestDelaysAsync()
    {
        if (IsTestingDelays || !IsConnected) return;
        IsTestingDelays = true;
        RaiseChanged();
        try
        {
            var report = await _transport.TestDelaysAsync();
            Delays.Clear();
            foreach (var kv in report.Delays)
                Delays[kv.Key] = kv.Value;
        }
        catch (Exception ex)
        {
            ErrorMessage = ex.Message;
        }
        finally
        {
            IsTestingDelays = false;
            RaiseChanged();
        }
    }

    public Task<bool> AddEmbeddedTailnetAsync(AddEmbeddedTailnetParams p) => RunActionAsync(async () =>
    {
        await _transport.AddEmbeddedTailnetAsync(p);
        State = await _transport.FetchStateAsync();
    });

    public async Task<TailnetProfile?> StartTailnetLoginAsync(StartTailnetLoginParams p)
    {
        if (IsBusy) return null;
        IsBusy = true;
        ErrorMessage = null;
        RaiseChanged();
        try
        {
            var profile = await _transport.StartTailnetLoginAsync(p);
            try { State = await _transport.FetchStateAsync(); } catch { }
            if (!string.IsNullOrEmpty(profile.AuthUrl))
                WindowsPlatform.OpenExternalHttps(profile.AuthUrl);
            return profile;
        }
        catch (Exception ex)
        {
            ErrorMessage = ex.Message;
            return null;
        }
        finally
        {
            IsBusy = false;
            RaiseChanged();
        }
    }

    public async Task CancelTailnetLoginAsync(string id)
    {
        try
        {
            State = await _transport.CancelTailnetLoginAsync(id);
            RaiseChanged();
        }
        catch (Exception ex)
        {
            ErrorMessage = ex.Message;
            RaiseChanged();
        }
    }

    public Task RemoveTailnetAsync(string id) => RunActionAsync(async () =>
    {
        await _transport.RemoveTailnetAsync(id);
        State = await _transport.FetchStateAsync();
    });

    public Task SwitchTailnetAsync(string? id) => RunActionAsync(async () =>
    {
        State = id is null
            ? await _transport.DisconnectTailnetAsync()
            : await _transport.SwitchTailnetAsync(id);
    }, () => SwitchTailnetAsync(id));

    public Task RunDiagAsync() => RunActionAsync(async () =>
    {
        LastDiag = await _transport.RunDiagAsync();
    });

    public async Task SetAutoCheckUpdatesAsync(bool enabled)
    {
        UpdateError = null;
        try
        {
            await _transport.SetUpdateConfigAsync(new SetUpdateConfigParams(enabled));
            State = await _transport.FetchStateAsync();
        }
        catch (Exception ex)
        {
            UpdateError = ex.Message;
        }
        RaiseChanged();
    }

    public async Task CheckForUpdatesAsync(bool force = true)
    {
        if (IsCheckingUpdate) return;
        IsCheckingUpdate = true;
        UpdateError = null;
        RaiseChanged();
        try
        {
            var arch = System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture == System.Runtime.InteropServices.Architecture.Arm64
                ? "windows-arm64"
                : "windows-amd64";
            await _transport.CheckUpdateAsync(new CheckUpdateParams(AppVersion, arch, force));
            State = await _transport.FetchStateAsync();
            MaybeAutoStageUpdate(State.Update);
        }
        catch (Exception ex)
        {
            if (force) UpdateError = ex.Message;
        }
        finally
        {
            IsCheckingUpdate = false;
            RaiseChanged();
        }
    }

    private void MaybeAutoStageUpdate(UpdateInfo? info)
    {
        if (!AutoInstallUpdates
            || info is null
            || info.Status is not (ProtocolV1.UpdateAvailable or ProtocolV1.UpdateRequired)
            || string.IsNullOrEmpty(info.LatestVersion)
            || _autoStagedVersion == info.LatestVersion
            || !WindowsAppUpdater.Shared.CanAutoStage(info))
            return;
        if (UpdatePhase.IsTransferring) return;
        if (UpdatePhase.Stage == AppUpdateStage.ReadyToRestart && UpdatePhase.Version == info.LatestVersion) return;
        StageAppUpdate(info, autoRestart: false);
    }

    public void InstallOrApplyAppUpdate()
    {
        if (UpdatePhase.Stage == AppUpdateStage.ReadyToRestart)
        {
            RestartToApplyUpdate();
            return;
        }
        if (UpdatePhase.IsTransferring) return;
        var info = State?.Update;
        if (info is null) return;
        if (WindowsAppUpdater.Shared.CanInteractiveInstall(info))
            StageAppUpdate(info, autoRestart: true);
        else if (info.ActionUrl is not null)
            WindowsPlatform.OpenExternalHttps(info.ActionUrl.ToString());
    }

    private void StageAppUpdate(UpdateInfo info, bool autoRestart)
    {
        UpdateError = null;
        _updateStageCts?.Cancel();
        var cts = new CancellationTokenSource();
        _updateStageCts = cts;

        var targetVersion = info.LatestVersion ?? info.DisplayLatestVersion;
        UpdatePhase = new AppUpdatePhase(AppUpdateStage.Downloading, 0, targetVersion);
        RaiseChanged();

        _ = Task.Run(async () =>
        {
            try
            {
                var stagedDir = await WindowsAppUpdater.Shared.DownloadAndStageAsync(
                    info,
                    requireSha256: !autoRestart,
                    onProgress: frac => RunOnUI(() =>
                    {
                        if (UpdatePhase.Stage == AppUpdateStage.Downloading)
                        {
                            UpdatePhase = new AppUpdatePhase(AppUpdateStage.Downloading, frac, targetVersion);
                            RaiseChanged();
                        }
                    }),
                    onVerifying: () => RunOnUI(() =>
                    {
                        UpdatePhase = new AppUpdatePhase(AppUpdateStage.Verifying, 1.0, targetVersion);
                        RaiseChanged();
                    }),
                    ct: cts.Token);

                RunOnUI(() =>
                {
                    if (cts.IsCancellationRequested) return;
                    _autoStagedVersion = targetVersion;
                    UpdatePhase = new AppUpdatePhase(AppUpdateStage.ReadyToRestart, 1.0, targetVersion, stagedDir);
                    RaiseChanged();
                    if (autoRestart)
                        RestartToApplyUpdate();
                });
            }
            catch (Exception ex)
            {
                RunOnUI(() =>
                {
                    if (cts.IsCancellationRequested) return;
                    UpdatePhase = new AppUpdatePhase(AppUpdateStage.Failed, Error: ex.Message);
                    if (autoRestart) UpdateError = ex.Message;
                    RaiseChanged();
                });
            }
        });
    }

    public void RestartToApplyUpdate()
    {
        var stagedDir = UpdatePhase.StagedDir;
        if (UpdatePhase.Stage != AppUpdateStage.ReadyToRestart || string.IsNullOrEmpty(stagedDir))
            return;
        UpdatePhase = new AppUpdatePhase(AppUpdateStage.Installing, 1.0, UpdatePhase.Version, stagedDir);
        RaiseChanged();
        try
        {
            WindowsAppUpdater.Shared.ApplyStagedAndRelaunch(stagedDir, () =>
            {
                Shutdown();
                RequestQuit?.Invoke();
            }, newVersion: UpdatePhase.Version);
        }
        catch (Exception ex)
        {
            UpdatePhase = new AppUpdatePhase(AppUpdateStage.Failed, Error: ex.Message);
            UpdateError = ex.Message;
            RaiseChanged();
        }
    }

    public async Task HandleOpenUrlAsync(string raw)
    {
        var s = raw.Trim();
        if (s.StartsWith("chaka://auth", StringComparison.OrdinalIgnoreCase)
            || s.StartsWith("asumi://bind", StringComparison.OrdinalIgnoreCase))
        {
            await BindAccountAsync(s);
        }
    }

    private async Task<bool> RunActionAsync(Func<Task> body, Func<Task>? retry = null)
    {
        if (IsBusy) return false;
        IsBusy = true;
        ErrorMessage = null;
        _retryAction = null;
        RaiseChanged();
        try
        {
            await body();
            return true;
        }
        catch (Exception ex)
        {
            ClientLogs.Append("error", ex.Message);
            ErrorMessage = ex.Message;
            _retryAction = retry;
            return false;
        }
        finally
        {
            IsBusy = false;
            RaiseChanged();
        }
    }

    public async Task<LogsResult?> TailLogsAsync(ulong afterSeq, int limit = 200)
    {
        try
        {
            return await _transport.TailLogsAsync(afterSeq: afterSeq, limit: limit);
        }
        catch
        {
            return null;
        }
    }

    public async Task ClearAllLogsAsync()
    {
        ClientLogs.Clear();
        try
        {
            await _transport.ClearLogsAsync();
        }
        catch (Exception ex)
        {
            ClientLogs.Append("warn", $"Clear core logs failed: {ex.Message}");
        }
    }

    public async Task<string?> SetCoreLogLevelAsync(string level)
    {
        try
        {
            var res = await _transport.SetLogLevelAsync(level);
            ClientLogs.Append("info", $"Core log level set to {res.LogLevel}");
            return res.LogLevel;
        }
        catch (Exception ex)
        {
            ClientLogs.Append("error", $"Set core log level failed: {ex.Message}");
            return null;
        }
    }

    private void RunOnUI(Action action)
    {
        if (_dispatcher is null || _dispatcher.HasThreadAccess)
            action();
        else
            _dispatcher.TryEnqueue(() => action());
    }

    private void RaiseChanged() => RunOnUI(() => StateChanged?.Invoke());
}
