using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

// Rozhraní aplikace (IMGUI): strohá horní lišta, ovládací panel, dialog Nastavení,
// nápověda, aktualizace a stavová lišta. Ve fullscreenu lišta zmizí, panel zůstane.
public partial class VisualizerMenu : MonoBehaviour
{
    SceneBuilder scene;
    DmxPatch patch;
    ArtNetReceiver artnet;
    Updater updater;
    QuestTools quest;          // jen Windows: instalace a nastavení Quest aplikace přes ADB
    SpoutOutput spout;         // obraz přes Spout (VirtualDJ, OBS…), jen Windows
    bool questDetected;
    VisualizerSettings s;

    bool uiVisible = true;
    int openMenu = -1;
    Rect dropRect;
    readonly Rect[] menuLabelRects = new Rect[3];
    string msg;
    float msgTime;

    // Okna
    const int WinPanel = 0, WinSettings = 1, WinControls = 2, WinUpdates = 3, WinAbout = 4, WinMonitor = 5;
    readonly bool[] winOpen = new bool[6];
    readonly Rect[] winRect = new Rect[6];

    // Dialog Nastavení – rozpracované hodnoty, potvrdí se OK / Použít
    int settingsTab;
    bool stEn, stStatus, stUpdates, stSpout;
    int stSpoutRes, stSpoutView = -1;
    bool startedByVdj;         // spuštěno z VirtualDJ (--vdj): posílat obraz i bez nastavení, okno jen jako ikona
    VdjInstaller.State vdjState = VdjInstaller.State.Unsupported;   // přijímač ve VirtualDJ, zjišťuje se při otevření nastavení
    List<FixtureEntry> stFixtures;
    readonly List<string> eName = new List<string>();
    readonly List<string> eUni = new List<string>();
    readonly List<string> eAddr = new List<string>();
    readonly List<int> eMode = new List<int>();
    readonly List<bool> eCustom = new List<bool>();
    readonly List<string[]> ePos = new List<string[]>();   // x, y, z, rx, ry, rz
    readonly List<bool> eOn = new List<bool>();
    readonly List<string> eOffset = new List<string>();
    readonly List<string> eTiltOffset = new List<string>();
    readonly List<bool> eInvPan = new List<bool>();
    readonly List<bool> eInvTilt = new List<bool>();
    int selFixture;
    Rect selectPopupRect;
    string[] selectModes;
    int selectIndex, selectFor;
    Vector2 lightsScroll, detailScroll, pickScroll;
    bool rigDirty;                 // seznam v dialogu se změnil – náhled ve scéně postavit znovu
    int popup;                     // 0 = nic, 1 = režim kanálů, 2 = přidat světlo, 3 = import sestavy, 4 = projekt SoundSwitche
    Rect popupAnchor;
    string rigName = "";
    string[] rigFiles;
    string settingsError;

    struct Cam { public string key; public Vector3 pos, look; }
    Cam[] cams;

    int lastPackets;
    float ppsTimer, pps, fps;

    float k = 1f;
    bool stylesReady;
    GUIStyle sBar, sBarItem, sDrop, sDropItem, sWin, sWinTitle, sClose, sMin, sMini, sLabel, sHead, sDim, sWarn, sButton, sBig, sTab, sField, sToggle, sStatus, sListItem, sSelect, sDot;
    string[] winTitles = new string[6];
    Texture2D tBar, tDrop, tWin, tHover, tOn, tStatus, tTabOn, tCloseHover;

    bool IsFullscreen => Screen.fullScreenMode != FullScreenMode.Windowed;
    float BarH => IsFullscreen ? 0f : 26 * k;
    float StatusH => s.showStatusBar ? 24 * k : 0f;

    // ------------------------------------------------------------------

    void Start()
    {
        scene = GetComponent<SceneBuilder>();
        patch = GetComponent<DmxPatch>();
        artnet = GetComponent<ArtNetReceiver>();
        updater = GetComponent<Updater>();
        if (updater == null) updater = gameObject.AddComponent<Updater>();
#if UNITY_STANDALONE_WIN
        quest = GetComponent<QuestTools>();
        if (quest == null) quest = gameObject.AddComponent<QuestTools>();
#endif
        s = VisualizerSettings.Load();
        Loc.En = s.language == "en";
        scene.roomLight = s.roomLight;

        Application.runInBackground = true;
        Application.targetFrameRate = VRRig.IsVR ? -1 : 60;   // v brýlích určuje snímky headset (72–120 Hz)

        scene.SetRoom(s.roomWidth, s.roomDepth, s.roomHeight);
        BuildCameras();
        spout = gameObject.AddComponent<SpoutOutput>();
        startedByVdj = AppWindow.StartedByVdj;
        ApplySpout();
        if (!VRRig.IsVR) VdjInstaller.RefreshPath();

        ApplyToPatch();
        if (patch != null && s.hazeDensity >= 0f) patch.hazeDensity = Mathf.Clamp01(s.hazeDensity);
        if (scene != null && s.sceneHaze >= 0f) scene.haze = Mathf.Clamp(s.sceneHaze, 0f, 3f);
        if (s.checkUpdatesOnStart && updater != null) updater.StartupCheck();
        winOpen[WinPanel] = s.panelOpen;
        if (VRRig.IsVR) { uiVisible = false; return; }   // v brýlích se 2D menu nekreslí (VR menu přijde zvlášť)
        SetCamera(s.cameraPreset);
        if (!AppWindow.InTray) ApplyWindowMode();   // schované v ikoně: okno nastavit, až ho uživatel otevře
    }

    void ApplyWindowMode()
    {
        if (s.fullscreen) GoFullscreen();
        else if (!Application.isEditor) Screen.SetResolution(s.windowWidth, s.windowHeight, FullScreenMode.Windowed);
        if (WindowFeatures) StartCoroutine(RestoreWindow());
    }

    void Update()
    {
        // Spuštěno z VirtualDJ a schované v ikoně: okno otevře kliknutí na ikonu nebo další ruční spuštění programu
        bool secondCopy = SingleInstance.ShowRequested();
        if (AppWindow.OpenRequested || secondCopy)
        {
            AppWindow.OpenRequested = false;
            bool wasInTray = AppWindow.InTray;
            AppWindow.Show();
            if (wasInTray && !VRRig.IsVR) ApplyWindowMode();
            if (secondCopy) SingleInstance.ConfirmShown();
        }
        AppWindow.KeepHidden();
        QuitWithVirtualDj();
        fps = Mathf.Lerp(fps, 1f / Mathf.Max(Time.unscaledDeltaTime, 0.001f), 0.05f);
        ppsTimer += Time.unscaledDeltaTime;
        if (ppsTimer >= 1f && artnet != null)
        {
            pps = (artnet.packetsReceived - lastPackets) / ppsTimer;
            lastPackets = artnet.packetsReceived;
            ppsTimer = 0f;
        }

        RescueWindow();
        UpdateMonitor();

        if (GUIUtility.keyboardControl != 0) return;   // píše se do textového pole
#if ENABLE_INPUT_SYSTEM
        var kb = Keyboard.current;
        if (kb == null) return;
        if (kb.hKey.wasPressedThisFrame) uiVisible = !uiVisible;
        if (kb.f11Key.wasPressedThisFrame) ToggleFullscreen();
        if (kb.f12Key.wasPressedThisFrame) TakeScreenshot();
        if (kb.f5Key.wasPressedThisFrame) ToggleDemo();
        if (kb.f10Key.wasPressedThisFrame) ToggleFreeze();
        if (kb.f6Key.wasPressedThisFrame) AddHaze(-0.1f);
        if (kb.f7Key.wasPressedThisFrame) AddHaze(0.1f);
        if (kb.f8Key.wasPressedThisFrame) AddRoomLight(-0.1f);
        if (kb.f9Key.wasPressedThisFrame) AddRoomLight(0.1f);
        if (kb.escapeKey.wasPressedThisFrame) EscapePressed();
        if (kb.digit1Key.wasPressedThisFrame) SetCamera(0);
        if (kb.digit2Key.wasPressedThisFrame) SetCamera(1);
        if (kb.digit3Key.wasPressedThisFrame) SetCamera(2);
        if (kb.digit4Key.wasPressedThisFrame) SetCamera(3);
#else
        if (Input.GetKeyDown(KeyCode.H)) uiVisible = !uiVisible;
        if (Input.GetKeyDown(KeyCode.F11)) ToggleFullscreen();
        if (Input.GetKeyDown(KeyCode.F12)) TakeScreenshot();
        if (Input.GetKeyDown(KeyCode.F5)) ToggleDemo();
        if (Input.GetKeyDown(KeyCode.F10)) ToggleFreeze();
        if (Input.GetKeyDown(KeyCode.F6)) AddHaze(-0.1f);
        if (Input.GetKeyDown(KeyCode.F7)) AddHaze(0.1f);
        if (Input.GetKeyDown(KeyCode.F8)) AddRoomLight(-0.1f);
        if (Input.GetKeyDown(KeyCode.F9)) AddRoomLight(0.1f);
        if (Input.GetKeyDown(KeyCode.Escape)) EscapePressed();
        for (int i = 0; i < 4; i++) if (Input.GetKeyDown(KeyCode.Alpha1 + i)) SetCamera(i);
#endif
    }

    void EscapePressed()
    {
        if (openMenu >= 0) { openMenu = -1; return; }
        if (winOpen[WinSettings]) ApplyVisibility();     // zavření bez uložení vrátí zatržítka
        bool closed = false;
        for (int i = 1; i < winOpen.Length; i++) if (winOpen[i]) { winOpen[i] = false; closed = true; }
        if (!closed && IsFullscreen) ToggleFullscreen();
    }

    // ------------------------------------------------------------------
    // Akce

    void ApplyToPatch()
    {
        if (patch == null) return;
        patch.fixtures = CloneList(s.fixtures);
        patch.hazeBuildRate = s.hazeBuildRate;
        patch.hazeDecay = s.hazeDecay;
        patch.holdSeconds = s.dataHold;
        if (scene != null) scene.Rebuild(patch.fixtures);
    }

    // Uložený stav → scéna (po zavření dialogu bez uložení)
    void ApplyVisibility()
    {
        if (scene == null || patch == null) return;
        ShowRoom(s.roomWidth, s.roomDepth, s.roomHeight);
        rigDirty = false;
        scene.Rebuild(patch.fixtures);
    }

    // Okamžitý náhled dialogu ve scéně (Zrušit vrátí uložený stav)
    void PreviewVisibility()
    {
        if (scene == null || stFixtures == null) return;
        for (int i = 0; i < stFixtures.Count; i++) stFixtures[i].hidden = !eOn[i];
        bool same = !rigDirty && scene.instances.Count == stFixtures.Count;
        for (int i = 0; same && i < stFixtures.Count; i++) same = scene.instances[i].entry == stFixtures[i];
        if (!same)
        {
            for (int i = 0; i < stFixtures.Count; i++) stFixtures[i].mode = eMode[i];
            scene.Rebuild(stFixtures);
            rigDirty = false;
            return;
        }
        for (int i = 0; i < stFixtures.Count; i++) scene.SetVisible(i, eOn[i]);
        scene.FinishVisibility();
    }

    void CloseSettingsWithoutSaving()
    {
        winOpen[WinSettings] = false;
        popup = 0;
        ApplyVisibility();
    }

    static List<FixtureEntry> CloneList(List<FixtureEntry> src)
    {
        var l = new List<FixtureEntry>();
        foreach (var f in src) if (f != null) l.Add(f.Clone());
        return l;
    }

    void OpenSettings()
    {
        stEn = Loc.En;
        stStatus = s.showStatusBar;
        stUpdates = s.checkUpdatesOnStart;
        stSpout = s.spoutSend; stSpoutRes = s.spoutRes; stSpoutView = s.spoutView;
        vdjState = VdjInstaller.GetState();
        stFixtures = CloneList(s.fixtures);
        LoadEditor();
        LoadRoomEditor();
        settingsError = null;
        rigDirty = true;
        popup = 0;
        OpenWindow(WinSettings);
        PreviewVisibility();   // náhled pracuje s kopií z dialogu
    }

    static string Num(float v) => v.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);

    void LoadEditor()
    {
        eName.Clear(); eUni.Clear(); eAddr.Clear(); eMode.Clear(); eOn.Clear(); eOffset.Clear(); eTiltOffset.Clear(); eInvPan.Clear(); eInvTilt.Clear();
        eCustom.Clear(); ePos.Clear();
        foreach (var f in stFixtures) AddEditorRow(f);
        selFixture = Mathf.Clamp(selFixture, 0, Mathf.Max(0, stFixtures.Count - 1));
        popup = 0;
    }

    void AddEditorRow(FixtureEntry f, int at = -1)
    {
        if (at < 0) at = eName.Count;
        eName.Insert(at, f.name);
        eUni.Insert(at, f.universe.ToString());
        eAddr.Insert(at, f.address.ToString());
        eMode.Insert(at, f.mode);
        eOn.Insert(at, !f.hidden);
        eOffset.Insert(at, f.panOffset.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture));
        eTiltOffset.Insert(at, f.tiltOffset.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture));
        eInvPan.Insert(at, f.invertPan);
        eInvTilt.Insert(at, f.invertTilt);
        eCustom.Insert(at, f.customPos);
        ePos.Insert(at, new[] { Num(f.pos.x), Num(f.pos.y), Num(f.pos.z), Num(f.rot.x), Num(f.rot.y), Num(f.rot.z) });
    }

    void RemoveEditorRow(int i)
    {
        stFixtures.RemoveAt(i);
        eName.RemoveAt(i); eUni.RemoveAt(i); eAddr.RemoveAt(i); eMode.RemoveAt(i); eOn.RemoveAt(i); eOffset.RemoveAt(i);
        eTiltOffset.RemoveAt(i); eInvPan.RemoveAt(i); eInvTilt.RemoveAt(i); eCustom.RemoveAt(i); ePos.RemoveAt(i);
    }

    void MoveEditorRow(int i, int d)
    {
        int j = i + d;
        if (j < 0 || j >= stFixtures.Count) return;
        var f = stFixtures[i];
        // zachovat rozepsané hodnoty
        RemoveRowInto(i, out string n, out string u, out string a, out int m, out bool on, out string po, out string to, out bool ip, out bool it, out bool cu, out string[] ps);
        stFixtures.Insert(j, f);
        eName.Insert(j, n); eUni.Insert(j, u); eAddr.Insert(j, a); eMode.Insert(j, m); eOn.Insert(j, on); eOffset.Insert(j, po);
        eTiltOffset.Insert(j, to); eInvPan.Insert(j, ip); eInvTilt.Insert(j, it); eCustom.Insert(j, cu); ePos.Insert(j, ps);
        selFixture = j;
        rigDirty = true;
        PreviewVisibility();
    }

    void RemoveRowInto(int i, out string n, out string u, out string a, out int m, out bool on, out string po, out string to, out bool ip, out bool it, out bool cu, out string[] ps)
    {
        n = eName[i]; u = eUni[i]; a = eAddr[i]; m = eMode[i]; on = eOn[i]; po = eOffset[i]; to = eTiltOffset[i];
        ip = eInvPan[i]; it = eInvTilt[i]; cu = eCustom[i]; ps = ePos[i];
        RemoveEditorRow(i);
    }

    // Nové světlo podle profilu: za vybrané, první volná adresa (v plném universe 1 až v dalším)
    void AddFixture(FixtureProfile p)
    {
        var f = new FixtureEntry(p.id, p.Label, 1);
        if (!p.IsProp)
        {
            var used = new List<AddressFinder.Block>();
            for (int i = 0; i < stFixtures.Count; i++)
            {
                int ch = EditorChannels(i);
                if (ch > 0 && int.TryParse(eUni[i], out int u) && int.TryParse(eAddr[i], out int a))
                    used.Add(new AddressFinder.Block(u, a, ch));
            }
            AddressFinder.Find(used, p.Channels(0), out f.universe, out f.address);
        }
        int at = stFixtures.Count == 0 ? 0 : Mathf.Clamp(selFixture + 1, 0, stFixtures.Count);
        stFixtures.Insert(at, f);
        AddEditorRow(f, at);
        selFixture = at;
        rigDirty = true;
        PreviewVisibility();
    }

    // Zkontroluje a uloží vše z dialogu. Vrací true, když se povedlo.
    bool ApplySettings()
    {
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        for (int i = 0; i < stFixtures.Count; i++)
        {
            var f = stFixtures[i];
            var p = f.Profile;
            int ch = p == null || p.IsProp ? 0 : p.Channels(eMode[i]);
            string nm = string.IsNullOrWhiteSpace(eName[i]) ? (p != null ? p.Label : f.profile) : eName[i].Trim();
            if (ch > 0)
            {
                if (!int.TryParse(eUni[i], out int u) || u < 1 || u > UniverseStore.MaxUniverses) { settingsError = Loc.F("errUniverse", nm); settingsTab = 1; selFixture = i; return false; }
                if (!int.TryParse(eAddr[i], out int a) || a < 1 || a + ch - 1 > 512) { settingsError = Loc.F("errAddress", nm, 513 - ch); settingsTab = 1; selFixture = i; return false; }
                f.universe = u; f.address = a;
            }
            if (!TryDeg(eOffset[i], out float po) || po < -540f || po > 540f)
            { settingsError = Loc.F("errOffset", nm); settingsTab = 1; selFixture = i; return false; }
            if (!TryDeg(eTiltOffset[i], out float to) || to < -270f || to > 270f)
            { settingsError = Loc.F("errTiltOffset", nm); settingsTab = 1; selFixture = i; return false; }
            var v = new float[6];
            for (int k = 0; k < 6; k++)
                if (!TryDeg(ePos[i][k], out v[k]) || Mathf.Abs(v[k]) > (k < 3 ? 50f : 360f))
                { if (eCustom[i]) { settingsError = Loc.F("errPos", nm); settingsTab = 1; selFixture = i; return false; } v[k] = 0f; }
            f.name = nm; f.mode = eMode[i]; f.hidden = !eOn[i];
            f.panOffset = po; f.tiltOffset = to; f.invertPan = eInvPan[i]; f.invertTilt = eInvTilt[i];
            f.customPos = eCustom[i];
            f.pos = new Vector3(v[0], v[1], v[2]);
            f.rot = new Vector3(v[3], v[4], v[5]);
        }
        s.fixtures = CloneList(stFixtures);
        s.showStatusBar = stStatus;
        s.checkUpdatesOnStart = stUpdates;
        s.spoutSend = stSpout; s.spoutRes = stSpoutRes; s.spoutView = stSpoutView;
        s.roomWidth = stRoomW; s.roomDepth = stRoomD; s.roomHeight = stRoomH;
        s.roomName = stRoomName.Trim();
        ShowRoom(stRoomW, stRoomD, stRoomH);
        ApplySpout();
        Loc.En = stEn;
        s.language = stEn ? "en" : "cs";
        ApplyToPatch();
        s.Save();
        // dialog dál pracuje s vlastní kopií (scéna teď ukazuje uložený stav)
        stFixtures = CloneList(s.fixtures);
        rigDirty = true;
        settingsError = null;
        Flash(Loc.T("saved"));
        return true;
    }

    int EditorChannels(int i)
    {
        var p = stFixtures[i].Profile;
        return p == null || p.IsProp ? 0 : p.Channels(eMode[i]);
    }

    string Overlap(int i)
    {
        int ch = EditorChannels(i);
        if (ch == 0) return null;
        if (!int.TryParse(eUni[i], out int u) || !int.TryParse(eAddr[i], out int a)) return null;
        int end = a + ch - 1;
        for (int j = 0; j < stFixtures.Count; j++)
        {
            int ch2 = j == i ? 0 : EditorChannels(j);
            if (ch2 == 0) continue;
            if (!int.TryParse(eUni[j], out int u2) || !int.TryParse(eAddr[j], out int a2) || u2 != u) continue;
            int end2 = a2 + ch2 - 1;
            if (a <= end2 && a2 <= end) return eName[j];
        }
        return null;
    }

    void SetCamera(int i)
    {
        if (cams == null || i < 0 || i >= cams.Length) return;
        if (VRRig.Instance != null) { VRRig.Instance.Teleport(cams[i].pos, cams[i].look); s.cameraPreset = i; return; }
        var cam = Camera.main;
        if (cam == null) return;
        cam.transform.position = cams[i].pos;
        cam.transform.LookAt(cams[i].look);
        var fly = cam.GetComponent<FlyCamera>();
        if (fly != null) fly.SyncAngles();
        s.cameraPreset = i;
    }

    // Fullscreen vždy v nativním rozlišení monitoru; ovládací panel zůstane otevřený.
    void GoFullscreen()
    {
        if (!IsFullscreen && Screen.width >= 640 && Screen.height >= 360) { s.windowWidth = Screen.width; s.windowHeight = Screen.height; }
        var d = Display.main;
        int w = d.systemWidth > 0 ? d.systemWidth : Screen.currentResolution.width;
        int h = d.systemHeight > 0 ? d.systemHeight : Screen.currentResolution.height;
        if (WindowFeatures)
        {
            // celá obrazovka na monitoru, kde okno právě je (ne vždy na hlavním)
            var cur = Screen.mainWindowDisplayInfo;
            if (cur.width > 0 && cur.height > 0) { w = cur.width; h = cur.height; }
        }
        Screen.SetResolution(w, h, FullScreenMode.FullScreenWindow);
        s.fullscreen = true;
        openMenu = -1;
        winOpen[WinPanel] = true;
    }

    void GoWindowed()
    {
        Screen.SetResolution(s.windowWidth, s.windowHeight, FullScreenMode.Windowed);
        s.fullscreen = false;
    }

    void ToggleFullscreen()
    {
        if (IsFullscreen) GoWindowed();
        else { CaptureWindow(); GoFullscreen(); }     // monitor a pozici uložit, až když okno opouštíme (ne při startu – to by přepsalo uložený monitor)
        s.Save();
    }

    // Zmrazit scénu: data se nepřebírají a čas stojí (blikání, rotace, pohyb hlav) – kamera se hýbe dál. Hodí se na screenshot.
    void ToggleFreeze()
    {
        if (patch == null || VRRig.IsVR) return;
        patch.frozen = !patch.frozen;
        Time.timeScale = patch.frozen ? 0f : 1f;
        Flash(Loc.T(patch.frozen ? "frozenOn" : "frozenOff"));
    }

    void TogglePanel()
    {
        if (winOpen[WinPanel] && s.panelMinimized) s.panelMinimized = false;   // sbalený → rozbalit
        else winOpen[WinPanel] = !winOpen[WinPanel];
        s.panelOpen = winOpen[WinPanel];
        s.Save();
    }

    void ToggleMonitor()
    {
        if (winOpen[WinMonitor]) winOpen[WinMonitor] = false;
        else OpenWindow(WinMonitor);
    }

    void OpenWindow(int w)
    {
        winOpen[w] = true;
        if (winRect[w].width < 1)
        {
            float width = w == WinSettings ? 720 : w == WinMonitor ? 760 : w == WinPanel ? 340 : 440;
            float x = w == WinPanel ? 16 * k : 380 * k;
            winRect[w] = new Rect(x, 40 * k, width * k, 10);
        }
        if (w == WinUpdates && (updater.state == Updater.State.Idle || updater.state == Updater.State.Error)) updater.Check();
        GUI.FocusWindow(10 + w);
    }

    void Flash(string m) { msg = m; msgTime = Time.unscaledTime; }

    void CaptureHaze()
    {
        if (s == null) return;
        if (patch != null) s.hazeDensity = patch.hazeDensity;
        if (scene != null) s.sceneHaze = scene.haze;
    }

    // Vizualizér, který spustil VirtualDJ a uživatel ho neotevřel (je pořád jen ikona), skončí spolu s VirtualDJ.
    float nextHostCheck;
    void QuitWithVirtualDj()
    {
        if (!AppWindow.StartedByVdj || !AppWindow.InTray || Time.unscaledTime < nextHostCheck) return;
        nextHostCheck = Time.unscaledTime + 0.5f;
        if (!VdjHost.Closed(Time.unscaledTime)) return;
        nextHostCheck = float.MaxValue;
        Debug.Log("VirtualDJ skončil – schovaný vizualizér se ukončuje.");
        Quit();
    }

    void Quit()
    {
        CaptureHaze();
        CaptureWindow();
        s.Save();
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    void OnApplicationQuit()
    {
        if (s != null) { CaptureHaze(); CaptureWindow(); s.Save(); }
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        // Pojistka: nastavení je uložené – kdyby se ukončování Unity zaseklo (vlákna, sokety, ovladač GPU),
        // proces se po 3 s ukončí sám, aby Windows nehlásily „program neodpovídá“.
        new System.Threading.Thread(() =>
        {
            System.Threading.Thread.Sleep(3000);
            try { System.Diagnostics.Process.GetCurrentProcess().Kill(); } catch { }
        }) { IsBackground = true, Name = "QuitWatchdog" }.Start();
#endif
    }

    // ------------------------------------------------------------------
    // Menu

    struct Item { public string label, shortcut; public bool check, separator; public Action action; }
    static Item It(string label, Action a, string sc = null, bool check = false) => new Item { label = label, action = a, shortcut = sc, check = check };
    static Item Sep() => new Item { separator = true };

    string[] MenuTitles => new[] { Loc.T("file"), Loc.T("view"), Loc.T("help") };

    List<Item> MenuItems(int m)
    {
        var l = new List<Item>();
        switch (m)
        {
            case 0:
                l.Add(It(Loc.T("settingsMenu"), OpenSettings));
                if (!VRRig.IsVR) l.Add(It(Loc.T("screenshot"), TakeScreenshot, "F12"));
                if (DisplayCount() > 1) l.Add(It(Loc.T("nextMonitor"), MoveToNextDisplay));
                l.Add(Sep());
                l.Add(It(Loc.T("quit"), Quit, "Alt+F4"));
                break;
            case 1:
                l.Add(It(Loc.T("panelMenu"), TogglePanel, null, winOpen[WinPanel]));
                l.Add(It(Loc.T("monitorMenu"), ToggleMonitor, null, winOpen[WinMonitor]));
                l.Add(It(Loc.T("fullscreen"), ToggleFullscreen, "F11", IsFullscreen));
                l.Add(It(Loc.T("freeze"), ToggleFreeze, "F10", patch != null && patch.frozen));
                break;
            case 2:
                l.Add(It(Loc.T("controlsMenu"), () => OpenWindow(WinControls)));
                l.Add(It(Loc.T("updatesMenu"), () => { OpenWindow(WinUpdates); updater.Check(); }));
                if (ErrorLog.Dir != null) l.Add(It(Loc.T("errorLogMenu"), () => OpenFolder(ErrorLog.Dir)));
                l.Add(Sep());
                l.Add(It(Loc.T("aboutMenu"), () => OpenWindow(WinAbout)));
                break;
        }
        return l;
    }

    // ------------------------------------------------------------------
    // Styly

    static Texture2D Tex(Color c)
    {
        var t = new Texture2D(1, 1, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
        t.SetPixel(0, 0, c);
        t.Apply();
        return t;
    }

    void EnsureStyles()
    {
        float nk = Screen.dpi > 0 ? Mathf.Clamp(Screen.dpi / 96f, 1f, 2f) : 1f;
        if (stylesReady && Mathf.Approximately(nk, k) && tBar != null) return;
        k = nk;
        stylesReady = true;

        tBar = Tex(new Color(0.11f, 0.11f, 0.13f, 1f));
        tDrop = Tex(new Color(0.15f, 0.15f, 0.18f, 1f));
        tWin = Tex(new Color(0.09f, 0.09f, 0.11f, 0.97f));
        tHover = Tex(new Color(0.22f, 0.42f, 0.70f, 1f));
        tOn = Tex(new Color(0.22f, 0.22f, 0.26f, 1f));
        tStatus = Tex(new Color(0.08f, 0.08f, 0.10f, 0.92f));
        tTabOn = Tex(new Color(0.18f, 0.45f, 0.75f, 1f));
        tCloseHover = Tex(new Color(0.75f, 0.2f, 0.2f, 1f));

        var text = new Color(0.93f, 0.93f, 0.95f);
        var dim = new Color(0.64f, 0.66f, 0.72f);
        int fs = Mathf.RoundToInt(13 * k);

        sBar = new GUIStyle(); sBar.normal.background = tBar;
        sBarItem = new GUIStyle { fontSize = fs, alignment = TextAnchor.MiddleCenter, padding = new RectOffset((int)(10 * k), (int)(10 * k), 0, 0) };
        sBarItem.normal.textColor = text;
        sBarItem.hover.background = sBarItem.onNormal.background = sBarItem.onHover.background = tOn;
        sBarItem.hover.textColor = sBarItem.onNormal.textColor = sBarItem.onHover.textColor = Color.white;

        sDrop = new GUIStyle(); sDrop.normal.background = tDrop;
        sDropItem = new GUIStyle { fontSize = fs, alignment = TextAnchor.MiddleLeft, padding = new RectOffset((int)(10 * k), (int)(10 * k), 0, 0) };
        sDropItem.normal.textColor = text;
        sDropItem.hover.background = tHover; sDropItem.hover.textColor = Color.white;

        sWin = new GUIStyle { fontSize = fs + 1, fontStyle = FontStyle.Bold, alignment = TextAnchor.UpperLeft };
        sWin.normal.background = sWin.onNormal.background = tWin;
        sWin.normal.textColor = sWin.onNormal.textColor = text;
        sWin.border = new RectOffset(2, 2, 2, 2);
        sWin.padding = new RectOffset((int)(12 * k), (int)(12 * k), (int)(42 * k), (int)(12 * k));
        sWinTitle = new GUIStyle { fontSize = fs + 1, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
        sWinTitle.normal.textColor = text;

        sClose = new GUIStyle { fontSize = Mathf.RoundToInt(16 * k), alignment = TextAnchor.MiddleCenter };
        sClose.normal.textColor = dim;
        sClose.hover.textColor = Color.white; sClose.hover.background = tCloseHover;
        sMin = new GUIStyle(sClose);
        sMin.hover.background = tOn;
        sMini = new GUIStyle { fontSize = Mathf.RoundToInt(18 * k), alignment = TextAnchor.MiddleCenter };
        sMini.normal.background = tWin; sMini.normal.textColor = text;
        sMini.hover.background = tHover; sMini.hover.textColor = Color.white;

        sLabel = new GUIStyle(GUI.skin.label) { fontSize = fs, wordWrap = true };
        sLabel.normal.textColor = text;
        sHead = new GUIStyle(sLabel) { fontStyle = FontStyle.Bold };
        sDim = new GUIStyle(sLabel) { fontSize = Mathf.RoundToInt(12 * k) };
        sDim.normal.textColor = dim;
        sWarn = new GUIStyle(sLabel);
        sWarn.normal.textColor = new Color(1f, 0.9f, 0.62f);   // světlá jantarová – červená se na tmavém pozadí špatně četla
        sButton = new GUIStyle(GUI.skin.button) { fontSize = fs, fixedHeight = 26 * k };
        sBig = new GUIStyle(sButton) { fixedHeight = 32 * k, fontStyle = FontStyle.Bold };
        sTab = new GUIStyle(sButton);
        sTab.onNormal.background = sTab.onHover.background = sTab.onActive.background = tTabOn;
        sTab.onNormal.textColor = sTab.onHover.textColor = Color.white;
        sField = new GUIStyle(GUI.skin.textField) { fontSize = fs, fixedHeight = 22 * k };
        sToggle = new GUIStyle(GUI.skin.toggle) { fontSize = fs };
        sToggle.normal.textColor = sToggle.onNormal.textColor = text;
        sToggle.hover.textColor = sToggle.onHover.textColor = Color.white;

        sListItem = new GUIStyle(sDropItem) { fixedHeight = 24 * k };
        sListItem.onNormal.background = sListItem.onHover.background = sListItem.onActive.background = tTabOn;
        sListItem.onNormal.textColor = sListItem.onHover.textColor = Color.white;
        sDot = new GUIStyle { fontSize = fs, alignment = TextAnchor.MiddleCenter, fixedHeight = 24 * k };
        sDot.normal.textColor = Color.white;
        sSelect = new GUIStyle(GUI.skin.button) { fontSize = fs, alignment = TextAnchor.MiddleLeft, fixedHeight = 24 * k, padding = new RectOffset((int)(8 * k), (int)(8 * k), 0, 0) };

        sStatus = new GUIStyle { fontSize = Mathf.RoundToInt(12 * k), alignment = TextAnchor.MiddleLeft, padding = new RectOffset((int)(10 * k), (int)(10 * k), 0, 0), richText = true };
        sStatus.normal.background = tStatus;
        sStatus.normal.textColor = new Color(0.82f, 0.83f, 0.87f);
    }

    // ------------------------------------------------------------------
    // Kreslení

    void OnGUI()
    {
        EnsureStyles();
        DrawSpoutScreen();
        if (!uiVisible) return;
        var e = Event.current;

        if (openMenu >= 0 && e.type == EventType.MouseDown && !dropRect.Contains(e.mousePosition) && !new Rect(0, 0, Screen.width, BarH).Contains(e.mousePosition))
            openMenu = -1;

        string[] titles = { Loc.T("panelTitle"), Loc.T("settingsTitle"), Loc.T("controlsTitle"), Loc.T("updatesTitle"), Loc.T("aboutTitle"), Loc.T("monitorTitle") };
        winTitles = titles;
        for (int w = 0; w < winOpen.Length; w++)
        {
            if (!winOpen[w]) continue;
            if (winRect[w].width < 1) OpenWindow(w);
            if (w == WinPanel && s.panelMinimized)
            {
                // sbalený panel = jen malé tlačítko v rohu
                var mini = new Rect(8 * k, BarH + 8 * k, 34 * k, 30 * k);
                if (GUI.Button(mini, new GUIContent("≡", Loc.T("panelTitle")), sMini)) { s.panelMinimized = false; s.Save(); }
                continue;
            }
            winRect[w] = GUILayout.Window(10 + w, winRect[w], DrawWindow, GUIContent.none, sWin);
            winRect[w].x = Mathf.Clamp(winRect[w].x, 0, Screen.width - 60 * k);
            winRect[w].y = Mathf.Clamp(winRect[w].y, BarH, Mathf.Max(BarH, Screen.height - StatusH - 40 * k));
        }

        DrawStatusBar();
        if (!IsFullscreen) DrawMenuBar();

        if (openMenu >= 0 && !IsFullscreen)
        {
            var items = MenuItems(openMenu);
            float itemH = 24 * k, w = 260 * k, h = 8 * k;
            foreach (var it in items) h += it.separator ? 9 * k : itemH;
            dropRect = new Rect(menuLabelRects[openMenu].x, BarH, w, h);
            GUI.Window(99, dropRect, id => DrawDropdown(items, itemH, w), GUIContent.none, sDrop);
            GUI.BringWindowToFront(99);
        }

        if (!string.IsNullOrEmpty(msg) && Time.unscaledTime - msgTime < 3f)
        {
            var c = new GUIContent(msg);
            var sz = sStatus.CalcSize(c);
            GUI.Label(new Rect(Screen.width - sz.x - 16 * k, BarH + 8 * k, sz.x, 26 * k), c, sStatus);
        }
    }

    void DrawMenuBar()
    {
        GUI.Box(new Rect(0, 0, Screen.width, BarH), GUIContent.none, sBar);
        float x = 4 * k;
        var titles = MenuTitles;
        for (int i = 0; i < titles.Length; i++)
        {
            var c = new GUIContent(titles[i]);
            float w = sBarItem.CalcSize(c).x;
            var r = new Rect(x, 0, w, BarH);
            menuLabelRects[i] = r;
            bool on = openMenu == i;
            if (GUI.Toggle(r, on, c, sBarItem) != on) openMenu = on ? -1 : i;
            if (openMenu >= 0 && openMenu != i && Event.current.type == EventType.Repaint && r.Contains(Event.current.mousePosition)) openMenu = i;
            x += w;
        }
        var right = new GUIContent("DMX Visualiser " + Application.version);
        var rs = sDim.CalcSize(right);
        GUI.Label(new Rect(Screen.width - rs.x - 10 * k, (BarH - rs.y) * 0.5f, rs.x, rs.y), right, sDim);
    }

    void DrawDropdown(List<Item> items, float itemH, float w)
    {
        float y = 4 * k;
        foreach (var it in items)
        {
            if (it.separator)
            {
                GUI.DrawTexture(new Rect(8 * k, y + 4 * k, w - 16 * k, 1), tOn);
                y += 9 * k;
                continue;
            }
            var r = new Rect(0, y, w, itemH);
            if (GUI.Button(r, (it.check ? "✓  " : "     ") + it.label, sDropItem))
            {
                openMenu = -1;
                it.action?.Invoke();
            }
            if (!string.IsNullOrEmpty(it.shortcut))
            {
                var sc = new GUIContent(it.shortcut);
                var ss = sDim.CalcSize(sc);
                GUI.Label(new Rect(w - ss.x - 12 * k, y + (itemH - ss.y) * 0.5f, ss.x, ss.y), sc, sDim);
            }
            y += itemH;
        }
    }

    // Když se zároveň posílá do VirtualDJ, kamera kreslí do textury – okno ji tu zobrazí (pod menu)
    void DrawSpoutScreen()
    {
        if (spout == null || Event.current.type != EventType.Repaint) return;
        var tex = spout.ScreenTexture;
        if (tex != null) GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), tex, ScaleMode.StretchToFill, false);
    }

    // Spout podle nastavení (a při spuštění z VirtualDJ vždy zapnutý)
    void ApplySpout()
    {
        if (spout == null || VRRig.IsVR) return;
        bool fixedView = cams != null && s.spoutView >= 0 && s.spoutView < cams.Length;
        var c = fixedView ? cams[s.spoutView] : default;
        spout.Apply(s.spoutSend || startedByVdj, s.spoutRes, fixedView, c.pos, c.look);
    }

    // Na celé obrazovce je lišta schovaná a vysune se, až myš dojede ke spodnímu okraji
    float statusShow = 1f;

    void DrawStatusBar()
    {
        if (!s.showStatusBar) return;
        if (!IsFullscreen) statusShow = 1f;
        else if (Event.current.type == EventType.Repaint)
        {
            bool near = Event.current.mousePosition.y >= Screen.height - StatusH * 1.5f;
            statusShow = Mathf.MoveTowards(statusShow, near ? 1f : 0f, Time.unscaledDeltaTime * 6f);
        }
        if (statusShow <= 0.001f) return;
        bool has = artnet != null && artnet.HasData;
        bool demo = patch != null && patch.forceDemo;
        string state = demo ? "<color=#f0b040>◐ " + Loc.T("demo") + "</color>"
                     : !has ? "<color=#f0b040>◐ " + Loc.T("noData").ToUpper() + "</color>" : "<color=#4be07a>● " + Loc.T("live") + "</color>";

        var unis = new SortedSet<int>();
        if (patch != null) foreach (var f in patch.fixtures) unis.Add(f.universe);

        string src = has ? Loc.T("source") + ": " + artnet.lastProtocol + " " + artnet.lastSender + "  •  " + Mathf.RoundToInt(pps) + " pkt/s"
                         : Loc.T("source") + ": " + Loc.T("noData");
        if (patch != null && patch.frozen) state = "<color=#6cc4ff>❄ " + Loc.T("frozen") + "</color>";
        string text = state
            + "    " + src
            + "    |    " + Loc.T("listen") + ": " + (artnet != null ? artnet.bindInfo : "-")
            + "    |    " + Loc.T("universe") + ": " + string.Join(", ", unis)
            + "    |    " + Loc.T("camera") + ": " + Loc.T(cams[Mathf.Clamp(s.cameraPreset, 0, cams.Length - 1)].key)
            + "    |    Haze " + HazePercent() + " %"
            + (spout != null && spout.Sending ? "    |    Spout " + spout.Info : "")
            + "    |    " + Mathf.RoundToInt(fps) + " FPS";
        GUI.Label(new Rect(0, Screen.height - StatusH * statusShow, Screen.width, StatusH), text, sStatus);
    }

    bool LiveData => artnet != null && artnet.HasData && patch != null && !patch.forceDemo;
    int HazePercent() => Mathf.RoundToInt((LiveData ? patch.hazeDensity : scene.haze / 3f) * 100);

    void DrawWindow(int id)
    {
        int w = id - 10;
        // titulek kreslíme sami – vestavěný titulek okna se překrýval s obsahem
        GUI.Label(new Rect(12 * k, 6 * k, winRect[w].width - 50 * k, 24 * k), winTitles[w], sWinTitle);
        GUI.DrawTexture(new Rect(0, 32 * k, winRect[w].width, 1), tOn);
        if (GUI.Button(new Rect(winRect[w].width - 30 * k, 4 * k, 26 * k, 24 * k), "×", sClose))
        {
            winOpen[w] = false;
            if (w == WinPanel) { s.panelOpen = false; s.Save(); }
            if (w == WinSettings) ApplyVisibility();
        }
        if (w == WinPanel && GUI.Button(new Rect(winRect[w].width - 58 * k, 4 * k, 26 * k, 24 * k), "–", sMin))
        {
            s.panelMinimized = true;
            s.Save();
        }

        switch (w)
        {
            case WinPanel: DrawPanel(); break;
            case WinSettings: DrawSettings(); break;
            case WinControls: GUILayout.Label(Loc.T("controlsText"), sLabel); break;
            case WinUpdates: DrawUpdates(); break;
            case WinMonitor: DrawMonitor(); break;
            case WinAbout: GUILayout.Label(Loc.F("aboutText", Application.version), sLabel); break;
        }
        GUI.DragWindow(new Rect(0, 0, 10000, 30 * k));
    }

    // ---- API pro VR menu (VRMenu) ----
    public VisualizerSettings Settings => s;
    public bool HasArtNet => artnet != null && artnet.HasData;
    public bool DemoForced => patch != null && patch.forceDemo;
    public string Sender => artnet != null ? artnet.lastSender : "";
    public float PacketsPerSec => pps;
    public float Fps => fps;
    public int HazePct => HazePercent();
    public int RoomLightPct => Mathf.RoundToInt(s.roomLight * 100);
    public void AddRoomLight(float d) { s.roomLight = Mathf.Clamp01(s.roomLight + d); scene.roomLight = s.roomLight; s.Save(); }
    public int CameraCount => cams != null ? cams.Length : 0;
    public int CurrentCamera => s != null ? s.cameraPreset : 0;
    public string CameraName(int i) => Loc.T(cams[i].key);
    public void ToggleDemo() { if (patch != null) patch.forceDemo = !patch.forceDemo; }
    public void GoToCamera(int i) { SetCamera(i); s.Save(); }
    public void AddHaze(float d)
    {
        if (LiveData) patch.hazeDensity = Mathf.Clamp01(patch.hazeDensity + d);
        else scene.haze = Mathf.Clamp(scene.haze + d * 3f, 0f, 3f);
    }

    // „Aktuální pozice ze SS = střed parketu“ pro všechny hlavy najednou. Vrací počet nakalibrovaných světel.
    public int CalibrateAllToCenter()
    {
        if (patch == null || scene == null || !HasArtNet) return 0;
        int n = 0;
        for (int i = 0; i < s.fixtures.Count; i++)
        {
            var f = s.fixtures[i];
            if (f == null || f.hidden || !f.HasMovers) continue;
            if (patch.SolveOffsets(i, f, scene.danceFloorCenter, out float po, out float to))
            {
                f.panOffset = Mathf.Round(po);
                f.tiltOffset = Mathf.Round(to);
                n++;
            }
        }
        if (n > 0) { ApplyToPatch(); s.Save(); }
        return n;
    }

    // ---- Ovládací panel ----
    // Příčina, proč nechodí data (prázdné, když chodí nebo běží demo)
    string DiagnosisText()
    {
        if (artnet == null || (patch != null && patch.forceDemo)) return null;
        switch (artnet.Diagnose())
        {
            case NetIssue.PortBusy: return Loc.T("diagPortBusy");
            case NetIssue.NoInterface: return Loc.T("diagNoInterface");
            case NetIssue.Waiting: return Loc.T("diagWaiting");
            case NetIssue.NoTraffic: return Loc.T("diagNoTraffic");
            case NetIssue.PolledNoData: return Loc.T("diagPolled");
            case NetIssue.Stopped: return Loc.T("diagStopped");
            default: return null;
        }
    }

    void DrawPanel()
    {
        bool has = artnet != null && artnet.HasData;
        bool demo = patch != null && patch.forceDemo;
        string st = demo ? "<color=#f0b040>◐</color> " + Loc.T("demoManual")
                  : has ? "<color=#4be07a>●</color> " + Loc.F("liveFrom", artnet.lastSender)
                  : "<color=#f0b040>◐</color> " + Loc.T("demoRunning");
        var rich = new GUIStyle(sLabel) { richText = true };
        GUILayout.Label(st, rich);
        string diag = DiagnosisText();
        if (diag != null) GUILayout.Label(diag, sWarn);
        if (updater != null && updater.state == Updater.State.Available)
            if (GUILayout.Button(Loc.F("updateAvailable", updater.latestVersion), sButton)) OpenWindow(WinUpdates);
        GUILayout.Space(8 * k);

        GUILayout.Label(Loc.T("camera") + "  (1–4)", sHead);
        GUILayout.BeginHorizontal();
        for (int i = 0; i < cams.Length; i++)
            if (GUILayout.Toggle(s.cameraPreset == i, Loc.T(cams[i].key), sTab) && s.cameraPreset != i) SetCamera(i);
        GUILayout.EndHorizontal();
        GUILayout.Space(10 * k);

        if (LiveData)
        {
            GUILayout.Label(Loc.F("hazeLive", HazePercent()), sHead);
            patch.hazeDensity = GUILayout.HorizontalSlider(patch.hazeDensity, 0f, 1f);
        }
        else
        {
            GUILayout.Label(Loc.F("hazeDemo", HazePercent()), sHead);
            scene.haze = GUILayout.HorizontalSlider(scene.haze, 0f, 3f);
        }
        GUILayout.Label(Loc.F("roomLight", RoomLightPct), sHead);
        s.roomLight = GUILayout.HorizontalSlider(s.roomLight, 0f, 1f);
        scene.roomLight = s.roomLight;
        GUILayout.Space(12 * k);

        if (patch != null)
        {
            if (GUILayout.Button(patch.forceDemo ? Loc.T("stopDemo") : Loc.T("startDemo"), sBig)) patch.forceDemo = !patch.forceDemo;
            if (!has && !patch.forceDemo) GUILayout.Label(Loc.T("demoHint"), sDim);
        }
        GUILayout.Space(6 * k);
        if (GUILayout.Button(IsFullscreen ? Loc.T("exitFullscreen") + "  (F11)" : Loc.T("fullscreen") + "  (F11)", sButton)) ToggleFullscreen();
    }

    // ---- Nastavení ----
    void DrawSettings()
    {
        // Otevřená nabídka leží nad ostatními prvky – klik do ní musí dostat ona, ne prvek pod ní
        var ev0 = Event.current;
        if (settingsTab == 1 && popup != 0 && selectPopupRect.Contains(ev0.mousePosition)
            && (ev0.type == EventType.MouseDown || ev0.type == EventType.MouseUp || ev0.type == EventType.ScrollWheel))
        {
            DrawPopup();
            if (ev0.type != EventType.Used) ev0.Use();
        }
        GUILayout.BeginHorizontal();
        if (GUILayout.Toggle(settingsTab == 0, Loc.T("tabGeneral"), sTab)) settingsTab = 0;
        if (GUILayout.Toggle(settingsTab == 1, Loc.T("tabLights"), sTab)) settingsTab = 1;
        if (GUILayout.Toggle(settingsTab == 4, Loc.T("tabRoom"), sTab)) settingsTab = 4;
        if (GUILayout.Toggle(settingsTab == 2, Loc.T("tabArtNet"), sTab)) settingsTab = 2;
        if (quest != null && GUILayout.Toggle(settingsTab == 3, Loc.T("tabQuest"), sTab)) settingsTab = 3;
        GUILayout.EndHorizontal();
        GUILayout.Space(10 * k);

        // Klik mimo rozbalený select ho zavře
        var ev = Event.current;
        if (popup != 0 && ev.type == EventType.MouseDown && !selectPopupRect.Contains(ev.mousePosition) && !FromScreen(popupAnchor).Contains(ev.mousePosition))
            popup = 0;

        // Obsah záložky má pevnou výšku – tlačítka jsou vždy na stejném místě vpravo dole
        GUILayout.BeginVertical(GUILayout.Height(520 * k));
        if (settingsTab == 0)
        {
            GUILayout.Label(Loc.T("language"), sHead);
            GUILayout.BeginHorizontal();
            if (GUILayout.Toggle(!stEn, "Čeština", sTab)) stEn = false;
            if (GUILayout.Toggle(stEn, "English", sTab)) stEn = true;
            GUILayout.EndHorizontal();
            GUILayout.Space(10 * k);
            stStatus = GUILayout.Toggle(stStatus, " " + Loc.T("showStatusBar"), sToggle);
            stUpdates = GUILayout.Toggle(stUpdates, " " + Loc.T("checkUpdatesOnStart"), sToggle);
#if UNITY_STANDALONE_WIN || UNITY_EDITOR
            GUILayout.Space(14 * k);
            GUILayout.Label(Loc.T("spoutHead"), sHead);
            stSpout = GUILayout.Toggle(stSpout, " " + Loc.T("spoutSend"), sToggle);
            if (stSpout)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(Loc.T("spoutRes"), sLabel, GUILayout.Width(200 * k));
                for (int i = 0; i < SpoutOutput.Sizes.Length; i++)
                    if (GUILayout.Toggle(stSpoutRes == i, SpoutOutput.Sizes[i].x + "×" + SpoutOutput.Sizes[i].y, sTab) && stSpoutRes != i) stSpoutRes = i;
                GUILayout.FlexibleSpace();
                GUILayout.EndHorizontal();
                GUILayout.BeginHorizontal();
                GUILayout.Label(Loc.T("spoutView"), sLabel, GUILayout.Width(200 * k));
                if (GUILayout.Toggle(stSpoutView < 0, Loc.T("spoutViewWindow"), sTab) && stSpoutView >= 0) stSpoutView = -1;
                for (int i = 0; i < CameraCount; i++)
                    if (GUILayout.Toggle(stSpoutView == i, CameraName(i), sTab) && stSpoutView != i) stSpoutView = i;
                GUILayout.FlexibleSpace();
                GUILayout.EndHorizontal();
                GUILayout.Label(Loc.T("spoutEcoHint"), sDim);
            }
            DrawVdjPlugin();
#endif
        }
        else if (settingsTab == 1)
        {
            DrawLightsEditor();
        }
        else if (settingsTab == 4)
        {
            DrawRoom();
        }
        else if (settingsTab == 3 && quest != null)
        {
            DrawQuest();
        }
        else
        {
            bool has = artnet != null && artnet.HasData;
            if (artnet != null)
            {
                GUILayout.Label(has ? Loc.F("receivingFrom", artnet.lastSender) : Loc.T("noData"), sHead);
                GUILayout.Label(Loc.F("packetsInfo", artnet.packetsReceived, Mathf.RoundToInt(pps)), sLabel);
                GUILayout.Label(Loc.T("listen") + ": " + artnet.bindInfo, sLabel);
                GUILayout.Label(Loc.F("pollReplies", artnet.pollsAnswered), sLabel);
                GUILayout.Label(Loc.F("protocolInfo", string.IsNullOrEmpty(artnet.lastProtocol) ? "-" : artnet.lastProtocol, artnet.ActiveUniverses, artnet.sacnPackets), sLabel);
                string diag = DiagnosisText();
                if (diag != null) GUILayout.Label(diag, sWarn);
                if (artnet.droppedPackets > 0) GUILayout.Label(Loc.F("droppedInfo", artnet.droppedPackets), sWarn);
            }
            GUILayout.Space(8 * k);
            GUILayout.Label(Loc.F("dataHold", Mathf.RoundToInt(s.dataHold)), sHead);
            s.dataHold = Mathf.Round(GUILayout.HorizontalSlider(s.dataHold, 0f, 30f));
            if (patch != null) patch.holdSeconds = s.dataHold;
            GUILayout.Label(Loc.T("dataHoldHint"), sDim);
            GUILayout.Space(8 * k);
            GUILayout.Label(Loc.T("artnetHint"), sDim);
        }

        GUILayout.FlexibleSpace();
        GUILayout.EndVertical();

        GUILayout.Space(10 * k);
        GUILayout.BeginHorizontal();
        if (!string.IsNullOrEmpty(settingsError)) GUILayout.Label(settingsError, sWarn);
        GUILayout.FlexibleSpace();
        if (GUILayout.Button(Loc.T("ok"), sButton, GUILayout.Width(90 * k))) { if (ApplySettings()) winOpen[WinSettings] = false; }
        if (GUILayout.Button(Loc.T("apply"), sButton, GUILayout.Width(90 * k))) ApplySettings();
        if (GUILayout.Button(Loc.T("cancel"), sButton, GUILayout.Width(90 * k))) CloseSettingsWithoutSaving();
        GUILayout.EndHorizontal();

        if (settingsTab == 1 && popup != 0) DrawPopup();
    }

    // Plovoucí nabídky (režim kanálů, přidat světlo, import sestavy) – kreslí se navrch, nic neposouvají
    // Kotva nabídky v souřadnicích obrazovky – tlačítko může být uvnitř posuvného panelu
    static Rect ToScreen(Rect r) => new Rect(GUIUtility.GUIToScreenPoint(r.position), r.size);
    static Rect FromScreen(Rect r) => new Rect(GUIUtility.ScreenToGUIPoint(r.position), r.size);

    void DrawPopup()
    {
        float ih = 24 * k;
        var popupAnchor = FromScreen(this.popupAnchor);
        if (popup == 1)
        {
            if (selectModes == null || selectFor < 0 || selectFor >= eMode.Count) { popup = 0; return; }
            selectPopupRect = new Rect(popupAnchor.x, popupAnchor.yMax + 2 * k, popupAnchor.width, ih * selectModes.Length + 4 * k);
            GUI.DrawTexture(selectPopupRect, tDrop);
            for (int j = 0; j < selectModes.Length; j++)
            {
                var r = new Rect(selectPopupRect.x, selectPopupRect.y + 2 * k + j * ih, selectPopupRect.width, ih);
                if (GUI.Button(r, (j == selectIndex ? "✓  " : "     ") + selectModes[j], sDropItem))
                {
                    if (eMode[selectFor] != j) { eMode[selectFor] = j; rigDirty = true; PreviewVisibility(); }
                    popup = 0;
                }
            }
            return;
        }

        // seznam profilů nebo souborů sestav
        var labels = new List<string>();
        List<FixtureProfile> profs = null;
        if (popup == 2)
        {
            profs = ProfileLibrary.All;
            foreach (var p in profs) labels.Add((p.IsProp ? "▫  " : p.IsHazer ? "≈  " : "•  ") + p.Label);
        }
        else if (popup == 4)
        {
            if (ssItems.Count == 0) labels.Add(Loc.T("ssNone"));
            else foreach (var it in ssItems) labels.Add(SsLabel(it));
        }
        else
        {
            if (rigFiles == null || rigFiles.Length == 0) labels.Add(Loc.T("rigNone"));
            else foreach (var f in rigFiles) labels.Add(Path.GetFileNameWithoutExtension(f));
        }
        float w = Mathf.Max(popupAnchor.width, 360 * k);
        float hMax = Mathf.Min(ih * labels.Count + 4 * k, 330 * k);
        selectPopupRect = new Rect(popupAnchor.x, popupAnchor.y - hMax - 2 * k, w, hMax);   // nad tlačítkem (je dole v okně)
        if (selectPopupRect.y < 40 * k) selectPopupRect.y = popupAnchor.yMax + 2 * k;
        GUI.DrawTexture(selectPopupRect, tDrop);
        pickScroll = GUI.BeginScrollView(selectPopupRect, pickScroll, new Rect(0, 0, w - 18 * k, ih * labels.Count + 4 * k));
        for (int j = 0; j < labels.Count; j++)
        {
            var r = new Rect(0, 2 * k + j * ih, w - 18 * k, ih);
            if (!GUI.Button(r, labels[j], sDropItem)) continue;
            int popupWas = popup;
            popup = 0;
            if (popupWas == 4) { if (j < ssItems.Count) ImportSoundSwitch(ssItems[j]); }
            else if (profs != null) AddFixture(profs[j]);
            else if (rigFiles != null && j < rigFiles.Length) ImportRig(rigFiles[j]);
        }
        GUI.EndScrollView();
    }

    void LoadPreset(List<FixtureEntry> list, string flash = null)
    {
        stFixtures = list;
        selFixture = 0;
        LoadEditor();
        rigDirty = true;
        PreviewVisibility();
        Flash(flash ?? Loc.T("resetLightsDone"));
    }

    // ---- Sestava jako soubor (export / import) ----
    [Serializable]
    class RigFile
    {
        public string app = "DMX Visualiser";
        public string appVersion;
        public int version = 9;
        public List<FixtureEntry> fixtures;
        public List<FixtureProfile> customProfiles;   // stejný název jako v settings.json → jde importovat i settings.json
    }

    static string RigsDir =>
#if UNITY_EDITOR
        Path.Combine(Path.GetDirectoryName(Application.dataPath), "Build", "Rigs");
#else
        Path.Combine(Path.GetDirectoryName(VisualizerSettings.FilePath), "Rigs");
#endif

    void ExportRig()
    {
        if (!ApplySettings()) return;   // exportuje se to, co je v dialogu
        try
        {
            string name = ProfileLibrary.SafeName(string.IsNullOrWhiteSpace(rigName) ? "sestava" : rigName.Trim());
            Directory.CreateDirectory(RigsDir);
            string path = Path.Combine(RigsDir, name + ".json");
            var rf = new RigFile { appVersion = Application.version, fixtures = CloneList(s.fixtures), customProfiles = VisualizerSettings.UsedCustomProfiles(s.fixtures) };
            File.WriteAllText(path, JsonUtility.ToJson(rf, true));
            Flash(Loc.F("rigExported", path));
        }
        catch (Exception e) { settingsError = Loc.F("rigImportErr", e.Message); }
    }

    void OpenRigPicker()
    {
        try { rigFiles = Directory.Exists(RigsDir) ? Directory.GetFiles(RigsDir, "*.json") : new string[0]; }
        catch { rigFiles = new string[0]; }
        popup = 3;
    }

    void ImportRig(string path)
    {
        try
        {
            var rf = JsonUtility.FromJson<RigFile>(File.ReadAllText(path));
            if (rf == null || rf.fixtures == null || rf.fixtures.Count == 0) throw new Exception(Loc.En ? "no fixtures in the file" : "soubor neobsahuje světla");
            // vlastní profily ze sestavy do knihovny (soubory ve složce Profiles), aby je šlo i upravit
            if (rf.customProfiles != null)
                foreach (var p in rf.customProfiles)
                    if (p != null && ProfileLibrary.Validate(p) == null) ProfileLibrary.SaveToLibrary(p);
            ProfileLibrary.Reload(s.customProfiles);
            foreach (var f in rf.fixtures) if (f != null) f.Migrate();
            rf.fixtures.RemoveAll(f => f == null);
            rigName = Path.GetFileNameWithoutExtension(path);
            LoadPreset(rf.fixtures, Loc.F("rigImported", rigName));
        }
        catch (Exception e) { settingsError = Loc.F("rigImportErr", e.Message); }
    }

    static void OpenFolder(string dir)
    {
        try { Directory.CreateDirectory(dir); Application.OpenURL("file:///" + dir.Replace('\\', '/')); }
        catch (Exception e) { Debug.LogWarning(e.Message); }
    }

    void ReloadProfiles()
    {
        ProfileLibrary.Reload(s.customProfiles);
        rigDirty = true;
        PreviewVisibility();
        Flash(Loc.F("profilesReloaded", ProfileLibrary.All.Count));
    }

    static bool TryDeg(string s, out float v) =>
        float.TryParse((s ?? "").Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v);
}

public partial class VisualizerMenu
{
    // Přijímač pro VirtualDJ: stav a tlačítko, které ho zkopíruje do VirtualDJ (nic se nestahuje)
    void DrawVdjPlugin()
    {
        GUILayout.Space(6 * k);
        switch (vdjState)
        {
            case VdjInstaller.State.Unsupported:
                GUILayout.Label(Loc.F("spoutHintOther", SpoutOutput.SenderName), sDim);
                return;
            case VdjInstaller.State.NoVirtualDJ:
                GUILayout.Label(Loc.T("vdjMissing"), sDim);
                GUILayout.Label(Loc.F("spoutHintOther", SpoutOutput.SenderName), sDim);
                return;
            case VdjInstaller.State.Installed:
                GUILayout.Label(Loc.T("vdjInstalled"), sDim);
                break;
            default:
                GUILayout.Label(Loc.T(vdjState == VdjInstaller.State.Outdated ? "vdjOutdated" : "vdjNotInstalled"), sDim);
                GUILayout.BeginHorizontal();
                if (GUILayout.Button(Loc.T(vdjState == VdjInstaller.State.Outdated ? "vdjUpdate" : "vdjInstall"), sButton, GUILayout.Width(260 * k)))
                {
                    string err = VdjInstaller.Install();
                    vdjState = VdjInstaller.GetState();
                    if (err == null) { stSpout = true; Flash(Loc.T("vdjDone")); }
                    else Flash(Loc.T(err));
                }
                GUILayout.FlexibleSpace();
                GUILayout.EndHorizontal();
                break;
        }
        GUILayout.Label(Loc.T("vdjHowTo"), sDim);
        GUILayout.Label(Loc.F("spoutHintOther", SpoutOutput.SenderName), sDim);
    }
}
