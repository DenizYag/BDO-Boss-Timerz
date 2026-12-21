using System.Text;
using System.Text.RegularExpressions;

namespace BdoBossTimerz.Ui;

/// <summary>
/// Prerecorded voice clips (WAV, PCM) in the "voice" folder next to the exe. File name = slug of the sentence,
/// e.g. "Kzarka and Uturi spawning now" → "kzarka_and_uturi_spawning_now.wav".
/// tools/voice/generate.py uses the same rule.
/// </summary>
public static partial class VoiceClips
{
    public static string Folder { get; set; } = Path.Combine(AppContext.BaseDirectory, "voice");

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NonAlnum();

    public static string Slug(string sentence) => NonAlnum().Replace(sentence.ToLowerInvariant(), "_").Trim('_');

    /// <summary>WAV for one or more sentences (separated by ". ") or null if a file is missing or does not match.</summary>
    public static byte[]? Build(string text)
    {
        var parts = text.Split(". ", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var wavs = new List<byte[]>(parts.Length);
        foreach (string p in parts)
        {
            string path = Path.Combine(Folder, Slug(p) + ".wav");
            if (!File.Exists(path)) return null;
            try { wavs.Add(File.ReadAllBytes(path)); } catch (IOException) { return null; }
        }
        return wavs.Count == 0 ? null : Concat(wavs);
    }

    /// <summary>Concatenates PCM WAVs of the same format; null if a format differs or is broken.</summary>
    internal static byte[]? Concat(IReadOnlyList<byte[]> wavs)
    {
        byte[]? fmt = null;
        using var data = new MemoryStream();
        foreach (byte[] w in wavs)
        {
            if (!TryRead(w, out byte[] f, out ArraySegment<byte> d)) return null;
            if (fmt == null) fmt = f;
            else if (!fmt.AsSpan().SequenceEqual(f)) return null;
            data.Write(d);
        }
        if (fmt == null) return null;

        using var ms = new MemoryStream();
        using var bw = new BinaryWriter(ms, Encoding.ASCII);
        bw.Write("RIFF"u8); bw.Write(4 + 8 + fmt.Length + 8 + (int)data.Length);
        bw.Write("WAVE"u8);
        bw.Write("fmt "u8); bw.Write(fmt.Length); bw.Write(fmt);
        bw.Write("data"u8); bw.Write((int)data.Length); bw.Write(data.GetBuffer(), 0, (int)data.Length);
        bw.Flush();
        return ms.ToArray();
    }

    private static bool TryRead(byte[] w, out byte[] fmt, out ArraySegment<byte> data)
    {
        fmt = []; data = default;
        if (w.Length < 12 || !w.AsSpan(0, 4).SequenceEqual("RIFF"u8) || !w.AsSpan(8, 4).SequenceEqual("WAVE"u8)) return false;
        int pos = 12;
        bool haveFmt = false;
        while (pos + 8 <= w.Length)
        {
            var id = w.AsSpan(pos, 4);
            int len = BitConverter.ToInt32(w, pos + 4);
            int body = pos + 8;
            if (len < 0 || body + len > w.Length) return false;
            if (id.SequenceEqual("fmt "u8)) { fmt = w.AsSpan(body, len).ToArray(); haveFmt = true; }
            else if (id.SequenceEqual("data"u8)) { data = new ArraySegment<byte>(w, body, len); return haveFmt; }
            pos = body + len + (len & 1);
        }
        return false;
    }
}
