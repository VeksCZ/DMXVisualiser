using System;
using System.IO;

// Instaluje vlastní přijímač obrazu do VirtualDJ (Tools/VdjPlugin, přibalený ve StreamingAssets/VirtualDJ).
// Nic se nestahuje: knihovna se jen zkopíruje do složky vizualizací VirtualDJ.
// Uživatel pak ve VirtualDJ zvolí video efekt „DMXVisualiserVDJ“ a zapne ho; na pořadí spouštění nezáleží.
public static class VdjInstaller
{
    public const string FileName = "DMXVisualiserVDJ.dll";

    public enum State { Unsupported, NoVirtualDJ, NotInstalled, Outdated, Installed }

#if UNITY_STANDALONE_WIN || UNITY_EDITOR
    static string Source => Path.Combine(UnityEngine.Application.streamingAssetsPath, "VirtualDJ", FileName);

    // Domovská složka VirtualDJ: od verze 8.5 v %LOCALAPPDATA%, starší verze v Dokumentech
    static string Home()
    {
        string local = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VirtualDJ");
        string docs = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "VirtualDJ");
        foreach (var d in new[] { local, docs })
            if (File.Exists(Path.Combine(d, "settings.xml")) || Directory.Exists(Path.Combine(d, "Plugins64")))
                return d;
        return null;
    }

    static string Target(string home) => Path.Combine(home, "Plugins64", "Visualisations", FileName);

    public static State GetState()
    {
        try
        {
            if (!File.Exists(Source)) return State.Unsupported;
            string home = Home();
            if (home == null) return State.NoVirtualDJ;
            string dst = Target(home);
            if (!File.Exists(dst)) return State.NotInstalled;
            return SameFile(Source, dst) ? State.Installed : State.Outdated;
        }
        catch { return State.Unsupported; }
    }

    public static bool VirtualDjRunning()
    {
        try { return System.Diagnostics.Process.GetProcessesByName("virtualdj").Length > 0; }
        catch { return false; }
    }

    // Vrací null při úspěchu, jinak klíč chybové hlášky pro Loc
    public static string Install()
    {
        try
        {
            string home = Home();
            if (home == null) return "vdjNotFound";
            string dst = Target(home);
            // Načtenou knihovnu Windows nedovolí přepsat
            if (File.Exists(dst) && VirtualDjRunning()) return "vdjCloseFirst";
            Directory.CreateDirectory(Path.GetDirectoryName(dst));
            File.Copy(Source, dst, true);
            return null;
        }
        catch (Exception e)
        {
            UnityEngine.Debug.LogWarning("VirtualDJ plugin: " + e.Message);
            return "vdjInstallFailed";
        }
    }

    static bool SameFile(string a, string b)
    {
        var fa = new FileInfo(a);
        var fb = new FileInfo(b);
        if (fa.Length != fb.Length) return false;
        byte[] x = File.ReadAllBytes(a), y = File.ReadAllBytes(b);
        for (int i = 0; i < x.Length; i++) if (x[i] != y[i]) return false;
        return true;
    }
#else
    public static State GetState() => State.Unsupported;
    public static bool VirtualDjRunning() => false;
    public static string Install() => "vdjInstallFailed";
#endif
}
