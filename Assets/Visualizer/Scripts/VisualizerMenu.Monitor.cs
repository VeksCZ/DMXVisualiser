using System.Collections.Generic;
using UnityEngine;

// Okno Zobrazení → Kontrolka DMX: které světlo dostává data, živé hodnoty kanálů a adresy bez světla.
// Součást VisualizerMenu (VisualizerMenu.cs).
public partial class VisualizerMenu
{
    const float MonitorInterval = 0.1f;
    const int MonitorCols = 32;

    readonly Dictionary<int, ChannelMonitor> monitors = new Dictionary<int, ChannelMonitor>();   // klíč = universe od 0
    readonly List<int> monUniverses = new List<int>();      // nabídka v okně (od 0)
    readonly List<int> monActive = new List<int>();
    readonly List<ChannelRange> monRanges = new List<ChannelRange>();
    readonly byte[] monData = new byte[512];
    readonly bool[] monCovered = new bool[512];
    readonly System.Diagnostics.Stopwatch monClock = System.Diagnostics.Stopwatch.StartNew();
    List<FixtureEntry> monFixtures = new List<FixtureEntry>();
    int monUniverse, monUniverseNext;
    float monNext;
    string monUnassigned = "", monHover = "";
    bool monZeros;
    Vector2 monScroll;
    GUIStyle sCell;
    float sCellK;

    static readonly Color SignalLive = new Color(0.29f, 0.88f, 0.48f);
    static readonly Color SignalZeros = new Color(0.94f, 0.69f, 0.25f);
    static readonly Color SignalNone = new Color(0.45f, 0.46f, 0.52f);

    // Volá se z Update – obsah okna se nesmí měnit mezi událostmi Layout a Repaint.
    void UpdateMonitor()
    {
        if (!winOpen[WinMonitor] && !winOpen[WinSettings])
        {
            if (monitors.Count > 0) monitors.Clear();
            return;
        }
        if (artnet == null || patch == null) return;
        if (monUniverse == monUniverseNext && Time.unscaledTime < monNext) return;
        monNext = Time.unscaledTime + MonitorInterval;

        monFixtures = new List<FixtureEntry>();
        monUniverses.Clear();
        foreach (var f in patch.fixtures)
        {
            if (f == null || f.Channels <= 0) continue;
            monFixtures.Add(f);
            AddMonitorUniverse(f.universe - 1);
        }
        // rozepsaná sestava v Nastavení může mít i jiná universa
        if (winOpen[WinSettings])
            foreach (string u in eUni) if (int.TryParse(u, out int n)) AddMonitorUniverse(n - 1);
        artnet.GetActiveUniverses(monActive);
        foreach (int u in monActive) AddMonitorUniverse(u);
        if (monUniverses.Count == 0) monUniverses.Add(0);
        monUniverses.Sort();
        monUniverse = monUniverses.Contains(monUniverseNext) ? monUniverseNext : monUniverses[0];
        monUniverseNext = monUniverse;

        long now = monClock.ElapsedMilliseconds;
        foreach (int u in monUniverses)
        {
            if (!monitors.TryGetValue(u, out var m)) monitors[u] = m = new ChannelMonitor();
            artnet.GetUniverse(u, monData);
            m.Update(monData, artnet.UniverseActive(u), now);
        }

        System.Array.Clear(monCovered, 0, monCovered.Length);
        foreach (var f in monFixtures)
            if (f.universe - 1 == monUniverse) ChannelMonitor.Cover(monCovered, f.address, f.Channels);
        var sel = monitors[monUniverse];
        sel.Unassigned(monCovered, monRanges);
        monUnassigned = string.Join(", ", monRanges);
        monZeros = sel.AllZeros;
    }

    void AddMonitorUniverse(int u)
    {
        if (u >= 0 && u < UniverseStore.MaxUniverses && !monUniverses.Contains(u)) monUniverses.Add(u);
    }

    ChannelSignal SignalOf(int universe, int address, int channels) =>
        monitors.TryGetValue(universe - 1, out var m) ? m.Signal(address, channels) : ChannelSignal.NoData;

    static Color SignalColor(ChannelSignal c) => c == ChannelSignal.Live ? SignalLive : c == ChannelSignal.Zeros ? SignalZeros : SignalNone;
    static string SignalText(ChannelSignal c) => c == ChannelSignal.Live ? Loc.T("monLive") : c == ChannelSignal.Zeros ? Loc.T("monZeros") : Loc.T("noData");

    void DrawDot(ChannelSignal c)
    {
        var old = GUI.contentColor;
        GUI.contentColor = SignalColor(c);
        GUILayout.Label(new GUIContent("●"), sDot, GUILayout.Width(18 * k));
        GUI.contentColor = old;
    }

    // Tečka v Nastavení → Světla, podle právě rozepsaných hodnot
    void DrawEditorDot(int i)
    {
        var p = stFixtures[i].Profile;
        int ch = p == null || p.IsProp ? 0 : p.Channels(eMode[i]);
        if (ch <= 0) { GUILayout.Label("", sDot, GUILayout.Width(18 * k)); return; }
        bool ok = int.TryParse(eUni[i], out int u) & int.TryParse(eAddr[i], out int a);
        DrawDot(ok ? SignalOf(u, a, ch) : ChannelSignal.NoData);
    }

    void DrawMonitor()
    {
        if (sCell == null || !Mathf.Approximately(sCellK, k))
        {
            sCellK = k;
            sCell = new GUIStyle { fontSize = Mathf.RoundToInt(9 * k), alignment = TextAnchor.MiddleCenter };
            sCell.normal.textColor = Color.white;
        }

        // ---- světla ----
        GUILayout.Label(Loc.T("monFixtures"), sHead);
        monScroll = GUILayout.BeginScrollView(monScroll, GUI.skin.box, GUILayout.Height(Mathf.Min(Screen.height * 0.25f, 190 * k)));
        foreach (var f in monFixtures)
        {
            var sig = SignalOf(f.universe, f.address, f.Channels);
            GUILayout.BeginHorizontal();
            DrawDot(sig);
            GUILayout.Label(f.name, sLabel, GUILayout.Width(300 * k));
            GUILayout.Label(Loc.F("monAddress", f.universe, new ChannelRange(f.address, f.address + f.Channels - 1)), sDim, GUILayout.Width(190 * k));
            GUILayout.Label(SignalText(sig), sDim);
            GUILayout.EndHorizontal();
        }
        GUILayout.EndScrollView();

        // ---- kanály ----
        GUILayout.Space(6 * k);
        GUILayout.BeginHorizontal();
        GUILayout.Label(Loc.T("monChannels"), sHead, GUILayout.ExpandWidth(false));
        GUILayout.Space(10 * k);
        foreach (int u in monUniverses)
            if (GUILayout.Toggle(u == monUniverse, "Universe " + (u + 1), sTab, GUILayout.ExpandWidth(false)) && u != monUniverse) monUniverseNext = u;
        GUILayout.FlexibleSpace();
        GUILayout.EndHorizontal();

        monitors.TryGetValue(monUniverse, out var mon);
        string info = mon == null || !mon.Active ? Loc.F("monSilent", monUniverse + 1)
                    : monZeros ? Loc.T("monAllZeros")
                    : monUnassigned.Length > 0 ? Loc.F("monUnassigned", monUnassigned)
                    : Loc.T("monOk");
        bool warn = mon == null || !mon.Active || monZeros || monUnassigned.Length > 0;
        GUILayout.Label(info, warn ? sWarn : sDim);

        int rows = ChannelMonitor.Channels / MonitorCols;
        float rowH = 17 * k, head = 30 * k;
        var r = GUILayoutUtility.GetRect(10, rows * rowH, GUILayout.ExpandWidth(true));
        if (Event.current.type == EventType.Repaint && mon != null) DrawChannelGrid(r, mon, rowH, head);
        GUILayout.Label(string.IsNullOrEmpty(monHover) ? Loc.T("monHoverHint") : monHover, sDim);
    }

    void DrawChannelGrid(Rect r, ChannelMonitor mon, float rowH, float head)
    {
        float cw = (r.width - head) / MonitorCols;
        var mouse = Event.current.mousePosition;
        var old = GUI.color;
        int hover = -1;
        for (int i = 0; i < ChannelMonitor.Channels; i++)
        {
            int col = i % MonitorCols, row = i / MonitorCols;
            if (col == 0) GUI.Label(new Rect(r.x, r.y + row * rowH, head - 4 * k, rowH), (i + 1).ToString(), sCell);
            var c = new Rect(r.x + head + col * cw, r.y + row * rowH, cw - 1, rowH - 1);
            int v = mon.Values[i];
            bool cov = monCovered[i];
            GUI.color = cov ? new Color(0.17f, 0.24f, 0.34f) : new Color(0.14f, 0.14f, 0.16f);
            GUI.DrawTexture(c, Texture2D.whiteTexture);
            if (v > 0)
            {
                float h = Mathf.Max(1f, c.height * v / 255f);
                GUI.color = cov ? new Color(0.16f, 0.52f, 0.31f) : new Color(0.62f, 0.42f, 0.10f);
                GUI.DrawTexture(new Rect(c.x, c.yMax - h, c.width, h), Texture2D.whiteTexture);
                GUI.color = Color.white;
                GUI.Label(c, v.ToString(), sCell);
            }
            GUI.color = old;
            if (c.Contains(mouse)) hover = i;
        }
        monHover = hover < 0 ? "" : DescribeChannel(hover + 1, mon.Values[hover]);
    }

    // „Kanál 112 = 255  •  Uplight 1, kanál 3 (green)“
    string DescribeChannel(int address, int value)
    {
        string t = Loc.F("monChannel", address, value);
        bool any = false;
        foreach (var f in monFixtures)
        {
            int rel = address - f.address + 1;
            if (f.universe - 1 != monUniverse || rel < 1 || rel > f.Channels) continue;
            any = true;
            string fn = ChannelFunction(f, rel);
            t += "   •   " + Loc.F("monChannelOf", f.name, rel) + (fn != null ? " (" + fn + ")" : "");
        }
        return any ? t : t + "   •   " + Loc.T("monFree");
    }

    static string ChannelFunction(FixtureEntry f, int rel)
    {
        var m = f.Profile?.Mode(f.mode);
        if (m == null || m.controls == null) return null;
        foreach (var c in m.controls)
        {
            if (c == null || c.fn == "none") continue;
            if (c.ch == rel) return c.fn;
            if (c.fine > 0 && c.fine == rel) return c.fn + " fine";
            if (c.fn == "pixels" && !string.IsNullOrEmpty(c.layout) && rel >= c.ch && rel < c.ch + c.count * c.layout.Length)
                return "pixel " + ((rel - c.ch) / c.layout.Length + 1) + " " + c.layout[(rel - c.ch) % c.layout.Length];
        }
        return null;
    }
}
