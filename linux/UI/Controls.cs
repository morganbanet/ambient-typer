using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace AmbientTyper;

/// <summary>Small factory helpers so the pages read like a description of the layout.</summary>
static class Ui
{
    public static TextBlock Text(string text, double size = Palette.BodySize, Color? color = null, FontWeight weight = FontWeight.Normal,
        bool wrap = false, bool trim = true) => new()
    {
        Text = text,
        FontFamily = Palette.Body,
        FontSize = size,
        FontWeight = weight,
        Foreground = Palette.B(color ?? Palette.Text),
        TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap,
        TextTrimming = !wrap && trim ? TextTrimming.CharacterEllipsis : TextTrimming.None,
    };

    public static TextBlock Bold(string text, double size = Palette.BodySize, Color? color = null) => Text(text, size, color, FontWeight.Bold);

    public static TextBlock Muted(string text, bool wrap = false) => Text(text, Palette.SmallSize, Palette.Muted, wrap: wrap);

    /// <summary>A small upper-case section heading ("KEYBOARD SOUND PACK").</summary>
    public static TextBlock Section(string text) => new()
    {
        Text = text.ToUpperInvariant(),
        FontFamily = Palette.Body,
        FontSize = Palette.SectionSize,
        FontWeight = FontWeight.Bold,
        LetterSpacing = 0.4,
        Foreground = Palette.B(Palette.Muted),
    };

    /// <summary>A rounded panel on the window background.</summary>
    public static Border Card(Control child, double padding = 18) => new()
    {
        Background = Palette.B(Palette.Surface),
        BorderBrush = Palette.B(Palette.Border),
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(12),
        Padding = new Thickness(padding),
        Child = child,
    };

    /// <summary>A setting row: title and hint on the left, a switch on the right.</summary>
    public static Grid SwitchRow(string title, string hint, Switch toggle)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var text = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(Text(title));
        text.Children.Add(Muted(hint));
        grid.Children.Add(text);
        toggle.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(toggle, 1);
        grid.Children.Add(toggle);
        return grid;
    }

    public static void DrawText(DrawingContext g, string text, double size, Color color, Point at, FontWeight weight = FontWeight.Normal,
        TextAlignment align = TextAlignment.Left, double maxWidth = double.PositiveInfinity)
    {
        var ft = new FormattedText(text, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface(Palette.Body, FontStyle.Normal, weight), size, Palette.B(color));
        if (!double.IsInfinity(maxWidth)) { ft.MaxTextWidth = maxWidth; ft.Trimming = TextTrimming.CharacterEllipsis; ft.MaxLineCount = 1; }
        double x = align switch
        {
            TextAlignment.Center => at.X - ft.Width / 2,
            TextAlignment.Right => at.X - ft.Width,
            _ => at.X,
        };
        g.DrawText(ft, new Point(x, at.Y - ft.Height / 2));
    }
}

/// <summary>An on/off switch in the theme's colours, with a short slide animation.</summary>
sealed class Switch : Control
{
    bool isOn, hover;
    double pos;
    readonly DispatcherTimer anim = new() { Interval = TimeSpan.FromMilliseconds(16) };

    /// <summary>Raised when the user flips the switch (not when IsOn is set from code).</summary>
    public event Action<bool>? Toggled;

    public Switch(bool on = false)
    {
        isOn = on;
        pos = on ? 1 : 0;
        Width = 46;
        Height = 26;
        Cursor = new Cursor(StandardCursorType.Hand);
        Focusable = true;
        anim.Tick += (_, _) =>
        {
            double target = isOn ? 1 : 0;
            pos += Math.Sign(target - pos) * 0.16;
            if (Math.Abs(pos - target) < 0.16) { pos = target; anim.Stop(); }
            InvalidateVisual();
        };
    }

    public bool IsOn
    {
        get => isOn;
        set
        {
            if (isOn == value) return;
            isOn = value;
            if (IsEffectivelyVisible) anim.Start(); else { pos = value ? 1 : 0; InvalidateVisual(); }
        }
    }

    protected override void OnGotFocus(GotFocusEventArgs e) { base.OnGotFocus(e); InvalidateVisual(); }
    protected override void OnLostFocus(Avalonia.Interactivity.RoutedEventArgs e) { base.OnLostFocus(e); InvalidateVisual(); }

    void Flip()
    {
        IsOn = !IsOn;
        Toggled?.Invoke(isOn);
    }

    protected override void OnPointerEntered(PointerEventArgs e) { hover = true; InvalidateVisual(); base.OnPointerEntered(e); }
    protected override void OnPointerExited(PointerEventArgs e) { hover = false; InvalidateVisual(); base.OnPointerExited(e); }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (e.InitialPressMouseButton == MouseButton.Left && new Rect(Bounds.Size).Contains(e.GetPosition(this))) { Flip(); e.Handled = true; }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key is Key.Space or Key.Enter) { Flip(); e.Handled = true; }
    }

    public override void Render(DrawingContext g)
    {
        var r = new Rect(Bounds.Size);
        Color track = Palette.Mix(Palette.Off, Palette.Accent, pos);
        if (hover) track = Palette.Shade(track, 0.07);
        g.DrawRectangle(Palette.B(track), null, r, r.Height / 2, r.Height / 2);
        double d = r.Height - 6;
        double x = 3 + pos * (r.Width - d - 6);
        Color thumb = Palette.IsDark ? Palette.Text : Palette.Surface;
        g.DrawEllipse(Palette.B(thumb), null, new Rect(x, 3, d, d));
        if (PseudoClasses.Contains(":focus-visible")) // keyboard focus only, not after a click
            g.DrawRectangle(null, new Pen(Palette.B(Palette.WithAlpha(Palette.Accent, 0.5)), 1.5), r.Inflate(2), r.Height / 2 + 2, r.Height / 2 + 2);
    }
}

/// <summary>A rounded button: primary (filled with the accent colour) or secondary (outlined).</summary>
sealed class PillButton : Border
{
    readonly TextBlock label;
    bool primary, hover, pressed, enabled = true;

    public event Action? Click;

    public PillButton(string text, bool primary = false, double width = double.NaN)
    {
        this.primary = primary;
        label = new TextBlock
        {
            Text = text,
            FontFamily = Palette.Body,
            FontSize = Palette.BodySize,
            FontWeight = FontWeight.Bold,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        Child = label;
        Height = 34;
        Width = width;
        MinWidth = 84;
        Padding = new Thickness(18, 0);
        CornerRadius = new CornerRadius(8);
        BorderThickness = new Thickness(1);
        Cursor = new Cursor(StandardCursorType.Hand);
        Focusable = true;
        UpdateLook();
    }

    public string Text { get => label.Text ?? ""; set => label.Text = value; }
    public bool Primary { get => primary; set { primary = value; UpdateLook(); } }

    public bool Enabled
    {
        get => enabled;
        set { enabled = value; Cursor = new Cursor(value ? StandardCursorType.Hand : StandardCursorType.Arrow); UpdateLook(); }
    }

    void UpdateLook()
    {
        bool filled = primary && enabled;
        Color bg = filled ? Palette.Accent : Palette.Surface;
        if (enabled && pressed) bg = Palette.Shade(bg, 0.14);
        else if (enabled && hover) bg = filled ? Palette.Shade(bg, 0.08) : Palette.SurfaceHover;
        Background = Palette.B(bg);
        BorderBrush = Palette.B(filled ? bg : Palette.Border);
        label.Foreground = Palette.B(filled ? Palette.AccentText : enabled ? Palette.Text : Palette.Faint);
    }

    protected override void OnPointerEntered(PointerEventArgs e) { hover = true; UpdateLook(); base.OnPointerEntered(e); }
    protected override void OnPointerExited(PointerEventArgs e) { hover = pressed = false; UpdateLook(); base.OnPointerExited(e); }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) { pressed = true; UpdateLook(); e.Handled = true; }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        bool wasPressed = pressed;
        pressed = false;
        UpdateLook();
        if (wasPressed && enabled && new Rect(Bounds.Size).Contains(e.GetPosition(this))) { e.Handled = true; Click?.Invoke(); }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (enabled && e.Key is Key.Space or Key.Enter) { e.Handled = true; Click?.Invoke(); }
    }
}

/// <summary>A volume slider: accent-filled track with a round thumb. Reports values while dragging and once at the end.</summary>
sealed class VolumeSlider : Control
{
    double value;
    bool dragging;

    /// <summary>(value 0..1, final). final is true when the drag ends, which is when a preview sound plays.</summary>
    public event Action<double, bool>? ValueChanged;

    public VolumeSlider(double value)
    {
        this.value = value;
        Height = 24;
        Cursor = new Cursor(StandardCursorType.Hand);
    }

    public double Value { get => value; set { this.value = Math.Clamp(value, 0, 1); InvalidateVisual(); } }

    const double Thumb = 16;

    double FromX(double x) => Math.Clamp((x - Thumb / 2) / Math.Max(1, Bounds.Width - Thumb), 0, 1);

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        dragging = true;
        e.Pointer.Capture(this);
        Value = FromX(e.GetPosition(this).X);
        ValueChanged?.Invoke(value, false);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!dragging) return;
        Value = FromX(e.GetPosition(this).X);
        ValueChanged?.Invoke(value, false);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (!dragging) return;
        dragging = false;
        e.Pointer.Capture(null);
        ValueChanged?.Invoke(value, true);
    }

    public override void Render(DrawingContext g)
    {
        double w = Bounds.Width, cy = Bounds.Height / 2;
        double x = Thumb / 2 + value * (w - Thumb);
        g.DrawRectangle(Palette.B(Palette.Off), null, new Rect(Thumb / 2, cy - 2, w - Thumb, 4), 2, 2);
        g.DrawRectangle(Palette.B(Palette.Accent), null, new Rect(Thumb / 2, cy - 2, x - Thumb / 2, 4), 2, 2);
        g.DrawEllipse(Palette.B(Palette.Surface), new Pen(Palette.B(Palette.Accent), 2.5), new Point(x, cy), Thumb / 2 - 1.5, Thumb / 2 - 1.5);
    }
}

/// <summary>A row of mutually exclusive options ("Keyboard | Mouse").</summary>
sealed class Segmented : Border
{
    readonly List<Border> items = new();
    int selected;

    public event Action<int>? SelectionChanged;

    public Segmented(int selected, params string[] options)
    {
        this.selected = selected;
        Background = Palette.B(Palette.Surface);
        BorderBrush = Palette.B(Palette.Border);
        BorderThickness = new Thickness(1);
        CornerRadius = new CornerRadius(10);
        Padding = new Thickness(3);
        Height = 36;
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        for (int i = 0; i < options.Length; i++)
        {
            int index = i;
            var item = new Border
            {
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(14, 0),
                MinWidth = 76,
                Cursor = new Cursor(StandardCursorType.Hand),
                Child = new TextBlock
                {
                    Text = options[i], FontFamily = Palette.Body, FontSize = Palette.BodySize,
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                },
            };
            item.PointerReleased += (_, e) =>
            {
                if (e.InitialPressMouseButton != MouseButton.Left || index == this.selected) return;
                SelectedIndex = index;
                SelectionChanged?.Invoke(index);
            };
            item.PointerEntered += (_, _) => { if (index != this.selected) item.Background = Palette.B(Palette.SurfaceHover); };
            item.PointerExited += (_, _) => UpdateLook();
            items.Add(item);
            row.Children.Add(item);
        }
        Child = row;
        UpdateLook();
    }

    public int SelectedIndex
    {
        get => selected;
        set { selected = value; UpdateLook(); }
    }

    void UpdateLook()
    {
        for (int i = 0; i < items.Count; i++)
        {
            bool on = i == selected;
            items[i].Background = on ? Palette.B(Palette.Accent) : Brushes.Transparent;
            var text = (TextBlock)items[i].Child!;
            text.Foreground = Palette.B(on ? Palette.AccentText : Palette.Muted);
            text.FontWeight = on ? FontWeight.Bold : FontWeight.Normal;
        }
    }
}

/// <summary>A little picture of a pack's typical click: mirrored bars of its loudness over time.</summary>
sealed class Waveform : Control
{
    readonly float[] bars;

    public Waveform(float[]? clip)
    {
        Width = 58;
        Height = 48;
        bars = Summarise(clip, 30);
    }

    static float[] Summarise(float[]? clip, int count)
    {
        var result = new float[count];
        if (clip == null || clip.Length < 2) return result;
        int length = Math.Min(clip.Length, AudioEngine.SampleRate / 4); // the first quarter second
        // Skip leading silence so the attack lines up on the left like the others.
        int start = 0;
        float peakAll = 0;
        for (int i = 0; i < length; i++) peakAll = Math.Max(peakAll, Math.Abs(clip[i]));
        if (peakAll <= 0) return result;
        while (start < length - 1 && Math.Abs(clip[start]) < peakAll * 0.05f) start++;
        int span = Math.Max(1, (length - start) / count);
        for (int b = 0; b < count; b++)
        {
            float peak = 0;
            for (int i = start + b * span; i < Math.Min(clip.Length, start + (b + 1) * span); i++) peak = Math.Max(peak, Math.Abs(clip[i]));
            result[b] = peak / peakAll;
        }
        return result;
    }

    public override void Render(DrawingContext g)
    {
        double w = Bounds.Width, h = Bounds.Height, cy = h / 2;
        double step = w / bars.Length;
        var pen = new Pen(Palette.B(Palette.WithAlpha(Palette.Muted, 0.85)), Math.Max(1, step * 0.55));
        for (int i = 0; i < bars.Length; i++)
        {
            double half = Math.Max(0.5, bars[i] * (h / 2 - 1));
            double x = i * step + step / 2;
            g.DrawLine(pen, new Point(x, cy - half), new Point(x, cy + half));
        }
    }
}

/// <summary>One pack on the Keyboard or Mouse tab: kind, name, a short description and its waveform.</summary>
sealed class PackCard : Border
{
    readonly bool selected;
    bool hover;

    public event Action? Click;

    public PackCard(SoundPack pack, bool selected)
    {
        this.selected = selected;
        Height = 80;
        CornerRadius = new CornerRadius(10);
        Padding = new Thickness(selected ? 15 : 16, selected ? 9 : 10);
        BorderThickness = new Thickness(selected ? 2 : 1);
        Cursor = new Cursor(StandardCursorType.Hand);

        string badge = pack.Source switch
        {
            PackSource.Mechvibes => "Mechvibes",
            PackSource.Folder => "Custom",
            _ => "Built-in",
        };
        string description = pack.IsCustom ? pack.Description.Replace("Mechvibes pack · ", "") : BuiltInBlurb(pack);

        var text = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(Ui.Text(badge.ToUpperInvariant(), Palette.SectionSize, selected ? Palette.Accent : Palette.Faint, FontWeight.Bold));
        text.Children.Add(Ui.Bold(pack.Name, Palette.CardTitleSize));
        text.Children.Add(Ui.Muted(description));

        float[]? sample = pack.Kind == PackKind.Mouse ? pack.PickMouse("MouseLeft", true, new Random(1)) : pack.PickDown(KeyKind.Key, new Random(1));
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 10 };
        grid.Children.Add(text);
        var wave = new Waveform(sample) { VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(wave, 1);
        grid.Children.Add(wave);
        Child = grid;
        ToolTip.SetTip(this, pack.Name);
        UpdateLook();
    }

    /// <summary>The Windows app's one-line descriptions of the built-in packs.</summary>
    static string BuiltInBlurb(SoundPack pack) => pack.Name switch
    {
        BuiltInPacks.DefaultPackName => "Crisp, tactile blue switches",
        "Mechanical — thocky" => "Deep, lubed linear switches",
        "Typewriter" => "Clacks, with a bell on Enter",
        "Soft laptop keys" => "Quiet low-profile keys",
        "Bubble pop" => "Playful little pops",
        BuiltInPacks.DefaultMousePackName => "Crisp microswitch clicks",
        "Soft click" => "Quiet, muted switches",
        _ => "Built in",
    };

    void UpdateLook()
    {
        Background = Palette.B(hover && !selected ? Palette.SurfaceHover : Palette.Surface);
        BorderBrush = Palette.B(selected ? Palette.Accent : Palette.Border);
    }

    protected override void OnPointerEntered(PointerEventArgs e) { hover = true; UpdateLook(); base.OnPointerEntered(e); }
    protected override void OnPointerExited(PointerEventArgs e) { hover = false; UpdateLook(); base.OnPointerExited(e); }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (e.InitialPressMouseButton == MouseButton.Left && new Rect(Bounds.Size).Contains(e.GetPosition(this))) Click?.Invoke();
    }
}
