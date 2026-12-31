using System.Collections.Generic;
using Xunit;

public class AddressFinderTests
{
    static (int, int) Find(int channels, params (int u, int a, int ch)[] used)
    {
        var l = new List<AddressFinder.Block>();
        foreach (var x in used) l.Add(new AddressFinder.Block(x.u, x.a, x.ch));
        AddressFinder.Find(l, channels, out int u, out int a);
        return (u, a);
    }

    [Fact] public void Empty_rig_starts_at_one() => Assert.Equal((1, 1), Find(10));
    [Fact] public void Goes_after_the_last_fixture() => Assert.Equal((1, 211), Find(10, (1, 201, 10), (1, 1, 10)));
    [Fact] public void Last_block_may_end_at_512() => Assert.Equal((1, 503), Find(10, (1, 1, 502)));
    [Fact] public void Uses_a_gap_when_the_end_is_full() => Assert.Equal((1, 11), Find(10, (1, 1, 10), (1, 21, 492)));
    [Fact] public void Too_small_gap_is_skipped() => Assert.Equal((2, 1), Find(11, (1, 1, 10), (1, 21, 492)));
    [Fact] public void Full_universe_moves_to_the_next() => Assert.Equal((2, 41), Find(40, (1, 1, 512), (2, 1, 40)));
    [Fact] public void Whole_universe_fixture_fits_an_empty_one() => Assert.Equal((2, 1), Find(512, (1, 100, 1)));
    [Fact] public void Invalid_addresses_are_ignored() => Assert.Equal((1, 6), Find(10, (1, -4, 10), (1, 9000, 10)));
}
