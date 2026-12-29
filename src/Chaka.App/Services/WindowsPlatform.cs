using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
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

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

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
