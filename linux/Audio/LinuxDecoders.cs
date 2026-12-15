using System.Diagnostics;
using NAudio.Wave;

namespace AmbientTyper;

/// <summary>
/// Audio decoding for formats Windows handles with Media Foundation. MP3, WAV and AIFF are decoded in managed code;
/// anything else (FLAC, M4A, WMA) goes through ffmpeg when it's installed. (OGG is handled in SoundPack.cs.)
/// </summary>
static class LinuxDecoders
{
    public static (float[] Samples, int Channels, int Rate) Decode(string path, double maxSeconds,
        Func<Func<float[], int, int>, int, float[]> readAll)
    {
        switch (Path.GetExtension(path).ToLowerInvariant())
        {
            case ".mp3":
            {
                // Decoded frame by frame with the encoder delay kept, like the Windows app, so Mechvibes slice times line up.
                using var mp3 = new NLayer.MpegFile(path);
                int channels = mp3.Channels, rate = mp3.SampleRate;
                return (readAll((buf, n) => mp3.ReadSamples(buf, 0, n), (int)(maxSeconds * rate) * channels), channels, rate);
            }
            case ".wav":
            {
                using var reader = new WaveFileReader(path);
                return ReadProvider(reader.ToSampleProvider(), maxSeconds, readAll);
            }
            case ".aif":
            case ".aiff":
            {
                using var reader = new AiffFileReader(path);
                return ReadProvider(reader.ToSampleProvider(), maxSeconds, readAll);
            }
            default:
                return Ffmpeg(path, maxSeconds);
        }
    }

    static (float[], int, int) ReadProvider(ISampleProvider provider, double maxSeconds, Func<Func<float[], int, int>, int, float[]> readAll)
    {
        int channels = provider.WaveFormat.Channels, rate = provider.WaveFormat.SampleRate;
        return (readAll((buf, n) => provider.Read(buf, 0, n), (int)(maxSeconds * rate) * channels), channels, rate);
    }

    /// <summary>Asks ffmpeg for mono 32-bit float at the engine rate.</summary>
    static (float[], int, int) Ffmpeg(string path, double maxSeconds)
    {
        if (!Desktop.HasProgram("ffmpeg"))
            throw new NotSupportedException($"{Path.GetExtension(path)} files need ffmpeg (sudo apt install ffmpeg)");

        var psi = new ProcessStartInfo("ffmpeg") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (string arg in new[] { "-nostdin", "-v", "error", "-t", maxSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture),
                     "-i", path, "-f", "f32le", "-ac", "1", "-ar", AudioEngine.SampleRate.ToString(), "pipe:1" })
            psi.ArgumentList.Add(arg);

        using var p = Process.Start(psi) ?? throw new InvalidOperationException("couldn't start ffmpeg");
        var stderr = p.StandardError.ReadToEndAsync();
        using var ms = new MemoryStream();
        p.StandardOutput.BaseStream.CopyTo(ms);
        p.WaitForExit();
        if (p.ExitCode != 0) throw new InvalidDataException("ffmpeg couldn't read it: " + stderr.Result.Trim());

        byte[] bytes = ms.ToArray();
        var samples = new float[bytes.Length / sizeof(float)];
        Buffer.BlockCopy(bytes, 0, samples, 0, samples.Length * sizeof(float));
        return (samples, 1, AudioEngine.SampleRate);
    }
}
