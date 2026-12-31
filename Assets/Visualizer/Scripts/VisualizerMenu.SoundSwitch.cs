using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

// Nastavení → Světla → Ze SoundSwitche: sestava podle projektu (*.ssproj). Součást VisualizerMenu (VisualizerMenu.cs).
public partial class VisualizerMenu
{
    struct SsItem { public string project; public SsVenue venue; }
    readonly List<SsItem> ssItems = new List<SsItem>();

    static string SoundSwitchDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), "SoundSwitch");

    void OpenSoundSwitchPicker()
    {
        ssItems.Clear();
        settingsError = null;
        popup = 4;
        try
        {
            if (!Directory.Exists(SoundSwitchDir)) return;
            var dirs = new List<string>(Directory.GetDirectories(SoundSwitchDir, "*.ssproj"));
            dirs.RemoveAll(d => !File.Exists(Path.Combine(d, "SoundSwitchVenues.bin")));
            // naposledy uložený projekt nahoře
            dirs.Sort((a, b) => File.GetLastWriteTimeUtc(Path.Combine(b, "SoundSwitchVenues.bin")).CompareTo(File.GetLastWriteTimeUtc(Path.Combine(a, "SoundSwitchVenues.bin"))));
            foreach (var d in dirs)
            {
                try
                {
                    // jen čtení, i když má projekt otevřený SoundSwitch
                    byte[] data;
                    using (var fs = new FileStream(Path.Combine(d, "SoundSwitchVenues.bin"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    using (var ms = new MemoryStream()) { fs.CopyTo(ms); data = ms.ToArray(); }
                    foreach (var v in SoundSwitchProject.Parse(data))
                        if (v.fixtures.Count > 0) ssItems.Add(new SsItem { project = Path.GetFileNameWithoutExtension(d), venue = v });
                }
                catch (Exception e) { Debug.LogWarning("SoundSwitch project " + Path.GetFileName(d) + ": " + e.Message); }
            }
        }
        catch (Exception e) { settingsError = Loc.F("rigImportErr", e.Message); }
    }

    static string SsLabel(SsItem it) => Loc.F("ssItem", it.project, it.venue.name, it.venue.fixtures.Count);

    static FixtureProfile ProfileFor(SsFixture f)
    {
        var p = ProfileLibrary.Get(SoundSwitchProject.KnownProfile(f.name));
        if (p != null) return p;
        // vlastní profil se stejným názvem
        string key = SoundSwitchProject.Key(f.name);
        foreach (var q in ProfileLibrary.All)
            if (!q.IsProp && (SoundSwitchProject.Key(q.name) == key || SoundSwitchProject.Key(q.Label) == key)) return q;
        return null;
    }

    // Světla v dialogu nahradí světly projektu; stoly, repro, kalibrace a umístění zůstanou. Uloží se až OK / Použít.
    void ImportSoundSwitch(SsItem it)
    {
        var skipped = new SortedDictionary<string, int>();
        var src = new List<SsFixture>();
        var modes = new List<int>();
        var want = new List<SoundSwitchProject.Slot>();
        foreach (var f in it.venue.fixtures)
        {
            var p = ProfileFor(f);
            int mode = -1;
            for (int m = 0; p != null && m < p.ModeCount && mode < 0; m++) if (p.Channels(m) == f.channels) mode = m;
            if (mode < 0)
            {
                skipped.TryGetValue(f.name, out int n);
                skipped[f.name] = n + 1;
                continue;
            }
            src.Add(f);
            modes.Add(mode);
            want.Add(new SoundSwitchProject.Slot(p.id, f.universe, f.address));
        }
        var parts = new List<string>();
        foreach (var kv in skipped) parts.Add((kv.Value > 1 ? kv.Value + "× " : "") + kv.Key);
        string missing = string.Join(", ", parts);
        if (src.Count == 0) { settingsError = Loc.F("ssNothing", missing); return; }

        var rig = new List<FixtureEntry>();
        var props = new List<FixtureEntry>();
        var have = new List<SoundSwitchProject.Slot>();
        for (int i = 0; i < stFixtures.Count; i++)
        {
            // rozepsané hodnoty z dialogu, ne jen uložené
            var f = stFixtures[i].Clone();
            f.name = eName[i];
            f.hidden = !eOn[i];
            f.mode = eMode[i];
            if (TryDeg(eOffset[i], out float po)) f.panOffset = po;
            if (TryDeg(eTiltOffset[i], out float to)) f.tiltOffset = to;
            f.invertPan = eInvPan[i];
            f.invertTilt = eInvTilt[i];
            if (int.TryParse(eUni[i], out int u)) f.universe = u;
            if (int.TryParse(eAddr[i], out int a)) f.address = a;
            var v = new float[6];
            bool posOk = true;
            for (int j = 0; j < 6; j++) posOk &= TryDeg(ePos[i][j], out v[j]);
            if (posOk) { f.customPos = eCustom[i]; f.pos = new Vector3(v[0], v[1], v[2]); f.rot = new Vector3(v[3], v[4], v[5]); }
            if (f.IsProp) { props.Add(f); continue; }
            rig.Add(f);
            have.Add(new SoundSwitchProject.Slot(f.profile, f.universe, f.address));
        }

        var match = SoundSwitchProject.MatchExisting(want, have);
        // typy, které v sestavě ještě nebyly, se přidají vypnuté (zapnou se zatržítkem); v cizím projektu zůstanou všechna zapnutá
        bool anyMatch = Array.Exists(match, k => k >= 0);
        int off = 0, kept = 0;
        var order = new List<KeyValuePair<int, FixtureEntry>>();
        for (int i = 0; i < src.Count; i++)
        {
            FixtureEntry e;
            if (match[i] >= 0) e = rig[match[i]];
            else
            {
                int nth = 1;
                for (int j = 0; j < i; j++) if (want[j].profile == want[i].profile) nth++;
                e = new FixtureEntry(want[i].profile, src[i].name + " " + nth, 1);
                string prof = want[i].profile;
                e.hidden = anyMatch && !have.Exists(s => s.profile == prof);
                if (e.hidden) off++;
            }
            e.universe = src[i].universe;
            e.address = src[i].address;
            // u světla, které už v sestavě je, platí jeho režim: SoundSwitch může mít jiný než skutečné světlo
            // (Pixel Tube v projektu 40ch, fyzicky 12ch) – jen se na rozdíl upozorní
            if (match[i] >= 0 && e.mode != modes[i]) kept++;
            else e.mode = modes[i];
            // dosavadní světla ve svém pořadí (určuje místo ve scéně), nová za ně
            order.Add(new KeyValuePair<int, FixtureEntry>(match[i] >= 0 ? match[i] : rig.Count + i, e));
        }
        order.Sort((x, y) => x.Key.CompareTo(y.Key));
        var list = new List<FixtureEntry>();
        foreach (var kv in order) list.Add(kv.Value);
        list.AddRange(props);

        LoadPreset(list, Loc.F("ssImported", src.Count, it.project) + (off > 0 ? Loc.F("ssNewOff", off) : "") + (kept > 0 ? Loc.F("ssModeKept", kept) : ""));
        settingsError = missing.Length > 0 ? Loc.F("ssSkipped", missing) : null;
    }
}
