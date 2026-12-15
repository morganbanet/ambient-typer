using System.Text.Json;

namespace AmbientTyper;

/// <summary>
/// Loads Mechvibes sound packs: a folder with a config.json plus audio. Supports
/// <list type="bullet">
/// <item>v2 "single": one recording, each key → [[downStartMs, downEndMs], [upStartMs, upEndMs]?] slices of it</item>
/// <item>v2 "multi": each key names its own file, optionally with slices of that file</item>
/// <item>v1 "single": "defines" maps iohook keycodes → [startMs, durationMs] of the "sound" file (press only)</item>
/// <item>v1 "multi": "defines" maps keycodes → file names; "0"-prefixed codes ("01") are key releases</item>
/// </list>
/// </summary>
static class MechvibesPack
{
    const double MaxFileSeconds = 600;
    static readonly int SamplesPerMs = AudioEngine.SampleRate / 1000;

    public static bool IsMechvibesFolder(string dir) => File.Exists(Path.Combine(dir, "config.json"));

    public static SoundPack Load(string dir, PackKind kindHint = PackKind.Keyboard)
    {
        string json = File.ReadAllText(Path.Combine(dir, "config.json"));
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions
        {
            AllowTrailingCommas = true,
            CommentHandling = JsonCommentHandling.Skip,
        });
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object) throw new InvalidDataException("config.json is not a JSON object");

        float gain = 1f;
        bool randomPitch = false;
        if (root.TryGetProperty("options", out var options) && options.ValueKind == JsonValueKind.Object)
        {
            if (Num(options, "recommended_volume") is double v && v > 0) gain = (float)Math.Clamp(v, 0.1, 2.0);
            if (options.TryGetProperty("random_pitch", out var rp))
                randomPitch = rp.ValueKind == JsonValueKind.True ||
                    (rp.ValueKind == JsonValueKind.String && rp.GetString() is "true" or "1");
        }

        var pack = new SoundPack
        {
            Name = Str(root, "name") is { Length: > 0 } n ? n : Path.GetFileName(dir),
            Source = PackSource.Mechvibes,
            Author = Str(root, "author"),
            FolderPath = dir,
            Gain = gain,
            RandomVariation = randomPitch,
        };

        var files = new AudioFiles(dir);
        string? mainFile = Str(root, "audio_file") ?? Str(root, "sound");
        if (string.IsNullOrWhiteSpace(mainFile) || !files.Exists(mainFile))
            mainFile = Directory.GetFiles(dir).Where(CustomPacks.IsAudioFile)
                .OrderBy(f => f, StringComparer.OrdinalIgnoreCase).Select(Path.GetFileName).FirstOrDefault();

        if (root.TryGetProperty("definitions", out var definitions) && definitions.ValueKind == JsonValueKind.Object)
        {
            // Mouse packs define only mouse buttons ("MouseLeft", "MouseWheelUp", …).
            var names = definitions.EnumerateObject().Select(d => d.Name).ToList();
            bool mouseOnly = names.Count > 0 && names.All(n => n.StartsWith("Mouse", StringComparison.Ordinal));
            pack.Kind = mouseOnly || (kindHint == PackKind.Mouse && names.Any(n => n.StartsWith("Mouse", StringComparison.Ordinal)))
                ? PackKind.Mouse : PackKind.Keyboard;
            LoadV2(pack, definitions, Str(root, "definition_method") == "multi", mainFile, files);
        }
        else if (root.TryGetProperty("defines", out var defines) && defines.ValueKind == JsonValueKind.Object)
        {
            // v1 configs don't say whether they're for a mouse; Mechvibes decides by the folder, and so do we.
            pack.Kind = kindHint;
            LoadV1(pack, defines, Str(root, "key_define_type") == "multi", mainFile, files);
        }
        else
            throw new InvalidDataException("config.json has no \"definitions\" or \"defines\"");

        pack.BuildPoolsFromPerKey();
        return pack;
    }

    static void LoadV2(SoundPack pack, JsonElement definitions, bool multi, string? mainFile, AudioFiles files)
    {
        // In single mode the one recording must load, so let its error surface.
        if (!multi) files.Get(mainFile ?? throw new InvalidDataException("No audio file found in the pack"));

        foreach (var def in definitions.EnumerateObject())
        {
            if (def.Value.ValueKind != JsonValueKind.Object) continue;
            if (def.Name.StartsWith("Mouse", StringComparison.Ordinal) != (pack.Kind == PackKind.Mouse)) continue;

            string? file = multi ? Str(def.Value, "audio_file") : null;
            if (string.IsNullOrWhiteSpace(file)) file = mainFile;
            if (file == null || !files.TryGet(file, out var audio)) continue;

            var segments = Segments(def.Value);
            KeyClip? clip;
            if (segments.Count == 0)
                clip = multi ? new KeyClip(audio, null) : null; // multi without timing plays the whole file
            else if (segments.Count > 2)
                clip = null; // Mechvibes plays nothing for these, so neither do we
            else
            {
                var down = Slice(audio, segments[0].start, segments[0].end);
                var up = segments.Count > 1 ? Slice(audio, segments[1].start, segments[1].end) : null;
                clip = down == null ? null : new KeyClip(down, up);
            }
            if (clip != null) pack.PerKey[def.Name] = clip;
        }
    }

    static void LoadV1(SoundPack pack, JsonElement defines, bool multi, string? mainFile, AudioFiles files)
    {
        if (multi)
        {
            var downs = new Dictionary<string, float[]>();
            var ups = new Dictionary<string, float[]>();
            foreach (var def in defines.EnumerateObject())
            {
                bool isPress = !(def.Name.Length > 1 && def.Name.StartsWith('0'));
                if (!int.TryParse(def.Name, out int code) || V1Name(pack, code) is not { } name) continue;
                if (def.Value.ValueKind != JsonValueKind.String) continue;
                string? file = def.Value.GetString();
                if (string.IsNullOrWhiteSpace(file) || file == "null" || !files.TryGet(file, out var audio)) continue;
                (isPress ? downs : ups).TryAdd(name, audio);
            }
            foreach (var (name, down) in downs)
                pack.PerKey[name] = new KeyClip(down, ups.GetValueOrDefault(name));
            return;
        }

        var recording = files.Get(mainFile ?? throw new InvalidDataException("No audio file found in the pack"));
        foreach (var def in defines.EnumerateObject())
        {
            if (!int.TryParse(def.Name, out int code) || V1Name(pack, code) is not { } name) continue;
            if (def.Value.ValueKind != JsonValueKind.Array) continue;
            var values = def.Value.EnumerateArray().Select(AsNumber).ToList();
            if (values.Count < 1 || values[0] is not double start) continue;
            double duration = values.Count > 1 && values[1] is double d ? d : 100;
            if (Slice(recording, start, start + duration) is { } down)
                pack.PerKey.TryAdd(name, new KeyClip(down, null)); // v1 single packs have no release sounds
        }
    }

    /// <summary>v1 numeric code → key/button name. Mouse packs use 1/2/3 for left/right/middle.</summary>
    static string? V1Name(SoundPack pack, int code) => pack.Kind == PackKind.Mouse
        ? code switch { 1 => "MouseLeft", 2 => "MouseRight", 3 => "MouseMiddle", _ => null }
        : KeyCodes.FromIohook(code);

    /// <summary>Copies [startMs, endMs) out of a recording, with tiny fades so slices never click.</summary>
    static float[]? Slice(float[] audio, double startMs, double endMs)
    {
        int s = (int)(startMs * SamplesPerMs);
        int e = Math.Min((int)(endMs * SamplesPerMs), audio.Length);
        if (s < 0 || s >= audio.Length || e - s < SamplesPerMs) return null;

        var clip = audio[s..e];
        int fadeIn = Math.Min(SamplesPerMs / 2, clip.Length / 4);
        int fadeOut = Math.Min(SamplesPerMs * 3, clip.Length / 4);
        for (int i = 0; i < fadeIn; i++) clip[i] *= (float)i / fadeIn;
        for (int i = 0; i < fadeOut; i++) clip[clip.Length - 1 - i] *= (float)i / fadeOut;
        return clip;
    }

    static List<(double start, double end)> Segments(JsonElement def)
    {
        var list = new List<(double, double)>();
        if (!def.TryGetProperty("timing", out var timing) || timing.ValueKind != JsonValueKind.Array) return list;
        foreach (var seg in timing.EnumerateArray())
        {
            if (seg.ValueKind != JsonValueKind.Array) continue;
            var nums = seg.EnumerateArray().Select(AsNumber).ToList();
            if (nums.Count >= 2 && nums[0] is double a && nums[1] is double b && b > a) list.Add((a, b));
        }
        return list;
    }

    static string? Str(JsonElement obj, string prop) =>
        obj.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    static double? Num(JsonElement obj, string prop) => obj.TryGetProperty(prop, out var v) ? AsNumber(v) : null;

    static double? AsNumber(JsonElement v) => v.ValueKind switch
    {
        JsonValueKind.Number => v.GetDouble(),
        JsonValueKind.String when double.TryParse(v.GetString(), System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out double d) => d,
        _ => null,
    };

    /// <summary>Decodes each referenced file once; refuses paths outside the pack folder.</summary>
    sealed class AudioFiles(string dir)
    {
        readonly string root = Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        readonly Dictionary<string, float[]?> cache = new(StringComparer.OrdinalIgnoreCase);

        string? Resolve(string file)
        {
            string full = Path.GetFullPath(Path.Combine(root, file));
            return full.StartsWith(root, StringComparison.OrdinalIgnoreCase) ? full : null;
        }

        public bool Exists(string file) => Resolve(file) is { } p && File.Exists(p);

        public float[] Get(string file)
        {
            string path = Resolve(file) ?? throw new InvalidDataException($"\"{file}\" is outside the pack folder");
            if (!File.Exists(path)) throw new FileNotFoundException($"Missing audio file \"{file}\"");
            if (cache.TryGetValue(path, out var cached) && cached != null) return cached;
            var audio = AudioDecoder.DecodeMono(path, MaxFileSeconds);
            cache[path] = audio;
            return audio;
        }

        public bool TryGet(string file, out float[] audio)
        {
            string? path = Resolve(file);
            if (path != null && cache.TryGetValue(path, out var cached))
            {
                audio = cached!;
                return cached != null;
            }
            try
            {
                audio = Get(file);
                return true;
            }
            catch
            {
                if (path != null) cache[path] = null; // remember failures so we don't retry per key
                audio = null!;
                return false;
            }
        }
    }
}
