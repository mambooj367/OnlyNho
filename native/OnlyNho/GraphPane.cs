using Avalonia.Controls.Primitives;

namespace OnlyNho;

sealed class GraphPane : Grid
{
    public readonly Graph Graph = new();
    readonly Border header = Band(new Grid(), true), footer = Band(new Grid(), false);
    readonly Border tools = PanelBox(new Grid(), H.Center, V.Top), palette = PanelBox(new Grid(), H.Center, V.Bottom),
        quick = PanelBox(new Grid(), H.Left, V.Top),
        data = PanelBox(new Grid(), H.Right, V.Center, 16);
    readonly TextBlock zoomValue = Strong("100%", 12), summary = Label(""), instruction = Label("");
    bool focusMode;
    public void HeaderProgress(double amount)
    {
        SetHeader(header, RowDefinitions[0], 52, amount);
        tools.IsVisible = amount > 0;
        tools.Opacity = amount;
        tools.IsHitTestVisible = amount == 1;
    }
    public void FocusMode(bool enabled)
    {
        focusMode = enabled;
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
        FontFamily = OperatingSystem.IsLinux() ? MathSymbols.EditorFont("Consolas") : new FontFamily("Consolas, monospace"),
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
    readonly Tween treeFeedback = new();
    double Reserved => data.Bounds.Width + 22;
    void CloseData()
    {
        if (!Opened(data)) return;
        if (Graph.Model.Tree && Graph.SavedView == Graph.TreeFit(Reserved))
            Graph.AnimateView(Graph.FitView());
        Dismiss(data);
    }
    bool sync, showPalette;
    public Action Dirty = () => { };
    public GraphPane()
    {
        ClipToBounds = true;
        RowDefinitions = new("52,*,Auto,54");
        Children.Add(header);
        Grid.SetRow(footer, 3);
        Children.Add(footer);
        foreach (var c in new Control[] { Graph, hint, tools, palette, data, quick })
        {
            // Reserve space below the edge list without resizing the graph itself.
            Grid.SetRow(c, c == palette ? 2 : 1);
            if (c != data && c != palette) Grid.SetRowSpan(c, 2);
            Children.Add(c);
        }
        Graph.ShowZoom = n => zoomValue.Text = n + "%";
        hint.HorizontalAlignment = H.Center;
        hint.Margin = new(14, 0);
        hint.IsHitTestVisible = false;
        quick.IsVisible = palette.IsVisible = data.IsVisible = false;
        Graph.Cycle = Cycle;
        Graph.AddHandler(PointerPressedEvent, (_, _) => CloseQuick(false), handledEventsToo: true);
        quick.PointerWheelChanged += (_, e) =>
        {
            if (!Shift(e.KeyModifiers) || e.Delta.Y == 0) return;
            Cycle(e.GetPosition(Graph), -Math.Sign(e.Delta.Y));
            e.Handled = true;
        };
        tools.Margin = new(8, 14, 8, 0);
        palette.Margin = new(8, 0, 8, 12);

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
                Graph.FinishLayout();
                Graph.Clear();
                if (g.Tree)
                { g.Arrange(g.Nodes.ContainsKey(g.Root) ? g.Root : ""); Graph.SetView(Graph.TreeFit(Reserved)); }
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
        if (!Opened(data))
        {
            Reveal(data);
            input.Focus();
        }
        else
        {
            CloseData();
            Graph.Focus();
        }
        Refresh();
        Dirty();
    }
    void Tree()
    {
        if (Graph.Model.Error != "")
            return;
        if (!Graph.ArrangeTree(root.Text?.Trim() ?? "", Reserved))
        {
            message.Text = T("Đỉnh gốc không có trong đồ thị.", "Root not in graph.");
            message.IsVisible = true;
            return;
        }
        if (tree.Content is Control label)
        {
            var pulse = new ScaleTransform(1, 1);
            label.RenderTransform = pulse;
            treeFeedback.Start(label, 270, t => pulse.ScaleX = pulse.ScaleY = 1 + .07 * Math.Sin(Math.PI * t));
        }
        root.Text = Graph.Model.Root;
        Graph.Clear();
        Graph.Choose(Graph.Mode == GraphMode.Pointer ? GraphMode.Pointer : GraphMode.Move);
    }
    void Lock(bool locked)
    {
        Graph.Model.Lock(locked);
        Graph.Wake();
        Graph.Refresh();
        Graph.Focus();
    }
    void LockAction(bool locked)
    {
        if (Graph.VertexCount == 0) Lock(locked);
        else { Graph.LockSelected(locked); Graph.Focus(); }
    }
    string? barKey, paletteKey;
    Button? lockButton, unlockButton;
    void Refresh()
    {
        var g = Graph.Model;
        message.Text = g.Error;
        message.IsVisible = g.Error != "";
        hint.Text = T("Chọn Thêm đỉnh hoặc nhập danh sách cạnh.", "Add a vertex or enter an edge list.");
        hint.IsVisible = !focusMode && g.Nodes.Count == 0 && Graph.Mode != GraphMode.Vertex;
        tree.IsEnabled = g.Error == "" && g.Nodes.Count > 0;
        bool hasNodes = Graph.VertexCount > 0;
        string counts = English ? $"{Graph.VertexCount} nodes · {Graph.EdgeCount} edges" : $"{Graph.VertexCount} đỉnh · {Graph.EdgeCount} cạnh";
        int size = Bounds.Width switch { < 380 => 0, < 560 => 1, < 920 => 2, _ => 3 };
        summary.Text = English ? $"{g.Nodes.Count} nodes   ·   {g.Edges.Count} edges" : $"{g.Nodes.Count} đỉnh   ·   {g.Edges.Count} cạnh";
        instruction.Text = Graph.Count > 1 ? T("Đã chọn ", "Selected ") + counts : Graph.Mode switch
        {
            GraphMode.Pointer => T("Kéo để chọn vùng  ·  Chuột giữa để di chuyển", "Drag to select  ·  Middle mouse to pan"),
            GraphMode.Vertex => T("Nhấp vào vùng trống để thêm đỉnh", "Click empty space to add a vertex"),
            GraphMode.Edge when Graph.From != null => T("Chọn đỉnh đích", "Pick an end vertex"),
            GraphMode.Edge => T("Chọn đỉnh bắt đầu", "Pick a start vertex"),
            GraphMode.Delete => T("Chọn đỉnh hoặc cạnh cần xóa", "Pick a vertex or an edge to delete"),
            _ when Graph.Vertex != null => T("Nhấn L để khóa hoặc mở khóa đỉnh", "Press L to toggle vertex lock"),
            _ when Graph.Edge != null => T("Nhấn Delete để xóa cạnh", "Press Delete to remove edge"),
            _ => T("Kéo nền để chọn vùng  ·  Chuột giữa để di chuyển", "Drag background to select  ·  Middle mouse to pan")
        };
        if (showPalette) RefreshPalette(size, counts);
        else if (paletteKey != null)
        {
            paletteKey = null;
            Dismiss(palette);
        }
        // Moving the selection between vertices only changes the text and swatches.
        var lockTip = hasNodes ? T("Khóa đỉnh đã chọn", "Lock selected vertices") : T("Khóa tất cả", "Lock all");
        var unlockTip = hasNodes ? T("Mở khóa đỉnh đã chọn", "Unlock selected vertices") : T("Mở khóa tất cả", "Unlock all");
        var key = $"{English}/{size}/{Graph.Mode}/{showPalette}/{Opened(data)}/{focusMode}";
        if (barKey == key && lockButton != null && unlockButton != null)
        {
            if (!Equals(ToolTip.GetTip(lockButton), lockTip))
            {
                Tip(lockButton, lockTip);
                Tip(unlockButton, unlockTip);
            }
            return;
        }
        barKey = key;
        data.Margin = new(8, focusMode ? 8 : 70, 12, 12);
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
            lockButton = Btn("lock", lockTip, () => LockAction(true)),
            unlockButton = Btn("unlock", unlockTip, () => LockAction(false)), Rule(),
            Btn("list", title.Text!, ToggleData, true, size == 0 ? null : size == 1 ? T("Cạnh", "Edges") : title.Text, Gold));
        var caption = FitRow(info);
        caption.HorizontalAlignment = H.Left;
        header.Child = Ends(caption, actions);
        dock = new ToolStrip(false, size == 3, Describe, 114, Gold, Bg);
        dock.Build(order, i =>
        {
            CloseQuick(false);
            Graph.Choose((GraphMode)i);
        }, nextTool ?? (int)Graph.Mode);
        var controls = Stack(false, 3, dock);
        var color = Btn("palette", T("Màu của phần tử", "Element color"), () =>
        {
            showPalette = !showPalette;
            Graph.Focus();
            Refresh();
            Dirty();
        }, showPalette, focusMode && size >= 2 ? T("Tô màu", "Color") : null, Gold);
        if (!focusMode)
        {
            controls.Children.Add(Rule());
            controls.Children.Add(color);
        }
        tools.Child = FitRow(controls);
        if (zoomValue.Parent is Button previousZoom)
            previousZoom.Content = null;
        var zoom = FitRow(ZoomBar(Graph, zoomValue, Graph.FitView));
        zoom.MaxWidth = size == 0 ? 101 : 175;
        var tip = Stack(false, 8);
        if (focusMode)
        {
            tip.Children.Add(color);
            tip.Children.Add(Btn("list", title.Text!, ToggleData, Opened(data), size >= 2 ? title.Text : null, Gold));
        }
        if (!focusMode || size >= 3)
            tip.Children.Add(Glyph("mouse", Subtle, 16));
        if (size >= (focusMode ? 3 : 2))
        {
            if (instruction.Parent is StackPanel old)
                old.Children.Remove(instruction);
            tip.Children.Add(instruction);
        }
        else if (!focusMode)
            tip.Children.Add(Label(Describe((int)Graph.Mode).Caption));
        var left = FitRow(tip);
        left.HorizontalAlignment = H.Left;
        footer.Child = Ends(left, zoom);
    }
    void RefreshPalette(int size, string counts)
    {
        var g = Graph.Model;
        bool selected = Graph.Count > 0;
        var tones = Graph.SelectedTones.Distinct().Take(2).ToArray();
        bool mixed = tones.Length > 1;
        string? tone = mixed ? null : tones.FirstOrDefault();
        var key = $"{English}/{size}/{counts}/{tone}/{mixed}/{Graph.Vertex}/{Graph.Edge?.Key}/{g.Directed}";
        if (paletteKey == key) return;
        paletteKey = key;
        var text = !selected ? T("Chọn đỉnh hoặc cạnh", "Select vertices or edges") :
            Graph.Count > 1 ? counts : Graph.Vertex ?? (Graph.Edge!.A + (g.Directed ? " → " : " — ") + Graph.Edge.B);
        void ApplyColor(string? value)
        {
            Graph.Focus();
            Graph.Colorize(value);
        }
        var colors = Row(Swatch(null, selected && !mixed && tone == null, () => ApplyColor(null)),
            Palette(tone, ApplyColor, async () =>
            {
                if (await Pick((Window)TopLevel.GetTopLevel(this)!, tone) is { } value)
                    ApplyColor(value);
            }));
        colors.IsEnabled = selected;
        colors.Opacity = selected ? 1 : .55;
        var label = Strong(text, 12, Gold);
        label.HorizontalAlignment = H.Center;
        palette.Child = size < 2 ? Col(label, FitRow(colors)) : FitRow(Row(label, colors));
        if (!Opened(palette)) Reveal(palette, 6);
    }
    static readonly int[] order = [(int)GraphMode.Pointer, (int)GraphMode.Move,
        (int)GraphMode.Vertex, (int)GraphMode.Edge, (int)GraphMode.Delete];
    static ToolInfo Describe(int index)
    {
        var (icon, name) = (GraphMode)index switch
        {
            GraphMode.Pointer => ("select", T("Con trỏ", "Pointer")),
            GraphMode.Move => ("move", T("Di chuyển", "Move")),
            GraphMode.Vertex => ("plus", T("Thêm đỉnh", "Add vertex")),
            GraphMode.Edge => ("connect", T("Nối cạnh", "Connect")),
            _ => ("trash", T("Xóa", "Delete"))
        };
        return new(icon, name, name);
    }
    ToolStrip? dock;
    int? nextTool;
    public bool Previewing => nextTool.HasValue;
    void Cycle(P at, int direction)
    {
        if (nextTool == null)
        {
            Graph.Focus();
            nextTool = (int)Graph.Mode;
            var menu = new ToolStrip(true, false, Describe, highlight: Gold, active: Bg);
            menu.Build(order, i => { nextTool = i; CloseQuick(true); }, nextTool.Value);
            quick.Child = menu;
            quick.Margin = new(Math.Clamp(at.X + 12, 2, Math.Max(2, Graph.Bounds.Width - 50)),
                Math.Clamp(at.Y - 16, 2, Math.Max(2, Graph.Bounds.Height - 206)), 0, 0);
            Reveal(quick, 5);
        }
        int index = Array.IndexOf(order, nextTool.Value);
        int choice = order[(index + direction + order.Length) % order.Length];
        nextTool = choice;
        ((ToolStrip)quick.Child!).HighlightTool(choice);
        dock?.HighlightTool(choice);
    }
    public void CloseQuick(bool apply)
    {
        if (nextTool is not int choice) return;
        nextTool = null;
        Dismiss(quick);
        if (apply) Graph.Choose((GraphMode)choice);
        dock?.HighlightTool((int)Graph.Mode);
    }
    public bool KeyEvent(Key key, KeyModifiers mods = 0, bool tabHeld = false)
    {
        if (Graph.Held)
        { if (key == Key.Escape) Graph.Cancel(); return true; }
        if (Ctrl(mods))
        {
            if (key != Key.A || mods.HasFlag(KeyModifiers.Alt) || (tabHeld && Shift(mods))) return false;
            Graph.SelectAll(nodes: !tabHeld, links: !Shift(mods));
        }
        else if (key == Key.Escape)
        { Graph.Clear(); showPalette = false; CloseData(); Graph.Refresh(); Graph.Focus(); }
        else if (key == Key.Tab && Graph.IsFocused)
            Graph.NextElement(Shift(mods));
        else if (key is Key.Delete or Key.Back)
            Graph.Remove();
        else if (key == Key.L && Graph.VertexCount > 0)
            Graph.LockSelected(!Graph.AllLocked);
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
        return new(g.Nodes.Values.ToArray(), g.Edges.ToArray(), g.Directed, g.Draft, g.Root, g.Tree, Graph.SavedView, g.Width, g.Height, Graph.Mode, Opened(data));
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
        Graph.Clear();
        Graph.FinishLayout();
        showPalette = false;
        Graph.Model = g;
        Graph.Mode = state.Mode;
        Graph.SetView(state.View.Valid ? state.View : View.Default);
        if (state.ShowData) Reveal(data); else Dismiss(data);
        Sync();
        Refresh();
        Graph.Wake();
    }
}
