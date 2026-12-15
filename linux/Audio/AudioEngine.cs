namespace AmbientTyper;

/// <summary>
/// Low-latency, polyphonic one-shot sample player (the Linux counterpart of the Windows AudioEngine). Keeps one
/// always-running PulseAudio/PipeWire stream and mixes short clips into it, so key presses never wait on device
/// start-up. If the sound server goes away it keeps retrying in the background.
/// </summary>
sealed class AudioEngine : IDisposable
{
    public const int SampleRate = 48000;
    const int Channels = 2;
    const int ChunkFrames = 240;       // 5 ms per write
    const int TargetLatencyMs = 25;    // how far ahead of the speakers we stay
    const int MaxVoices = 64;          // a burst beyond this drops the oldest-started extras

    readonly object gate = new();
    readonly List<Voice> voices = new();
    readonly Thread thread;
    readonly ManualResetEventSlim wake = new(false);
    volatile bool running, disposed;
    volatile float volume = 1f;

    /// <summary>Why there's no sound right now (no sound server, say), or null while playing normally.</summary>
    public string? Problem { get; private set; }

    public float Volume
    {
        get => volume;
        set => volume = Math.Clamp(value, 0f, 1f);
    }

    public AudioEngine()
    {
        thread = new Thread(Run) { IsBackground = true, Name = "Audio output", Priority = ThreadPriority.AboveNormal };
        thread.Start();
    }

    /// <summary>Plays a mono clip. gain: linear, pitch: playback-rate multiplier, pan: -1 (left) .. 1 (right).</summary>
    public void Play(float[] clip, float gain, float pitch, float pan)
    {
        if (!running || clip.Length < 2) return;
        lock (gate)
        {
            if (voices.Count < MaxVoices) voices.Add(new Voice(clip, gain, pitch, pan));
        }
    }

    void Run()
    {
        var buffer = new float[ChunkFrames * Channels];
        while (!disposed)
        {
            IntPtr stream = Pulse.Open(SampleRate, Channels, TargetLatencyMs, ChunkFrames, out string? error);
            if (stream == IntPtr.Zero)
            {
                Problem = "No sound output: " + error;
                wake.Wait(5000); // no sound server yet (e.g. very early at login): try again shortly
                continue;
            }

            Problem = null;
            running = true;
            try
            {
                while (!disposed)
                {
                    Render(buffer);
                    if (!Pulse.Write(stream, buffer, out error))
                    {
                        Problem = "Sound output stopped: " + error;
                        break;
                    }
                }
            }
            finally
            {
                running = false;
                lock (gate) voices.Clear();
                Pulse.Close(stream);
            }
            if (!disposed) wake.Wait(1000);
        }
    }

    void Render(float[] buffer)
    {
        Array.Clear(buffer);
        lock (gate)
        {
            for (int i = voices.Count - 1; i >= 0; i--)
                if (!voices[i].MixInto(buffer)) voices.RemoveAt(i);
        }

        // Master volume plus a gentle soft-clipper so bursts of fast typing never crackle.
        float v = volume;
        for (int i = 0; i < buffer.Length; i++)
        {
            float x = buffer[i] * v;
            float a = Math.Abs(x);
            if (a > 0.9f) x = Math.Sign(x) * (0.9f + 0.1f * MathF.Tanh((a - 0.9f) / 0.1f));
            buffer[i] = x;
        }
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        wake.Set();
        thread.Join(1000);
    }

    /// <summary>One playing instance of a clip, resampled for pitch and panned to stereo.</summary>
    sealed class Voice
    {
        readonly float[] data;
        readonly double rate;
        readonly float gainL, gainR;
        double pos;

        public Voice(float[] data, float gain, float pitch, float pan)
        {
            this.data = data;
            rate = pitch;
            // Equal-power pan, normalised so centre = unity gain.
            double angle = (Math.Clamp(pan, -1f, 1f) + 1) * Math.PI / 4;
            gainL = (float)(Math.Cos(angle) * Math.Sqrt(2) * gain);
            gainR = (float)(Math.Sin(angle) * Math.Sqrt(2) * gain);
        }

        /// <summary>Adds the next stretch of this voice into the buffer. False once it has finished.</summary>
        public bool MixInto(float[] buffer)
        {
            int frames = buffer.Length / Channels;
            int last = data.Length - 1;
            for (int i = 0; i < frames; i++)
            {
                int idx = (int)pos;
                if (idx >= last) return false;
                float frac = (float)(pos - idx);
                float s = data[idx] + (data[idx + 1] - data[idx]) * frac;
                buffer[2 * i] += s * gainL;
                buffer[2 * i + 1] += s * gainR;
                pos += rate;
            }
            return (int)pos < last;
        }
    }
}
