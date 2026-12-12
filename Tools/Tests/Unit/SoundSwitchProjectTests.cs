using System;
using System.IO;
using System.Linq;
using Xunit;

public class SoundSwitchProjectTests
{
    static byte[] Sample() => File.ReadAllBytes(Path.Combine(Repo.Root, "Docs", "samples", "2502.ssproj", "SoundSwitchVenues.bin"));
    static string Line(SsFixture f) => $"{f.name} {f.universe}/{f.address} {f.channels}ch";

    [Fact]
    public void ReadsVenuesFromSample() =>
        Assert.Equal(new[] { "DJ S Weddings", "Panorama" }, SoundSwitchProject.Parse(Sample()).Select(v => v.name));

    [Fact]
    public void ReadsFixturesAddressesAndModes()
    {
        var v = SoundSwitchProject.Parse(Sample())[0];
        Assert.Equal(new[]
        {
            "GigBar 2 (Custom Profile) 1/1 23ch",
            "Hurricane Haze 1DX 1/100 1ch",
            "Pocket Pro 1/33 13ch",
            "Pocket Pro 1/46 13ch",
            "LED Flat Par 7X18W RGBWA UV 1/59 9ch",
            "LED Flat Par 7X18W RGBWA UV 1/68 9ch",
            "Kula LED Flower 1/77 8ch",
            "Wireless Battery LED Stage Up Par Light 1/130 10ch",
            "Wireless Battery LED Stage Up Par Light 1/140 10ch",
            "Wireless Battery LED Stage Up Par Light 1/110 10ch",
            "Wireless Battery LED Stage Up Par Light 1/120 10ch",
            "GigBar Move ILS (EU) 1/200 52ch",
            "LED Pixel Tube 360 RGBWA 1/300 40ch",
            "LED Pixel Tube 360 RGBWA 1/350 40ch",
            "LED Pixel Tube 360 RGBWA 1/400 40ch",
            "LED Pixel Tube 360 RGBWA 1/450 40ch",
        }, v.fixtures.Select(Line));
    }

    [Fact]
    public void SecondVenueUsesSecondUniverse()
    {
        var v = SoundSwitchProject.Parse(Sample())[1];
        Assert.Contains(v.fixtures, f => f.universe == 2 && f.address == 100);   // 611 od nuly
        Assert.All(v.fixtures, f => Assert.InRange(f.address, 1, 512));
        Assert.All(v.fixtures, f => Assert.True(f.channels > 0, Line(f)));
    }

    [Fact]
    public void DamagedFilesDoNotCrash()
    {
        Assert.Throws<FormatException>(() => SoundSwitchProject.Parse(null));
        Assert.Throws<FormatException>(() => SoundSwitchProject.Parse(new byte[500]));
        var d = Sample();
        foreach (int n in new[] { 70, 5000, 22700, 23953, 24170, 29500, 150000 }) SoundSwitchProject.Parse(d.Take(n).ToArray());
        var r = new Random(1);
        for (int k = 0; k < 20; k++)
        {
            var c = (byte[])d.Clone();
            for (int i = 0; i < 2000; i++) c[r.Next(8, 48000)] = (byte)r.Next(256);
            SoundSwitchProject.Parse(c);
        }
    }

    [Theory]
    [InlineData("GigBar Move ILS (EU)", "chauvet-gigbar-move-ils")]
    [InlineData("LED Pixel Tube 360 RGBWA", "pixel-tube-360")]
    [InlineData("Wireless Battery LED Stage Up Par Light", "battery-par-rgbwauv")]
    [InlineData("GigBar 2 (Custom Profile)", "chauvet-gigbar-2")]
    [InlineData("Kula LED Flower", "light4me-kula-led-flower")]
    [InlineData("LED Flat Par 7X18W RGBWA UV", "shehds-flat-par-7x18")]
    [InlineData("THRILL Vertical Fogger", "martin-thrill-vertical-fogger")]
    [InlineData("Neznámé světlo", null)]
    public void MapsNamesToProfiles(string name, string id) => Assert.Equal(id, SoundSwitchProject.KnownProfile(name));

    [Fact]
    public void KnownProfilesExist()
    {
        foreach (var n in new[] { "GigBar Move ILS", "Pocket Pro", "Pixel Tube 360", "Hurricane Haze", "Wireless Battery LED Stage Up Par", "DerbyStrobe", "MHL820", "Black Par 30x3", "GigBar 2", "Kula LED Flower", "LED Flat Par 7X18W", "THRILL Vertical Fogger" })
            Assert.True(File.Exists(Path.Combine(Repo.Root, "Assets", "Visualizer", "Resources", "Profiles", SoundSwitchProject.KnownProfile(n) + ".json")), n);
    }

    [Fact]
    public void KeepsCalibratedFixtures()
    {
        SoundSwitchProject.Slot S(string p, int a, int u = 1) => new SoundSwitchProject.Slot(p, u, a);
        // stejná adresa má přednost, přesunuté světlo se vezme podle typu, navíc je nové
        Assert.Equal(new[] { 1, 0, -1 }, SoundSwitchProject.MatchExisting(
            new[] { S("par", 120), S("par", 500), S("par", 10) }, new[] { S("par", 110), S("par", 120), S("tube", 10) }));
        Assert.Equal(new[] { 0 }, SoundSwitchProject.MatchExisting(new[] { S("par", 110, 2) }, new[] { S("par", 110) }));
    }
}
