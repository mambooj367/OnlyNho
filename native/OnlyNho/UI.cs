using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Platform;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Styling;

namespace OnlyNho;

static class UI
{
    public const string Bg = "#0A1019", PanelColor = "#192331", Line = "#303D50",
        Primary = "#68E6C0", Muted = "#ADBED2", TextColor = "#F1F6FD", Highlight = "#1D423F",
        Paper = "#101925", GraphPaper = "#111A27", Gold = "#FFCC80", Subtle = "#8399B2",
        Transparent = "#00000000", Chrome = "#151E2B", OnAccent = "#0B2526";
    public static bool English, Reduced;
    public static string T(string vi, string en) => English ? en : vi;
    static readonly Dictionary<string, IBrush> BrushesByColor = new();
    public static IBrush B(string c)
    {
        if (!BrushesByColor.TryGetValue(c, out var b))
            BrushesByColor[c] = b = new Avalonia.Media.Immutable.ImmutableSolidColorBrush(Color.Parse(c));
        return b;
    }
    public static Stream Asset(string file) => AssetLoader.Open(new Uri("avares://OnlyNho/Assets/" + file));
    static readonly Lazy<Dictionary<string, string>> Paths = new(() => { using var stream = Asset("icons.json"); return JsonSerializer.Deserialize<Dictionary<string, string>>(stream)!; });
    public static Control Glyph(string key, string color = Muted, double size = 18)
    {
        var graphic = new Canvas { Width = 24, Height = 24 };
        graphic.Children.Add(new Avalonia.Controls.Shapes.Path
        {
            Data = StreamGeometry.Parse(Paths.Value[key]),
            Stroke = B(color),
            StrokeThickness = key == "mark" ? 3.5 : 1.85,
            StrokeLineCap = PenLineCap.Round,
            StrokeJoin = PenLineJoin.Round
        });
        return new Viewbox { Child = graphic, Width = size, Height = size, VerticalAlignment = V.Center };
    }
    public static StackPanel Stack(bool vertical, double gap, params Control[] controls)
    {
        var p = new StackPanel { Orientation = vertical ? Orientation.Vertical : Orientation.Horizontal, Spacing = gap, VerticalAlignment = V.Center };
        foreach (var c in controls)
            p.Children.Add(c);
        return p;
    }
    public static StackPanel Row(params Control[] controls) => Stack(false, 4, controls);
    public static StackPanel Col(params Control[] controls) => Stack(true, 5, controls);
    public static TextBlock Label(string text, double size = 12, string color = Muted) => new()
    {
        Text = text,
        FontSize = size,
        Foreground = B(color),
        VerticalAlignment = V.Center,
        TextWrapping = TextWrapping.Wrap
    };
    public static void Tip(Control c, string tip)
    {
        ToolTip.SetTip(c, tip);
        ToolTip.SetShowDelay(c, 440);
        Avalonia.Automation.AutomationProperties.SetName(c, tip);
    }
    public static TextBlock Strong(string text, double size = 13, string color = TextColor)
    {
        var label = Label(text, size, color);
        label.FontWeight = FontWeight.SemiBold;
        return label;
    }
    public static Border Rule() => new()
    {
        Width = 1, Height = 21, Background = B(Line), Margin = new(5, 0)
    };
    public static Viewbox FitRow(Control child) => new()
    {
        Child = child, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly
    };
    static DoubleTransition Motion(AvaloniaProperty property, int ms) => new()
    {
        Property = property, Duration = TimeSpan.FromMilliseconds(ms), Easing = new CubicEaseOut()
    };
    public static void SetHeader(Control bar, RowDefinition row, int height, double amount)
    {
        bar.ClipToBounds = true;
        bar.IsVisible = amount > 0;
        bar.IsHitTestVisible = amount == 1;
        bar.Opacity = amount;
        row.Height = new GridLength(height * amount);
    }
    sealed class PanelAnimation
    {
        public readonly Tween Track = new();
        public bool Closing;
        public double Offset;
        public readonly TranslateTransform Slide = new();
    }
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Control, PanelAnimation> motions = new();
    public static bool Opened(Control c) => c.IsVisible && !(motions.TryGetValue(c, out var m) && m.Closing);
    public static void Reveal(Control c, double offset = -8)
    {
        var m = motions.GetOrCreateValue(c);
        double from = m.Closing ? c.Opacity : 0;
        m.Closing = false;
        m.Offset = offset;
        c.IsVisible = true;
        c.IsHitTestVisible = true;
        c.RenderTransform = m.Slide;
        m.Track.Start(c, 165, t =>
        {
            c.Opacity = from + (1 - from) * t;
            m.Slide.Y = offset * (1 - c.Opacity);
        });
    }
    public static void Dismiss(Control c, Action? done = null)
    {
        if (!Opened(c)) return;
        var m = motions.GetOrCreateValue(c);
        m.Closing = true;
        c.IsHitTestVisible = false;
        c.RenderTransform = m.Slide;
        double from = c.Opacity;
        m.Track.Start(c, 145, t =>
        {
            c.Opacity = from * (1 - t);
            m.Slide.Y = m.Offset * (1 - c.Opacity);
            if (t < 1) return;
            c.IsVisible = false;
            m.Closing = false;
            done?.Invoke();
        });
    }
    public static void SlideTo(TranslateTransform slide, double offset, bool vertical = false)
    {
        var axis = vertical ? TranslateTransform.YProperty : TranslateTransform.XProperty;
        if (Reduced)
            slide.Transitions = null;
        else
            slide.Transitions ??= new Transitions { Motion(axis, 190) };
        slide.SetValue(axis, offset);
    }
    static readonly Lazy<Cursor> Hand = new(() => new Cursor(StandardCursorType.Hand));
    public static Button Btn(string icon, string title, Action action, bool active = false, string? caption = null,
        string? accent = null)
    {
        var color = active ? OnAccent : Muted;
        var content = icon == "" ? (Control)Strong(caption ?? title, 12, color) : Glyph(icon, color, 19);
        if (caption != null && icon != "")
            content = Stack(false, 7, content, Strong(caption, 12.5, color));
        var b = new Button
        {
            Height = 36,
            MinHeight = 0,
            MinWidth = 0,
            CornerRadius = new(9),
            Background = B(active ? accent ?? Primary : Transparent),
            BorderThickness = new(0),
            Content = content,
            Padding = new Thickness(10, 2),
            HorizontalContentAlignment = H.Center,
            VerticalContentAlignment = V.Center,
            Focusable = false,
            Cursor = Hand.Value
        };
        if (icon != "" && caption == null)
            b.Width = 36;
        b.Resources["ButtonBackgroundPointerOver"] = B(active ? accent ?? Primary : "#29384A");
        b.Resources["ButtonBackgroundPressed"] = B(active ? accent ?? Primary : "#34485D");
        var scale = new ScaleTransform(1, 1);
        b.RenderTransform = scale;
        void Scale(double n)
        {
            if (!Reduced)
                scale.Transitions ??= new Transitions { Motion(ScaleTransform.ScaleXProperty, 125), Motion(ScaleTransform.ScaleYProperty, 125) };
            else
                scale.Transitions = null;
            scale.ScaleX = scale.ScaleY = Reduced ? 1 : n;
        }
        b.PointerEntered += (_, _) => Scale(1.035);
        b.PointerExited += (_, _) => Scale(1);
        b.AddHandler(InputElement.PointerPressedEvent, (_, _) => Scale(.93), handledEventsToo: true);
        b.PointerCaptureLost += (_, _) => Scale(1);
        Tip(b, title.Length > 0 ? title : caption ?? "");
        b.Click += (_, _) => action();
        return b;
    }
    public static Border Band(Control child, bool top) => new()
    {
        Background = B(Chrome), BorderBrush = B(Line),
        BorderThickness = top ? new(0, 0, 0, 1) : new(0, 1, 0, 0),
        Padding = new(12, 0), Child = child
    };
    public static Border Workspace(Control child) => new()
    {
        ClipToBounds = true, Child = child, BorderThickness = new(1),
        BorderBrush = B(Line), CornerRadius = new(15), Background = B(Chrome)
    };
    public static DockPanel Ends(Control start, Control end)
    {
        var panel = new DockPanel { VerticalAlignment = V.Center };
        DockPanel.SetDock(end, Dock.Right);
        panel.Children.Add(end);
        panel.Children.Add(start);
        return panel;
    }
    public static Control ZoomBar(Surface surface, TextBlock value, Func<View> fit)
    {
        var pulse = new ScaleTransform(1, 1);
        value.RenderTransformOrigin = RelativePoint.Center;
        value.RenderTransform = pulse;
        surface.ZoomPulse = amount => pulse.ScaleX = pulse.ScaleY = 1 + .16 * amount;
        var reset = Btn("", T("Đặt lại 100%", "Reset to 100%"), () => surface.ZoomButton(null));
        reset.Content = value;
        reset.Width = 52;
        reset.Padding = new(0);
        var row = Stack(false, 0, Btn("minus", T("Thu nhỏ", "Zoom out"), () => surface.ZoomButton(.8)), reset,
            Btn("plus", T("Phóng to", "Zoom in"), () => surface.ZoomButton(1.25)),
            Rule(), Btn("fit", T("Vừa khung", "Fit"), () => surface.AnimateView(fit())));
        return row;
    }
    public static Border PanelBox(Control control, H h = H.Center, V v = V.Center, double pad = 5) => new()
    {
        Background = B(PanelColor),
        BorderBrush = B(Line),
        BorderThickness = new(1),
        CornerRadius = new(14),
        BoxShadow = BoxShadows.Parse("0 6 20 0 #48000000"),
        Padding = new Thickness(pad),
        Child = control,
        HorizontalAlignment = h,
        VerticalAlignment = v
    };
    public static TextBox Field(string value, int max, double width = 52)
    {
        var tb = new TextBox
        {
            Text = value,
            MaxLength = max,
            Width = width,
            Height = 34,
            MinHeight = 0,
            MinWidth = 0,
            Padding = new Thickness(3),
            FontSize = 13,
            VerticalContentAlignment = V.Center,
            TextAlignment = TextAlignment.Center,
            CornerRadius = new(8),
            Background = B(Bg),
            BorderBrush = B(Line),
            Foreground = B(TextColor)
        };
        return tb;
    }
    public static Slider Range(double value, int min, int max, int step, int width, Action<int> change)
    {
        var slider = new Slider
        {
            Width = width,
            Minimum = min,
            Maximum = max,
            Value = value,
            TickFrequency = step,
            IsSnapToTickEnabled = true,
            SmallChange = step,
            LargeChange = step,
            Height = 44,
            Margin = new Thickness(0, -9),
            MinHeight = 0,
            VerticalAlignment = V.Center,
            Foreground = B(Primary)
        };
        slider.ValueChanged += (_, e) => change((int)Math.Round(e.NewValue));
        return slider;
    }
    public static ComboBox Choices(string[] items, string value, Action<string> change, int width = 115)
    {
        var combo = new ComboBox
        {
            ItemsSource = items,
            SelectedItem = value,
            Width = width,
            FontSize = 12,
            Height = 34,
            MinHeight = 0,
            Background = B(Bg),
            Foreground = B(TextColor),
            BorderBrush = B(Line),
            CornerRadius = new(8),
            Padding = new(7, 3)
        };
        combo.SelectionChanged += (_, _) => { if (combo.SelectedItem is string s) change(s); };
        return combo;
    }
    public static Button Swatch(string? tone, bool active, Action select, int size = 27)
    {
        var color = tone == null ? Bg : Tones.Hex(tone);
        var b = Btn("", tone ?? T("Mặc định", "Default"), select);
        b.CornerRadius = new(size);
        b.BorderThickness = new(1.6);
        b.BorderBrush = B(active ? TextColor : Transparent);
        b.Content = new Border
        {
            Background = B(color),
            Width = size - 8,
            Height = size - 8,
            CornerRadius = new(size),
            BorderBrush = B("#55ffffff"),
            BorderThickness = new(.7),
            Child = active ? Glyph("check", color == Bg ? TextColor : Bg, 13) : tone == null ? Glyph("plus", Muted, 12) : null
        };
        b.Padding = new(0);
        b.Height = b.Width = size;
        return b;
    }
    public static Control Palette(string? current, Action<string> set, Action custom, Action? slots = null)
    {
        var p = Stack(false, 1);
        foreach (var color in Tones.All.Keys)
            p.Children.Add(Swatch(color, color == current, () => set(color)));
        var more = Btn("palette", T("Màu tùy chỉnh", "Custom color"), custom, current?.StartsWith('#') == true);
        more.Width = more.Height = 32;
        p.Children.Add(more);
        if (slots != null)
        {
            var memory = Btn("list", T("Ô nhớ màu", "Saved colors"), slots);
            memory.Width = memory.Height = 32;
            p.Children.Add(memory);
        }
        return p;
    }
    public static async Task<string?> Pick(Window owner, string? tone)
    {
        var picker = new ColorView
        {
            Color = Color.Parse(Tones.Hex(tone ?? "#9b7fe4")),
            IsAlphaEnabled = false,
            IsAlphaVisible = false,
            IsColorPaletteVisible = false
        };
        var w = new Window
        {
            Title = T("Màu tùy chỉnh", "Custom color"),
            SizeToContent = SizeToContent.WidthAndHeight,
            CanResize = false,
            Background = B(PanelColor),
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        var panel = Stack(true, 12, Strong(T("Màu tùy chỉnh", "Custom color"), 16), picker, Row(Btn("close", T("Huỷ", "Cancel"), () => w.Close(), false, T("Huỷ", "Cancel")),
            Btn("check", "OK", () => w.Close($"#{picker.Color.R:x2}{picker.Color.G:x2}{picker.Color.B:x2}"), true, "OK")));
        panel.Margin = new(18);
        w.Content = panel;
        return await w.ShowDialog<string?>(owner);
    }
    public static double Len(P p) => Math.Sqrt(p.X * p.X + p.Y * p.Y);
    public static Rect Box(P a, P b) => new(new P(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y)), new P(Math.Max(a.X, b.X), Math.Max(a.Y, b.Y)));
    public static bool Ctrl(KeyModifiers mods) => mods.HasFlag(KeyModifiers.Control);
    public static bool Shift(KeyModifiers mods) => mods.HasFlag(KeyModifiers.Shift);
}
