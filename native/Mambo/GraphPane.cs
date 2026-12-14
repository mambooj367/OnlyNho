using Avalonia.Controls.Primitives;

namespace Mambo;

sealed class GraphPane : Grid
{
    public readonly Graph Graph = new();
    readonly Border rail = PanelBox(new Grid(), H.Left), palette = PanelBox(new Grid(), H.Center, V.Top),
        zoom = PanelBox(new Grid(), H.Right, V.Bottom, 3), data = PanelBox(new Grid(), H.Right, V.Center, 12);
    readonly TextBox input = new()
    {
        AcceptsReturn = true,
        TextWrapping = TextWrapping.NoWrap,
        MaxLength = 20000,
        Height = 183,
        FontFamily = new FontFamily("Consolas, monospace"),
        FontSize = 13,
        Foreground = B(TextColor),
        Background = B(Bg),
        BorderBrush = B(Line)
    };
    readonly TextBox root = Field("", 12, 94);
    readonly CheckBox directed = new() { FontSize = 13 };
    readonly TextBlock message = Label("", 12, "#ff909c"), hint = Label("", 13, "#9787ae"), title = Label("", 14, TextColor),
        help = Label("", 11), rootLabel = Label(""), rootHint = Label("", 11);
    readonly Button tree, close, free;
    bool sync, showPalette;
    public Action Dirty = () => { };
    public GraphPane()
    {
        ClipToBounds = true;
        Children.Add(Graph);
        foreach (var c in new Control[] { hint, rail, zoom, palette, data })
            Children.Add(c);
        hint.HorizontalAlignment = H.Center;
        hint.IsHitTestVisible = false;
        palette.IsVisible = data.IsVisible = false;
        rail.Margin = new(9, 0, 0, 0);
        palette.Margin = new(4, 13, 4, 0);
        data.Margin = new(0, 0, 10, 0);
        zoom.Margin = new(0, 0, 9, 9);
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
        tree = Btn("", "", Tree, true);
        free = Btn("refresh", "", () => Lock(false));
        var caption = new DockPanel();
        DockPanel.SetDock(close, Dock.Right);
        caption.Children.Add(close);
        caption.Children.Add(title);
        var content = Col(caption, directed, input, message, help, Row(rootLabel, root), rootHint,
            Row(tree, free));
        var scroll = new ScrollViewer { Content = content, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        data.Child = scroll;
        SizeChanged += (_, _) =>
        {
            data.Width = Math.Clamp(Bounds.Width - 68, 160, 293);
            data.MaxHeight = Math.Max(168, Bounds.Height - 100);
            if (rail.Child is Viewbox v)
                v.MaxHeight = Math.Max(160, Bounds.Height - 100);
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
        directed.Content = T("Đồ thị có hướng", "Directed graph");
        tree.Content = Label(T("Xếp dạng cây", "Arrange as tree"), 12, Primary);
        zoom.Child = Row(Btn("minus", T("Thu nhỏ", "Zoom out"), () => Graph.Zoom(Graph.Center, .8)),
            Btn("plus", T("Phóng to", "Zoom in"), () => Graph.Zoom(Graph.Center, 1.25)), Btn("fit", T("Vừa khung", "Fit"), Graph.Fit));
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
            showPalette = false;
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
        hint.IsVisible = g.Nodes.Count == 0 && Graph.Mode != GraphMode.Vertex;
        tree.IsEnabled = g.Error == "" && g.Nodes.Count > 0;
        string? tone = Graph.Vertex is { } name ? g.Nodes.GetValueOrDefault(name)?.Tone : Graph.Edge?.Tone;
        bool selected = Graph.Vertex != null || Graph.Edge != null;
        var key = $"{Graph.Mode}/{selected}/{tone}/{showPalette}/{data.IsVisible}/{Graph.Vertex}/{Graph.Edge?.Key}/{g.Directed}";
        if (barKey == key)
            return;
        barKey = key;
        string[] modes = [T("Di chuyển", "Move"), T("Thêm đỉnh", "Add vertex"), T("Nối cạnh", "Connect"), T("Xóa", "Delete")];
        string[] icons = ["move", "plus", "connect", "trash"];
        var controls = Stack(true, 2);
        for (int k = 0; k < 4; k++)
        {
            int i = k;
            controls.Children.Add(Btn(icons[i], modes[i], () => Graph.Choose((GraphMode)i), (int)Graph.Mode == i));
        }
        controls.Children.Add(Btn("lock", T("Khóa tất cả", "Lock all"), () => Lock(true)));
        controls.Children.Add(Btn("unlock", T("Mở khóa tất cả", "Unlock all"), () => Lock(false)));
        controls.Children.Add(Btn("list", title.Text!, ToggleData, data.IsVisible));
        var color = Btn("palette", T("Màu của phần tử", "Element color"), () =>
        {
            showPalette = !showPalette;
            data.IsVisible = false;
            Refresh();
            Dirty();
        }, showPalette && selected);
        color.IsHitTestVisible = selected;
        color.Opacity = selected ? 1 : .42;
        controls.Children.Add(color);
        rail.Child = new Viewbox { Child = controls, MaxHeight = Math.Max(160, Bounds.Height - 100), StretchDirection = StretchDirection.DownOnly };
        palette.IsVisible = showPalette && selected;
        if (palette.IsVisible)
        {
            var text = Graph.Vertex ?? (Graph.Edge!.A + (g.Directed ? " → " : " — ") + Graph.Edge.B);
            palette.Child = new Viewbox
            {
                StretchDirection = StretchDirection.DownOnly,
                Child = Row(Label(text),
                Swatch(null, tone == null, () => Graph.Colorize(null)), Palette(tone, Graph.Colorize, async () =>
                {
                    if (await Pick((Window)TopLevel.GetTopLevel(this)!, tone) is { } value)
                        Graph.Colorize(value);
                }))
            };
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
