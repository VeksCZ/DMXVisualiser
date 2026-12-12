using System;
using System.Collections.Generic;
using System.Text;

// Světlo z projektu SoundSwitche. Universe i adresa od 1 jako v SoundSwitchi.
public class SsFixture
{
    public string name, mode;
    public int universe, address, channels;   // channels 0 = režim se nepodařilo najít
}

public class SsVenue
{
    public string name;
    public List<SsFixture> fixtures = new List<SsFixture>();
}

// Čte SoundSwitchVenues.bin (SoundSwitch 2.x). Formát není dokumentovaný, zjištěný ze skutečných projektů:
// little-endian u32, texty jako u32 délka (včetně nuly) + UTF-16.
//   venue:   4, guid, 1, jméno, n, 2, 1
//   typ:     id|0x80000000, 0, 14, 1, jméno, …, guid, …, režimy (kanálů, 1, jméno, 94 B, 2, číslo režimu)
//   světlo:  id|0x80000000, 1, 7, hlav, -hlav, hlavy (id, 2, 5, 1, jméno, 186 B …), guid typu, 1, u8, adresa, číslo režimu
// Adresa je od nuly a průběžná přes universa (512 = universe 2, kanál 1). Bez Unity, aby šlo testovat.
public static class SoundSwitchProject
{
    const uint Magic = 0x5509AAAA;
    const int HeadTail = 186, ModeTail = 94, MaxText = 200;

    struct TypeRec { public int at; public string name; }

    public static List<SsVenue> Parse(byte[] d)
    {
        if (d == null || d.Length < 64 || U32(d, 0) != Magic) throw new FormatException("SoundSwitchVenues.bin");

        var venues = new List<SsVenue>();
        var starts = new List<int>();
        for (int i = 0; i + 40 < d.Length; i++)
        {
            if (d[i] != 4 || U32(d, i) != 4 || U32(d, i + 20) != 1) continue;
            string n = Text(d, i + 24, out int e);
            if (n == null || e + 12 > d.Length || U32(d, e) > 255 || U32(d, e + 4) != 2 || U32(d, e + 8) != 1) continue;
            venues.Add(new SsVenue { name = n });
            starts.Add(i);
            i = e;
        }
        for (int v = 0; v < venues.Count; v++)
            ParseVenue(d, starts[v], v + 1 < starts.Count ? starts[v + 1] : d.Length, venues[v]);
        return venues;
    }

    static void ParseVenue(byte[] d, int from, int to, SsVenue venue)
    {
        var types = new List<TypeRec>();
        for (int i = from; i + 24 < to; i++)
        {
            if (d[i + 3] != 0x80) continue;                       // id|0x80000000
            uint a = U32(d, i + 4), b = U32(d, i + 8);
            if (a == 0 && b == 14 && U32(d, i + 12) == 1)
            {
                string n = Text(d, i + 16, out _);
                if (n != null) types.Add(new TypeRec { at = i, name = n });
            }
            else if (a == 1 && b == 7)
            {
                uint heads = U32(d, i + 12);
                if (heads == 0 || heads > 512 || unchecked(heads + U32(d, i + 16)) != 0) continue;
                int p = SkipHeads(d, i + 20, to, (int)heads);
                if (p < 0 || p + 29 > to) continue;
                ReadFixture(d, from, i, p, to, types, venue);
                i = p;
            }
        }
    }

    // Vrací konec hlav (začátek guid typu), -1 = nejde o světlo
    static int SkipHeads(byte[] d, int p, int to, int heads)
    {
        for (int h = 0; h < heads; h++)
        {
            if (p + 20 > to || U32(d, p + 4) != 2 || U32(d, p + 8) != 5 || U32(d, p + 12) != 1) return -1;
            if (Text(d, p + 16, out int e) == null) return -1;
            p = e + HeadTail;
            if (h == heads - 1) return p <= to ? p : -1;
            // další hlava začíná hned za touto, délka se mezi verzemi může o pár bajtů lišit
            int q = e, end = Math.Min(to - 20, e + 400);
            while (q < end && !(U32(d, q + 4) == 2 && U32(d, q + 8) == 5 && U32(d, q + 12) == 1 && d[q + 3] == 0x80)) q++;
            if (q >= end) return -1;
            p = q;
        }
        return -1;
    }

    static void ReadFixture(byte[] d, int from, int start, int p, int to, List<TypeRec> types, SsVenue venue)
    {
        uint abs = U32(d, p + 21), mode = U32(d, p + 25);
        if (abs >= 512 * 256) return;
        // typ = poslední typ před prvním výskytem stejného guid
        int g = from;
        while (g < start && !Same(d, g, p, 16)) g++;
        if (g >= start) return;
        int t = -1;
        for (int i = 0; i < types.Count; i++) if (types[i].at < g) t = i;
        if (t < 0) return;

        var f = new SsFixture { name = types[t].name, universe = (int)(abs / 512) + 1, address = (int)(abs % 512) + 1 };
        int typeEnd = t + 1 < types.Count ? types[t + 1].at : start;
        for (int i = types[t].at; i + 8 <= typeEnd && i + 8 <= to; i++)
            if (d[i] == 2 && U32(d, i) == 2 && U32(d, i + 4) == mode && ReadMode(d, types[t].at, i - ModeTail, f)) break;
        venue.fixtures.Add(f);
    }

    // Před číslem režimu: počet kanálů, 1, jméno režimu (končí na textEnd)
    static bool ReadMode(byte[] d, int from, int textEnd, SsFixture f)
    {
        for (int q = textEnd - 4; q >= from + 8 && q > textEnd - 4 - 2 * MaxText; q -= 2)
        {
            if (U32(d, q) * 2 != (uint)(textEnd - q - 4) || U32(d, q - 4) != 1) continue;
            string n = Text(d, q, out _);
            uint ch = U32(d, q - 8);
            if (n == null || ch == 0 || ch > 512) continue;
            f.mode = n;
            f.channels = (int)ch;
            return true;
        }
        return false;
    }

    static uint U32(byte[] d, int i) => i < 0 || i + 4 > d.Length ? uint.MaxValue : (uint)(d[i] | d[i + 1] << 8 | d[i + 2] << 16 | d[i + 3] << 24);

    static bool Same(byte[] d, int a, int b, int n)
    {
        for (int i = 0; i < n; i++) if (d[a + i] != d[b + i]) return false;
        return true;
    }

    // Text na pozici i; null = není tam platný text
    static string Text(byte[] d, int i, out int end)
    {
        end = i;
        uint l = U32(d, i);
        if (l < 2 || l > MaxText || i + 4 + 2 * l > d.Length) return null;
        end = i + 4 + 2 * (int)l;
        if (d[end - 1] != 0 || d[end - 2] != 0) return null;
        string s = Encoding.Unicode.GetString(d, i + 4, 2 * (int)l - 2);
        foreach (char c in s) if (c < ' ' || c >= 0xD800 && c < 0xF900) return null;
        return s;
    }

    // ---- převod na sestavu vizualizéru ----

    // Název v SoundSwitchi (část, malá písmena, jen písmena a číslice) → vestavěný profil
    static readonly string[,] Known =
    {
        { "gigbarmoveils", "chauvet-gigbar-move-ils" },
        { "pocketpro", "adj-pocket-pro" },
        { "pixeltube360", "pixel-tube-360" },
        { "hurricanehaze", "hurricane-haze" },
        { "gigbar2", "chauvet-gigbar-2" },
        { "kulaledflower", "light4me-kula-led-flower" },
        { "ledflatpar7x18w", "shehds-flat-par-7x18" },
        { "thrillverticalfogger", "martin-thrill-vertical-fogger" },
        { "wirelessbatteryledstageuppar", "battery-par-rgbwauv" },
        { "derbystrobe", "beamz-derbystrobe" },
        { "mhl820", "beamz-mhl820-double-helix" },
        { "blackpar30x3", "light4me-black-par-30x3" },
    };

    public static string Key(string name)
    {
        var sb = new StringBuilder();
        foreach (char c in name ?? "") if (char.IsLetterOrDigit(c)) sb.Append(char.ToLowerInvariant(c));
        return sb.ToString();
    }

    public static string KnownProfile(string name)
    {
        string key = Key(name);
        for (int i = 0; i < Known.GetLength(0); i++) if (key.Contains(Known[i, 0])) return Known[i, 1];
        return null;
    }

    public struct Slot
    {
        public string profile;
        public int universe, address;
        public Slot(string p, int u, int a) { profile = p; universe = u; address = a; }
    }

    // Ke každému světlu projektu najde světlo současné sestavy, aby mu zůstala kalibrace, jméno a umístění:
    // nejdřív stejná adresa, pak zbylá světla stejného typu v pořadí. -1 = nové světlo.
    public static int[] MatchExisting(IList<Slot> project, IList<Slot> rig)
    {
        var res = new int[project.Count];
        var used = new bool[rig.Count];
        for (int i = 0; i < res.Length; i++)
        {
            res[i] = -1;
            for (int j = 0; j < rig.Count && res[i] < 0; j++)
                if (!used[j] && rig[j].profile == project[i].profile && rig[j].universe == project[i].universe && rig[j].address == project[i].address)
                { res[i] = j; used[j] = true; }
        }
        for (int i = 0; i < res.Length; i++)
            for (int j = 0; j < rig.Count && res[i] < 0; j++)
                if (!used[j] && rig[j].profile == project[i].profile) { res[i] = j; used[j] = true; }
        return res;
    }
}
