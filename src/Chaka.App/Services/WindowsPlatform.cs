using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using Chaka.CoreClient;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.Win32;
using Windows.ApplicationModel.DataTransfer;
using Windows.Graphics;
using WinRT.Interop;

namespace Chaka.App.Services;

/// <summary>
/// Windows integration helpers: autostart registry, URI schemes, single-instance
/// forwarding, DWM dark caption bar, external HTTPS launcher, and clipboard.
/// </summary>
public static class WindowsPlatform
{
    public const string SingleInstanceMutexName = @"Local\Chaka.App.SingleInstance";
    public const string SingleInstancePipeName = "chaka-ui-ipc";
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunValueName = "Chaka";

    private const string InternetSettingsKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Internet Settings";
    private const int INTERNET_OPTION_REFRESH = 37;
    private const int INTERNET_OPTION_SETTINGS_CHANGED = 39;
    private const int INTERNET_OPTION_PER_CONNECTION_OPTION = 75;
    private const uint INTERNET_PER_CONN_FLAGS = 1;
    private const uint INTERNET_PER_CONN_PROXY_SERVER = 2;
    private const uint INTERNET_PER_CONN_PROXY_BYPASS = 3;
    private const ulong PROXY_TYPE_DIRECT = 0x00000001;

    [StructLayout(LayoutKind.Sequential)]
    private struct INTERNET_PER_CONN_OPTION
    {
        public uint dwOption;
        public ulong dwValue;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct INTERNET_PER_CONN_OPTION_LIST
    {
        public uint dwSize;
        public IntPtr pszConnection;
        public uint dwOptionCount;
        public uint dwOptionError;
        public IntPtr pOptions;
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    [DllImport("wininet.dll", SetLastError = true)]
    private static extern bool InternetSetOptionW(IntPtr hInternet, int dwOption, IntPtr lpBuffer, int dwBufferLength);

    [DllImport("dnsapi.dll")]
    private static extern bool DnsFlushResolverCache();

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SetCurrentProcessExplicitAppUserModelID(string appId);

    public static string ApplicationId => AppIdentity.ResolveApplicationId(typeof(WindowsPlatform).Assembly);

    public static void ApplyProcessAppUserModelId()
    {
        try { _ = SetCurrentProcessExplicitAppUserModelID(ApplicationId); } catch { }
    }

    /// <summary>
    /// Clears residual HKCU + WinINet DefaultConnectionSettings proxy entries ONLY
    /// when ProxyServer points exclusively at Chaka's local loopback port.
    /// </summary>
    public static void ClearResidualChakaSystemProxy(int port = 7893)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(InternetSettingsKeyPath, writable: true);
            if (key is null) return;
            var current = key.GetValue("ProxyServer") as string ?? "";
            var want = $"127.0.0.1:{port}";
            if (!IsMatchingProxyServer(current, want))
                return;

            ApplyWininetDirect();
            key.SetValue("ProxyEnable", 0, RegistryValueKind.DWord);
            key.DeleteValue("ProxyServer", throwOnMissingValue: false);
            key.DeleteValue("ProxyOverride", throwOnMissingValue: false);
            _ = InternetSetOptionW(IntPtr.Zero, INTERNET_OPTION_SETTINGS_CHANGED, IntPtr.Zero, 0);
            _ = InternetSetOptionW(IntPtr.Zero, INTERNET_OPTION_REFRESH, IntPtr.Zero, 0);
        }
        catch
        {
            // Best-effort cleanup during exit.
        }
    }

    public static void FlushSystemDnsCache()
    {
        try { _ = DnsFlushResolverCache(); } catch { }
    }

    private static bool IsMatchingProxyServer(string current, string want)
    {
        var cur = current.Trim();
        var target = want.Trim();
        if (string.IsNullOrEmpty(cur) || string.IsNullOrEmpty(target))
            return false;
        if (cur.Equals(target, StringComparison.OrdinalIgnoreCase))
            return true;
        if (!cur.Contains('='))
            return false;
        bool matchedAny = false;
        foreach (var part in cur.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var idx = part.IndexOf('=');
            if (idx <= 0) return false;
            var val = part[(idx + 1)..].Trim();
            if (!val.Equals(target, StringComparison.OrdinalIgnoreCase))
                return false;
            matchedAny = true;
        }
        return matchedAny;
    }

    private static void ApplyWininetDirect()
    {
        IntPtr emptyServer = IntPtr.Zero;
        IntPtr emptyBypass = IntPtr.Zero;
        IntPtr optionsPtr = IntPtr.Zero;
        IntPtr listPtr = IntPtr.Zero;
        try
        {
            emptyServer = Marshal.StringToHGlobalUni("");
            emptyBypass = Marshal.StringToHGlobalUni("");
            var opts = new[]
            {
                new INTERNET_PER_CONN_OPTION { dwOption = INTERNET_PER_CONN_FLAGS, dwValue = PROXY_TYPE_DIRECT },
                new INTERNET_PER_CONN_OPTION { dwOption = INTERNET_PER_CONN_PROXY_SERVER, dwValue = (ulong)emptyServer.ToInt64() },
                new INTERNET_PER_CONN_OPTION { dwOption = INTERNET_PER_CONN_PROXY_BYPASS, dwValue = (ulong)emptyBypass.ToInt64() },
            };
            int optSize = Marshal.SizeOf<INTERNET_PER_CONN_OPTION>();
            optionsPtr = Marshal.AllocHGlobal(optSize * opts.Length);
            for (int i = 0; i < opts.Length; i++)
                Marshal.StructureToPtr(opts[i], IntPtr.Add(optionsPtr, i * optSize), fDeleteOld: false);

            int listSize = Marshal.SizeOf<INTERNET_PER_CONN_OPTION_LIST>();
            var list = new INTERNET_PER_CONN_OPTION_LIST
            {
                dwSize = (uint)listSize,
                pszConnection = IntPtr.Zero,
                dwOptionCount = (uint)opts.Length,
                dwOptionError = 0,
                pOptions = optionsPtr,
            };
            listPtr = Marshal.AllocHGlobal(listSize);
            Marshal.StructureToPtr(list, listPtr, fDeleteOld: false);
            _ = InternetSetOptionW(IntPtr.Zero, INTERNET_OPTION_PER_CONNECTION_OPTION, listPtr, listSize);
        }
        finally
        {
            if (listPtr != IntPtr.Zero) Marshal.FreeHGlobal(listPtr);
            if (optionsPtr != IntPtr.Zero) Marshal.FreeHGlobal(optionsPtr);
            if (emptyBypass != IntPtr.Zero) Marshal.FreeHGlobal(emptyBypass);
            if (emptyServer != IntPtr.Zero) Marshal.FreeHGlobal(emptyServer);
        }
    }

    public static void SyncLaunchAtLogin(bool enabled)
    {
        try
        {
            if (!enabled)
            {
                using var existingKey = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);
                existingKey?.DeleteValue(RunValueName, throwOnMissingValue: false);
                return;
            }

            var exe = Environment.ProcessPath;
            if (string.IsNullOrEmpty(exe) || !File.Exists(exe)) return;

            using var key = Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true);
            key?.SetValue(RunValueName, $"\"{exe}\" --silent");
        }
        catch
        {
            // Surface explicit toggle errors in caller when needed.
        }
    }

    public static void SetLaunchAtLoginOrThrow(bool enabled)
    {
        if (!enabled)
        {
            using var existingKey = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);
            existingKey?.DeleteValue(RunValueName, throwOnMissingValue: false);
            return;
        }

        var exe = Environment.ProcessPath
            ?? throw new InvalidOperationException("Cannot resolve Chaka executable path.");
        using var key = Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true)
            ?? throw new InvalidOperationException("Unable to open Windows Run registry key.");
        key.SetValue(RunValueName, $"\"{exe}\" --silent");
    }

    public static void RegisterUriSchemes()
    {
        try
        {
            var exe = Environment.ProcessPath;
            if (string.IsNullOrEmpty(exe) || !File.Exists(exe)) return;
            foreach (var scheme in new[] { "chaka", "asumi" })
            {
                using var root = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{scheme}");
                root?.SetValue("", $"URL:{scheme} Protocol");
                root?.SetValue("URL Protocol", "");
                using var cmd = root?.CreateSubKey(@"shell\open\command");
                cmd?.SetValue("", $"\"{exe}\" \"%1\"");
            }
        }
        catch
        {
            // Best-effort protocol registration.
        }
    }

    public static void OpenExternalHttps(string? rawUrl)
    {
        if (string.IsNullOrWhiteSpace(rawUrl)) return;
        if (!Uri.TryCreate(rawUrl.Trim(), UriKind.Absolute, out var uri)) return;
        if (!uri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase)
            && !uri.Scheme.Equals("http", StringComparison.OrdinalIgnoreCase))
            return;
        try
        {
            Process.Start(new ProcessStartInfo(uri.ToString()) { UseShellExecute = true });
        }
        catch
        {
            // Ignore shell launch failures.
        }
    }

    public static void CopyToClipboard(string text)
    {
        try
        {
            var pkg = new DataPackage();
            pkg.SetText(text);
            Clipboard.SetContent(pkg);
            Clipboard.Flush();
        }
        catch
        {
            // Ignore transient clipboard contention.
        }
    }

    public static async Task<string?> ReadClipboardTextAsync()
    {
        try
        {
            var view = Clipboard.GetContent();
            if (view.Contains(StandardDataFormats.Text))
                return (await view.GetTextAsync())?.Trim();
        }
        catch
        {
            // Ignore clipboard errors.
        }
        return null;
    }

    public static void ForwardArgsToPrimaryInstance(string[] args)
    {
        try
        {
            var payload = args.Length > 0 ? string.Join("\n", args) : "--activate";
            using var client = new NamedPipeClientStream(".", SingleInstancePipeName, PipeDirection.Out);
            client.Connect(1200);
            var bytes = Encoding.UTF8.GetBytes(payload + "\n");
            client.Write(bytes, 0, bytes.Length);
            client.Flush();
        }
        catch
        {
            // Ignore if primary instance is exiting.
        }
    }

    public static AppWindow ConfigureObsidianWindow(Microsoft.UI.Xaml.Window window, int width, int height, bool canResize = false, bool canMaximize = false)
    {
        var hwnd = WindowNative.GetWindowHandle(window);
        // Enable immersive dark mode & obsidian caption color on Windows 11.
        int dark = 1;
        _ = DwmSetWindowAttribute(hwnd, 20, ref dark, sizeof(int));
        int captionColor = 0x0020130E; // BGR for #0E1320
        _ = DwmSetWindowAttribute(hwnd, 35, ref captionColor, sizeof(int));

        var windowId = Win32Interop.GetWindowIdFromWindow(hwnd);
        var appWindow = AppWindow.GetFromWindowId(windowId);

        var iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "chaka.ico");
        if (File.Exists(iconPath))
            appWindow.SetIcon(iconPath);

        if (appWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.IsResizable = canResize;
            presenter.IsMaximizable = canMaximize;
        }

        if (AppWindowTitleBar.IsCustomizationSupported())
        {
            var tb = appWindow.TitleBar;
            tb.ExtendsContentIntoTitleBar = true;
            tb.ButtonBackgroundColor = Colors.Transparent;
            tb.ButtonInactiveBackgroundColor = Colors.Transparent;
            tb.ButtonForegroundColor = Theme.ChakaColors.Porcelain;
            tb.ButtonHoverBackgroundColor = Theme.ChakaColors.SurfaceHover;
            tb.ButtonHoverForegroundColor = Theme.ChakaColors.Porcelain;
            tb.ButtonPressedBackgroundColor = Theme.ChakaColors.Surface;
            tb.ButtonInactiveForegroundColor = Theme.ChakaColors.Faint;
        }

        var displayArea = DisplayArea.GetFromWindowId(windowId, DisplayAreaFallback.Primary);
        double scale = 1.0;
        try
        {
            var dpi = GetDpiForWindow(hwnd);
            if (dpi > 0) scale = dpi / 96.0;
        }
        catch { }

        int pxW = (int)Math.Round(width * scale);
        int pxH = (int)Math.Round(height * scale);
        appWindow.Resize(new SizeInt32(pxW, pxH));

        var work = displayArea.WorkArea;
        int x = work.X + (work.Width - pxW) / 2;
        int y = work.Y + (work.Height - pxH) / 2;
        appWindow.Move(new PointInt32(Math.Max(work.X, x), Math.Max(work.Y, y)));
        return appWindow;
    }

    public static void BringWindowToFront(Microsoft.UI.Xaml.Window window, AppWindow? appWindow = null)
    {
        var hwnd = WindowNative.GetWindowHandle(window);
        var resolved = appWindow ?? AppWindow.GetFromWindowId(Win32Interop.GetWindowIdFromWindow(hwnd));
        resolved.Show();
        if (resolved.Presenter is OverlappedPresenter presenter && presenter.State == OverlappedPresenterState.Minimized)
            presenter.Restore();
        _ = SetForegroundWindow(hwnd);
        window.Activate();
    }

    public static bool IsWindowVisibleAndActive(AppWindow appWindow, IntPtr hwnd) =>
        appWindow.IsVisible && GetForegroundWindow() == hwnd;

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();
}
