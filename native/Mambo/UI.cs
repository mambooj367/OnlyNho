using Avalonia.Platform;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Styling;

namespace Mambo;

static class UI
{
    public const string Bg = "#120f1b", PanelColor = "#1d182b", Line = "#352b4c", Primary = "#bfa3ff", Muted = "#b6acc9", TextColor = "#f4f1ff", Highlight = "#32234f";
    public static bool English, Reduced;
    public static string T(string vi, string en) => English ? en : vi;
    static readonly Dictionary<string, IBrush> BrushesByColor = new();
    public static IBrush B(string c)
    {
        if (!BrushesByColor.TryGetValue(c, out var b))
            BrushesByColor[c] = b = new Avalonia.Media.Immutable.ImmutableSolidColorBrush(Color.Parse(c));
        return b;
    }
    public static Stream Asset(string file) => AssetLoader.Open(new Uri("avares://MamboOJ-Utilities/Assets/" + file));
    static readonly Lazy<Dictionary<string, string>> Paths = new(() => { using var stream = Asset("icons.json"); return JsonSerializer.Deserialize<Dictionary<string, string>>(stream)!; });
    public static Control Glyph(string key, string color = Muted, double size = 17)
    {
        var graphic = new Canvas { Width = 24, Height = 24 };
        graphic.Children.Add(new Avalonia.Controls.Shapes.Path
        {
            Data = StreamGeometry.Parse(Paths.Value[key]),
            Stroke = B(color),
            StrokeThickness = 2,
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
    public static Button Btn(string icon, string title, Action action, bool active = false, string? caption = null)
    {
        var color = active ? Primary : Muted;
        Control content = icon == "" ? Label(caption ?? title, 12, color) : Glyph(icon, color);
        if (caption != null && icon != "")
            content = Stack(false, 7, content, Label(caption, 12, color));
        var b = new Button
        {
            Height = 33,
            MinHeight = 0,
            MinWidth = 0,
            CornerRadius = new(7),
            Background = B(active ? Highlight : "#00000000"),
            BorderThickness = new(1),
            BorderBrush = B(active ? "#60488c" : "#00000000"),
            Content = content,
            Padding = new Thickness(6, 2),
            HorizontalContentAlignment = H.Center,
            VerticalContentAlignment = V.Center,
            Focusable = false,
            Cursor = new Cursor(StandardCursorType.Hand)
        };
        if (icon != "" && caption == null)
            b.Width = 33;
        Tip(b, title);
        b.Click += (_, _) => action();
        return b;
    }
    public static Border PanelBox(Control control, H h = H.Center, V v = V.Center, double pad = 5) => new()
    {
        Background = B(PanelColor),
        BorderBrush = B(Line),
        BorderThickness = new(1),
        CornerRadius = new(11),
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
            Height = 32,
            MinHeight = 0,
            MinWidth = 0,
            Padding = new Thickness(3),
            FontSize = 13,
            VerticalContentAlignment = V.Center,
            TextAlignment = TextAlignment.Center,
            CornerRadius = new(6),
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
            Height = 32,
            MinHeight = 0,
            Background = B(Bg),
            Foreground = B(TextColor),
            BorderBrush = B(Line),
            CornerRadius = new(6),
            Padding = new(7, 3)
        };
        combo.SelectionChanged += (_, _) => { if (combo.SelectedItem is string s) change(s); };
        return combo;
    }
    public static Button Swatch(string? tone, bool active, Action select, int size = 25)
    {
        var color = tone == null ? PanelColor : Tones.Hex(tone);
        var b = Btn("", tone ?? T("Mặc định", "Default"), select, active);
        b.Content = new Border
        {
            Background = B(color),
            Width = size - 10,
            Height = size - 10,
            CornerRadius = new(4),
            BorderBrush = B("#55ffffff"),
            BorderThickness = new(.7),
            Child = active ? Glyph("check", "#ffffff", 12) : null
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
        more.Width = more.Height = 25;
        p.Children.Add(more);
        if (slots != null)
        {
            var memory = Btn("list", T("Ô nhớ màu", "Saved colors"), slots);
            memory.Width = memory.Height = 25;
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
        var panel = Col(picker, Row(Btn("close", T("Huỷ", "Cancel"), () => w.Close(), false, T("Huỷ", "Cancel")),
            Btn("check", "OK", () => w.Close($"#{picker.Color.R:x2}{picker.Color.G:x2}{picker.Color.B:x2}"), true, "OK")));
        panel.Margin = new(12);
        w.Content = panel;
        return await w.ShowDialog<string?>(owner);
    }
    public static double Len(P p) => Math.Sqrt(p.X * p.X + p.Y * p.Y);
    public static Rect Box(P a, P b) => new(new P(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y)), new P(Math.Max(a.X, b.X), Math.Max(a.Y, b.Y)));
    public static bool Ctrl(KeyModifiers mods) => mods.HasFlag(KeyModifiers.Control);
    public static bool Shift(KeyModifiers mods) => mods.HasFlag(KeyModifiers.Shift);
}
