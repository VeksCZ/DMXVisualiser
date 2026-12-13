using UnityEngine;
#if UNITY_STANDALONE_WIN || UNITY_EDITOR
using Klak.Spout;

// Posílá obraz scény přes Spout (sdílení textury přímo na grafické kartě, bez kopírování).
// Ve VirtualDJ ho ukáže vlastní přijímač (Tools/VdjPlugin, instaluje VdjInstaller), dále OBS, Resolume a další.
//  • Posílat obraz: kamera kreslí do okna jako dřív, Spout dostane kopii v rozlišení okna.
//  • Jen posílat obraz: kamera kreslí jen do malého obrazu 640×360 při 30 FPS, okno ukazuje jen náhled,
//    proces běží s nižší prioritou – grafika a procesor zůstanou VirtualDJ.
public class SpoutOutput : MonoBehaviour
{
    public const string SenderName = "DMX Visualiser";
    public const int OnlyW = 640, OnlyH = 360, OnlyFps = 30;

    bool wantOn, wantOnly, dirty;
    bool on, only;
    SpoutSender sender;
    RenderTexture rt;
    Camera cam;

    public bool Sending => on && sender != null;
    public bool SendOnly => Sending && only;
    public Texture Preview => only ? rt : null;
    public string Info => !Sending ? "" : only ? OnlyW + "×" + OnlyH + " • " + OnlyFps + " FPS" : Screen.width + "×" + Screen.height;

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
