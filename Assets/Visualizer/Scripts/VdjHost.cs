#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

// Hlídá VirtualDJ, který vizualizér spustil (--vdj). Zavřený VirtualDJ = schovaný vizualizér nemá pro koho běžet.
// Drží se handle procesu, ne jeho číslo – to může Windows po ukončení přidělit jinému programu.
public static class VdjHost
{
    // Po zavření chvíli počkat: VirtualDJ se může hned spustit znovu. Jeho přijímač by nás viděl běžet
    // a novou kopii by nespustil, proto se v té době hledá nový VirtualDJ a pokračuje se s ním.
    const float GraceSeconds = 3f;
    const uint SYNCHRONIZE = 0x00100000, QUERY_LIMITED = 0x1000, WAIT_TIMEOUT = 258;

    [StructLayout(LayoutKind.Sequential)]
    struct BasicInfo { public IntPtr exitStatus, peb, affinity, priority, pid, parentPid; }

    [DllImport("ntdll")] static extern int NtQueryInformationProcess(IntPtr process, int cls, ref BasicInfo info, int size, out int returned);
    [DllImport("kernel32")] static extern IntPtr GetCurrentProcess();
    [DllImport("kernel32")] static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32")] static extern uint WaitForSingleObject(IntPtr h, uint ms);
    [DllImport("kernel32")] static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageNameW(IntPtr h, uint flags, StringBuilder name, ref uint size);

    static IntPtr host;
    static string hostName = "virtualdj";
    static bool started;
    static float goneSince = -1f;

    // true = VirtualDJ skončil a nový se neobjevil. Volat zhruba dvakrát za sekundu.
    public static bool Closed(float now)
    {
        if (!started) { started = true; FindParent(); }
        if (Alive()) { goneSince = -1f; return false; }
        if (goneSince < 0f) goneSince = now;
        return now - goneSince >= GraceSeconds;
    }

    static bool Alive()
    {
        if (host != IntPtr.Zero)
        {
            if (WaitForSingleObject(host, 0) == WAIT_TIMEOUT) return true;
            CloseHandle(host);
            host = IntPtr.Zero;
        }
        bool any = false;
        foreach (var p in Process.GetProcessesByName(hostName))
            using (p)
            {
                any = true;
                if (host == IntPtr.Zero) host = OpenProcess(SYNCHRONIZE, false, (uint)p.Id);
            }
        return any;
    }

    // Vizualizér spouští přijímač přímo z procesu VirtualDJ, takže je to náš rodič
    static void FindParent()
    {
        var bi = new BasicInfo();
        if (NtQueryInformationProcess(GetCurrentProcess(), 0, ref bi, Marshal.SizeOf(typeof(BasicInfo)), out _) != 0) return;
        IntPtr h = OpenProcess(SYNCHRONIZE | QUERY_LIMITED, false, (uint)bi.parentPid.ToInt64());
        if (h == IntPtr.Zero) return;               // už skončil → hledá se podle jména
        var sb = new StringBuilder(1024);
        uint n = (uint)sb.Capacity;
        string name = QueryFullProcessImageNameW(h, 0, sb, ref n) ? Path.GetFileNameWithoutExtension(sb.ToString()) : "";
        // jiný rodič: číslo procesu mezitím dostal cizí program, nebo --vdj spustil někdo ručně
        if (name.IndexOf("virtualdj", StringComparison.OrdinalIgnoreCase) < 0) { CloseHandle(h); return; }
        hostName = name;
        host = h;
    }
}
#else
public static class VdjHost
{
    public static bool Closed(float now) => false;
}
#endif
