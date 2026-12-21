using BdoBossTimerz.Ui;

namespace BdoBossTimerz.Tests.Ui;

[Collection(GdiSerial.Name)]
public class BossEmblemTests
{
    private static readonly string[] Names = LoadNames();

    private static string[] LoadNames()
    {
        using var s = typeof(BossEmblem).Assembly.GetManifestResourceStream("BdoBossTimerz.Data.schedule.json")!;
        using var doc = System.Text.Json.JsonDocument.Parse(s);
        return doc.RootElement.GetProperty("bosses").EnumerateArray().Select(b => b.GetProperty("name").GetString()!).ToArray();
    }

    private static Bitmap Render(string name, int size = 20)
    {
        var b = new Bitmap(size, size);
        using var g = Graphics.FromImage(b);
        g.Clear(Theme.Card);
        BossEmblem.Draw(g, new RectangleF(0, 0, size, size), name);
        return b;
    }

    [Fact]
    public void EveryScheduledBoss_HasOwnBadge()
    {
        Assert.True(Names.Length >= 15);
        Assert.All(Names, n => Assert.True(BossEmblem.IsKnown(n), n));
    }

    [Fact]
    public void Badges_AreDistinguishableAt20Px()
    {
        var pics = Names.Append("Unbekannt").Select(n => (n, b: Render(n))).ToList();
        for (int a = 0; a < pics.Count; a++)
            for (int b = a + 1; b < pics.Count; b++)
            {
                double diff = 0;
                for (int i = 0; i < 400; i++)
                {
                    Color p = pics[a].b.GetPixel(i % 20, i / 20), q = pics[b].b.GetPixel(i % 20, i / 20);
                    diff += Math.Abs(p.R - q.R) + Math.Abs(p.G - q.G) + Math.Abs(p.B - q.B);
                }
                Assert.True(diff / 400 > 40, $"{pics[a].n} and {pics[b].n} too similar: {diff / 400:0}");
            }
        pics.ForEach(p => p.b.Dispose());
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Äther")]
    [InlineData("🐉 Dragon")]
    public void UnknownNames_AreDrawn(string name)
    {
        Assert.False(BossEmblem.IsKnown(name));
        using var b = Render(name);
        Assert.NotEqual(Theme.Card.ToArgb(), b.GetPixel(10, 3).ToArgb());
    }

    [Fact]
    public void Color_OfUnknownNames_IsStable()
    {
        // Fixed value: catches it if the color ever depends on the run.
        Assert.Equal(Color.FromArgb(200, 60, 188).ToArgb(), BossEmblem.ColorFor("Neuer Boss").ToArgb());
        Assert.NotEqual(BossEmblem.ColorFor("Neuer Boss"), BossEmblem.ColorFor("Anderer Boss"));
    }

    [Fact]
    public void Drawing_LeavesGraphicsStateUnchanged()
    {
        using var b = new Bitmap(40, 40);
        using var g = Graphics.FromImage(b);
        BossEmblem.Draw(g, new RectangleF(5, 5, 20, 20), "Muraka");
        using var t = g.Transform;
        Assert.True(t.IsIdentity);
    }
}

[Collection(GdiSerial.Name)]
public class BossPortraitTests
{
    [Fact]
    public void Portrait_ReplacesBadge_AndMissingFallsBack()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        var old = BossEmblem.PortraitFolder;
        try
        {
            using (var green = new Bitmap(96, 96)) { using (var g = Graphics.FromImage(green)) g.Clear(Color.Lime); green.Save(Path.Combine(dir, "rawr_rawr.png")); }
            BossEmblem.PortraitFolder = dir;
            BossEmblem.ClearPortraits();
            Assert.NotNull(BossEmblem.Portrait("Rawr-Rawr"));
            Assert.Null(BossEmblem.Portrait("Kzarka"));
            using var b = new Bitmap(40, 40);
            using (var g = Graphics.FromImage(b)) BossEmblem.Draw(g, new RectangleF(0, 0, 40, 40), "Rawr-Rawr");
            Assert.Equal(Color.Lime.ToArgb(), b.GetPixel(20, 20).ToArgb());
            File.Delete(Path.Combine(dir, "rawr_rawr.png")); // the file must not be locked
        }
        finally
        {
            BossEmblem.PortraitFolder = old;
            BossEmblem.ClearPortraits();
            Directory.Delete(dir, true);
        }
    }
}
