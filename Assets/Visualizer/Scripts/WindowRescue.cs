#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using System.Runtime.InteropServices;
using UnityEngine;

// Okno, které není minimalizované, ale zůstalo mimo obrazovku (Windows tam odkládají minimalizovaná okna, −32000),
// nejde z lišty otevřít ani přepnout na celou obrazovku. Tady se pozná a vrátí na hlavní monitor.
public static class WindowRescue
{
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int left, top, right, bottom; }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int t, uint flags);
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int i);
    [DllImport("kernel32.dll")] static extern uint GetCurrentProcessId();

    static IntPtr hwnd;

    static IntPtr Window()
    {
        if (hwnd != IntPtr.Zero) return hwnd;
        uint me = GetCurrentProcessId();
        IntPtr h = IntPtr.Zero;
        while ((h = FindWindowEx(IntPtr.Zero, h, "UnityWndClass", null)) != IntPtr.Zero)
        {
            GetWindowThreadProcessId(h, out uint pid);
            if (pid == me) return hwnd = h;
        }
        return IntPtr.Zero;
    }

    static bool Lost(IntPtr h)
    {
        if (!IsWindowVisible(h) || IsIconic(h) || !GetWindowRect(h, out RECT r)) return false;
        return WindowPlacement.IsLost(r.left, r.top, r.right - r.left, r.bottom - r.top,
            GetSystemMetrics(76), GetSystemMetrics(77), GetSystemMetrics(78), GetSystemMetrics(79));   // plocha přes všechny monitory
    }

    // Pozice a velikost okna teď nemají smysl (minimalizované nebo ztracené) – neukládat je do nastavení.
    public static bool Unusable()
    {
        IntPtr h = Window();
        return h != IntPtr.Zero && (IsIconic(h) || Lost(h));
    }

    public static bool Minimized()
    {
        IntPtr h = Window();
        return h != IntPtr.Zero && IsIconic(h);
    }

    // Vrací true, když bylo okno ztracené a vrátilo se. w, h = požadovaná velikost obsahu.
    public static bool Check(int w, int h)
    {
        IntPtr win = Window();
        if (win == IntPtr.Zero || !Lost(win)) return false;
        int sw = GetSystemMetrics(0), sh = GetSystemMetrics(1);
        int ow = Mathf.Min(w + 16, sw - 120), oh = Mathf.Min(h + 39, sh - 120);   // + rámeček a titulek
        return SetWindowPos(win, IntPtr.Zero, (sw - ow) / 2, (sh - oh) / 3, ow, oh, 0x0014);   // bez změny pořadí a fokusu
    }
}
#endif
