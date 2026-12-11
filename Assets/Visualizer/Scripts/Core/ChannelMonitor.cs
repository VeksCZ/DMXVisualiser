using System;
using System.Collections.Generic;

public enum ChannelSignal { NoData, Zeros, Live }

// Rozsah DMX adres (od 1, včetně obou krajů)
public struct ChannelRange
{
    public int from, to;
    public ChannelRange(int f, int t) { from = f; to = t; }
    public override string ToString() => from == to ? from.ToString() : from + "–" + to;
}

// Vyhodnocení kanálů jednoho universa pro kontrolku DMX. Bez Unity, aby šlo testovat.
// Nenulová hodnota se pamatuje HoldMs, aby stav při blackoutu a stroboskopu neblikal.
public sealed class ChannelMonitor
{
    public const int Channels = 512;
    public const int HoldMs = 15000;
    const int MaxGap = 8;       // tolik nulových kanálů uvnitř jednoho neznámého světla se ještě přeskočí

    public readonly byte[] Values = new byte[Channels];
    public bool Active { get; private set; }

    readonly long[] lastLive = new long[Channels];
    long now;

    public ChannelMonitor() { Reset(); }

    public void Reset()
    {
        Active = false;
        Array.Clear(Values, 0, Channels);
        for (int i = 0; i < Channels; i++) lastLive[i] = -1;
    }

    // active = universe právě dostává data
    public void Update(byte[] data, bool active, long nowMs)
    {
        now = nowMs;
        if (!active || data == null) { Reset(); return; }
        Active = true;
        int n = Math.Min(Channels, data.Length);
        for (int i = 0; i < n; i++)
        {
            Values[i] = data[i];
            if (data[i] != 0) lastLive[i] = nowMs;
        }
    }

    bool Live(int i) => lastLive[i] >= 0 && now - lastLive[i] <= HoldMs;

    // Stav světla na adrese (od 1) s daným počtem kanálů
    public ChannelSignal Signal(int address, int channels)
    {
        if (!Active) return ChannelSignal.NoData;
        int end = Math.Min(Channels, address - 1 + channels);
        for (int i = Math.Max(0, address - 1); i < end; i++) if (Live(i)) return ChannelSignal.Live;
        return ChannelSignal.Zeros;
    }

    public bool AllZeros => Active && Signal(1, Channels) == ChannelSignal.Zeros;

    // Označí kanály obsazené světlem
    public static void Cover(bool[] covered, int address, int channels)
    {
        int end = Math.Min(covered.Length, address - 1 + channels);
        for (int i = Math.Max(0, address - 1); i < end; i++) covered[i] = true;
    }

    // Adresy, kam chodí data, ale žádné světlo na nich není
    public void Unassigned(bool[] covered, List<ChannelRange> result)
    {
        result.Clear();
        if (!Active) return;
        int from = -1, last = -1;
        for (int i = 0; i < Channels; i++)
        {
            bool hit = !covered[i] && Live(i);
            if (from >= 0 && (covered[i] || i - last > MaxGap))
            {
                result.Add(new ChannelRange(from + 1, last + 1));
                from = -1;
            }
            if (!hit) continue;
            if (from < 0) from = i;
            last = i;
        }
        if (from >= 0) result.Add(new ChannelRange(from + 1, last + 1));
    }
}
