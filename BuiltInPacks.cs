namespace AmbientTyper;

/// <summary>
/// Built-in sound packs, synthesised at start-up (no audio files to ship). Every pack gets several
/// slightly different variants per key type so typing sounds organic rather than looped.
/// </summary>
/// <summary>
/// The packs new users start with. They're official Mechvibes recordings licensed for personal use only, so they
/// aren't shipped with the app: it downloads them from the Mechvibes library on first run (built-in sounds play
/// until then, or if the PC is offline).
/// </summary>
static class DefaultPacks
{
    public const string KeyboardName = "CherryMX Brown - ABS keycaps";
    public const string KeyboardId = "default-keyboard-cherrymx-brown-abs";
    public const string MouseName = "Wooden";
    public const string MouseId = "default-mouse-wooden";
}

static class BuiltInPacks
{
    public const string DefaultPackName = "Mechanical — clicky";

    public const string DefaultMousePackName = "Classic click";

    static readonly Lazy<List<SoundPack>> all = new(Create);
    static readonly Lazy<List<SoundPack>> mouse = new(CreateMouse);
    /// <summary>Built-in keyboard packs.</summary>
    public static List<SoundPack> All => all.Value;
    /// <summary>Built-in mouse packs.</summary>
    public static List<SoundPack> Mouse => mouse.Value;

    static List<SoundPack> CreateMouse() => new()
    {
        ClassicMouse(),
        SoftMouse(),
    };

    // ---------------- Mouse: classic microswitch ----------------
    static SoundPack ClassicMouse()
    {
        var r = new Random(6006);
        var p = new SoundPack { Name = DefaultMousePackName, Kind = PackKind.Mouse };
        Fill(p.Keys, 6, r, r =>
        {
            var b = Synth.New(0.04);
            Synth.Noise(b, r, 0, Synth.Vary(r, 0.0007, .2), 1.0, Biquad.BandPass(Synth.Vary(r, 4500, .12), 1.2)); // switch snap
            Synth.Tone(b, 0, Synth.Vary(r, 3200, .08), 0.0015, 0.3);
            Synth.Noise(b, r, 0.0015, Synth.Vary(r, 0.003, .2), 0.5, Biquad.BandPass(Synth.Vary(r, 1600, .12), 1.0)); // shell
            Synth.Tone(b, 0.0015, Synth.Vary(r, 900, .1), 0.004, 0.15);
            return Synth.Finish(b, 0.5);
        });
        Fill(p.KeyUps, 6, r, r =>
        {
            var b = Synth.New(0.03);
            Synth.Noise(b, r, 0, Synth.Vary(r, 0.0006, .2), 1.0, Biquad.BandPass(Synth.Vary(r, 5200, .12), 1.2));
            Synth.Noise(b, r, 0.001, 0.002, 0.3, Biquad.BandPass(Synth.Vary(r, 2000, .12), 1.0));
            return Synth.Finish(b, 0.33);
        });
        Fill(p.Wheel, 4, r, r =>
        {
            var b = Synth.New(0.015);
            Synth.Noise(b, r, 0, 0.0004, 1.0, Biquad.HighPass(Synth.Vary(r, 3000, .15)));
            Synth.Tone(b, 0, Synth.Vary(r, 2500, .1), 0.0008, 0.2);
            return Synth.Finish(b, 0.18);
        });
        return p;
    }

    // ---------------- Mouse: soft / silent switches ----------------
    static SoundPack SoftMouse()
    {
        var r = new Random(7007);
        var p = new SoundPack { Name = "Soft click", Kind = PackKind.Mouse };
        Fill(p.Keys, 6, r, r =>
        {
            var b = Synth.New(0.04);
            Synth.Noise(b, r, 0, Synth.Vary(r, 0.003, .2), 1.0, Biquad.LowPass(Synth.Vary(r, 1500, .15)));
            Synth.Tone(b, 0, Synth.Vary(r, 250, .1), 0.006, 0.3);
            return Synth.Finish(b, 0.35);
        });
        Fill(p.KeyUps, 6, r, r =>
        {
            var b = Synth.New(0.025);
            Synth.Noise(b, r, 0, 0.002, 1.0, Biquad.LowPass(Synth.Vary(r, 2000, .15)));
            return Synth.Finish(b, 0.18);
        });
        Fill(p.Wheel, 4, r, r =>
        {
            var b = Synth.New(0.012);
            Synth.Noise(b, r, 0, 0.0008, 1.0, Biquad.LowPass(Synth.Vary(r, 2500, .15)));
            return Synth.Finish(b, 0.1);
        });
        return p;
    }

    static List<SoundPack> Create() => new()
    {
        Clicky(),
        Thocky(),
        Typewriter(),
        Laptop(),
        Bubbles(),
    };

    static void Fill(List<float[]> list, int count, Random r, Func<Random, float[]> make)
    {
        for (int i = 0; i < count; i++) list.Add(make(r));
    }

    // ---------------- Mechanical, clicky (blue-switch style) ----------------
    static SoundPack Clicky()
    {
        var r = new Random(1001);
        var p = new SoundPack { Name = DefaultPackName };
        Fill(p.Keys, 8, r, r => ClickyKey(r, thockHz: 245, bodyHz: 1350, peak: 0.65));
        Fill(p.Backspace, 3, r, r => ClickyKey(r, thockHz: 195, bodyHz: 1050, peak: 0.7));
        Fill(p.Enter, 3, r, r => ClickyBig(r, thockHz: 165, bodyHz: 900, rattle: 0.12, peak: 0.8));
        Fill(p.Space, 3, r, r => ClickyBig(r, thockHz: 120, bodyHz: 650, rattle: 0.25, peak: 0.8));
        Fill(p.KeyUps, 6, r, r =>
        {
            var b = Synth.New(0.05);
            Synth.Noise(b, r, 0, Synth.Vary(r, 0.0018, .2), 0.8, Biquad.BandPass(Synth.Vary(r, 2900, .15), 1.1));
            Synth.Tone(b, 0, Synth.Vary(r, 620, .1), 0.004, 0.2);
            return Synth.Finish(b, 0.28);
        });
        return p;
    }

    static float[] ClickyKey(Random r, double thockHz, double bodyHz, double peak)
    {
        var b = Synth.New(0.13);
        // the click leaf snapping on the way down
        Synth.Noise(b, r, 0, Synth.Vary(r, 0.0012, .2), 1.0, Biquad.BandPass(Synth.Vary(r, 4300, .15), 1.4));
        Synth.Tone(b, 0, Synth.Vary(r, 5200, .08), 0.0012, 0.25);
        // bottoming out a few ms later
        double t = Synth.Vary(r, 0.016, .25);
        Synth.Noise(b, r, t, Synth.Vary(r, 0.005, .2), 0.9, Biquad.BandPass(Synth.Vary(r, bodyHz, .15), 0.9));
        Synth.Tone(b, t, Synth.Vary(r, thockHz, .08), Synth.Vary(r, 0.016, .2), 0.55);
        Synth.Tone(b, t, Synth.Vary(r, 2300, .1), 0.006, 0.12);
        return Synth.Finish(b, peak);
    }

    static float[] ClickyBig(Random r, double thockHz, double bodyHz, double rattle, double peak)
    {
        var b = Synth.New(0.2);
        Synth.Noise(b, r, 0, 0.0012, 0.6, Biquad.BandPass(Synth.Vary(r, 3800, .1), 1.4));
        double t = Synth.Vary(r, 0.018, .2);
        Synth.Noise(b, r, t, Synth.Vary(r, 0.01, .2), 1.0, Biquad.BandPass(Synth.Vary(r, bodyHz, .1), 0.8));
        Synth.Tone(b, t, Synth.Vary(r, thockHz, .06), Synth.Vary(r, 0.035, .15), 0.7);
        // stabiliser wire rattle
        Synth.Noise(b, r, t + Synth.Vary(r, 0.012, .2), 0.002, rattle, Biquad.HighPass(3500));
        Synth.Noise(b, r, t + Synth.Vary(r, 0.024, .2), 0.002, rattle * 0.6, Biquad.HighPass(3500));
        return Synth.Finish(b, peak);
    }

    // ---------------- Mechanical, thocky (lubed linear) ----------------
    static SoundPack Thocky()
    {
        var r = new Random(2002);
        var p = new SoundPack { Name = "Mechanical — thocky" };
        Fill(p.Keys, 8, r, r => ThockKey(r, thockHz: 150, bodyHz: 620, tau: 0.024, peak: 0.7));
        Fill(p.Backspace, 3, r, r => ThockKey(r, thockHz: 125, bodyHz: 540, tau: 0.03, peak: 0.72));
        Fill(p.Enter, 3, r, r => ThockKey(r, thockHz: 112, bodyHz: 480, tau: 0.036, peak: 0.78));
        Fill(p.Space, 3, r, r =>
        {
            var b = ThockRaw(r, thockHz: 92, bodyHz: 400, tau: 0.05, length: 0.22);
            Synth.Noise(b, r, Synth.Vary(r, 0.016, .2), 0.002, 0.08, Biquad.HighPass(3000));
            return Synth.Finish(b, 0.8);
        });
        Fill(p.KeyUps, 6, r, r =>
        {
            var b = Synth.New(0.05);
            Synth.Noise(b, r, 0, Synth.Vary(r, 0.0022, .2), 0.7, Biquad.BandPass(Synth.Vary(r, 1500, .15), 0.9));
            Synth.Tone(b, 0, Synth.Vary(r, 310, .1), 0.006, 0.3);
            return Synth.Finish(b, 0.22);
        });
        return p;
    }

    static float[] ThockKey(Random r, double thockHz, double bodyHz, double tau, double peak) =>
        Synth.Finish(ThockRaw(r, thockHz, bodyHz, tau, 0.13), peak);

    static float[] ThockRaw(Random r, double thockHz, double bodyHz, double tau, double length)
    {
        var b = Synth.New(length);
        Synth.Noise(b, r, 0, 0.0008, 0.3, Biquad.BandPass(Synth.Vary(r, 2100, .15), 1.0)); // keycap contact
        double t = Synth.Vary(r, 0.004, .3);
        Synth.Noise(b, r, t, Synth.Vary(r, 0.008, .2), 1.0, Biquad.BandPass(Synth.Vary(r, bodyHz, .12), 0.7));
        Synth.Tone(b, t, Synth.Vary(r, thockHz, .07), Synth.Vary(r, tau, .15), 0.8);
        Synth.Tone(b, t, Synth.Vary(r, thockHz * 3.1, .08), tau * 0.4, 0.28);
        return b;
    }

    // ---------------- Typewriter ----------------
    static SoundPack Typewriter()
    {
        var r = new Random(3003);
        var p = new SoundPack { Name = "Typewriter" };
        Fill(p.Keys, 8, r, r => TypeKey(r, strikeHz: 1900, thudHz: 105, peak: 0.72));
        Fill(p.Backspace, 3, r, r => TypeKey(r, strikeHz: 1450, thudHz: 92, peak: 0.72));
        Fill(p.Space, 3, r, r =>
        {
            // space bar: no type bar, just the carriage escapement stepping along
            var b = Synth.New(0.12);
            Synth.Noise(b, r, 0, 0.004, 0.7, Biquad.BandPass(Synth.Vary(r, 1200, .1), 1.0));
            Synth.Tone(b, 0, Synth.Vary(r, 90, .08), 0.02, 0.4);
            Synth.Noise(b, r, Synth.Vary(r, 0.02, .15), 0.0015, 0.4, Biquad.HighPass(3000));
            Synth.Noise(b, r, Synth.Vary(r, 0.036, .15), 0.0015, 0.3, Biquad.HighPass(3000));
            return Synth.Finish(b, 0.6);
        });
        Fill(p.Enter, 2, r, CarriageReturn);
        // no key-up sounds: typewriters are quiet on the way back up
        return p;
    }

    static float[] TypeKey(Random r, double strikeHz, double thudHz, double peak)
    {
        var b = Synth.New(0.2);
        // type bar hitting the paper and platen
        Synth.Noise(b, r, 0, Synth.Vary(r, 0.003, .2), 1.0, Biquad.BandPass(Synth.Vary(r, strikeHz, .15), 1.2));
        Synth.Noise(b, r, 0.0015, 0.008, 0.6, Biquad.LowPass(700));
        Synth.Tone(b, 0, Synth.Vary(r, thudHz, .1), 0.02, 0.5);
        // metallic ring of the type bar
        double f = Synth.Vary(r, 1150, .06);
        Synth.Tone(b, 0, f, 0.045, 0.12);
        Synth.Tone(b, 0, f * 2.31, 0.03, 0.08);
        Synth.Tone(b, 0, f * 3.47, 0.02, 0.05);
        // type bar falling back into the basket
        double tr = Synth.Vary(r, 0.075, .2);
        Synth.Noise(b, r, tr, 0.0025, 0.3, Biquad.BandPass(2600, 1.5));
        Synth.Tone(b, tr, 800, 0.006, 0.08);
        return Synth.Finish(b, peak);
    }

    static float[] CarriageReturn(Random r)
    {
        var b = Synth.New(1.6);
        // ding!
        double bell = Synth.Vary(r, 2093, .01);
        Synth.Tone(b, 0, bell, 0.5, 0.35, attack: 0.001);
        Synth.Tone(b, 0, bell * 2.76, 0.18, 0.12, attack: 0.001);
        Synth.Tone(b, 0, bell * 5.40, 0.06, 0.05, attack: 0.001);
        // lever hit
        double t = 0.11;
        Synth.Noise(b, r, t, 0.005, 0.8, Biquad.BandPass(1500, 1.0));
        Synth.Tone(b, t, 95, 0.03, 0.4);
        // zzzip: ratchet clicks while the carriage slides back, slowing down
        Synth.Noise(b, r, t + 0.03, 0.12, 0.06, Biquad.BandPass(900, 0.5), attack: 0.05, length: 0.32);
        t += 0.05;
        for (int i = 0; i < 16; i++)
        {
            Synth.Noise(b, r, t, 0.0015, Synth.Vary(r, 0.35, .3), Biquad.HighPass(2500, 0.7));
            Synth.Tone(b, t, Synth.Vary(r, 3200, .1), 0.002, 0.06);
            t += 0.016 + i * 0.0011;
        }
        // carriage slams into its stop
        t += 0.01;
        Synth.Noise(b, r, t, 0.008, 1.0, Biquad.BandPass(800, 0.8));
        Synth.Tone(b, t, 85, 0.04, 0.6);
        return Synth.Finish(b, 0.85);
    }

    // ---------------- Soft laptop / membrane ----------------
    static SoundPack Laptop()
    {
        var r = new Random(4004);
        var p = new SoundPack { Name = "Soft laptop keys" };
        Fill(p.Keys, 8, r, r => SoftKey(r, lowpass: 1800, thudHz: 180, tau: 0.004, peak: 0.45));
        Fill(p.Backspace, 3, r, r => SoftKey(r, lowpass: 1500, thudHz: 160, tau: 0.005, peak: 0.48));
        Fill(p.Enter, 3, r, r => SoftKey(r, lowpass: 1300, thudHz: 140, tau: 0.007, peak: 0.52));
        Fill(p.Space, 3, r, r => SoftKey(r, lowpass: 1000, thudHz: 118, tau: 0.009, peak: 0.55));
        Fill(p.KeyUps, 6, r, r =>
        {
            var b = Synth.New(0.03);
            Synth.Noise(b, r, 0, 0.002, 0.6, Biquad.LowPass(Synth.Vary(r, 2200, .15)));
            return Synth.Finish(b, 0.13);
        });
        return p;
    }

    static float[] SoftKey(Random r, double lowpass, double thudHz, double tau, double peak)
    {
        var b = Synth.New(0.07);
        Synth.Noise(b, r, 0, 0.0008, 0.3, Biquad.BandPass(Synth.Vary(r, 3000, .15), 1.0));
        Synth.Noise(b, r, 0.001, Synth.Vary(r, tau, .2), 0.8, Biquad.LowPass(Synth.Vary(r, lowpass, .15)));
        Synth.Tone(b, 0.001, Synth.Vary(r, thudHz, .1), tau * 2, 0.3);
        return Synth.Finish(b, peak);
    }

    // ---------------- Bubble pop ----------------
    static SoundPack Bubbles()
    {
        var r = new Random(5005);
        var p = new SoundPack { Name = "Bubble pop" };
        Fill(p.Keys, 8, r, r => Pop(r, from: Synth.Vary(r, 700, .25), to: 1.9, tau: 0.018, peak: 0.5));
        Fill(p.Space, 3, r, r => Pop(r, from: Synth.Vary(r, 330, .1), to: 1.85, tau: 0.03, peak: 0.55));
        Fill(p.Backspace, 3, r, r => Pop(r, from: Synth.Vary(r, 950, .1), to: 0.5, tau: 0.02, peak: 0.5)); // "un-pop"
        Fill(p.Enter, 2, r, r =>
        {
            var b = Synth.New(0.16);
            Synth.Tone(b, 0, 500, 0.02, 0.9, attack: 0.001, freqEnd: 950, sweepTau: 0.012);
            Synth.Tone(b, 0.06, 760, 0.025, 0.9, attack: 0.001, freqEnd: 1450, sweepTau: 0.012);
            return Synth.Finish(b, 0.55);
        });
        Fill(p.KeyUps, 6, r, r => Pop(r, from: Synth.Vary(r, 1500, .15), to: 1.35, tau: 0.007, peak: 0.1));
        return p;
    }

    static float[] Pop(Random r, double from, double to, double tau, double peak)
    {
        var b = Synth.New(tau * 5);
        Synth.Tone(b, 0, from, tau, 0.9, attack: 0.001, freqEnd: from * to, sweepTau: tau * 0.7);
        Synth.Noise(b, r, 0, 0.0005, 0.12, Biquad.BandPass(3000, 1.0));
        return Synth.Finish(b, peak);
    }
}

/// <summary>Tiny percussive-sound synthesiser: filtered noise bursts and decaying (optionally sweeping) sines.</summary>
static class Synth
{
    const int Rate = AudioEngine.SampleRate;

    public static float[] New(double seconds) => new float[(int)(seconds * Rate)];

    /// <summary>Randomises a value by ±pct (0.1 = ±10%).</summary>
    public static double Vary(Random r, double value, double pct) => value * (1 + (r.NextDouble() * 2 - 1) * pct);

    /// <summary>Adds an exponentially decaying burst of filtered white noise.</summary>
    public static void Noise(float[] b, Random r, double start, double tau, double amp, Biquad filter,
        double attack = 0.0003, double length = 0)
    {
        int s = (int)(start * Rate);
        int n = (int)((length > 0 ? length : tau * 8) * Rate);
        for (int i = 0; i < n && s + i < b.Length; i++)
        {
            double t = (double)i / Rate;
            double env = amp * Math.Exp(-t / tau) * (t < attack ? t / attack : 1);
            if (length > 0 && t < attack) env = amp * t / attack; // swell for long "whoosh" sounds
            b[s + i] += (float)(filter.Process(r.NextDouble() * 2 - 1) * env);
        }
    }

    /// <summary>Adds a decaying sine; if freqEnd > 0 it glides from freq to freqEnd.</summary>
    public static void Tone(float[] b, double start, double freq, double tau, double amp,
        double attack = 0.0005, double freqEnd = 0, double sweepTau = 0.01)
    {
        int s = (int)(start * Rate);
        int n = (int)(tau * 8 * Rate);
        double phase = 0;
        for (int i = 0; i < n && s + i < b.Length; i++)
        {
            double t = (double)i / Rate;
            double f = freqEnd > 0 ? freqEnd + (freq - freqEnd) * Math.Exp(-t / sweepTau) : freq;
            phase += 2 * Math.PI * f / Rate;
            double env = amp * Math.Exp(-t / tau) * (t < attack ? t / attack : 1);
            b[s + i] += (float)(Math.Sin(phase) * env);
        }
    }

    /// <summary>Removes DC/rumble, fades the tail and normalises to the given peak.</summary>
    public static float[] Finish(float[] b, double peak)
    {
        var hp = Biquad.HighPass(35);
        for (int i = 0; i < b.Length; i++) b[i] = (float)hp.Process(b[i]);

        int fade = Math.Max(1, b.Length / 10);
        for (int i = 0; i < fade; i++) b[b.Length - 1 - i] *= (float)i / fade;

        float max = 0;
        foreach (float x in b) max = Math.Max(max, Math.Abs(x));
        if (max > 0)
        {
            float scale = (float)(peak / max);
            for (int i = 0; i < b.Length; i++) b[i] *= scale;
        }
        return b;
    }
}

/// <summary>RBJ-cookbook biquad filter.</summary>
sealed class Biquad
{
    double b0, b1, b2, a1, a2, z1, z2;

    public static Biquad LowPass(double hz, double q = 0.707) => Make(0, hz, q);
    public static Biquad HighPass(double hz, double q = 0.707) => Make(1, hz, q);
    public static Biquad BandPass(double hz, double q = 1.0) => Make(2, hz, q);

    static Biquad Make(int type, double hz, double q)
    {
        hz = Math.Min(hz, AudioEngine.SampleRate * 0.45);
        double w = 2 * Math.PI * hz / AudioEngine.SampleRate;
        double cs = Math.Cos(w), alpha = Math.Sin(w) / (2 * q);
        double nb0, nb1, nb2;
        switch (type)
        {
            case 0: nb0 = (1 - cs) / 2; nb1 = 1 - cs; nb2 = nb0; break;
            case 1: nb0 = (1 + cs) / 2; nb1 = -(1 + cs); nb2 = nb0; break;
            default: nb0 = alpha; nb1 = 0; nb2 = -alpha; break;
        }
        double a0 = 1 + alpha;
        return new Biquad
        {
            b0 = nb0 / a0, b1 = nb1 / a0, b2 = nb2 / a0,
            a1 = -2 * cs / a0, a2 = (1 - alpha) / a0,
        };
    }

    public double Process(double x)
    {
        double y = b0 * x + z1;
        z1 = b1 * x - a1 * y + z2;
        z2 = b2 * x - a2 * y;
        return y;
    }
}
