using UnityEngine;
#if UNITY_STANDALONE_WIN || UNITY_EDITOR
using System;
using System.Runtime.InteropServices;
using Klak.Spout;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Posílá obraz scény přes Spout do VirtualDJ (vlastní přijímač Tools/VdjPlugin), OBS, Resolume a dalších.
// Okno kreslí celý program jako vždy, VirtualDJ dostává zmenšený obraz (640×360 až 1280×720).
//
// Kreslí se jen tehdy, když je to potřeba:
//  • VirtualDJ obraz neukazuje → nic navíc, okno kreslí normálně (přijímač při každém snímku zapíše čas
//    do sdílené paměti „DMX Visualiser VDJ watch“; bez nainstalovaného přijímače se posílá pořád, kvůli OBS).
//  • ukazuje, pohled „jako okno“ → kamera kreslí jednou do textury v rozlišení okna, okno ji zobrazí
//    a pro VirtualDJ se jen zmenší (scéna se nekreslí dvakrát).
//  • ukazuje, pohled „z publika“ → druhá kamera s pevným záběrem kreslí jen malý obraz.
//  • okno je minimalizované → kreslí se jen malý obraz, 30 FPS, nižší priorita procesu (úsporný režim);
//    když se VirtualDJ nedívá, nekreslí se vůbec.
public class SpoutOutput : MonoBehaviour
{
    public const string SenderName = "DMX Visualiser";
    public const int Fps = 30;
    public static readonly Vector2Int[] Sizes = { new Vector2Int(640, 360), new Vector2Int(960, 540), new Vector2Int(1280, 720) };

    // požadované nastavení
    bool wantOn, wantFixed, dirty;
    int wantRes;
    Vector3 wantPos, wantLook;

    // stav
    bool on, fixedView;
    Vector2Int size;
    SpoutSender sender;
    RenderTexture small;     // obraz pro VirtualDJ
    RenderTexture full;      // obraz okna, když se zároveň posílá (jinak null = kamera kreslí rovnou do okna)
    Camera cam, vdjCam;
    bool gate;               // nainstalovaný přijímač → posílat jen, když se VirtualDJ dívá
    bool watched, minimized, applied;
    int mode = -1;
    float nextPoll;

    public bool Sending => on && sender != null;
    public bool Watched => Sending && (!gate || watched);
    public bool Minimized => minimized;
    /// <summary>Textura, kterou má okno zobrazit místo kamery (null = kamera kreslí do okna sama).</summary>
    public Texture ScreenTexture => full;
    public string Info => !Sending ? "" : !Watched ? Loc.T("spoutWaiting") : size.x + "×" + size.y + (minimized ? " • " + Loc.T("spoutEco") : "");

    // Nastavení se projeví v nejbližším LateUpdate (kamera ze SceneBuilderu nemusí při startu ještě existovat)
    public void Apply(bool send, int resolution, bool fixedView, Vector3 fixedPos, Vector3 fixedLook)
    {
        wantOn = send;
        wantRes = Mathf.Clamp(resolution, 0, Sizes.Length - 1);
        wantFixed = fixedView;
        wantPos = fixedPos;
        wantLook = fixedLook;
        dirty = true;
    }

    void LateUpdate()
    {
        if (dirty)
        {
            if (wantOn && Camera.main == null) return;   // počká na kameru
            dirty = false;
            Stop();
            if (wantOn) Begin();
        }
        if (!on) return;
        if (cam == null) { dirty = true; return; }

        if (Time.unscaledTime >= nextPoll)
        {
            nextPoll = Time.unscaledTime + 0.25f;
            watched = VdjWatch.Watching();
            minimized = AppWindow.Minimized();
        }
        UpdateMode();

        // okno se zvětšilo/zmenšilo – textura okna musí mít jeho rozměr
        if (full != null && (full.width != Screen.width || full.height != Screen.height)) { mode = -1; UpdateMode(); }
    }

    void Begin()
    {
        var res = Resources.Load<SpoutResources>("SpoutResources");
        if (res == null) { Debug.LogWarning("Spout: chybí Resources/SpoutResources"); return; }
        cam = Camera.main;
        size = Sizes[wantRes];
        fixedView = wantFixed;
        small = new RenderTexture(size.x, size.y, 24) { name = "SpoutVDJ" };
        small.Create();
        sender = gameObject.AddComponent<SpoutSender>();
        sender.SetResources(res);
        sender.spoutName = SenderName;
        sender.keepAlpha = false;
        sender.captureMethod = CaptureMethod.Texture;
        sender.sourceTexture = small;
        if (fixedView) vdjCam = MakeFixedCamera(cam, wantPos, wantLook);
        gate = VdjInstaller.GetState() == VdjInstaller.State.Installed;
        watched = VdjWatch.Watching();
        minimized = AppWindow.Minimized();
        mode = -1;
        on = true;
        RenderPipelineManager.endCameraRendering += OnCameraRendered;
    }

    // Pevný záběr pro VirtualDJ (jedna z předvoleb pohledu): kopie hlavní kamery včetně nastavení URP
    static Camera MakeFixedCamera(Camera main, Vector3 pos, Vector3 look)
    {
        var go = new GameObject("VDJ Camera");
        var c = go.AddComponent<Camera>();
        c.CopyFrom(main);
        go.transform.position = pos;
        go.transform.LookAt(look);
        var src = main.GetComponent<UniversalAdditionalCameraData>();
        var dst = go.GetComponent<UniversalAdditionalCameraData>();
        if (dst == null) dst = go.AddComponent<UniversalAdditionalCameraData>();
        if (src != null)
        {
            dst.renderPostProcessing = src.renderPostProcessing;
            dst.antialiasing = src.antialiasing;
            dst.renderShadows = src.renderShadows;
        }
        c.enabled = false;
        return c;
    }

    // Režimy: 0 nic navíc, 1 okno přes texturu + zmenšení, 2 okno normálně + pevná kamera do malého,
    //         3 minimalizováno: kreslit jen malý obraz, 4 minimalizováno a nikdo se nedívá: nekreslit nic
    void UpdateMode()
    {
        bool w = !gate || watched;
        int m = minimized ? (w ? 3 : 4) : (!w ? 0 : fixedView ? 2 : 1);
        if (m == mode) return;
        mode = m;

        ReleaseFull();
        cam.targetTexture = null;
        cam.enabled = true;
        if (vdjCam != null) { vdjCam.enabled = false; vdjCam.targetTexture = null; }

        switch (m)
        {
            case 1:
                full = new RenderTexture(Screen.width, Screen.height, 24) { name = "SpoutWindow" };
                full.Create();
                cam.targetTexture = full;
                break;
            case 2:
                vdjCam.targetTexture = small;
                vdjCam.enabled = true;
                break;
            case 3:
                if (vdjCam != null) { cam.enabled = false; vdjCam.targetTexture = small; vdjCam.enabled = true; }
                else cam.targetTexture = small;
                break;
            case 4:
                cam.enabled = false;
                break;
        }
        bool eco = m >= 3;
        Application.targetFrameRate = m == 4 ? 10 : eco ? Fps : 60;
        SetPriority(eco ? System.Diagnostics.ProcessPriorityClass.BelowNormal : System.Diagnostics.ProcessPriorityClass.Normal);
    }

    // Pohled „jako okno“: hotový obraz okna zmenšit pro VirtualDJ
    void OnCameraRendered(ScriptableRenderContext ctx, Camera c)
    {
        if (mode == 1 && c == cam && full != null && small != null) Graphics.Blit(full, small);
    }

    void ReleaseFull()
    {
        if (full == null) return;
        if (cam != null && cam.targetTexture == full) cam.targetTexture = null;
        full.Release();
        Destroy(full);
        full = null;
    }

    void Stop()
    {
        if (on) RenderPipelineManager.endCameraRendering -= OnCameraRendered;
        ReleaseFull();
        if (cam != null) { cam.enabled = true; if (cam.targetTexture == small) cam.targetTexture = null; }
        if (vdjCam != null) Destroy(vdjCam.gameObject);
        vdjCam = null;
        if (sender != null) Destroy(sender);
        sender = null;
        if (small != null) { small.Release(); Destroy(small); small = null; }
        if (on)
        {
            Application.targetFrameRate = 60;
            SetPriority(System.Diagnostics.ProcessPriorityClass.Normal);
        }
        on = false;
        mode = -1;
        cam = null;
    }

    static System.Diagnostics.ProcessPriorityClass lastPriority = System.Diagnostics.ProcessPriorityClass.Normal;
    static void SetPriority(System.Diagnostics.ProcessPriorityClass p)
    {
        if (p == lastPriority) return;
        try { System.Diagnostics.Process.GetCurrentProcess().PriorityClass = p; lastPriority = p; }
        catch (Exception e) { Debug.LogWarning("Spout: prioritu procesu nejde změnit: " + e.Message); }
    }

    void OnDestroy() => Stop();
}

// Čte značku, kterou zapisuje přijímač ve VirtualDJ při každém vykreslení (Tools/VdjPlugin).
static class VdjWatch
{
    const string Name = "DMX Visualiser VDJ watch";
    const uint FILE_MAP_READ = 0x0004;
    static IntPtr map, view;

    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr OpenFileMappingW(uint access, bool inherit, string name);
    [DllImport("kernel32", SetLastError = true)]
    static extern IntPtr MapViewOfFile(IntPtr map, uint access, uint offHigh, uint offLow, UIntPtr bytes);
    [DllImport("kernel32")]
    static extern ulong GetTickCount64();

    // VirtualDJ kreslil náš efekt během poslední 1,5 s
    public static bool Watching()
    {
        try
        {
            if (view == IntPtr.Zero)
            {
                if (map == IntPtr.Zero) map = OpenFileMappingW(FILE_MAP_READ, false, Name);
                if (map == IntPtr.Zero) return false;
                view = MapViewOfFile(map, FILE_MAP_READ, 0, 0, (UIntPtr)8);
                if (view == IntPtr.Zero) return false;
            }
            ulong t = (ulong)Marshal.ReadInt64(view);
            return t != 0 && GetTickCount64() - t < 1500;
        }
        catch { return false; }
    }
}

// Okno aplikace: je minimalizované? a minimalizace při spuštění z VirtualDJ
public static class AppWindow
{
    [DllImport("user32")] static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32")] static extern bool ShowWindow(IntPtr hwnd, int cmd);
    static IntPtr hwnd;

    static IntPtr Handle()
    {
        if (hwnd == IntPtr.Zero)
        {
            try { hwnd = System.Diagnostics.Process.GetCurrentProcess().MainWindowHandle; } catch { }
        }
        return hwnd;
    }

    public static bool Minimized()
    {
#if UNITY_EDITOR
        return false;
#else
        var h = Handle();
        return h != IntPtr.Zero && IsIconic(h);
#endif
    }

    public static void Minimize()
    {
#if !UNITY_EDITOR
        var h = Handle();
        if (h != IntPtr.Zero) ShowWindow(h, 6);   // SW_MINIMIZE
#endif
    }
}
#else
// Quest: Spout není (jen Windows)
public class SpoutOutput : MonoBehaviour
{
    public static readonly Vector2Int[] Sizes = { new Vector2Int(640, 360), new Vector2Int(960, 540), new Vector2Int(1280, 720) };
    public bool Sending => false;
    public bool Watched => false;
    public bool Minimized => false;
    public Texture ScreenTexture => null;
    public string Info => "";
    public void Apply(bool send, int resolution, bool fixedView, Vector3 fixedPos, Vector3 fixedLook) { }
}

public static class AppWindow
{
    public static bool Minimized() => false;
    public static void Minimize() { }
}
#endif
