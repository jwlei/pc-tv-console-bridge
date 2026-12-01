using System.Runtime.InteropServices;

namespace PcTvConsoleBridge.Platform.Audio;

/// <summary>
/// Opens (but never plays on) an audio output in this process, so Windows creates an audio session for it.
/// Only used by the sound self-test: per-app routing is only accepted for processes with a session.
/// </summary>
public sealed partial class SilentAudioSession : IDisposable
{
    private nint _handle;

    public SilentAudioSession()
    {
        var format = new WaveFormat
        {
            FormatTag = 1,          // PCM
            Channels = 2,
            SamplesPerSec = 48000,
            BitsPerSample = 16,
            BlockAlign = 4,
            AvgBytesPerSec = 48000 * 4,
        };
        Result = waveOutOpen(out _handle, WaveMapper, ref format, 0, 0, 0);
    }

    /// <summary>0 when the session was opened.</summary>
    public int Result { get; }

    public void Dispose()
    {
        if (_handle != 0)
        {
            _ = waveOutClose(_handle);
            _handle = 0;
        }
    }

    private const uint WaveMapper = unchecked((uint)-1);

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    private struct WaveFormat
    {
        public ushort FormatTag;
        public ushort Channels;
        public uint SamplesPerSec;
        public uint AvgBytesPerSec;
        public ushort BlockAlign;
        public ushort BitsPerSample;
        public ushort Size;
    }

#pragma warning disable SA1300, IDE1006 // native names
    [LibraryImport("winmm.dll")]
    private static partial int waveOutOpen(out nint handle, uint deviceId, ref WaveFormat format, nint callback, nint instance, uint flags);

    [LibraryImport("winmm.dll")]
    private static partial int waveOutClose(nint handle);
#pragma warning restore SA1300, IDE1006
}
