using UnityEngine;
#if UNITY_STANDALONE_WIN || UNITY_EDITOR
using Klak.Spout;

// Posílá obraz scény přes Spout (sdílení textury přímo na grafické kartě, bez kopírování).
// Ve VirtualDJ ho ukáže vlastní přijímač (Tools/VdjPlugin, instaluje VdjInstaller), dále OBS, Resolume a další.
//  • Posílat obraz: kamera kreslí do okna jako dřív, Spout dostane kopii v rozlišení okna.
//  • Jen posílat obraz: kamera kreslí jen do malého obrazu 640×360 při 30 FPS, okno ukazuje jen náhled,
//    proces běží s nižší prioritou – grafika a procesor zůstanou VirtualDJ.
//    Je-li nainstalovaný náš přijímač pro VirtualDJ, kamera kreslí jen tehdy, když ho VirtualDJ právě ukazuje
//    (přijímač při každém snímku zapíše čas do sdílené paměti „DMX Visualiser VDJ watch“). Jinak nekreslí vůbec.
public class SpoutOutput : MonoBehaviour
{
    public const string SenderName = "DMX Visualiser";
    public const int OnlyW = 640, OnlyH = 360, OnlyFps = 30;

    bool wantOn, wantOnly, dirty;
    bool on, only;
    SpoutSender sender;
    RenderTexture rt;
    Camera cam;
    bool gate;            // čekat na VirtualDJ (je nainstalovaný náš přijímač)
    bool watched = true;  // VirtualDJ obraz právě ukazuje
    float nextPoll;

    public bool Sending => on && sender != null;
    public bool SendOnly => Sending && only;
    public Texture Preview => only ? rt : null;
    public bool Waiting => SendOnly && gate && !watched;   // nekreslí, VirtualDJ se nedívá
    public string Info => !Sending ? "" : only ? (Waiting ? Loc.T("spoutWaiting") : OnlyW + "×" + OnlyH + " • " + OnlyFps + " FPS") : Screen.width + "×" + Screen.height;

    // Nastavení se projeví v nejbližším LateUpdate (kamera ze SceneBuilderu nemusí při startu ještě existovat)
    public void Apply(bool send, bool sendOnly)
    {
        wantOn = send;
        wantOnly = send && sendOnly;
        dirty = true;
    }

    void LateUpdate()
    {
        if (!dirty && (!on || cam != null)) return;
        if (wantOn && Camera.main == null) return;   // počká na kameru
        dirty = false;
        Stop();
        if (!wantOn) return;

        var res = Resources.Load<SpoutResources>("SpoutResources");
        if (res == null) { Debug.LogWarning("Spout: chybí Resources/SpoutResources"); return; }
        cam = Camera.main;
        only = wantOnly;
        sender = gameObject.AddComponent<SpoutSender>();
        sender.SetResources(res);
        sender.spoutName = SenderName;
        sender.keepAlpha = false;
        if (only)
        {
            rt = new RenderTexture(OnlyW, OnlyH, 24) { name = "SpoutOnly" };
            rt.Create();
            cam.targetTexture = rt;
            sender.captureMethod = CaptureMethod.Texture;
            sender.sourceTexture = rt;
            Application.targetFrameRate = OnlyFps;
            SetPriority(System.Diagnostics.ProcessPriorityClass.BelowNormal);
            gate = VdjInstaller.GetState() == VdjInstaller.State.Installed;
            watched = true;
            nextPoll = 0f;
        }
        else
        {
            sender.captureMethod = CaptureMethod.Camera;
            sender.sourceCamera = cam;
        }
        on = true;
    }

    void Stop()
    {
        if (cam != null) cam.enabled = true;
        gate = false;
        watched = true;
        if (sender != null) Destroy(sender);
        sender = null;
        if (cam != null && cam.targetTexture == rt) cam.targetTexture = null;
        if (rt != null) { rt.Release(); Destroy(rt); rt = null; }
        if (on && only)
        {
            Application.targetFrameRate = 60;
            SetPriority(System.Diagnostics.ProcessPriorityClass.Normal);
        }
        on = false;
        only = false;
        cam = null;
    }

    // Jen posílat obraz: kreslit, jen když se VirtualDJ dívá (kontrola 4× za vteřinu)
    void Update()
    {
        if (!SendOnly || !gate || cam == null || Time.unscaledTime < nextPoll) return;
        nextPoll = Time.unscaledTime + 0.25f;
        bool w = VdjWatch.Watching();
        if (w == watched) return;
        watched = w;
        cam.enabled = w;
        Application.targetFrameRate = w ? OnlyFps : 10;   // bez kreslení stačí smyčka 10× za vteřinu
    }

    static void SetPriority(System.Diagnostics.ProcessPriorityClass p)
    {
        try { System.Diagnostics.Process.GetCurrentProcess().PriorityClass = p; }
        catch (System.Exception e) { Debug.LogWarning("Spout: prioritu procesu nejde změnit: " + e.Message); }
    }

    void OnDestroy() => Stop();
}
#else
// Quest: Spout není (jen Windows)
public class SpoutOutput : MonoBehaviour
{
    public bool Sending => false;
    public bool SendOnly => false;
    public Texture Preview => null;
    public string Info => "";
    public void Apply(bool send, bool sendOnly) { }
}
#endif

#if UNITY_STANDALONE_WIN || UNITY_EDITOR
// Čte značku, kterou zapisuje přijímač ve VirtualDJ při každém vykreslení (Tools/VdjPlugin).
static class VdjWatch
{
    const string Name = "DMX Visualiser VDJ watch";
    const uint FILE_MAP_READ = 0x0004;
    static System.IntPtr map, view;

    [System.Runtime.InteropServices.DllImport("kernel32", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
    static extern System.IntPtr OpenFileMappingW(uint access, bool inherit, string name);
    [System.Runtime.InteropServices.DllImport("kernel32", SetLastError = true)]
    static extern System.IntPtr MapViewOfFile(System.IntPtr map, uint access, uint offHigh, uint offLow, System.UIntPtr bytes);
    [System.Runtime.InteropServices.DllImport("kernel32")]
    static extern ulong GetTickCount64();

    // VirtualDJ kreslil náš efekt během poslední 1,5 s
    public static bool Watching()
    {
        try
        {
            if (view == System.IntPtr.Zero)
            {
                if (map == System.IntPtr.Zero) map = OpenFileMappingW(FILE_MAP_READ, false, Name);
                if (map == System.IntPtr.Zero) return false;
                view = MapViewOfFile(map, FILE_MAP_READ, 0, 0, (System.UIntPtr)8);
                if (view == System.IntPtr.Zero) return false;
            }
            ulong t = (ulong)System.Runtime.InteropServices.Marshal.ReadInt64(view);
            return t != 0 && GetTickCount64() - t < 1500;
        }
        catch { return false; }
    }
}
#endif
