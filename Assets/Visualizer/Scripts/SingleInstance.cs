#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using System.Runtime.InteropServices;
using System.Threading;
using UnityEngine;

// Druhá kopie aplikace by sdílela port 6454 i settings.json. Proto smí běžet jen jedna.
// Druhá kopie požádá tu běžící, ať ukáže své okno (může být schovaná jen jako ikona po spuštění z VirtualDJ), a skončí.
// Když běžící kopie neodpoví, protože se zrovna ukončuje (aktualizace), nová počká a převezme její místo
// (nejdéle 6 s, QuitWatchdog starou ukončí do 3 s).
public static class SingleInstance
{
    static Mutex mutex;
    static EventWaitHandle showRequest, shown;      // druhá kopie → první: ukaž okno; první → druhá: hotovo

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern int MessageBox(IntPtr hWnd, string text, string caption, uint type);
    [DllImport("user32.dll")]
    static extern bool AllowSetForegroundWindow(int pid);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Guard()
    {
        try
        {
            mutex = new Mutex(true, "Local\\DMXVisualiser.SingleInstance", out bool created);
            showRequest = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\DMXVisualiser.ShowRequest");
            shown = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\DMXVisualiser.Shown");
            if (created) return;

            if (AppWindow.StartedByVdj)
            {
                // VirtualDJ jinou kopii už má: okno neukazovat, jen tiše skončit
                if (!TakeOver()) Exit();
                return;
            }
            AllowSetForegroundWindow(-1);           // běžící kopie smí své okno dát do popředí
            AppWindow.SetVisible(false);            // prázdné okno druhé kopie nemá co ukazovat
            shown.Reset();
            showRequest.Set();
            if (!TakeOver(shown)) return;
            showRequest.Reset();                    // žádost, kterou si stará kopie už nevyzvedla
            AppWindow.SetVisible(true);
        }
        catch (Exception e) { Debug.LogWarning("Single instance check failed: " + e.Message); AppWindow.SetVisible(!AppWindow.InTray); }
    }

    // true = předchozí kopie skončila a tahle ji nahradí. S potvrzením (answered) se jinak proces ukončí rovnou tady.
    static bool TakeOver(EventWaitHandle answered = null)
    {
        int r;
        try { r = answered == null ? (mutex.WaitOne(6000) ? 0 : WaitHandle.WaitTimeout) : WaitHandle.WaitAny(new WaitHandle[] { mutex, answered }, 6000); }
        catch (AbandonedMutexException) { r = 0; }  // předchozí kopie spadla nebo ji ukončil watchdog
        if (r != WaitHandle.WaitTimeout && r != 1) return true;     // mutex (i opuštěný: 0x80)
        if (answered == null) return false;
        if (r == WaitHandle.WaitTimeout)
        {
            bool cs = Application.systemLanguage == SystemLanguage.Czech || Application.systemLanguage == SystemLanguage.Slovak;
            MessageBox(IntPtr.Zero,
                cs ? "DMX Visualiser už běží, ale neodpovídá. Ukonči ho ve Správci úloh (DMXVisualiser.exe) a spusť znovu." : "DMX Visualiser is already running but does not respond. End DMXVisualiser.exe in Task Manager and start it again.",
                "DMX Visualiser", 0x40);
        }
        Exit();
        return false;
    }

    static void Exit()
    {
        AppWindow.RemoveTrayIcon();                 // Kill by po sobě nechal mrtvou ikonu
        System.Diagnostics.Process.GetCurrentProcess().Kill();
    }

    // Chce druhá kopie, aby se ukázalo okno? Volá se každý snímek, nečeká.
    public static bool ShowRequested() => showRequest != null && showRequest.WaitOne(0);
    public static void ConfirmShown() { if (shown != null) shown.Set(); }
}
#else
public static class SingleInstance
{
    public static bool ShowRequested() => false;
    public static void ConfirmShown() { }
}
#endif
