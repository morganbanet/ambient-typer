using System.Runtime.InteropServices;

namespace AmbientTyper;

/// <summary>
/// Minimal binding to libpulse-simple, which every Ubuntu desktop has (PipeWire serves the PulseAudio protocol).
/// One playback stream of 32-bit float stereo; the server moves it to whatever output device is the default.
/// </summary>
static unsafe class Pulse
{
    const string SimpleLib = "libpulse-simple.so.0";
    const string Lib = "libpulse.so.0";
    const int PA_STREAM_PLAYBACK = 1;
    const int PA_SAMPLE_FLOAT32LE = 5;

    [StructLayout(LayoutKind.Sequential)]
    struct SampleSpec { public int Format; public uint Rate; public byte Channels; }

    [StructLayout(LayoutKind.Sequential)]
    struct BufferAttr { public uint MaxLength, TLength, PreBuf, MinReq, FragSize; }

    [DllImport(SimpleLib)]
    static extern IntPtr pa_simple_new(string? server, string name, int dir, string? dev, string streamName,
        ref SampleSpec spec, IntPtr channelMap, ref BufferAttr attr, out int error);

    [DllImport(SimpleLib)]
    static extern int pa_simple_write(IntPtr s, void* data, nuint bytes, out int error);

    [DllImport(SimpleLib)]
    static extern void pa_simple_free(IntPtr s);

    [DllImport(Lib)]
    static extern IntPtr pa_strerror(int error);

    /// <summary>Opens a low-latency playback stream. Returns 0 and an error message on failure.</summary>
    public static IntPtr Open(int sampleRate, int channels, int targetLatencyMs, int chunkFrames, out string? error)
    {
        error = null;
        try
        {
            var spec = new SampleSpec { Format = PA_SAMPLE_FLOAT32LE, Rate = (uint)sampleRate, Channels = (byte)channels };
            uint frameBytes = (uint)(channels * sizeof(float));
            var attr = new BufferAttr
            {
                MaxLength = uint.MaxValue,
                TLength = (uint)(sampleRate * targetLatencyMs / 1000) * frameBytes, // how far ahead we write
                PreBuf = uint.MaxValue,
                MinReq = (uint)chunkFrames * frameBytes,
                FragSize = uint.MaxValue,
            };
            IntPtr s = pa_simple_new(null, "Ambient Typer", PA_STREAM_PLAYBACK, null, "Keyboard and mouse sounds",
                ref spec, IntPtr.Zero, ref attr, out int code);
            if (s == IntPtr.Zero) error = Describe(code);
            return s;
        }
        catch (DllNotFoundException)
        {
            error = "PulseAudio client library (libpulse0) isn't installed";
            return IntPtr.Zero;
        }
    }

    /// <summary>Writes interleaved samples; blocks while the server's buffer is full. False when the stream broke.</summary>
    public static bool Write(IntPtr stream, float[] samples, out string? error)
    {
        error = null;
        fixed (float* p = samples)
        {
            if (pa_simple_write(stream, p, (nuint)(samples.Length * sizeof(float)), out int code) == 0) return true;
            error = Describe(code);
            return false;
        }
    }

    public static void Close(IntPtr stream)
    {
        if (stream != IntPtr.Zero) pa_simple_free(stream);
    }

    static string Describe(int code)
    {
        try { return Marshal.PtrToStringUTF8(pa_strerror(code)) ?? $"error {code}"; }
        catch { return $"error {code}"; }
    }
}
