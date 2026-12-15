using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace AmbientTyper;

/// <summary>
/// Low-latency, polyphonic one-shot sample player. Keeps a single always-running output stream and mixes
/// short clips into it, so key presses never wait on device start-up. Follows the Windows default output
/// device (e.g. when headphones are plugged in).
/// </summary>
sealed class AudioEngine : IDisposable, IMMNotificationClient
{
    public const int SampleRate = 48000;

    readonly MixingSampleProvider mixer;
    readonly OutputStage stage;
    readonly object gate = new();
    readonly System.Threading.Timer restartTimer;
    MMDeviceEnumerator? enumerator;
    IWavePlayer? output;
    volatile bool running;
    bool disposed;

    public float Volume
    {
        get => stage.Volume;
        set => stage.Volume = Math.Clamp(value, 0f, 1f);
    }

    public AudioEngine()
    {
        mixer = new MixingSampleProvider(WaveFormat.CreateIeeeFloatWaveFormat(SampleRate, 2)) { ReadFully = true };
        stage = new OutputStage(mixer);

        // Output devices are created/destroyed on a thread-pool (MTA) thread to keep COM happy.
        restartTimer = new System.Threading.Timer(_ => StartOutput(), null, Timeout.Infinite, Timeout.Infinite);

        try
        {
            enumerator = new MMDeviceEnumerator();
            enumerator.RegisterEndpointNotificationCallback(this);
        }
        catch
        {
            enumerator = null;
        }

        ScheduleRestart(0);
    }

    /// <summary>Plays a mono clip. gain: linear, pitch: playback-rate multiplier, pan: -1 (left) .. 1 (right).</summary>
    public void Play(float[] clip, float gain, float pitch, float pan)
    {
        if (!running || clip.Length < 2) return;
        try
        {
            mixer.AddMixerInput(new Voice(clip, gain, pitch, pan, mixer.WaveFormat));
        }
        catch
        {
            // Mixer full or shutting down: dropping a click is fine.
        }
    }

    void ScheduleRestart(int delayMs)
    {
        lock (gate)
        {
            if (!disposed) restartTimer.Change(delayMs, Timeout.Infinite);
        }
    }

    void StartOutput()
    {
        lock (gate)
        {
            if (disposed) return;
            StopOutputLocked();

            IWavePlayer? player = null;
            try
            {
                var wasapi = new WasapiOut(AudioClientShareMode.Shared, true, 25);
                wasapi.Init(stage);
                player = wasapi;
            }
            catch
            {
                try
                {
                    var waveOut = new WaveOutEvent { DesiredLatency = 80, NumberOfBuffers = 3 };
                    waveOut.Init(stage);
                    player = waveOut;
                }
                catch
                {
                    player = null;
                }
            }

            if (player == null)
            {
                // No usable device right now (e.g. none plugged in). Try again shortly.
                restartTimer.Change(5000, Timeout.Infinite);
                return;
            }

            player.PlaybackStopped += OnPlaybackStopped;
            player.Play();
            output = player;
            running = true;
        }
    }

    void StopOutputLocked()
    {
        running = false;
        if (output == null) return;
        output.PlaybackStopped -= OnPlaybackStopped;
        try { output.Stop(); } catch { }
        try { output.Dispose(); } catch { }
        output = null;
        mixer.RemoveAllMixerInputs();
    }

    void OnPlaybackStopped(object? sender, StoppedEventArgs e)
    {
        // Only fires unexpectedly (we unsubscribe before stopping ourselves) — e.g. the device was unplugged.
        running = false;
        ScheduleRestart(1000);
    }

    // ---- IMMNotificationClient: follow the default playback device ----
    public void OnDefaultDeviceChanged(DataFlow flow, Role role, string defaultDeviceId)
    {
        if (flow == DataFlow.Render) ScheduleRestart(300); // debounced: fires once per role
    }
    public void OnDeviceStateChanged(string deviceId, DeviceState newState) { }
    public void OnDeviceAdded(string pwstrDeviceId) { }
    public void OnDeviceRemoved(string deviceId) { }
    public void OnPropertyValueChanged(string pwstrDeviceId, PropertyKey key) { }

    public void Dispose()
    {
        lock (gate)
        {
            if (disposed) return;
            disposed = true;
            restartTimer.Change(Timeout.Infinite, Timeout.Infinite);
        }
        restartTimer.Dispose();
        Task.Run(() => { lock (gate) StopOutputLocked(); }).Wait(2000);
        try
        {
            enumerator?.UnregisterEndpointNotificationCallback(this);
            enumerator?.Dispose();
        }
        catch { }
    }

    /// <summary>One playing instance of a clip, resampled for pitch and panned to stereo.</summary>
    sealed class Voice : ISampleProvider
    {
        readonly float[] data;
        readonly double rate;
        readonly float gainL, gainR;
        double pos;

        public WaveFormat WaveFormat { get; }

        public Voice(float[] data, float gain, float pitch, float pan, WaveFormat format)
        {
            this.data = data;
            rate = pitch;
            WaveFormat = format;
            // Equal-power pan, normalised so centre = unity gain.
            double angle = (Math.Clamp(pan, -1f, 1f) + 1) * Math.PI / 4;
            gainL = (float)(Math.Cos(angle) * Math.Sqrt(2) * gain);
            gainR = (float)(Math.Sin(angle) * Math.Sqrt(2) * gain);
        }

        public int Read(float[] buffer, int offset, int count)
        {
            int written = 0;
            int frames = count / 2;
            int last = data.Length - 1;
            for (int i = 0; i < frames; i++)
            {
                int idx = (int)pos;
                if (idx >= last) break;
                float frac = (float)(pos - idx);
                float s = data[idx] + (data[idx + 1] - data[idx]) * frac;
                buffer[offset + written++] = s * gainL;
                buffer[offset + written++] = s * gainR;
                pos += rate;
            }
            return written; // returning < count tells the mixer this voice is finished
        }
    }

    /// <summary>Master volume plus a gentle soft-clipper so bursts of fast typing never crackle.</summary>
    sealed class OutputStage : ISampleProvider
    {
        readonly ISampleProvider source;
        volatile float volume = 1f;

        public OutputStage(ISampleProvider source) => this.source = source;
        public WaveFormat WaveFormat => source.WaveFormat;
        public float Volume { get => volume; set => volume = value; }

        public int Read(float[] buffer, int offset, int count)
        {
            int n = source.Read(buffer, offset, count);
            float v = volume;
            for (int i = offset; i < offset + n; i++)
            {
                float x = buffer[i] * v;
                float a = Math.Abs(x);
                // Only peaks near full scale are rounded off, so single clicks pass through untouched.
                if (a > 0.9f) x = Math.Sign(x) * (0.9f + 0.1f * MathF.Tanh((a - 0.9f) / 0.1f));
                buffer[i] = x;
            }
            return n;
        }
    }
}
