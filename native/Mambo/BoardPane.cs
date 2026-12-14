using Avalonia.VisualTree;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;
using System.Text;

namespace Mambo;

sealed class BoardPane : Grid
{
    public readonly Board Board = new();
    readonly TextBlock zoom = Label("100%");
    readonly Border tools = PanelBox(new Grid(), H.Left), files = PanelBox(new Grid(), H.Center, V.Bottom),
        zoomBox = PanelBox(new Grid(), H.Right, V.Bottom, 3), popup = PanelBox(new Grid(), H.Center, V.Bottom),
        quick = PanelBox(new Grid(), H.Left, V.Top);
    readonly StackPanel top = Col(), bottom = Col();
    readonly Canvas textLayer = new() { ClipToBounds = true };
    readonly TextBlock hint = Label("", 13, "#9387aa");
    TextBox? editor;
    bool slots, saving, split;
    public string?[] Colors = new string?[6];
    readonly Button undo, redo;
    int nextTool = -1;
    public Action<string> Notice = _ => { };
    public Action Dirty = () => { };
    Window Owner => (Window)TopLevel.GetTopLevel(this)!;
    static readonly string[] icons = ["pen", "eraser", "select", "text", "move", "shapes"];
    static string ToolName(int n) => n switch
    {
        0 => T("Bút vẽ", "Pen"),
        1 => T("Tẩy nét", "Eraser"),
        2 => T("Chọn đối tượng", "Select"),
        3 => T("Chèn ô chữ", "Text"),
        4 => T("Kéo bảng", "Pan"),
        _ => T("Hình", "Shapes")
    };
    public BoardPane()
    {
        ClipToBounds = true;
        undo = Btn("undo", "Ctrl + Z", () => Replay(false));
        redo = Btn("redo", "Ctrl + Y", () => Replay(true));
        Children.Add(Board);
        Children.Add(textLayer);
        hint.HorizontalAlignment = H.Center;
        hint.IsHitTestVisible = false;
        Children.Add(hint);
        top.HorizontalAlignment = bottom.HorizontalAlignment = H.Center;
        top.VerticalAlignment = V.Top;
        top.Margin = new(6, 14, 6, 0);
        bottom.VerticalAlignment = V.Bottom;
        tools.Margin = new(12, 0, 0, 0);
        zoomBox.Margin = new(0, 0, 8, 8);
        files.Margin = new(0, 0, 0, 12);
        popup.IsVisible = quick.IsVisible = false;
        foreach (var c in new Control[] { tools, top, zoomBox, files, bottom, popup, quick })
            Children.Add(c);
        Board.Change = () => Dirty();
        Board.ShowZoom = n => { zoom.Text = n + "%"; PositionEditor(); };
        Board.ControlsChanged = Refresh;
        Board.Edit = i => { if (editor != null) Finish(); else StartEditor(i); };
        Board.Cycle = Cycle;
        Board.AddHandler(PointerPressedEvent, (_, _) => { if (Board.Mode is Tool.Pen or Tool.Line) hint.IsVisible = false; popup.IsVisible = false; CloseQuick(false); }, handledEventsToo: true);
        SizeChanged += (_, _) => { PositionEditor(); ArrangeBars(); };
        Refresh();
    }
    public void LayoutFor(bool embedded)
    {
        split = embedded;
        Refresh(true);
    }
    void ArrangeBars()
    {
        double offset = Bounds.Width < 520 ? 51 : 0;
        files.Margin = new(0, 0, 0, 12 + offset);
        bottom.Margin = new(6, 0, 6, 62 + offset);
        popup.Margin = new(0, 0, 0, 62 + offset);
        tools.Margin = new(split ? 7 : 12, 0, 0, 0);
        if (tools.Child is Viewbox scale)
            scale.MaxHeight = Math.Max(140, Bounds.Height - 145 - offset);
    }
    static Viewbox FitRow(Control child) => new() { Child = child, Stretch = Stretch.Uniform, StretchDirection = Avalonia.Media.StretchDirection.DownOnly };
    void TopRow(Control child) => top.Children.Add(FitRow(PanelBox(child)));
    void BottomRow(Control child) => bottom.Children.Add(FitRow(PanelBox(child)));
    string? barKey;
    public void Refresh() => Refresh(false);
    public void Refresh(bool force)
    {
        var b = Board;
        undo.Opacity = (undo.IsHitTestVisible = b.History.CanUndo) ? 1 : .42;
        redo.Opacity = (redo.IsHitTestVisible = b.History.CanRedo) ? 1 : .42;
        hint.IsVisible = b.Items.Length == 0 && b.Editing == null && b.Mode != Tool.Text;
        hint.Text = T("Vẽ hoặc dán ảnh để bắt đầu.", "Draw or paste an image to begin.");
        zoom.Text = Math.Round(b.View.Scale * 100) + "%";
        var single = b.Editing ?? b.Only;
        string key = $"{English},{split},{b.Mode},{b.Palette},{b.Tone},{b.WidthPx},{b.Square},{b.Eraser},{slots},{saving},{b.Selected.Count},{b.Editing != null},{single?.Id},{single?.Color},{single?.Rows},{single?.Columns},{single?.Size},{single?.FontFamily}";
        if (!force && barKey == key)
            return;
        barKey = key;
        var rail = Stack(true, 2);
        for (int n = 0; n < 6; n++)
        {
            int i = n;
            rail.Children.Add(Btn(icons[i], ToolName(i) + (i < 4 ? $"   Shift + {i + 1}" : ""), () => Choose((Tool)i), i == (int)b.Mode));
        }
        rail.Children.Add(Btn("palette", T("Màu bút", "Pen color"), () =>
        {
            if (!split && b.Mode is Tool.Pen or Tool.Line or Tool.Select)
            { slots = !slots; Refresh(); return; }
            b.Palette = b.Mode is Tool.Eraser or Tool.Pan or Tool.Text || !b.Palette;
            if (b.Mode is Tool.Eraser or Tool.Pan or Tool.Text)
                Choose(Tool.Pen);
            else
            { Refresh(); Dirty(); }
        }, split ? b.Palette : slots));
        tools.Child = FitRow(rail);
        // Buttons are shared between refreshes. Detach them before moving the toolbar.
        if (files.Child is StackPanel old)
            old.Children.Clear();
        var save = Btn("download", T("Định dạng tải xuống", "Save as"), () =>
        {
            if (popup.IsVisible)
            { popup.IsVisible = false; return; }
            popup.Child = Col(Btn("folder", "Ctrl + S", () => Save(false), false, T("Lưu tệp", "Save file")),
                Btn("image", "PNG", () => Save(true), false, T("Xuất PNG nền trong suốt", "Export transparent PNG")));
            popup.IsVisible = true;
        }, true, "▾");
        save.Background = B("#7144de");
        save.Width = 61;
        files.Child = Row(undo, redo, Btn("folder", T("Mở tệp", "Open file") + "   Ctrl + O", Open), save);
        if (zoomBox.Child is StackPanel z)
            z.Children.Clear();
        zoomBox.Child = Row(Btn("minus", T("Thu nhỏ", "Zoom out"), () => b.Zoom(b.Center, .8)), zoom,
            Btn("plus", T("Phóng to", "Zoom in"), () => b.Zoom(b.Center, 1.25)), Btn("fit", T("Vừa khung", "Fit"), b.Fit));
        top.Children.Clear();
        bottom.Children.Clear();
        if (b.Mode == Tool.Line)
        {
            TopRow(Row(Btn("line", ToolName(5), () => Choose(Tool.Pen), true, T("Đường thẳng", "Line")), TableForm(null)));
        }
        if (b.Mode == Tool.Eraser)
        {
            var round = T("Tẩy tròn", "Round");
            var square = T("Tẩy vuông", "Square");
            var value = Label(b.Eraser + " px");
            value.Width = 47;
            TopRow(Row(Choices([round, square], b.Square ? square : round, s => { b.Square = s == square; barKey = null; b.InvalidateVisual(); Dirty(); }, 106),
                Label(T("Kích thước tẩy", "Size")), Range(b.Eraser, 4, 160, 4, 105, n => { b.Eraser = n; barKey = null; value.Text = n + " px"; Dirty(); }), value));
        }
        if (b.Mode is Tool.Select or Tool.Pen or Tool.Line && (!split || b.Palette || b.Editing != null))
        {
            var current = single?.Color ?? b.Tone;
            var group = Col(Palette(current, SetColor, async () =>
            {
                if (await Pick(Owner, current) is { } color)
                    SetColor(color);
            }, () => { slots = !slots; Refresh(); }));
            if (b.Mode != Tool.Select)
            {
                var value = Label(b.WidthPx + " px");
                value.Width = 41;
                group.Children.Add(Row(Label(T("  Nét bút", "  Stroke")), Range(b.WidthPx, 1, 24, 1, 258, n => { b.WidthPx = n; barKey = null; value.Text = n + " px"; Dirty(); }), value));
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
                swatches.Children.Add(Btn("", T("Lưu màu", "Save color"), () => { saving = !saving; Refresh(); }, saving));
                group.Children.Add(swatches);
            }
            TopRow(group);
        }
        if (b.Mode == Tool.Select && (b.Selected.Count > 0 || b.Editing != null))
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
                var size = Field(single.Size.ToString(), 3, 48);
                void ApplySize()
                {
                    if (int.TryParse(size.Text, out int n) && n >= 8 && n <= 128)
                        Format(i => i with { FontSize = n });
                    else
                        size.Text = (b.Editing ?? b.Only)?.Size.ToString();
                }
                size.KeyDown += (_, e) => { if (e.Key == Key.Enter) { ApplySize(); (editor as Control ?? b).Focus(); e.Handled = true; } };
                size.LostFocus += (_, _) => { if (size.IsAttachedToVisualTree() && size.Text != single.Size.ToString()) ApplySize(); };
                context.Children.Add(Choices(Document.Fonts, single.FontFamily ?? "Inter", s => Format(i => i with { FontFamily = s })));
                context.Children.Add(size);
                context.Children.Add(Label("px"));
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
        ArrangeBars();
    }
    Control TableForm(Item? table)
    {
        var rows = Field((table?.Rows ?? 3).ToString(), 2, 40);
        var columns = Field((table?.Columns ?? 4).ToString(), 2, 40);
        void Apply()
        {
            if (!int.TryParse(rows.Text, out int r) || !int.TryParse(columns.Text, out int c) || r is < 1 or > 50 || c is < 1 or > 50)
            {
                Notice(T("Số hàng và cột từ 1 đến 50.", "Rows and columns must be 1–50."));
                return;
            }
            Board.Table(r, c, table != null);
            Board.Focus();
        }
        foreach (var f in new[] { rows, columns })
            f.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Apply(); e.Handled = true; } };
        return Row(Label(T("Hàng", "Rows")), rows, Label(T("Cột", "Cols")), columns,
            Btn("check", table == null ? T("Chèn bảng", "Insert table") : T("Cập nhật bảng", "Update table"), Apply));
    }
    void Choose(Tool tool)
    {
        Finish();
        slots = false;
        popup.IsVisible = false;
        Board.Choose(tool == Tool.Line && Board.Mode == tool ? Tool.Pen : tool);
        Board.Focus();
    }
    void Cycle(P p, int direction)
    {
        if (editor != null)
            return;
        if (nextTool == -1)
            nextTool = Math.Min((int)Board.Mode, 3);
        nextTool = (nextTool + direction + 4) % 4;
        var menu = Col();
        for (int k = 0; k < 4; k++)
        {
            int i = k;
            menu.Children.Add(Btn(icons[i], ToolName(i), () => { nextTool = i; CloseQuick(true); }, i == nextTool, ToolName(i)));
        }
        quick.Child = menu;
        quick.Margin = new(Math.Clamp(p.X + 12, 2, Math.Max(2, Bounds.Width - 165)), Math.Clamp(p.Y - 16, 2, Math.Max(2, Bounds.Height - 166)), 0, 0);
        quick.IsVisible = true;
    }
    public void CloseQuick(bool apply)
    {
        if (apply && nextTool >= 0)
            Choose((Tool)nextTool);
        quick.IsVisible = false;
        nextTool = -1;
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
            Board.Editing = edit(item);
            PositionEditor();
            Refresh();
            Dirty();
        }
        else if (Board.Only?.Kind == "text")
            Board.Replace(i => edit(i));
    }
    void PositionEditor()
    {
        if (editor == null || Board.Editing is not { } i)
            return;
        var v = Board.View;
        editor.FontFamily = i.FontFamily == null || i.FontFamily == "Inter" ? FontFamily.Default : new FontFamily(i.FontFamily);
        editor.FontSize = i.Size;
        editor.Foreground = B(Tones.Hex(i.Color));
        editor.Width = i.Width;
        editor.Height = i.Height;
        var m = Matrix.CreateTranslation(i.X, i.Y) * i.Matrix * Matrix.CreateScale(v.Scale, v.Scale) * Matrix.CreateTranslation(v.X, v.Y);
        editor.RenderTransformOrigin = RelativePoint.TopLeft;
        editor.RenderTransform = new MatrixTransform(m);
    }
    void StartEditor(Item item)
    {
        if (editor != null)
            return;
        Board.Mode = Tool.Select;
        Board.Editing = item;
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
            TextWrapping = TextWrapping.Wrap,
            Background = B("#ee181326"),
            BorderBrush = B(Primary),
            BorderThickness = new(1)
        };
        editor = box;
        textLayer.Children.Add(box);
        PositionEditor();
        box.TextChanging += (_, _) =>
        {
            if (Board.Editing is { } current)
            { Board.Editing = current.TextChanged(box.Text ?? ""); Dirty(); }
        };
        box.AddHandler(InputElement.KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Escape)
            { EndEdit(false); e.Handled = true; }
            if (e.Key == Key.Enter && Ctrl(e.KeyModifiers))
            { Finish(); e.Handled = true; }
            if (e.Key == Key.Tab && e.KeyModifiers == 0)
            {
                if ((box.Text?.Length ?? 0) - Math.Abs(box.SelectionEnd - box.SelectionStart) <= 3996)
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

    static readonly FilePickerFileType FileType = new("MamboOJ Whiteboard") { Patterns = ["*.mambo-board", "*.json"] };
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
        bool board = Path.GetExtension(file.Name).ToLowerInvariant() is ".mambo-board" or ".json";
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
            .64 * Math.Min(Bounds.Width / item.Width, Bounds.Height / item.Height) / Board.View.Scale);
        var w = item.Width * scale;
        var h = item.Height * scale;
        Board.Add(item with { X = c.X - w * .5, Y = c.Y - h * .5, Width = w, Height = h });
    }
    async void Save(bool png)
    {
        popup.IsVisible = false;
        if (busy || Board.Held)
            return;
        busy = true;
        try
        {
            Finish();
            var items = Board.Items;
            if (png && items.Length == 0)
            { Notice(T("Bảng chưa có nội dung.", "The board is empty.")); return; }
            var ext = png ? "png" : "mambo-board";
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
                Board.FileName = Path.GetFileNameWithoutExtension(file.Name);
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
            if (text?.StartsWith(Document.Prefix, StringComparison.Ordinal) == true)
            {
                Board.Paste(await Task.Run(() => Document.Decode(Encoding.UTF8.GetBytes(text[Document.Prefix.Length..]))));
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
                var w = Math.Min(400, .8 * Bounds.Width / Board.View.Scale);
                var h = Math.Min(220, .8 * Bounds.Height / Board.View.Scale);
                Board.Add(new Item { Kind = "text", Color = Board.Tone, X = c.X - w / 2, Y = c.Y - h / 2, Width = w, Height = h, Text = text.ReplaceLineEndings("\n") });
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
        { Board.Cancel(); Board.Clear(); Board.Refresh(); popup.IsVisible = false; CloseQuick(false); return true; }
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
