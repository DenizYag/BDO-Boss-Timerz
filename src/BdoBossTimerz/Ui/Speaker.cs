using System.Globalization;
using System.Media;
using System.Speech.Synthesis;

namespace BdoBossTimerz.Ui;

/// <summary>Speaks announcements: prerecorded clips first (<see cref="VoiceClips"/>), otherwise the Windows voice. Never throws.</summary>
public sealed class Speaker : IDisposable
{
    private SpeechSynthesizer? _synth;
    private SoundPlayer? _player;
    private MemoryStream? _clip;

    public bool Speak(string text)
    {
        try
        {
            byte[]? wav = VoiceClips.Build(text);
            if (wav != null && PlayClip(wav)) return true;
            return SpeakTts(text);
        }
        catch { return false; }
    }

    private bool PlayClip(byte[] wav)
    {
        try
        {
            _synth?.SpeakAsyncCancelAll();
            StopClip();
            _clip = new MemoryStream(wav, writable: false);
            _player = new SoundPlayer(_clip);
            _player.Play(); // asynchronous, one sentence at a time
            return true;
        }
        catch { StopClip(); return false; }
    }

    private void StopClip()
    {
        _player?.Stop();
        _player?.Dispose(); _player = null;
        _clip?.Dispose(); _clip = null;
    }

    private bool SpeakTts(string text)
    {
        try
        {
            StopClip();
            if (_synth == null)
            {
                var s = new SpeechSynthesizer();
                try { s.SelectVoiceByHints(VoiceGender.NotSet, VoiceAge.NotSet, 0, new CultureInfo("en-US")); } catch { }
                try { s.SetOutputToDefaultAudioDevice(); } catch { s.Dispose(); throw; }
                _synth = s;
            }
            _synth.SpeakAsyncCancelAll();
            _synth.SpeakAsync(text);
            return true;
        }
        catch { return false; }
    }

    public void Dispose() { StopClip(); _synth?.Dispose(); _synth = null; }
}
