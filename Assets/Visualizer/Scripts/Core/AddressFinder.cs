using System.Collections.Generic;

// Volná DMX adresa pro nové světlo. Bez Unity (má unit testy). Universe i adresy od 1.
public static class AddressFinder
{
    public struct Block
    {
        public int universe, address, channels;
        public Block(int u, int a, int ch) { universe = u; address = a; channels = ch; }
    }

    // Za poslední světlo universa; když se tam nevejde, první dost velká mezera; jinak další universe.
    public static void Find(IList<Block> used, int channels, out int universe, out int address)
    {
        address = 1;
        for (universe = 1; universe < UniverseStore.MaxUniverses; universe++)
        {
            var taken = new bool[513];
            int end = 0;
            foreach (var b in used)
            {
                if (b.universe != universe) continue;
                for (int c = b.address; c < b.address + b.channels; c++)
                    if (c >= 1 && c <= 512) { taken[c] = true; if (c > end) end = c; }
            }
            if (end + channels <= 512) { address = end + 1; return; }
            int free = 0;
            for (int c = 1; c <= 512; c++)
            {
                free = taken[c] ? 0 : free + 1;
                if (free == channels) { address = c - channels + 1; return; }
            }
        }
    }
}
