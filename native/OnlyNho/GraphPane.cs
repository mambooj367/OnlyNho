using Avalonia.Controls.Primitives;

namespace OnlyNho;

sealed class GraphPane : Grid
{
    public readonly Graph Graph = new();
    readonly Border header = Band(new Grid(), true), footer = Band(new Grid(), false);
    readonly Border tools = PanelBox(new Grid(), H.Center, V.Top), palette = PanelBox(new Grid(), H.Center, V.Bottom),
        data = PanelBox(new Grid(), H.Right, V.Center, 16);
    readonly TextBlock zoomValue = Strong("100%", 12), summary = Label(""), instruction = Label("");
    bool focusMode;
    public void FocusMode(bool enabled)
    {
        focusMode = enabled;
        header.IsVisible = !enabled;
        RowDefinitions[0].Height = new GridLength(enabled ? 0 : 52);
        tools.IsVisible = !enabled;
        Refresh();
    }
    readonly TextBox input = new()
    {
        AcceptsReturn = true,
        TextWrapping = TextWrapping.NoWrap,
        MaxLength = 20000,
        Height = 170,
        Padding = new(10),
        CornerRadius = new(8),
        FontFamily = new FontFamily("Consolas, monospace"),
        FontSize = 13,
        Foreground = B(TextColor),
        Background = B(Bg),
        BorderBrush = B(Line)
    };
    readonly TextBox root = Field("", 12, 94);
    readonly CheckBox directed = new() { FontSize = 13 };
    readonly TextBlock message = Label("", 12, "#ff909c"), hint = Label("", 13), title = Strong("", 16),
        help = Label("", 11), rootLabel = Label(""), rootHint = Label("", 11);
    readonly Button tree, close, free;
    bool sync, showPalette;
    public Action Dirty = () => { };
    public GraphPane()
    {
        ClipToBounds = true;
        RowDefinitions = new("52,*,54");
        Children.Add(header);
        Grid.SetRow(footer, 2);
        Children.Add(footer);
        foreach (var c in new Control[] { Graph, hint, tools, palette, data })
        {
            Grid.SetRow(c, 1);
            Children.Add(c);
        }
        Graph.ShowZoom = n => zoomValue.Text = n + "%";
        hint.HorizontalAlignment = H.Center;
        hint.Margin = new(14, 0);
        hint.IsHitTestVisible = false;
        palette.IsVisible = data.IsVisible = false;
        tools.Margin = new(8, 14, 8, 0);
        palette.Margin = new(8, 0, 8, 12);
        data.Margin = new(8, 8, 12, 8);
        Graph.Change = () => Dirty();
        Graph.Updated = refresh => { if (refresh) Sync(); Refresh(); };
        input.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Auto);
        input.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty, ScrollBarVisibility.Auto);
        input.TextChanging += (_, _) =>
        {
            if (sync)
                return;
            var g = Graph.Model;
            if (g.Parse(input.Text ?? ""))
            {
                Graph.Clear();
                if (g.Tree)
                { g.Arrange(g.Nodes.ContainsKey(g.Root) ? g.Root : ""); Graph.Fit(); }
                Graph.Wake();
                Graph.InvalidateVisual();
            }
            Refresh();
            Dirty();
        };
        directed.IsCheckedChanged += (_, _) => { if (!sync) { Graph.Model.Directed = directed.IsChecked == true; Graph.Refresh(); } };
        root.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Tree(); e.Handled = true; } };
        close = Btn("close", "Esc", () => ToggleData());
        tree = Btn("", "", Tree, true, null, Gold);
        free = Btn("refresh", "", () => Lock(false), false, T("Tự do", "Free"));
        var caption = new DockPanel();
        DockPanel.SetDock(close, Dock.Right);
        caption.Children.Add(close);
        caption.Children.Add(title);
        var content = Stack(true, 9, caption, directed, input, message, help,
            new Border { Height = 1, Background = B(Line) }, Row(rootLabel, root), rootHint, FitRow(Row(tree, free)));
        var scroll = new ScrollViewer { Content = content, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        data.Child = scroll;
        SizeChanged += (_, _) =>
        {
            data.Width = Math.Clamp(Bounds.Width - 22, 192, 304);
            Refresh();
        };
        Sync();
        Localize();
    }
    public void Localize()
    {
        Tip(free, T("Bố cục tự do", "Free layout"));
        title.Text = T("Danh sách cạnh", "Edge list");
        help.Text = T("Mỗi dòng nhập u, u v hoặc u v w. Ví dụ 1 2 \"1 2\".", "One u, u v or u v w per line. Example 1 2 \"1 2\".");
        rootLabel.Text = T("Gốc R", "Root R");
        rootHint.Text = T("Để trống để chọn đỉnh nhỏ nhất.", "Leave empty for the smallest node.");
        directed.Resources["SystemAccentColor"] = Color.Parse(Gold);
        directed.Content = T("Đồ thị có hướng", "Directed graph");
        Tip(tree, T("Xếp dạng cây", "Arrange as tree"));
        tree.Content = Stack(false, 7, Glyph("graph", OnAccent, 16), Strong(T("Xếp dạng cây", "Arrange as tree"), 12, OnAccent));
        free.Content = Row(Glyph("refresh", Muted, 16), Strong(T("Tự do", "Free"), 12, Muted));
        zoomValue.Text = Math.Round(Graph.View.Scale * 100) + "%";
        barKey = null;
        Refresh();
    }
    void Sync()
    {
        sync = true;
        input.Text = Graph.Model.Draft ?? Graph.Model.Source();
        directed.IsChecked = Graph.Model.Directed;
        root.Text = Graph.Model.Root;
        sync = false;
    }
    void ToggleData()
    {
        data.IsVisible = !data.IsVisible;
        if (data.IsVisible)
        {
            showPalette = false;
            Reveal(data);
            input.Focus();
        }
        else
            Graph.Focus();
        Refresh();
        Dirty();
    }
    void Tree()
    {
        if (Graph.Model.Error != "")
            return;
        if (!Graph.Model.Arrange(root.Text?.Trim() ?? ""))
        {
            message.Text = T("Đỉnh gốc không có trong đồ thị.", "Root not in graph.");
            message.IsVisible = true;
            return;
        }
        root.Text = Graph.Model.Root;
        Graph.Fit();
        Graph.Clear();
        Graph.Choose(GraphMode.Move);
        data.IsVisible = false;
        Refresh();
        Dirty();
    }
    void Lock(bool locked)
    {
        Graph.Model.Lock(locked);
        Graph.Wake();
        Graph.Refresh();
        Graph.Focus();
    }
    string? barKey;
    void Refresh()
    {
        var g = Graph.Model;
        message.Text = g.Error;
        message.IsVisible = g.Error != "";
        hint.Text = T("Chọn Thêm đỉnh hoặc nhập danh sách cạnh.", "Add a vertex or enter an edge list.");
        hint.IsVisible = !focusMode && g.Nodes.Count == 0 && Graph.Mode != GraphMode.Vertex;
        tree.IsEnabled = g.Error == "" && g.Nodes.Count > 0;
        string? tone = Graph.Vertex is { } name ? g.Nodes.GetValueOrDefault(name)?.Tone : Graph.Edge?.Tone;
        bool selected = Graph.Vertex != null || Graph.Edge != null;
        int size = Bounds.Width switch { < 380 => 0, < 560 => 1, < 920 => 2, _ => 3 };
        summary.Text = English ? $"{g.Nodes.Count} nodes   ·   {g.Edges.Count} edges" : $"{g.Nodes.Count} đỉnh   ·   {g.Edges.Count} cạnh";
        string[] modes = [T("Di chuyển", "Move"), T("Thêm đỉnh", "Add vertex"), T("Nối cạnh", "Connect"), T("Xóa", "Delete")];
        instruction.Text = Graph.Mode switch
        {
            GraphMode.Vertex => T("Nhấp vào vùng trống để thêm đỉnh", "Click empty space to add a vertex"),
            GraphMode.Edge when Graph.From != null => T("Chọn đỉnh đích", "Pick an end vertex"),
            GraphMode.Edge => T("Chọn đỉnh bắt đầu", "Pick a start vertex"),
            GraphMode.Delete => T("Chọn đỉnh hoặc cạnh cần xóa", "Pick a vertex or an edge to delete"),
            _ when Graph.Vertex != null => T("Nhấn L để khóa hoặc mở khóa đỉnh", "Press L to toggle vertex lock"),
            _ when Graph.Edge != null => T("Nhấn Delete để xóa cạnh", "Press Delete to remove edge"),
            _ => T("Kéo để di chuyển  ·  Nhấp đúp để khóa đỉnh", "Drag to move  ·  Double-click to lock a vertex")
        };
        var key = $"{English}/{size}/{Graph.Mode}/{selected}/{tone}/{showPalette}/{data.IsVisible}/{Graph.Vertex}/{Graph.Edge?.Key}/{g.Directed}/{focusMode}";
        if (barKey == key)
            return;
        barKey = key;
        var info = Stack(false, 9, Glyph("graph", Gold, 21));
        if (size > 0)
            info.Children.Add(Strong(T("Đồ thị", "Graph")));
        if (size >= 2)
        {
            if (summary.Parent is StackPanel previous)
                previous.Children.Remove(summary);
            info.Children.Add(Rule());
            info.Children.Add(summary);
        }
        var actions = Stack(false, 2,
            Btn("lock", T("Khóa tất cả", "Lock all"), () => Lock(true)),
            Btn("unlock", T("Mở khóa tất cả", "Unlock all"), () => Lock(false)), Rule(),
            Btn("list", title.Text!, ToggleData, true, size == 0 ? null : size == 1 ? T("Cạnh", "Edges") : title.Text, Gold));
        var caption = FitRow(info);
        caption.HorizontalAlignment = H.Left;
        header.Child = Ends(caption, actions);
        string[] icons = ["move", "plus", "connect", "trash"];
        var controls = Stack(false, 3);
        for (int k = 0; k < 4; k++)
        {
            int i = k;
            controls.Children.Add(Btn(icons[i], modes[i], () => Graph.Choose((GraphMode)i), (int)Graph.Mode == i,
                size == 3 ? modes[i] : null, Gold));
        }
        controls.Children.Add(Rule());
        var color = Btn("palette", T("Màu của phần tử", "Element color"), () =>
        {
            showPalette = !showPalette;
            data.IsVisible = false;
            Refresh();
            Dirty();
        }, showPalette && selected, null, Gold);
        color.IsHitTestVisible = selected;
        color.Opacity = selected ? 1 : .42;
        controls.Children.Add(color);
        tools.Child = FitRow(controls);
        if (zoomValue.Parent is Button previousZoom)
            previousZoom.Content = null;
        var zoom = FitRow(ZoomBar(Graph, zoomValue, Graph.FitView));
        zoom.MaxWidth = size == 0 ? 101 : 175;
        var tip = Stack(false, 8, Glyph("mouse", Subtle, 16));
        if (size >= 2)
        {
            if (instruction.Parent is StackPanel old)
                old.Children.Remove(instruction);
            tip.Children.Add(instruction);
        }
        else
            tip.Children.Add(Label(modes[(int)Graph.Mode]));
        var left = FitRow(tip);
        left.HorizontalAlignment = H.Left;
        footer.Child = Ends(left, zoom);
        palette.IsVisible = showPalette && selected;
        if (palette.IsVisible)
        {
            var text = Graph.Vertex ?? (Graph.Edge!.A + (g.Directed ? " → " : " — ") + Graph.Edge.B);
            palette.Child = FitRow(Row(Strong(text, 12, Gold),
                Swatch(null, tone == null, () => Graph.Colorize(null)), Palette(tone, Graph.Colorize, async () =>
                {
                    if (await Pick((Window)TopLevel.GetTopLevel(this)!, tone) is { } value)
                        Graph.Colorize(value);
                })));
            Reveal(palette, 6);
        }
    }
    public bool KeyEvent(Key key, bool reverse = false)
    {
        if (Graph.Held)
        { if (key == Key.Escape) Graph.Cancel(); return true; }
        if (key == Key.Escape)
        { Graph.Clear(); showPalette = data.IsVisible = false; Graph.Refresh(); Graph.Focus(); }
        else if (key == Key.Tab && Graph.IsFocused)
            Graph.NextElement(reverse);
        else if (key is Key.Delete or Key.Back)
            Graph.Remove();
        else if (key == Key.L && Graph.Vertex is { } id)
            Graph.ToggleLock(id);
        else if (key is Key.Enter or Key.Space && Graph.Mode == GraphMode.Vertex)
            Graph.Add(Graph.Actual.World(Graph.Center));
        else if (key is Key.Space or Key.Enter)
            Graph.ActivateSelection();
        else
            return false;
        return true;
    }
    public GraphState State()
    {
        var g = Graph.Model;
        return new(g.Nodes.Values.ToArray(), g.Edges.ToArray(), g.Directed, g.Draft, g.Root, g.Tree, Graph.View, g.Width, g.Height, Graph.Mode, data.IsVisible);
    }
    public void Restore(GraphState state)
    {
        var g = new GraphModel
        {
            Nodes = state.Nodes.ToDictionary(n => n.Label),
            Edges = state.Edges.ToList(),
            Directed = state.Directed,
            Tree = state.Tree,
            Width = state.Width,
            Height = state.Height,
            Root = state.Root
        };
        if (g.Nodes.Count > 100 || g.Edges.Count > 400 || g.Width is < 760 or > 20000 || g.Height is < 480 or > 20000 ||
           g.Nodes.Values.Any(v => string.IsNullOrEmpty(v.Label) || v.Tone != null && !Tones.Valid(v.Tone)) ||
           g.Edges.Any(e => e.Weight == null || e.Tone != null && !Tones.Valid(e.Tone)) ||
           !Enum.IsDefined(state.Mode) ||
           g.Edges.Any(e => !g.Nodes.ContainsKey(e.A) || !g.Nodes.ContainsKey(e.B)))
            throw new InvalidDataException();
        if (state.Draft != null)
            g.Parse(state.Draft);
        g.Group();
        Graph.Model = g;
        Graph.Mode = state.Mode;
        Graph.View = state.View.Valid ? state.View : View.Default;
        data.IsVisible = state.ShowData;
        Sync();
        Refresh();
        Graph.Wake();
    }
}
