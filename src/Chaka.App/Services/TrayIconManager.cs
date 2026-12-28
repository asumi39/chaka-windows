using System.Runtime.InteropServices;
using Chaka.CoreClient;
using Microsoft.UI.Dispatching;

namespace Chaka.App.Services;

/// <summary>
/// Pure Win32 Shell_NotifyIconW system tray manager with 3-state Chakana .ico switching,
/// TaskbarCreated recovery, left-click main window activation, and native context menu
/// (zero WinForms dependency).
/// </summary>
public sealed class TrayIconManager : IDisposable
{
    private const uint WM_NULL = 0x0000;
    private const uint WM_USER = 0x0400;
    private const uint WM_TRAYICON = WM_USER + 42;
    private const uint WM_LBUTTONUP = 0x0202;
    private const uint WM_RBUTTONUP = 0x0205;
    private const uint WM_CONTEXTMENU = 0x007B;
    private const uint WM_DESTROY = 0x0002;

    private const int SM_CXSMICON = 49;
    private const int SM_CYSMICON = 50;

    private const uint NIM_ADD = 0x00000000;
    private const uint NIM_MODIFY = 0x00000001;
    private const uint NIM_DELETE = 0x00000002;
    private const uint NIF_MESSAGE = 0x00000001;
    private const uint NIF_ICON = 0x00000002;
    private const uint NIF_TIP = 0x00000004;

    private const uint IMAGE_ICON = 1;
    private const uint LR_LOADFROMFILE = 0x00000010;
    private const uint LR_DEFAULTSIZE = 0x00000040;

    private const uint MF_STRING = 0x0000;
    private const uint MF_SEPARATOR = 0x0800;
    private const uint MF_CHECKED = 0x0008;
    private const uint MF_GRAYED = 0x0001;
    private const uint TPM_RETURNCMD = 0x0100;
    private const uint TPM_NONOTIFY = 0x0080;
    private const uint TPM_BOTTOMALIGN = 0x0020;

    private const uint CMD_OPEN = 1001;
    private const uint CMD_TOGGLE = 1002;
    private const uint CMD_SMART = 1003;
    private const uint CMD_GLOBAL = 1004;
    private const uint CMD_REFRESH = 1005;
    private const uint CMD_SETTINGS = 1006;
    private const uint CMD_QUIT = 1007;

    private readonly AppStore _store;
    private readonly Action _onOpenMain;
    private readonly Action _onOpenSettings;
    private readonly Action _onQuit;
    private readonly DispatcherQueue? _dispatcher;
    private readonly WndProcDelegate _wndProc;
    private readonly uint _wmTaskbarCreated;

    private IntPtr _hwnd;
    private IntPtr _iconOff;
    private IntPtr _iconProxy;
    private IntPtr _iconTailnet;
    private string _currentState = ProtocolV1.TrayOff;
    private string _currentTooltip = "Chaka";
    private bool _added;
    private bool _disposed;

    public TrayIconManager(
        AppStore store,
        Action onOpenMain,
        Action onOpenSettings,
        Action onQuit,
        DispatcherQueue? dispatcher = null)
    {
        _store = store;
        _onOpenMain = onOpenMain;
        _onOpenSettings = onOpenSettings;
        _onQuit = onQuit;
        _dispatcher = dispatcher ?? DispatcherQueue.GetForCurrentThread();
        _wndProc = WndProc;
        _wmTaskbarCreated = RegisterWindowMessageW("TaskbarCreated");

        LoadIcons();
        CreateHiddenWindow();
        AddOrUpdateIcon(ProtocolV1.TrayOff, "Chaka");
    }

    public void Update(string trayState, string tooltip)
    {
        if (_disposed || _hwnd == IntPtr.Zero) return;
        _currentState = trayState;
        _currentTooltip = tooltip;
        AddOrUpdateIcon(trayState, tooltip);
    }

    private void Dispatch(Action action)
    {
        if (_dispatcher is not null)
            _dispatcher.TryEnqueue(() => action());
        else
            action();
    }

    private void LoadIcons()
    {
        var baseDir = Path.Combine(AppContext.BaseDirectory, "Assets");
        _iconOff = LoadIco(Path.Combine(baseDir, "tray-off.ico"));
        _iconProxy = LoadIco(Path.Combine(baseDir, "tray-proxy.ico"));
        _iconTailnet = LoadIco(Path.Combine(baseDir, "tray-proxy_tailnet.ico"));
        if (_iconOff == IntPtr.Zero)
            _iconOff = LoadIco(Path.Combine(baseDir, "chaka.ico"));
    }

    private static IntPtr LoadIco(string path)
    {
        if (!File.Exists(path)) return IntPtr.Zero;
        int cx = GetSystemMetrics(SM_CXSMICON);
        int cy = GetSystemMetrics(SM_CYSMICON);
        if (cx > 0 && cy > 0)
        {
            var sized = LoadImageW(IntPtr.Zero, path, IMAGE_ICON, cx, cy, LR_LOADFROMFILE);
            if (sized != IntPtr.Zero) return sized;
        }
        return LoadImageW(IntPtr.Zero, path, IMAGE_ICON, 0, 0, LR_LOADFROMFILE | LR_DEFAULTSIZE);
    }

    private void CreateHiddenWindow()
    {
        var clsName = "ChakaTrayWnd_" + Environment.ProcessId;
        var wc = new WNDCLASSEXW
        {
            cbSize = (uint)Marshal.SizeOf<WNDCLASSEXW>(),
            lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_wndProc),
            hInstance = GetModuleHandleW(null),
            lpszClassName = clsName,
        };
        RegisterClassExW(ref wc);
        _hwnd = CreateWindowExW(0, clsName, "ChakaTray", 0, 0, 0, 0, 0, IntPtr.Zero, IntPtr.Zero, wc.hInstance, IntPtr.Zero);
    }

    private void AddOrUpdateIcon(string trayState, string tooltip)
    {
        var icon = trayState switch
        {
            ProtocolV1.TrayProxy => _iconProxy != IntPtr.Zero ? _iconProxy : _iconOff,
            ProtocolV1.TrayProxyTailnet => _iconTailnet != IntPtr.Zero ? _iconTailnet : _iconProxy,
            _ => _iconOff,
        };
        var tip = tooltip.Length > 120 ? tooltip[..120] : tooltip;
        var data = new NOTIFYICONDATAW
        {
            cbSize = (uint)Marshal.SizeOf<NOTIFYICONDATAW>(),
            hWnd = _hwnd,
            uID = 1,
            uFlags = NIF_MESSAGE | NIF_ICON | NIF_TIP,
            uCallbackMessage = WM_TRAYICON,
            hIcon = icon,
            szTip = tip,
        };
        Shell_NotifyIconW(_added ? NIM_MODIFY : NIM_ADD, ref data);
        _added = true;
    }

    private IntPtr WndProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        if (_wmTaskbarCreated != 0 && msg == _wmTaskbarCreated && !_disposed)
        {
            _added = false;
            AddOrUpdateIcon(_currentState, _currentTooltip);
            return IntPtr.Zero;
        }
        if (msg == WM_TRAYICON)
        {
            uint ev = (uint)(lParam.ToInt64() & 0xFFFF);
            if (ev == WM_LBUTTONUP)
            {
                Dispatch(_onOpenMain);
                return IntPtr.Zero;
            }
            if (ev is WM_RBUTTONUP or WM_CONTEXTMENU)
            {
                ShowContextMenu();
                return IntPtr.Zero;
            }
        }
        else if (msg == WM_DESTROY)
        {
            return IntPtr.Zero;
        }
        return DefWindowProcW(hwnd, msg, wParam, lParam);
    }

    private void ShowContextMenu()
    {
        var l10n = _store.L10n;
        var menu = CreatePopupMenu();
        if (menu == IntPtr.Zero) return;
        try
        {
            AppendMenuW(menu, MF_STRING, CMD_OPEN, l10n.Text(L10nKey.OpenMainWindow));
            AppendMenuW(menu, MF_SEPARATOR, 0, null);

            uint toggleFlags = _store.IsBound && !_store.IsBusy ? MF_STRING : MF_STRING | MF_GRAYED;
            AppendMenuW(menu, toggleFlags, CMD_TOGGLE, _store.IsConnected ? l10n.Text(L10nKey.Disconnect) : l10n.Text(L10nKey.Connect));

            var mode = _store.State?.Mode ?? ProtocolV1.ModeRule;
            uint modeBase = _store.IsBound && !_store.IsBusy ? MF_STRING : MF_STRING | MF_GRAYED;
            AppendMenuW(menu, modeBase | (mode == ProtocolV1.ModeRule ? MF_CHECKED : 0), CMD_SMART, l10n.Text(L10nKey.MenuSmartMode));
            AppendMenuW(menu, modeBase | (mode == ProtocolV1.ModeGlobal ? MF_CHECKED : 0), CMD_GLOBAL, l10n.Text(L10nKey.MenuGlobalMode));
            AppendMenuW(menu, modeBase, CMD_REFRESH, l10n.Text(L10nKey.MenuRefreshUsage));

            AppendMenuW(menu, MF_SEPARATOR, 0, null);
            AppendMenuW(menu, MF_STRING, CMD_SETTINGS, l10n.Text(L10nKey.SettingsEllipsis));
            AppendMenuW(menu, MF_STRING, CMD_QUIT, l10n.Text(L10nKey.QuitChaka));

            GetCursorPos(out var pt);
            SetForegroundWindow(_hwnd);
            uint cmd = TrackPopupMenuEx(menu, TPM_RETURNCMD | TPM_NONOTIFY | TPM_BOTTOMALIGN, pt.X, pt.Y, _hwnd, IntPtr.Zero);
            // KB135788: ensure popup menu dismisses cleanly on subsequent clicks.
            PostMessageW(_hwnd, WM_NULL, IntPtr.Zero, IntPtr.Zero);
            switch (cmd)
            {
                case CMD_OPEN: Dispatch(_onOpenMain); break;
                case CMD_TOGGLE: Dispatch(() => _ = _store.ToggleConnectionAsync()); break;
                case CMD_SMART: Dispatch(() => _ = _store.SetModeAsync(ProtocolV1.ModeRule)); break;
                case CMD_GLOBAL: Dispatch(() => _ = _store.SetModeAsync(ProtocolV1.ModeGlobal)); break;
                case CMD_REFRESH: Dispatch(() => _ = _store.RefreshAccountAsync()); break;
                case CMD_SETTINGS: Dispatch(_onOpenSettings); break;
                case CMD_QUIT: Dispatch(_onQuit); break;
            }
        }
        finally
        {
            DestroyMenu(menu);
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_added && _hwnd != IntPtr.Zero)
        {
            var data = new NOTIFYICONDATAW { cbSize = (uint)Marshal.SizeOf<NOTIFYICONDATAW>(), hWnd = _hwnd, uID = 1 };
            Shell_NotifyIconW(NIM_DELETE, ref data);
            _added = false;
        }
        if (_hwnd != IntPtr.Zero)
        {
            DestroyWindow(_hwnd);
            _hwnd = IntPtr.Zero;
        }
        if (_iconOff != IntPtr.Zero) DestroyIcon(_iconOff);
        if (_iconProxy != IntPtr.Zero) DestroyIcon(_iconProxy);
        if (_iconTailnet != IntPtr.Zero) DestroyIcon(_iconTailnet);
    }

    private delegate IntPtr WndProcDelegate(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X; public int Y; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WNDCLASSEXW
    {
        public uint cbSize;
        public uint style;
        public IntPtr lpfnWndProc;
        public int cbClsExtra;
        public int cbWndExtra;
        public IntPtr hInstance;
        public IntPtr hIcon;
        public IntPtr hCursor;
        public IntPtr hbrBackground;
        public string? lpszMenuName;
        public string lpszClassName;
        public IntPtr hIconSm;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NOTIFYICONDATAW
    {
        public uint cbSize;
        public IntPtr hWnd;
        public uint uID;
        public uint uFlags;
        public uint uCallbackMessage;
        public IntPtr hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string szTip;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern bool Shell_NotifyIconW(uint dwMessage, ref NOTIFYICONDATAW lpData);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern ushort RegisterClassExW(ref WNDCLASSEXW lpwcx);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateWindowExW(uint exStyle, string className, string windowName, uint style,
        int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);

    [DllImport("user32.dll")]
    private static extern bool DestroyWindow(IntPtr hwnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr DefWindowProcW(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr LoadImageW(IntPtr hInst, string name, uint type, int cx, int cy, uint fuLoad);

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr hIcon);

    [DllImport("user32.dll")]
    private static extern IntPtr CreatePopupMenu();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool AppendMenuW(IntPtr hMenu, uint flags, uint id, string? text);

    [DllImport("user32.dll")]
    private static extern uint TrackPopupMenuEx(IntPtr hMenu, uint flags, int x, int y, IntPtr hwnd, IntPtr tpmParams);

    [DllImport("user32.dll")]
    private static extern bool DestroyMenu(IntPtr hMenu);

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out POINT pt);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern bool PostMessageW(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint RegisterWindowMessageW(string lpString);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int nIndex);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandleW(string? moduleName);
}
