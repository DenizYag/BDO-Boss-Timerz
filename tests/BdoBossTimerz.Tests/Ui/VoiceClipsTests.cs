using System.Text;
using BdoBossTimerz.Ui;

namespace BdoBossTimerz.Tests.Ui;

[Collection("VoiceFolder")]
public class VoiceClipsTests
{
    [Theory]
    [InlineData("Kzarka and Uturi spawning now", "kzarka_and_uturi_spawning_now")]
    [InlineData("Karanda, Kutum and Nouver spawning in 15 minutes", "karanda_kutum_and_nouver_spawning_in_15_minutes")]
    [InlineData("Rawr-Rawr spawning in 1 minute", "rawr_rawr_spawning_in_1_minute")]
    public void Slug_MatchesGenerator(string text, string slug) => Assert.Equal(slug, VoiceClips.Slug(text));

    private static byte[] Wav(int rate, params byte[] pcm)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms, Encoding.ASCII);
        w.Write("RIFF"u8); w.Write(36 + pcm.Length); w.Write("WAVE"u8);
        w.Write("fmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
        w.Write("data"u8); w.Write(pcm.Length); w.Write(pcm);
        w.Flush();
        return ms.ToArray();
    }

    [Fact]
    public void Concat_AppendsData()
    {
        byte[] r = VoiceClips.Concat([Wav(16000, 1, 2), Wav(16000, 3, 4)])!;
        Assert.Equal(Wav(16000, 1, 2, 3, 4), r);
    }

    [Fact]
    public void Concat_DifferentOrBrokenFormat_Null()
    {
        Assert.Null(VoiceClips.Concat([Wav(16000, 1, 2), Wav(22050, 3, 4)]));
        Assert.Null(VoiceClips.Concat([[1, 2, 3]]));
    }

    [Fact]
    public void Build_MissingFile_Null()
    {
        string dir = Path.Combine(Path.GetTempPath(), "bdo-voice-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        string old = VoiceClips.Folder;
        try
        {
            VoiceClips.Folder = dir;
            File.WriteAllBytes(Path.Combine(dir, "kzarka_spawning_now.wav"), Wav(16000, 1, 2));
            Assert.NotNull(VoiceClips.Build("Kzarka spawning now"));
            Assert.Null(VoiceClips.Build("Kzarka spawning now. Kutum spawning now"));
        }
        finally { VoiceClips.Folder = old; Directory.Delete(dir, true); }
    }
}
