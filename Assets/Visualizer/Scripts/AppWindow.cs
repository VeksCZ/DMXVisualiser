using UnityEngine;
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using System.Runtime.InteropServices;
using System.Text;
#endif

// Okno aplikace na Windows: je schované nebo minimalizované (kreslí se jen obraz pro VirtualDJ)?
// Při spuštění z VirtualDJ (--vdj) se okno schová hned při startu enginu, aby neproblikl celý program,
// a vizualizér běží jen jako ikona v oznamovací oblasti. Kliknutím na ikonu se okno otevře a ikona zmizí.
public static class AppWindow
{
    public static bool StartedByVdj { get; private set; }
    /// <summary>Uživatel klikl na ikonu – menu má okno ukázat a nastavit jeho režim (celá obrazovka / okno).</summary>
    public static bool OpenRequested { get; set; }
    public static bool InTray { get; private set; }

#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSplashScreen)]
    static void EarlyHide()
    {
        StartedByVdj = Array.IndexOf(Environment.GetCommandLineArgs(), "--vdj") >= 0;
        if (!StartedByVdj) return;
        var h = Handle();
        if (h != IntPtr.Zero) ShowWindow(h, SW_HIDE);
        AddTrayIcon(h);
    }

    const int SW_HIDE = 0, SW_SHOW = 5, SW_RESTORE = 9;

    [DllImport("user32")] static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32")] static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32")] static extern bool ShowWindow(IntPtr hwnd, int cmd);
    [DllImport("user32")] static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetClassNameW(IntPtr hwnd, StringBuilder name, int max);
    delegate bool EnumProc(IntPtr hwnd, IntPtr lParam);
    [DllImport("user32")] static extern bool EnumWindows(EnumProc proc, IntPtr lParam);
    [DllImport("kernel32")] static extern uint GetCurrentProcessId();

    static IntPtr hwnd;

    // Okno Unity (UnityWndClass) tohoto procesu – funguje i pro schované okno (MainWindowHandle ne)
    static IntPtr Handle()
    {
        if (hwnd != IntPtr.Zero) return hwnd;
        uint me = GetCurrentProcessId();
        EnumWindows(FindUnityWindow, (IntPtr)me);
        return hwnd;
    }

    [AOT.MonoPInvokeCallback(typeof(EnumProc))]
    static bool FindUnityWindow(IntPtr h, IntPtr lParam)
    {
        GetWindowThreadProcessId(h, out uint pid);
        if (pid != (uint)lParam) return true;
        var sb = new StringBuilder(64);
        GetClassNameW(h, sb, sb.Capacity);
        if (sb.ToString() != "UnityWndClass") return true;
        hwnd = h;
        return false;
    }

    public static bool Minimized()
    {
        var h = Handle();
        return h != IntPtr.Zero && (IsIconic(h) || !IsWindowVisible(h));
    }

    // Unity okno při startu může ukázat znovu – dokud je program jen ikona, držet ho schované
    public static void KeepHidden()
    {
        if (!InTray) return;
        var h = Handle();
        if (h != IntPtr.Zero && IsWindowVisible(h)) ShowWindow(h, SW_HIDE);
    }

    public static void SetVisible(bool visible)
    {
        var h = Handle();
        if (h != IntPtr.Zero) ShowWindow(h, visible ? SW_SHOW : SW_HIDE);
    }

    // Ukázat okno (z ikony, z lišty nebo zpod jiných oken) a ikonu odebrat – dál už je program normálně na liště
    public static void Show()
    {
        RemoveTrayIcon();
        var h = Handle();
        if (h == IntPtr.Zero) return;
        ShowWindow(h, SW_SHOW);
        if (IsIconic(h)) ShowWindow(h, SW_RESTORE);     // jinak by maximalizované okno zmenšilo
        SetForegroundWindow(h);
    }

    // ---------------- ikona v oznamovací oblasti ----------------

    const uint NIM_ADD = 0, NIM_DELETE = 2, NIF_MESSAGE = 1, NIF_ICON = 2, NIF_TIP = 4;
    const uint WM_APP_TRAY = 0x8000 + 1;
    const uint WM_LBUTTONUP = 0x0202, WM_LBUTTONDBLCLK = 0x0203, WM_RBUTTONUP = 0x0205;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct NOTIFYICONDATAW
    {
        public uint cbSize;
        public IntPtr hWnd;
        public uint uID;
        public uint uFlags;
        public uint uCallbackMessage;
        public IntPtr hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string szTip;
        public uint dwState;
        public uint dwStateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string szInfo;
        public uint uVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string szInfoTitle;
        public uint dwInfoFlags;
        public Guid guidItem;
        public IntPtr hBalloonIcon;
    }

    delegate IntPtr WndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct WNDCLASSEXW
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
        public string lpszMenuName;
        public string lpszClassName;
        public IntPtr hIconSm;
    }

    [DllImport("shell32", CharSet = CharSet.Unicode)] static extern bool Shell_NotifyIconW(uint msg, ref NOTIFYICONDATAW data);
    [DllImport("shell32", CharSet = CharSet.Unicode)] static extern IntPtr ExtractIconW(IntPtr hInst, string file, int index);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandleW(string name);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern ushort RegisterClassExW(ref WNDCLASSEXW wc);
    [DllImport("user32", CharSet = CharSet.Unicode)]
    static extern IntPtr CreateWindowExW(uint exStyle, string cls, string name, uint style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr param);
    [DllImport("user32")] static extern IntPtr DefWindowProcW(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    static WndProc trayProc;   // držet odkaz, jinak ho GC uklidí a Windows zavolá neplatnou adresu
    static IntPtr trayWnd;
    static NOTIFYICONDATAW tray;

    static void AddTrayIcon(IntPtr appWindow)
    {
        try
        {
            IntPtr inst = GetModuleHandleW(null);
            trayProc = TrayWndProc;
            var wc = new WNDCLASSEXW
            {
                cbSize = (uint)Marshal.SizeOf(typeof(WNDCLASSEXW)),
                lpfnWndProc = Marshal.GetFunctionPointerForDelegate(trayProc),
                hInstance = inst,
                lpszClassName = "DMXVisualiserTray",
            };
            RegisterClassExW(ref wc);
            // okno jen pro zprávy (HWND_MESSAGE = -3); zprávy rozešle smyčka Unity na hlavním vlákně
            trayWnd = CreateWindowExW(0, "DMXVisualiserTray", "", 0, 0, 0, 0, 0, (IntPtr)(-3), IntPtr.Zero, inst, IntPtr.Zero);
            if (trayWnd == IntPtr.Zero) return;

            string exe = System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName;
            tray = new NOTIFYICONDATAW
            {
                cbSize = (uint)Marshal.SizeOf(typeof(NOTIFYICONDATAW)),
                hWnd = trayWnd,
                uID = 1,
                uFlags = NIF_MESSAGE | NIF_ICON | NIF_TIP,
                uCallbackMessage = WM_APP_TRAY,
                hIcon = ExtractIconW(inst, exe, 0),
                szTip = "DMX Visualiser",
                szInfo = "",
                szInfoTitle = "",
            };
            InTray = Shell_NotifyIconW(NIM_ADD, ref tray);
            Debug.Log("Tray icon: " + InTray + ", window " + appWindow);
            if (InTray) Application.quitting += RemoveTrayIcon;
            else ShowWindow(appWindow, SW_SHOW);   // bez ikony by se okno nedalo otevřít
        }
        catch (Exception e)
        {
            Debug.LogWarning("Tray: " + e.Message);
            if (appWindow != IntPtr.Zero) ShowWindow(appWindow, SW_SHOW);
        }
    }

    [AOT.MonoPInvokeCallback(typeof(WndProc))]
    static IntPtr TrayWndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        if (msg == WM_APP_TRAY)
        {
            uint m = (uint)lParam.ToInt64() & 0xFFFF;
            if (m == WM_LBUTTONUP || m == WM_LBUTTONDBLCLK || m == WM_RBUTTONUP) OpenRequested = true;
            return IntPtr.Zero;
        }
        return DefWindowProcW(hWnd, msg, wParam, lParam);
    }

    public static void RemoveTrayIcon()
    {
        if (!InTray) return;
        InTray = false;
        Shell_NotifyIconW(NIM_DELETE, ref tray);
    }
#else
    public static bool Minimized() => false;
    public static void Show() { }
    public static void KeepHidden() { }
#endif
}
