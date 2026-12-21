using Avalonia.VisualTree;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;
using System.Text;

namespace OnlyNho;

sealed class BoardPane : Grid
{
    public readonly Board Board = new();
    readonly Border header = Band(new Grid(), true), footer = Band(new Grid(), false);
    readonly Border tools = new() { HorizontalAlignment = H.Center, VerticalAlignment = V.Center },
        popup = PanelBox(new Grid(), H.Right, V.Top, 8),
        quick = PanelBox(new Grid(), H.Left, V.Top);
    readonly StackPanel bottom = Col();
    readonly Canvas textLayer = new() { ClipToBounds = true };
    readonly Border hint = new() { IsHitTestVisible = false, HorizontalAlignment = H.Center, VerticalAlignment = V.Center };
    readonly TextBlock filename = Strong(""), zoom = Strong("100%", 12);
    readonly Viewbox symbols = new() { IsVisible = false, StretchDirection = StretchDirection.DownOnly };
    MathSymbols.Group symbolGroup = MathSymbols.Groups[0];
    TextBox? editor;
    bool slots, saving, focusMode, tableForm;
    public string?[] Colors = new string?[6];
    Button undo = null!, redo = null!;
    int nextTool = -1;
    public Action<string> Notice = _ => { };
    public Action Dirty = () => { };
    Window Owner => (Window)TopLevel.GetTopLevel(this)!;
    static readonly string[] icons = ["pen", "eraser", "select", "text", "move", "line"];
    static string ToolName(int n) => n switch
    {
        0 => T("Bút vẽ", "Pen"),
        1 => T("Tẩy nét", "Eraser"),
        2 => T("Chọn đối tượng", "Select"),
        3 => T("Chèn ô chữ", "Text"),
        4 => T("Kéo bảng", "Pan"),
        _ => T("Đường thẳng", "Line")
    };
    public BoardPane()
    {
        ClipToBounds = true;
        RowDefinitions = new("52,*,54");
        Children.Add(header);
        Grid.SetRow(footer, 2);
        Children.Add(footer);
        tools.Margin = new(6, 0);
        bottom.SizeChanged += (_, _) => PositionSymbols();
        Board.SizeChanged += (_, _) => PositionSymbols();
        bottom.IsVisible = false;
        bottom.VerticalAlignment = V.Bottom;
        bottom.HorizontalAlignment = H.Center;
        bottom.Margin = new(8, 0, 8, 12);
        popup.Margin = new(6, 4, 10, 0);
        popup.IsVisible = quick.IsVisible = false;
        foreach (var c in new Control[] { Board, textLayer, hint, bottom, symbols, popup, quick })
        {
            Grid.SetRow(c, 1);
            Children.Add(c);
        }
        Board.Change = () => Dirty();
        Board.ShowZoom = n => { zoom.Text = n + "%"; PositionEditor(); };
        Board.ControlsChanged = Refresh;
        Board.Edit = i => { if (editor != null) Finish(); else StartEditor(i); };
        Board.Cycle = Cycle;
        Board.AddHandler(PointerPressedEvent, (_, _) =>
        {
            if (Board.Mode is Tool.Pen or Tool.Line)
                hint.IsVisible = false;
            Dismiss(popup);
            CloseQuick(false);
            if (tableForm || slots || Board.Palette)
            {
                tableForm = slots = saving = Board.Palette = false;
                Refresh();
            }
        }, handledEventsToo: true);
        SizeChanged += (_, _) => { PositionEditor(); Refresh(); };
        Refresh(true);
    }
    public void HeaderProgress(double amount)
    {
        SetHeader(header, RowDefinitions[0], 52, amount);
    }
    public void FocusMode(bool enabled)
    {
        focusMode = enabled;
        Dismiss(popup);
        CloseQuick(false);
        Refresh();
    }

    string? barKey;
    int layout = -1;
    void BuildHeader(int size)
    {
        bool narrow = size < 3;
        if (tools.Parent is Panel previous)
            previous.Children.Remove(tools);
        header.Child = null;
        if (filename.Parent is StackPanel oldTitle)
            oldTitle.Children.Remove(filename);
        var save = Btn("save", T("Lưu và xuất", "Save and export"), () =>
        {
            if (Opened(popup))
            { Dismiss(popup); return; }
            popup.Child = Col(Btn("file", "Ctrl + S", () => Save(false), false, T("Lưu bảng vẽ", "Save board")),
                Btn("image", "Ctrl + Shift + S", () => Save(true), false, T("Xuất PNG trong suốt", "Export transparent PNG")));
            Reveal(popup);
        }, true, narrow ? null : T("Lưu", "Save"));
        if (save.Content is StackPanel row)
            row.Children.Add(Glyph("chevron", OnAccent, 14));
        undo = Btn("undo", T("Hoàn tác", "Undo") + "   Ctrl + Z", () => Replay(false));
        redo = Btn("redo", T("Làm lại", "Redo") + "   Ctrl + Y", () => Replay(true));
        var actions = Stack(false, 2, undo, redo, Rule(),
            Btn("folder", T("Mở bảng hoặc ảnh", "Open board or image") + "   Ctrl + O", Open), save);
        if (size < 2)
        {
            // Scale both groups together so file actions cannot crowd out the tools.
            header.Padding = new(3, 0);
            header.Child = FitRow(Stack(false, 0, tools, actions));
            return;
        }
        header.Padding = new(12, 0);
        var title = Stack(false, 9, Glyph("draw", Primary, 21), filename);
        title.HorizontalAlignment = H.Left;
        actions.HorizontalAlignment = H.Right;
        var rowGrid = new Grid
        {
            VerticalAlignment = V.Center,
            ColumnDefinitions = new(size >= 5 ? "*,Auto,*" : "Auto,*,Auto")
        };
        Grid.SetColumn(tools, 1);
        Grid.SetColumn(actions, 2);
        var left = FitRow(title);
        left.HorizontalAlignment = H.Left;
        rowGrid.Children.Add(left);
        rowGrid.Children.Add(tools);
        rowGrid.Children.Add(actions);
        header.Child = rowGrid;
    }
    // Both selectors preview the same tool, without committing until Shift is released.
    sealed class ToolStrip(bool vertical, bool expanded) : Grid
    {
        readonly TranslateTransform marker = new();
        readonly Dictionary<int, (Button Button, double Offset)> buttons = [];
        int selected = -1;
        public void Build(IEnumerable<int> order, Action<int> select, int initial)
        {
            double width = expanded ? 86 : 36;
            var row = Stack(vertical, 3);
            double offset = 0;
            foreach (int i in order)
            {
                if (!vertical && i == 0)
                {
                    row.Children.Add(Rule());
                    offset += 14;
                }
                string name = i == 6 ? T("Tạo bảng", "Table") : ToolName(i);
                var button = Btn("", name + (i < 4 ? $"   Shift + {i + 1}" : ""), () => select(i));
                button.Width = width;
                button.Padding = new(0);
                button.Resources["ButtonBackgroundPointerOver"] = B("#14FFFFFF");
                buttons.Add(i, (button, offset));
                row.Children.Add(button);
                offset += (vertical ? 36 : width) + 3;
            }
            Children.Add(new Border
            {
                Width = width, Height = 36, Background = B(Highlight), CornerRadius = new(9),
                HorizontalAlignment = H.Left, VerticalAlignment = V.Top, RenderTransform = marker
            });
            Children.Add(row);
            HighlightTool(initial);
        }
        public void HighlightTool(int index)
        {
            if (index == selected)
                return;
            var offset = buttons[index].Offset;
            if (selected < 0)
            {
                if (vertical) marker.Y = offset;
                else marker.X = offset;
            }
            else
                SlideTo(marker, offset, vertical);
            string[] labels = [T("Bút", "Pen"), T("Tẩy", "Erase"), T("Chọn", "Select"),
                T("Chữ", "Text"), T("Kéo", "Pan"), T("Kẻ", "Line"), T("Bảng", "Table")];
            foreach (var (i, entry) in buttons)
            {
                if (selected >= 0 && i != selected && i != index)
                    continue;
                string color = i == index ? Primary : Muted;
                var icon = Glyph(i == 6 ? "table" : icons[i], color, 19);
                entry.Button.Content = expanded ? Stack(false, 7, icon, Strong(labels[i], 12.5, color)) : icon;
            }
            selected = index;
        }
    }
    ToolStrip? dock;
    (bool Expanded, bool English) dockStyle;
    int ActiveTool => nextTool >= 0 ? nextTool : tableForm ? 6 : (int)Board.Mode;
    void DockTools(bool expanded)
    {
        if (dock != null && dockStyle == (expanded, English))
        {
            dock.HighlightTool(ActiveTool);
            return;
        }
        dockStyle = (expanded, English);
        dock = new ToolStrip(false, expanded);
        dock.Build([2, 4, 0, 1, 5, 3, 6], i =>
        {
            CloseQuick(false);
            if (i != 6)
            { Choose((Tool)i); return; }
            CreateTable();
        }, ActiveTool);
        tools.Child = FitRow(dock);
    }
    void EmptyState()
    {
        var glyph = new Canvas { Width = 144, Height = 64, HorizontalAlignment = H.Center };
        void Stroke(string data, string color, double size) => glyph.Children.Add(new Avalonia.Controls.Shapes.Path
        {
            Data = StreamGeometry.Parse(data), Stroke = B(color), StrokeThickness = size,
            StrokeLineCap = PenLineCap.Round, StrokeJoin = PenLineJoin.Round
        });
        Stroke("M6 46 C24 54 65 3 42 9 C25 14 15 71 45 45 Q81 10 65 35 C45 70 94 20 89 38 Q84 52 111 36", Primary, 3.2);
        Stroke("M38 57 Q76 47 100 54", "#5F89AC", 2);
        Stroke("M115 26 L130 11 Q133 8 136 11 L139 14 Q142 17 139 20 L124 35 L112 38 Z M127 14 L136 23 M115 26 L124 35", TextColor, 2.4);
        Stroke("M97 16 L101 20 M107 9 L108 15 M93 25 L98 26", Gold, 2.4);
        var container = Stack(true, 6, glyph, Strong(T("Vẽ nét đầu tiên", "Draw your first stroke"), 17),
            Label(T("Dùng bút vẽ hoặc nhấn Ctrl + V để dán ảnh", "Use the pen or press Ctrl + V to paste an image"), 13));
        foreach (var item in container.Children)
            item.HorizontalAlignment = H.Center;
        hint.Child = FitRow(container);
        hint.Margin = new(16, 0);
    }
    public void Refresh() => Refresh(false);
    public void Refresh(bool force)
    {
        var b = Board;
        int size = Bounds.Width switch { < 380 => 0, < 540 => 1, < 670 => 2, < 920 => 3, < 1120 => 4, _ => 5 };
        if (force || size != layout)
        {
            layout = size;
            BuildHeader(size);
            EmptyState();
            force = true;
        }
        filename.Text = b.FileName == "whiteboard" ? T("Bảng vẽ", "Whiteboard") : b.FileName;
        filename.MaxWidth = size switch { 2 => 42, 3 => 92, _ => 180 };
        filename.TextTrimming = TextTrimming.CharacterEllipsis;
        filename.TextWrapping = TextWrapping.NoWrap;
        undo.Opacity = (undo.IsHitTestVisible = b.History.CanUndo) ? 1 : .36;
        redo.Opacity = (redo.IsHitTestVisible = b.History.CanRedo) ? 1 : .36;
        hint.IsVisible = !focusMode && !b.Held && b.Items.Length == 0 && b.Mode == Tool.Pen && !tableForm;
        zoom.Text = Math.Round(b.View.Scale * 100) + "%";
        var single = b.Editing ?? b.Only;
        string key = $"{English},{size},{b.Mode},{b.Palette},{b.Tone},{b.WidthPx},{b.Square},{b.Eraser},{slots},{saving},{b.Selected.Count},{b.Editing != null},{single?.Id},{single?.Color},{single?.Rows},{single?.Columns},{single?.Size},{single?.FontFamily},{tableForm},{b.MultiSelect}";
        if (!force && barKey == key)
            return;
        barKey = key;
        DockTools(size >= 4);
        int rows = 0;
        void BottomRow(Control child)
        {
            var row = FitRow(PanelBox(child));
            if (rows == bottom.Children.Count)
            {
                bottom.Children.Add(row);
                if (Opened(bottom)) Reveal(row, 6);
            }
            else bottom.Children[rows] = row;
            rows++;
        }
        var controls = Stack(false, 6);
        if (b.Mode == Tool.Select && b.Editing == null)
            controls.Children.Add(Btn("layers", T("Chọn nhiều", "Multi-select") + "   Ctrl + +",
                b.ToggleMultiSelect, b.MultiSelect, size >= 3 ? T("Chọn nhiều", "Multi-select") : null));
        if (b.Mode == Tool.Eraser)
        {
            var value = Strong(b.Eraser + " px", 12);
            value.Width = 48;
            void Shape(bool square) { b.Square = square; b.InvalidateVisual(); Refresh(); Dirty(); }
            controls.Children.Add(Row(Btn("circle", T("Tẩy tròn", "Round"), () => Shape(false), !b.Square),
                Btn("square", T("Tẩy vuông", "Square"), () => Shape(true), b.Square), Rule(),
                Range(b.Eraser, 4, 160, 4, size >= 2 ? 155 : 86, n => { b.Eraser = n; barKey = null; value.Text = n + " px"; Dirty(); }), value));
            if (size >= 2)
                controls.Children.Add(Label(T("Shift để xóa cả nét", "Shift to erase a stroke")));
        }
        else if (b.Mode is Tool.Select or Tool.Pen or Tool.Line or Tool.Text)
        {
            var current = single?.Color ?? b.Tone;
            var colors = Palette(current, SetColor, async () =>
            {
                if (await Pick(Owner, current) is { } color)
                    SetColor(color);
            }, () => { slots = !slots; saving = false; Refresh(); });
            if (size < 3)
            {
                var choose = Btn("palette", T("Màu bút", "Pen color"), () =>
                {
                    b.Palette = !b.Palette;
                    saving = slots = false;
                    Refresh();
                });
                choose.Content = Glyph("palette", Tones.Hex(current), 23);
                if (size == 2 && !b.Palette && b.Editing == null)
                {
                    var favorites = Stack(false, 0);
                    foreach (var color in new[] { "grandmaster", "gold", "pupil", "sky", "expert", "rose" })
                        favorites.Children.Add(Swatch(color, current == color, () => SetColor(color)));
                    controls.Children.Add(favorites);
                }
                controls.Children.Add(choose);
                if (b.Palette || b.Editing != null)
                    BottomRow(colors);
            }
            else
                controls.Children.Add(colors);
            if (b.Mode is Tool.Pen or Tool.Line)
            {
                var value = Strong(b.WidthPx + " px", 12);
                value.Width = 39;
                controls.Children.Add(Rule());
                if (size >= 4)
                    controls.Children.Add(Label(T("Cỡ bút", "Size")));
                controls.Children.Add(Range(b.WidthPx, 1, 24, 1, size >= 4 ? 160 : 96, n => { b.WidthPx = n; b.InvalidateVisual(); barKey = null; value.Text = n + " px"; Dirty(); }));
                controls.Children.Add(value);
            }
            if (slots)
            {
                var swatches = Row();
                for (int i = 0; i < 6; i++)
                {
                    int k = i;
                    swatches.Children.Add(Swatch(Colors[k], false, () =>
                    {
                        if (saving || Colors[k] == null)
                        { Colors[k] = current; saving = false; Dirty(); Refresh(true); }
                        else
                            SetColor(Colors[k]!);
                    }, 30));
                }
                swatches.Children.Add(Btn("save", T("Lưu màu", "Save color"), () => { saving = !saving; Refresh(); }, saving,
                    saving ? T("Chọn ô", "Pick a slot") : T("Lưu màu", "Save color")));
                BottomRow(swatches);
            }
        }
        else
            controls.Children.Add(Label(T("Kéo để di chuyển bảng", "Drag to pan")));
        if (zoom.Parent is Button prior)
            prior.Content = null;
        var left = FitRow(controls);
        left.HorizontalAlignment = H.Left;
        var right = FitRow(ZoomBar(b, zoom, b.FitView));
        right.MaxWidth = size == 0 ? 101 : 175;
        footer.Child = Ends(left, right);
        if (!tableForm && b.Mode == Tool.Select && (b.Selected.Count > 0 || b.Editing != null))
        {
            var context = Row();
            if (editor == null)
            {
                context.Children.Add(Btn("flipHorizontal", T("Lật ngang", "Flip horizontally"), () => b.Flip(true)));
                context.Children.Add(Btn("flipVertical", T("Lật dọc", "Flip vertically"), () => b.Flip(false)));
            }
            if (single?.Kind == "table")
                context.Children.Add(TableForm(single));
            if (single?.Kind == "text")
            {
                var fontSize = Field(single.Size.ToString(), 3, 48);
                void ApplySize()
                {
                    if (int.TryParse(fontSize.Text, out int n) && n >= 8 && n <= 128)
                        Format(i => i with { FontSize = n });
                    else
                        fontSize.Text = (b.Editing ?? b.Only)?.Size.ToString();
                }
                fontSize.KeyDown += (_, e) => { if (e.Key == Key.Enter) { ApplySize(); (editor as Control ?? b).Focus(); e.Handled = true; } };
                fontSize.LostFocus += (_, _) => { if (fontSize.IsAttachedToVisualTree() && fontSize.Text != single.Size.ToString()) ApplySize(); };
                context.Children.Add(Choices(Document.Fonts, single.FontFamily ?? "Inter", s => Format(i => i with { FontFamily = s })));
                context.Children.Add(fontSize);
                context.Children.Add(Label("px"));
                if (editor != null)
                {
                    var math = Btn("", T("Ký hiệu toán học", "Math symbols") + "   Ctrl + M", ToggleSymbols);
                    math.Width = 36;
                    math.Padding = new(0);
                    math.Content = MathSymbols.Symbol("∑", Primary);
                    context.Children.Add(math);
                    if (Opened(symbols))
                        ShowSymbols(symbolGroup);
                }
                context.Children.Add(editor != null ? Btn("check", T("Lưu chữ", "Apply text") + "   Ctrl + Enter", Finish, true) :
                    Btn("text", T("Sửa ô chữ", "Edit text"), () => StartEditor(b.Only!)));
            }
            if (single?.Kind == "image")
            {
                void Scale(double ratio) => b.Replace(i =>
                {
                    double f = Math.Min(16000 / Math.Max(i.Width, i.Height), Math.Max(16 / Math.Min(i.Width, i.Height), ratio));
                    return i with { Width = i.Width * f, Height = i.Height * f };
                });
                context.Children.Add(Btn("minus", T("Thu nhỏ ảnh", "Shrink image"), () => Scale(.8)));
                context.Children.Add(Btn("plus", T("Phóng to ảnh", "Enlarge image"), () => Scale(1.25)));
            }
            if (b.Selected.Count > 1)
                context.Children.Add(Label(b.Selected.Count + T(" đối tượng", " objects")));
            if (editor == null)
                context.Children.Add(Btn("trash", T("Xóa", "Delete"), b.Delete));
            else
                context.Children.Add(Btn("close", T("Hủy", "Cancel"), () => EndEdit(false)));
            BottomRow(context);
        }
        if (rows == 0)
            Dismiss(bottom, bottom.Children.Clear);
        else
        {
            foreach (var obsolete in bottom.Children.Skip(rows).ToArray())
                Dismiss(obsolete, () => bottom.Children.Remove(obsolete));
            if (!Opened(bottom)) Reveal(bottom, 6);
        }
    }
    async void CreateTable()
    {
        if (tableForm || Board.Held)
            return;
        Finish();
        Dismiss(popup);
        tableForm = true;
        Refresh();
        var dialog = new Window
        {
            Title = T("Tạo bảng", "Create table"),
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            SizeToContent = SizeToContent.WidthAndHeight,
            CanResize = false,
            Background = B(PanelColor)
        };
        dialog.Content = TableForm(null, dialog);
        await dialog.ShowDialog(Owner);
        tableForm = false;
        Refresh();
        Board.Focus();
    }
    Control TableForm(Item? table, Window? dialog = null)
    {
        var rows = Field((table?.Rows ?? 3).ToString(), 2, 40);
        var columns = Field((table?.Columns ?? 4).ToString(), 2, 40);
        var hint = Label(T("Mỗi chiều từ 1 đến 50.", "Each dimension must be 1–50."));
        void Apply()
        {
            if (!int.TryParse(rows.Text, out int r) || !int.TryParse(columns.Text, out int c) || r is < 1 or > 50 || c is < 1 or > 50)
            {
                if (dialog == null)
                    Notice(T("Số hàng và cột từ 1 đến 50.", "Rows and columns must be 1–50."));
                else
                {
                    hint.Foreground = B("#FF909C");
                    var invalid = !int.TryParse(rows.Text, out int n) || n is < 1 or > 50 ? rows : columns;
                    invalid.Focus();
                    invalid.SelectAll();
                }
                return;
            }
            dialog?.Close();
            Board.Table(r, c, table != null);
            Board.Focus();
        }
        if (dialog != null)
        {
            rows.Width = columns.Width = 126;
            var rowName = T("Số hàng", "Rows");
            var colName = T("Số cột", "Columns");
            Avalonia.Automation.AutomationProperties.SetName(rows, rowName);
            Avalonia.Automation.AutomationProperties.SetName(columns, colName);
            dialog.Opened += (_, _) => { rows.Focus(); rows.SelectAll(); };
            dialog.AddHandler(KeyDownEvent, (_, e) =>
            {
                if (e.Key == Key.Escape) dialog.Close();
                else if (e.Key == Key.Enter) Apply();
                else return;
                e.Handled = true;
            }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
            var insert = T("Chèn bảng", "Insert table");
            var actions = Row(Btn("", T("Hủy", "Cancel"), dialog.Close), Btn("check", insert, Apply, true, insert));
            actions.HorizontalAlignment = H.Right;
            var content = Stack(true, 13,
                Row(Glyph("table", Primary, 22), Strong(dialog.Title!, 17)),
                Stack(false, 14, Col(Label(rowName), rows), Col(Label(colName), columns)), hint, actions);
            content.Margin = new(20);
            return content;
        }
        foreach (var f in new[] { rows, columns })
            f.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Apply(); e.Handled = true; } };
        return Row(Label(T("Hàng", "Rows")), rows, Label(T("Cột", "Cols")), columns,
            Btn("check", table == null ? T("Chèn bảng", "Insert table") : T("Cập nhật bảng", "Update table"), Apply));
    }
    void Choose(Tool tool)
    {
        Finish();
        tableForm = saving = slots = Board.Palette = false;
        Dismiss(popup);
        Board.Choose(tool);
        Board.Focus();
    }
    static readonly int[] QuickTools = [0, 1, 2, 3, 6];
    void Cycle(P p, int direction)
    {
        if (editor != null)
            return;
        if (!Opened(quick))
        {
            nextTool = Math.Min((int)Board.Mode, 3);
            var menu = new ToolStrip(true, false);
            menu.Build(QuickTools, i => { nextTool = i; CloseQuick(true); }, nextTool);
            quick.Child = menu;
            quick.Margin = new(Math.Clamp(p.X + 12, 2, Math.Max(2, Board.Bounds.Width - 50)),
                Math.Clamp(p.Y - 16, 2, Math.Max(2, Board.Bounds.Height - 206)), 0, 0);
            Reveal(quick, 5);
        }
        int index = Array.IndexOf(QuickTools, nextTool);
        nextTool = QuickTools[(index + direction + QuickTools.Length) % QuickTools.Length];
        ((ToolStrip)quick.Child!).HighlightTool(nextTool);
        dock?.HighlightTool(nextTool);
    }
    public void CloseQuick(bool apply)
    {
        if (nextTool < 0)
            return;
        int choice = nextTool;
        Dismiss(quick);
        nextTool = -1;
        if (apply && choice == 6)
            CreateTable();
        else if (apply)
            Choose((Tool)choice);
        dock?.HighlightTool(ActiveTool);
    }
    void SetColor(string color)
    {
        Board.Tone = color;
        saving = false;
        if (editor == null)
        { Board.Colorize(color); return; }
        int a = Math.Min(editor.SelectionStart, editor.SelectionEnd), b = Math.Max(editor.SelectionStart, editor.SelectionEnd);
        Format(i =>
        {
            if (a == b)
                return i with { Color = color, TextColors = null };
            var colors = i.TextColors?.ToArray() ?? new string?[i.Text!.Length];
            Array.Fill(colors, color, a, b - a);
            return i with { TextColors = colors };
        });
        editor.Focus();
        editor.SelectionStart = a;
        editor.SelectionEnd = b;
    }
    void Format(Func<Item, Item> edit)
    {
        if (Board.Editing is { } item)
        {
            Board.Editing = Ink.FitText(edit(item));
            PositionEditor();
            Refresh();
            Dirty();
        }
        else if (Board.Only?.Kind == "text")
            Board.Replace(i => Ink.FitText(edit(i)));
    }
    void ToggleSymbols()
    {
        if (Opened(symbols))
            HideSymbols();
        else
        {
            ShowSymbols(symbolGroup);
        }
    }
    void HideSymbols()
    {
        Dismiss(symbols, () => symbols.Child = null);
        editor?.Focus();
    }
    void ShowSymbols(MathSymbols.Group group)
    {
        if (editor == null)
            return;
        symbolGroup = group;
        symbols.Child = MathSymbols.Picker(group, ShowSymbols, InsertSymbol, HideSymbols);
        if (!Opened(symbols)) Reveal(symbols, 6);
        PositionSymbols();
        editor.Focus();
    }
    void PositionSymbols()
    {
        if (!Opened(symbols) || Board.Editing is not { } item)
            return;
        var note = Board.View.Screen(item.Bounds);
        double toolbar = bottom.Bounds.Height + 22;
        double above = note.Top - 22;
        double below = Board.Bounds.Height - toolbar - note.Bottom - 14;
        bool useTop = below < 265 && above > below;
        symbols.HorizontalAlignment = H.Center;
        symbols.VerticalAlignment = useTop ? V.Top : V.Bottom;
        symbols.Margin = new Thickness(8, 12, 8, toolbar);
        symbols.MaxHeight = Math.Max(140, useTop ? above : below);
    }
    void InsertSymbol(string sign)
    {
        if (editor is not { } box)
            return;
        box.Focus();
        if ((box.Text?.Length ?? 0) - Math.Abs(box.SelectionEnd - box.SelectionStart) + sign.Length > box.MaxLength)
        {
            Notice(T("Tối đa 4000 ký tự.", "Maximum 4000 characters."));
            return;
        }
        box.SelectedText = sign;
    }
    void PositionEditor()
    {
        if (editor == null || Board.Editing is not { } i)
            return;
        var v = Board.View;
        editor.FontFamily = MathSymbols.EditorFont(i.FontFamily);
        editor.FontSize = i.Size;
        editor.Foreground = B(Tones.Hex(i.Color));
        editor.Width = i.Width + 5;
        editor.Height = i.Height + 4;
        var m = Matrix.CreateTranslation(i.X, i.Y) * i.Matrix * Matrix.CreateScale(v.Scale, v.Scale) * Matrix.CreateTranslation(v.X, v.Y);
        editor.RenderTransformOrigin = RelativePoint.TopLeft;
        editor.RenderTransform = new MatrixTransform(m);
    }
    void StartEditor(Item item)
    {
        if (editor != null)
            return;
        Board.Mode = Tool.Select;
        Board.Editing = Ink.FitText(item);
        var box = new TextBox
        {
            Text = item.Text,
            MaxLength = 4000,
            AcceptsReturn = true,
            AcceptsTab = false,
            Padding = new Thickness(4),
            MinWidth = 0,
            MinHeight = 0,
            VerticalContentAlignment = V.Top,
            TextWrapping = TextWrapping.NoWrap,
            Background = B("#F5151E2B"),
            BorderBrush = B(Primary),
            BorderThickness = new(1)
        };
        editor = box;
        textLayer.Children.Add(box);
        PositionEditor();
        box.TextChanging += (_, _) =>
        {
            if (Board.Editing is { } current)
            {
                Board.Editing = Ink.FitText(current.TextChanged(box.Text ?? ""));
                PositionEditor();
                Dirty();
            }
        };
        box.AddHandler(InputElement.KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.M && Ctrl(e.KeyModifiers))
            { ToggleSymbols(); e.Handled = true; }
            if (e.Key == Key.Escape)
            {
                if (Opened(symbols)) HideSymbols();
                else EndEdit(false);
                e.Handled = true;
            }
            if (e.Key == Key.Enter && Ctrl(e.KeyModifiers))
            { Finish(); e.Handled = true; }
            if (e.Key == Key.Tab && e.KeyModifiers == 0)
            {
                if (!MathSymbols.Expand(box) && (box.Text?.Length ?? 0) - Math.Abs(box.SelectionEnd - box.SelectionStart) <= box.MaxLength - 4)
                    box.SelectedText = "    ";
                e.Handled = true;
            }
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        Board.Refresh();
        Dispatcher.UIThread.Post(() => { if (editor == box) { box.Focus(); box.CaretIndex = box.Text?.Length ?? 0; } }, DispatcherPriority.Input);
    }
    public void Finish() => EndEdit(true);
    void EndEdit(bool commit)
    {
        if (Board.Editing is not { } current)
            return;
        HideSymbols();
        textLayer.Children.Clear();
        editor = null;
        if (commit)
            Board.Complete(current);
        else
        { Board.Editing = null; Board.Refresh(); }
        Board.Focus();
    }
    public BoardState Draft()
    {
        var state = Board.State();
        if (Board.Editing is not { } note || string.IsNullOrWhiteSpace(note.Text))
            return state;
        return state with { Items = [.. state.Items.Where(i => i.Id != note.Id), note] };
    }
    void Replay(bool redo) { Finish(); Board.Replay(redo); Board.Focus(); }

    static readonly FilePickerFileType FileType = new("OnlyNho Whiteboard") { Patterns = ["*.onlynho-board", "*.mambo-board", "*.json"] };
    static readonly FilePickerFileType Pictures = new("Images") { Patterns = ["*.png", "*.jpg", "*.jpeg", "*.webp", "*.gif"] };
    bool busy;
    async void Open()
    {
        if (busy || Board.Held)
            return;
        busy = true;
        try
        {
            Finish();
            var files = await Owner.StorageProvider.OpenFilePickerAsync(new()
            {
                Title = T("Mở bảng hoặc ảnh", "Open board or image"),
                AllowMultiple = false,
                FileTypeFilter = [FileType, Pictures]
            });
            if (files.FirstOrDefault() is not { } file)
                return;
            await LoadFile(file);
        }
        catch { Notice(T("Tệp không hợp lệ hoặc quá lớn.", "Invalid or oversized file.")); }
        finally { busy = false; Board.Focus(); }
    }
    async Task LoadFile(IStorageFile file)
    {
        bool board = Path.GetExtension(file.Name).ToLowerInvariant() is ".onlynho-board" or ".mambo-board" or ".json";
        int limit = board ? Document.MaxBytes : 8 * 1024 * 1024;
        await using var input = await file.OpenReadAsync();
        if (input.CanSeek && input.Length > limit)
            throw new InvalidDataException();
        using var ms = new MemoryStream();
        await input.CopyToAsync(ms);
        if (ms.Length > limit)
            throw new InvalidDataException();
        if (board)
        {
            var items = await Task.Run(() => Document.Decode(ms.ToArray()));
            Board.Cancel();
            Board.History.Commit(items);
            Board.FileName = Path.GetFileNameWithoutExtension(file.Name);
            Board.Clear();
            Board.Fit();
            Board.Refresh();
        }
        else
            await InsertImage(ms.ToArray());
    }
    async Task InsertImage(byte[] bytes)
    {
        if (bytes.Length > 8 * 1024 * 1024)
            throw new InvalidDataException();
        var item = await Task.Run(() =>
        {
            using var codec = SKCodec.Create(new MemoryStream(bytes)) ?? throw new InvalidDataException();
            var type = codec.EncodedFormat switch
            {
                SKEncodedImageFormat.Jpeg => "jpeg",
                SKEncodedImageFormat.Png => "png",
                SKEncodedImageFormat.Webp => "webp",
                SKEncodedImageFormat.Gif => "gif",
                _ => throw new InvalidDataException()
            };
            var src = "data:image/" + type + ";base64," + Convert.ToBase64String(bytes);
            var img = Ink.Image(src);
            return new Item { Kind = "image", Src = src, Width = img.Width, Height = img.Height };
        });
        var c = Board.View.World(Board.Center);
        var scale = Math.Min(Math.Min(1, 16000 / Math.Max(item.Width, item.Height)),
            .64 * Math.Min(Board.Bounds.Width / item.Width, Board.Bounds.Height / item.Height) / Board.View.Scale);
        var w = item.Width * scale;
        var h = item.Height * scale;
        Board.Add(item with { X = c.X - w * .5, Y = c.Y - h * .5, Width = w, Height = h });
    }
    async void Save(bool png)
    {
        Dismiss(popup);
        if (busy || Board.Held)
            return;
        busy = true;
        try
        {
            Finish();
            var items = Board.Items;
            if (png && items.Length == 0)
            { Notice(T("Bảng chưa có nội dung.", "The board is empty.")); return; }
            var ext = png ? "png" : "onlynho-board";
            var file = await Owner.StorageProvider.SaveFilePickerAsync(new()
            {
                SuggestedFileName = Board.FileName + "." + ext,
                DefaultExtension = ext,
                FileTypeChoices = [png ? FilePickerFileTypes.ImagePng : FileType],
                ShowOverwritePrompt = true
            });
            if (file == null)
                return;
            var bytes = await Task.Run(() => png ? Ink.Export(items) : Document.Encode(items));
            if (file.TryGetLocalPath() is { } local)
                await Storage.WriteAtomic(local, bytes);
            else
            {
                await using var output = await file.OpenWriteAsync();
                if (output.CanSeek)
                    output.SetLength(0);
                await output.WriteAsync(bytes);
            }
            if (!png)
            {
                Board.FileName = Path.GetFileNameWithoutExtension(file.Name);
                Refresh();
                Dirty();
            }
            Notice(T("Đã lưu ", "Saved ") + file.Name);
        }
        catch { Notice(T("Không thể lưu. Kiểm tra đường dẫn và kích thước tệp.", "Could not save. Check path and file size.")); }
        finally { busy = false; Board.Focus(); }
    }
    async void Copy(bool cut)
    {
        if (Board.Selected.Count == 0 || Owner.Clipboard is not { } clipboard)
            return;
        try
        {
            var selection = Board.Selected.Values.ToArray();
            var content = await Task.Run(() => Document.Prefix + Encoding.UTF8.GetString(Document.Encode(selection)));
            await clipboard.SetTextAsync(content);
            if (cut && Board.Selected.Values.SequenceEqual(selection))
                Board.Delete();
        }
        catch { Notice(T("Không thể sao chép.", "Cannot copy selection.")); }
    }
    async void Paste()
    {
        if (Owner.Clipboard is not { } clipboard)
            return;
        try
        {
            string? text = await clipboard.TryGetTextAsync();
            var prefix = text?.StartsWith(Document.LegacyPrefix, StringComparison.Ordinal) == true
                ? Document.LegacyPrefix : Document.Prefix;
            if (text?.StartsWith(prefix, StringComparison.Ordinal) == true)
            {
                Board.Paste(await Task.Run(() => Document.Decode(Encoding.UTF8.GetBytes(text[prefix.Length..]))));
            }
            else if (await clipboard.TryGetBitmapAsync() is { } bitmap)
            {
                using var mem = new MemoryStream();
                bitmap.Save(mem);
                await InsertImage(mem.ToArray());
            }
            else if (await clipboard.TryGetFileAsync() is IStorageFile file && Path.GetExtension(file.Name).ToLowerInvariant() is ".png" or ".jpg" or ".jpeg" or ".gif" or ".webp")
            {
                await LoadFile(file);
            }
            else if (!string.IsNullOrEmpty(text))
            {
                if (text.Length > 4000)
                { Notice(T("Tối đa 4000 ký tự.", "Maximum 4000 characters.")); return; }
                var c = Board.View.World(Board.Center);
                var note = Ink.NewText(text.ReplaceLineEndings("\n"), Board.Tone);
                Board.Add(note with { X = c.X - note.Width / 2, Y = c.Y - note.Height / 2 });
            }
        }
        catch { Notice(T("Không dán được. Ảnh tối đa 8 MiB.", "Cannot paste. Image limit is 8 MiB.")); }
    }
    public bool KeyEvent(Key key, KeyModifiers mods, bool up)
    {
        if (key is Key.LeftShift or Key.RightShift)
        {
            Board.ChangeShift(!up);
            if (up)
                CloseQuick(true);
            return false;
        }
        if (up)
            return false;
        if (key == Key.Escape)
        { tableForm = slots = saving = Board.Palette = false; Board.Cancel(); Board.Clear(); if (Board.MultiSelect) Board.ToggleMultiSelect(); Board.Refresh(); Dismiss(popup); CloseQuick(false); return true; }
        if (Board.Held)
            return false;
        if (key == Key.Enter && nextTool >= 0)
        { CloseQuick(true); return true; }
        if (mods == KeyModifiers.Shift && key is >= Key.D1 and <= Key.D4)
        { Choose((Tool)(key - Key.D1)); return true; }
        if (Ctrl(mods))
            switch (key)
            {
                case Key.OemPlus:
                case Key.Add:
                    if (Board.Mode == Tool.Select)
                        Board.ToggleMultiSelect();
                    else
                        Board.ResizeTool(1);
                    break;
                case Key.OemMinus:
                case Key.Subtract:
                    Board.ResizeTool(-1);
                    break;
                case Key.A:
                    Board.All();
                    break;
                case Key.Z:
                case Key.Y:
                    Replay(key == Key.Y || Shift(mods));
                    break;
                case Key.C:
                case Key.X:
                    Copy(key == Key.X);
                    break;
                case Key.V:
                    Paste();
                    break;
                case Key.S:
                    Save(Shift(mods));
                    break;
                case Key.O:
                    Open();
                    break;
                default:
                    return false;
            }
        else if (key is Key.Delete or Key.Back)
            Board.Delete();
        else
            return false;
        return true;
    }
}
