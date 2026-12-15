using System.IO.Compression;
using System.Text.Json;
using NAudio.Wave;

namespace AmbientTyper;

enum PackSource { BuiltIn, Folder, Mechvibes }
enum PackKind { Keyboard, Mouse }

/// <summary>Sounds for one specific key or mouse button: a press clip and an optional release clip.</summary>
sealed record KeyClip(float[] Down, float[]? Up);

/// <summary>Where a pack installed from the Mechvibes library came from (saved next to it as JSON).</summary>
sealed record LibraryInfo(string Id, long Revision, string Name, string? Author, string? License, string? Url);

sealed class SoundPack
{
    public required string Name { get; init; }
    public PackSource Source { get; init; } = PackSource.BuiltIn;
    public PackKind Kind { get; set; } = PackKind.Keyboard;
    public string? Author { get; init; }
    public string? FolderPath { get; init; }
    /// <summary>Loudness correction for the pack (Mechvibes "recommended_volume").</summary>
    public float Gain { get; init; } = 1f;
    /// <summary>
    /// Whether each play gets a tiny random pitch and loudness change. Keeps synthesized packs from sounding robotic;
    /// Mechvibes packs use it only when their config asks for "random_pitch", so recordings play exactly as recorded.
    /// </summary>
    public bool RandomVariation { get; init; } = true;
    /// <summary>Set when the pack was installed from the Mechvibes library.</summary>
    public LibraryInfo? Library { get; set; }

    public bool IsCustom => Source != PackSource.BuiltIn;

    /// <summary>Per-key sounds keyed by key/button name ("KeyA", "Space", "MouseLeft", …). Used first when present.</summary>
    public Dictionary<string, KeyClip> PerKey { get; } = new(StringComparer.Ordinal);

    // Random-variant pools, used for keys without a per-key sound.
    public List<float[]> Keys { get; } = new();
    public List<float[]> KeyUps { get; } = new();
    public List<float[]> Space { get; } = new();
    public List<float[]> Enter { get; } = new();
    public List<float[]> Backspace { get; } = new();
    /// <summary>Mouse packs: scroll-wheel ticks.</summary>
    public List<float[]> Wheel { get; } = new();

    public bool IsEmpty => PerKey.Count + Keys.Count + Space.Count + Enter.Count + Backspace.Count + Wheel.Count == 0;

    public string Description
    {
        get
        {
            string by = Author is { Length: > 0 } ? " · by " + Author : "";
            return Source switch
            {
                PackSource.Mechvibes when Kind == PackKind.Mouse => $"Mechvibes pack · {PerKey.Count} buttons{by}",
                PackSource.Mechvibes => $"Mechvibes pack · {PerKey.Count} keys{by}",
                PackSource.Folder => $"Custom folder · {Keys.Count + KeyUps.Count + Space.Count + Enter.Count + Backspace.Count + Wheel.Count} sounds",
                _ => "Built in",
            };
        }
    }

    int lastPick = -1;

    public float[]? PickDown(KeyInfo key, Random rng)
    {
        if (PerKey.Count > 0 && KeyCodes.FromKey(key) is { } code && PerKey.TryGetValue(code, out var clip))
            return clip.Down;
        return PickDown(KeyLayout.Classify(key.Vk), rng);
    }

    public float[]? PickDown(KeyKind kind, Random rng)
    {
        var list = kind switch
        {
            KeyKind.Space => Space,
            KeyKind.Enter => Enter,
            KeyKind.Backspace => Backspace,
            _ => Keys,
        };
        if (list.Count == 0) list = Keys; // packs without special-key sounds fall back to regular keys
        return Pick(list, rng);
    }

    public float[]? PickUp(KeyInfo key, Random rng)
    {
        if (PerKey.Count > 0 && KeyCodes.FromKey(key) is { } code && PerKey.TryGetValue(code, out var clip))
            return clip.Up; // a mapped key without a release sound stays silent
        return Pick(KeyUps, rng);
    }

    /// <summary>Sound for a mouse button ("MouseLeft", "MouseWheelUp", …) going down or up.</summary>
    public float[]? PickMouse(string code, bool down, Random rng)
    {
        if (PerKey.TryGetValue(code, out var clip)) return down ? clip.Down : clip.Up;
        if (code.StartsWith("MouseWheel", StringComparison.Ordinal))
        {
            // Packs often define only one wheel direction; use it for both.
            string other = code == "MouseWheelUp" ? "MouseWheelDown" : "MouseWheelUp";
            if (PerKey.TryGetValue(other, out var otherClip)) return otherClip.Down;
            return Pick(Wheel, rng);
        }
        return Pick(down ? Keys : KeyUps, rng);
    }

    float[]? Pick(List<float[]> list, Random rng)
    {
        if (list.Count == 0) return null;
        if (list.Count == 1) return list[0];
        // Avoid the exact same sample twice in a row — sounds less robotic.
        int i = rng.Next(list.Count);
        if (i == lastPick) i = (i + 1 + rng.Next(list.Count - 1)) % list.Count;
        lastPick = i;
        return list[i];
    }

    /// <summary>Fills the random pools from the per-key sounds so unmapped keys still make a matching sound.</summary>
    public void BuildPoolsFromPerKey()
    {
        static bool IsTypingKey(string code) => code.StartsWith("Key", StringComparison.Ordinal) || code.StartsWith("Digit", StringComparison.Ordinal);
        bool hasTypingKeys = PerKey.Keys.Any(IsTypingKey);

        foreach (var (code, clip) in PerKey)
        {
            var list = code switch
            {
                _ when code.StartsWith("MouseWheel", StringComparison.Ordinal) => Wheel,
                "Space" => Space,
                "Enter" or "NumpadEnter" => Enter,
                "Backspace" or "Delete" => Backspace,
                // Unmapped keys borrow from letters/digits, which sound most like an ordinary key.
                _ when !hasTypingKeys || IsTypingKey(code) => Keys,
                _ => null,
            };
            if (list == null) continue;
            list.Add(clip.Down);
            if (clip.Up != null && list == Keys) KeyUps.Add(clip.Up);
        }
    }
}

/// <summary>
/// User packs live in the "sounds" folder next to the exe (mouse packs in "sounds\mouse"). Each sub-folder is a
/// pack: either a Mechvibes pack (it has a config.json) or a plain folder of clips sorted by file name.
/// </summary>
static class CustomPacks
{
    static readonly string[] Extensions = { ".wav", ".ogg", ".mp3", ".flac", ".aiff", ".aif", ".m4a", ".wma" };
    const double MaxClipSeconds = 3.0;
    public const string LibraryInfoFile = "ambienttyper-library.json";

#if LINUX
    /// <summary>Packs live in ~/.local/share/ambient-typer, so installing, updating or removing the app never loses them.</summary>
    public static string Folder => Path.Combine(LinuxPaths.DataDir, "sounds");
#else
    /// <summary>Packs live with the settings in %APPDATA%, so installing, updating or moving the app never loses them.</summary>
    public static string Folder => Path.Combine(Installer.DataDir, "sounds");
#endif
    /// <summary>Where versions before 1.2 kept packs: a "sounds" folder next to the exe.</summary>
    static string LegacyFolder => Path.Combine(AppContext.BaseDirectory, "sounds");

    /// <summary>
    /// Copies packs from the old folder next to the exe into the data folder (packs already there are kept).
    /// Returns true when there was an old folder to copy from. The old folder is left as it was.
    /// </summary>
    public static bool CopyLegacyPacks()
    {
        try
        {
            if (!Directory.Exists(LegacyFolder)) return false;
            if (string.Equals(Path.GetFullPath(LegacyFolder), Path.GetFullPath(Folder), StringComparison.OrdinalIgnoreCase)) return false;
            foreach (var (from, to) in new[] { (LegacyFolder, Folder), (Path.Combine(LegacyFolder, "mouse"), MouseFolder) })
            {
                if (!Directory.Exists(from)) continue;
                foreach (string dir in Directory.GetDirectories(from))
                {
                    if (from == LegacyFolder && Path.GetFileName(dir).Equals("mouse", StringComparison.OrdinalIgnoreCase)) continue;
                    string target = Path.Combine(to, Path.GetFileName(dir));
                    if (!Directory.Exists(target)) CopyDirectory(dir, target);
                }
            }
            return true;
        }
        catch
        {
            return false; // try again next time
        }
    }


    public static string MouseFolder => Path.Combine(Folder, "mouse");
    public static string FolderFor(PackKind kind) => kind == PackKind.Mouse ? MouseFolder : Folder;

    public static bool IsAudioFile(string path) => Extensions.Contains(Path.GetExtension(path).ToLowerInvariant());

    /// <summary>Loads every custom pack, keyboard and mouse. Problems with individual packs go to <paramref name="errors"/>.</summary>
    public static List<SoundPack> Load(List<string>? errors = null)
    {
        var packs = new List<SoundPack>();
        LoadFrom(Folder, PackKind.Keyboard, packs, errors);
        LoadFrom(MouseFolder, PackKind.Mouse, packs, errors);
        return packs;
    }

    static void LoadFrom(string root, PackKind kind, List<SoundPack> packs, List<string>? errors)
    {
        if (!Directory.Exists(root)) return;
        foreach (string dir in Directory.GetDirectories(root).OrderBy(d => d, StringComparer.OrdinalIgnoreCase))
        {
            if (kind == PackKind.Keyboard && string.Equals(dir, MouseFolder, StringComparison.OrdinalIgnoreCase)) continue;
            try
            {
                var pack = MechvibesPack.IsMechvibesFolder(dir) ? MechvibesPack.Load(dir, kind) : LoadClipFolder(dir, kind);
                pack.Library = ReadLibraryInfo(dir);
                if (!pack.IsEmpty) packs.Add(pack);
                else errors?.Add($"{Path.GetFileName(dir)}: no usable sounds found");
            }
            catch (Exception ex)
            {
                errors?.Add($"{Path.GetFileName(dir)}: {ex.Message}");
            }
        }
    }

    static SoundPack LoadClipFolder(string dir, PackKind kind)
    {
        var pack = new SoundPack { Name = Path.GetFileName(dir), Source = PackSource.Folder, Kind = kind, FolderPath = dir };
        foreach (string file in Directory.GetFiles(dir).OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
        {
            if (!IsAudioFile(file)) continue;
            float[] clip;
            try { clip = AudioDecoder.DecodeMono(file, MaxClipSeconds); }
            catch { continue; } // unreadable file: skip it
            if (clip.Length < 2) continue;

            string n = Path.GetFileNameWithoutExtension(file).ToLowerInvariant();
            bool Starts(params string[] prefixes) => prefixes.Any(n.StartsWith);
            var target = kind == PackKind.Mouse
                ? Starts("wheel", "scroll") ? pack.Wheel : Starts("keyup", "release", "up") ? pack.KeyUps : pack.Keys
                : Starts("keyup", "release") ? pack.KeyUps :
                  Starts("space") ? pack.Space :
                  Starts("enter", "return") ? pack.Enter :
                  Starts("backspace", "delete") ? pack.Backspace :
                  pack.Keys;
            target.Add(clip);
        }
        return pack;
    }

    static LibraryInfo? ReadLibraryInfo(string dir)
    {
        try
        {
            string path = Path.Combine(dir, LibraryInfoFile);
            return File.Exists(path) ? JsonSerializer.Deserialize<LibraryInfo>(File.ReadAllText(path)) : null;
        }
        catch { return null; }
    }

    /// <summary>
    /// Installs a pack from a .zip (e.g. one downloaded from Mechvibes) or copies a pack folder into the sounds
    /// folder for its kind. Returns the installed folder.
    /// </summary>
    public static string Install(string source, PackKind kind, string? preferredName = null, LibraryInfo? library = null,
        string? replaceFolder = null)
    {
        string parent = FolderFor(kind);
        Directory.CreateDirectory(parent);

        if (Directory.Exists(source))
        {
            string target = UniqueFolder(parent, preferredName ?? Path.GetFileName(source.TrimEnd('\\', '/')));
            CopyDirectory(source, target);
            return target;
        }

        // Extract to a temp folder first (ExtractToDirectory refuses entries that escape it), then move
        // the folder that actually holds the sounds into place.
        string temp = Path.Combine(Path.GetTempPath(), "AmbientTyper-import-" + Guid.NewGuid().ToString("N"));
        try
        {
            ZipFile.ExtractToDirectory(source, temp);
            string root = FindPackRoot(temp)
                ?? throw new InvalidDataException("The zip doesn't contain a config.json or any audio files.");

            if (replaceFolder != null && Directory.Exists(replaceFolder))
                Directory.Delete(replaceFolder, recursive: true); // updating a library pack in place

            string name = preferredName ?? (root == temp ? Path.GetFileNameWithoutExtension(source) : Path.GetFileName(root));
            string target = replaceFolder ?? UniqueFolder(parent, name);
            CopyDirectory(root, target);
            if (library != null)
                File.WriteAllText(Path.Combine(target, LibraryInfoFile), JsonSerializer.Serialize(library, new JsonSerializerOptions { WriteIndented = true }));
            return target;
        }
        finally
        {
            try { Directory.Delete(temp, recursive: true); } catch { }
        }
    }

    static string? FindPackRoot(string dir)
    {
        var config = Directory.GetFiles(dir, "config.json", SearchOption.AllDirectories)
            .OrderBy(p => p.Length).FirstOrDefault();
        if (config != null) return Path.GetDirectoryName(config);
        var audio = Directory.GetFiles(dir, "*", SearchOption.AllDirectories).Where(IsAudioFile)
            .OrderBy(p => p.Length).FirstOrDefault();
        return audio == null ? null : Path.GetDirectoryName(audio);
    }

    static string UniqueFolder(string parent, string name)
    {
        name = string.Concat(name.Split(Path.GetInvalidFileNameChars())).Trim().TrimEnd('.');
        if (name.Length == 0 || name.Equals("mouse", StringComparison.OrdinalIgnoreCase)) name = "Imported pack";
        if (name.Length > 80) name = name[..80].Trim();
        string path = Path.Combine(parent, name);
        for (int i = 2; Directory.Exists(path); i++) path = Path.Combine(parent, $"{name} ({i})");
        return path;
    }

    static void CopyDirectory(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (string file in Directory.GetFiles(from))
            File.Copy(file, Path.Combine(to, Path.GetFileName(file)));
        foreach (string sub in Directory.GetDirectories(from))
            CopyDirectory(sub, Path.Combine(to, Path.GetFileName(sub)));
    }

#if LINUX
    const string ExportCommand = "ambient-typer --export";
#else
    const string ExportCommand = "AmbientTyper.exe --export";
#endif

    public static void EnsureFolderWithReadme()
    {
        Directory.CreateDirectory(Folder);
        Directory.CreateDirectory(MouseFolder);
        string readme = Path.Combine(Folder, "HOW TO ADD SOUNDS.txt");
        if (File.Exists(readme)) return;
        File.WriteAllText(readme,
            $"""
            Ambient Typer — custom sound packs
            ==================================

            The easiest way: open Ambient Typer and use the "Get more packs" tab to browse and install packs
            from the Mechvibes community library.

            Mechvibes packs
            ---------------
            Any Mechvibes sound pack works (both the old v1 and the new v2 format): a folder with a config.json
            and its audio file(s). Every key plays its own recorded sound.
            Use "Import pack…" in the Ambient Typer window to install a downloaded .zip, or copy the folder in here.
            Mouse packs go in the "mouse" folder (Mechvibes v2 mouse packs are recognised anywhere).

            Your own clips
            --------------
            1. Make a new folder in here (or in "mouse" for mouse sounds). The folder name becomes the pack name.
            2. Drop short audio clips into it (.wav, .ogg, .mp3, .flac, .aiff, .m4a).
            3. Click "Reload" in the Ambient Typer window.

            Keyboard packs — file names decide which key a clip is used for:

              key1.wav, key2.wav, ...        regular keys (any other name also counts as a regular key)
              keyup1.wav, release1.wav, ...  played when a key is released (optional)
              space1.wav, ...                space bar (optional, falls back to regular keys)
              enter1.wav, return1.wav, ...   Enter (optional)
              backspace1.wav, delete1.wav    Backspace / Delete (optional)

            Mouse packs:

              click1.wav, ...                button presses (any other name also counts)
              release1.wav, up1.wav, ...     button releases (optional)
              wheel1.wav, scroll1.wav, ...   scroll wheel ticks (optional)

            Several clips per category are picked at random, which sounds more natural.
            Keep clips short (under ~0.3 s) and trim the silence at the start for the snappiest response.

            Tip: run  {ExportCommand}  to write the built-in packs out as WAV files you can use as a starting point.
            """);
    }
}

static class AudioDecoder
{
    /// <summary>Decodes an audio file to mono float samples at the engine's sample rate.</summary>
    public static float[] DecodeMono(string path, double maxSeconds)
    {
        float[] interleaved;
        int channels, rate;

        if (Path.GetExtension(path).Equals(".ogg", StringComparison.OrdinalIgnoreCase))
        {
            using var vorbis = new NVorbis.VorbisReader(path);
            channels = vorbis.Channels;
            rate = vorbis.SampleRate;
            interleaved = ReadAll((buf, n) => vorbis.ReadSamples(buf, 0, n), (int)(maxSeconds * rate) * channels);
        }
#if LINUX
        else
        {
            // No Media Foundation on Linux: managed decoders for MP3/WAV/AIFF, ffmpeg (if installed) for the rest.
            (interleaved, channels, rate) = LinuxDecoders.Decode(path, maxSeconds, ReadAll);
        }
#else
        else if (Path.GetExtension(path).Equals(".mp3", StringComparison.OrdinalIgnoreCase) && TryMp3(path, maxSeconds) is { } mp3)
        {
            (interleaved, channels, rate) = mp3;
        }
        else
        {
            using var reader = new AudioFileReader(path);
            channels = reader.WaveFormat.Channels;
            rate = reader.WaveFormat.SampleRate;
            interleaved = ReadAll((buf, n) => reader.Read(buf, 0, n), (int)(maxSeconds * rate) * channels);
        }
#endif

        int frames = interleaved.Length / channels;
        var mono = new float[frames];
        for (int f = 0; f < frames; f++)
        {
            float sum = 0;
            for (int c = 0; c < channels; c++) sum += interleaved[f * channels + c];
            mono[f] = sum / channels;
        }
        return Resample(mono, rate);
    }

#if !LINUX
    /// <summary>
    /// Decodes an MP3 frame by frame, keeping the encoder delay at the start. Windows Media Foundation (what
    /// AudioFileReader uses) trims that delay, which shifts everything ~25-50 ms earlier than the times in a
    /// Mechvibes config, so short slices miss the click entirely.
    /// </summary>
    static (float[] Samples, int Channels, int Rate)? TryMp3(string path, double maxSeconds)
    {
        try
        {
            using var reader = new Mp3FileReader(path);
            var provider = reader.ToSampleProvider();
            int channels = provider.WaveFormat.Channels, rate = provider.WaveFormat.SampleRate;
            return (ReadAll((buf, n) => provider.Read(buf, 0, n), (int)(maxSeconds * rate) * channels), channels, rate);
        }
        catch
        {
            return null; // no MP3 decoder available, or an unusual file: fall back to Media Foundation
        }
    }
#endif

    static float[] ReadAll(Func<float[], int, int> read, int maxSamples)
    {
        var all = new List<float>();
        var buf = new float[16384];
        int n;
        while (all.Count < maxSamples && (n = read(buf, buf.Length)) > 0)
            all.AddRange(new ArraySegment<float>(buf, 0, n));
        return all.ToArray();
    }

    /// <summary>
    /// Resamples to the engine rate with a windowed-sinc filter. Clicks are mostly treble, which simple linear
    /// interpolation dulls noticeably, so this keeps them crisp. The filter is tabulated once per rate pair.
    /// </summary>
    static float[] Resample(float[] mono, int srcRate)
    {
        int dstRate = AudioEngine.SampleRate;
        if (srcRate == dstRate || mono.Length < 2) return mono;

        const int ZeroCrossings = 16, Phases = 512;
        double step = (double)srcRate / dstRate;
        double cutoff = Math.Min(1.0, 1.0 / step) * 0.97; // just below the lower Nyquist, to avoid aliasing
        int half = (int)Math.Ceiling(ZeroCrossings / cutoff);
        int taps = 2 * half;

        // table[phase, k]: weight of input sample (idx - half + 1 + k) for output position idx + phase/Phases
        var table = new float[(Phases + 1) * taps];
        for (int ph = 0; ph <= Phases; ph++)
        {
            double frac = (double)ph / Phases, sum = 0;
            for (int k = 0; k < taps; k++)
            {
                double x = k - half + 1 - frac;                    // distance in input samples
                double w = Math.Abs(x) >= half ? 0 : Blackman(x / half);
                double s = x == 0 ? cutoff : Math.Sin(Math.PI * cutoff * x) / (Math.PI * x);
                table[ph * taps + k] = (float)(s * w);
                sum += s * w;
            }
            for (int k = 0; k < taps; k++) table[ph * taps + k] /= (float)sum; // unity gain at DC
        }

        var output = new float[(int)((mono.Length - 1) / step) + 1];
        for (int i = 0; i < output.Length; i++)
        {
            double p = i * step;
            int idx = (int)p;
            int ph = (int)Math.Round((p - idx) * Phases);
            int row = ph * taps, start = idx - half + 1;
            float acc = 0;
            for (int k = 0; k < taps; k++)
            {
                int j = start + k;
                if ((uint)j < (uint)mono.Length) acc += mono[j] * table[row + k];
            }
            output[i] = acc;
        }
        return output;
    }

    /// <summary>Blackman window over -1..1.</summary>
    static double Blackman(double t) => 0.42 + 0.5 * Math.Cos(Math.PI * t) + 0.08 * Math.Cos(2 * Math.PI * t);
}

static class SoundExporter
{
    public static void ExportBuiltIns(string dir)
    {
        foreach (var pack in BuiltInPacks.All.Concat(BuiltInPacks.Mouse))
        {
            string packDir = Path.Combine(dir, string.Concat(pack.Name.Split(Path.GetInvalidFileNameChars())));
            Directory.CreateDirectory(packDir);
            bool mouse = pack.Kind == PackKind.Mouse;
            Write(packDir, mouse ? "click" : "key", pack.Keys);
            Write(packDir, mouse ? "release" : "keyup", pack.KeyUps);
            Write(packDir, "space", pack.Space);
            Write(packDir, "enter", pack.Enter);
            Write(packDir, "backspace", pack.Backspace);
            Write(packDir, "wheel", pack.Wheel);
        }
    }

    static void Write(string dir, string prefix, List<float[]> clips)
    {
        for (int i = 0; i < clips.Count; i++)
        {
            using var writer = new WaveFileWriter(Path.Combine(dir, $"{prefix}{i + 1}.wav"), new WaveFormat(AudioEngine.SampleRate, 16, 1));
            writer.WriteSamples(clips[i], 0, clips[i].Length);
        }
    }
}
