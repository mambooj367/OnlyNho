namespace OnlyNho;

enum Tool { Pen, Eraser, Select, Text, Pan, Line }
sealed record BoardState(Item[] Items, View View, Tool Tool, string Color, int Width, int Eraser, bool Square, bool Palette, string FileName);

sealed class Board : Surface
{
    public readonly History History = new();
    public Item[] Items => History.Items;
    public Tool Mode = Tool.Pen;
    public int WidthPx = 4, Eraser = 24;
    public bool Square, Palette;
    public string Tone = "expert", FileName = "whiteboard";
    public Action ControlsChanged = () => { };
    public Action<Item> Edit = _ => { };
    public Action<P, int> Cycle = (_, _) => { };
    public Item? Editing;
    public Dictionary<string, Item> Selected = new();

    readonly Dictionary<string, Item> rests = new();
    public Item? Only => Selected.Count == 1 ? Selected.Values.First() : null;
    public BoardState State() => new(Items, Destination, Mode, Tone, WidthPx, Eraser, Square, Palette, FileName);
    public void Restore(BoardState s)
    {
        Document.Validate(s.Items);
        History.Load(s.Items);
        View = s.View.Valid ? s.View : View.Default;
        Mode = Enum.IsDefined(s.Tool) ? s.Tool : Tool.Pen;
        Tone = Tones.Valid(s.Color) ? s.Color : "expert";
        WidthPx = Math.Clamp(s.Width, 1, 24);
        Eraser = Math.Clamp(s.Eraser, 4, 160);
        Square = s.Square;
        Palette = s.Palette;
        FileName = s.FileName;
        Refresh();
    }
    readonly Cursor hiddenCursor = new(StandardCursorType.None), cross = new(StandardCursorType.Cross),
        panCursor = new(StandardCursorType.Hand), textCursor = new(StandardCursorType.Ibeam);
    public void Refresh()
    {
        Cursor = Mode switch
        {
            Tool.Pen or Tool.Eraser => hiddenCursor,
            Tool.Line => cross,
            Tool.Pan => panCursor,
            Tool.Text => textCursor,
            _ => Cursor.Default
        };
        UpdateSelectionCursor();
        InvalidateVisual();
        Change();
        ControlsChanged();
    }
    public bool MultiSelect { get; private set; }
    string? toggleOnClick;
    public void ToggleMultiSelect()
    {
        MultiSelect = !MultiSelect;
        ControlsChanged();
        Focus();
    }
    public void Clear() { Selected.Clear(); rests.Clear(); }
    public void Choose(Tool tool)
    {
        Cancel();
        MultiSelect = false;
        Mode = tool;
        if (tool != Tool.Select)
            Clear();
        Refresh();
    }
    public void ResizeTool(int direction)
    {
        if (Mode == Tool.Eraser)
            Eraser = Math.Clamp(Eraser + 4 * direction, 4, 160);
        else if (Mode is Tool.Pen or Tool.Line)
            WidthPx = Math.Clamp(WidthPx + direction, 1, 24);
        Refresh();
    }
    protected override bool Wheel(P at, double delta, KeyModifiers mods)
    {
        if (Ctrl(mods))
        { ResizeTool(Math.Sign(delta)); return true; }
        if (Shift(mods))
        { Cycle(at, -Math.Sign(delta)); return true; }
        return false;
    }
    View? fitted;
    WeakReference<Item[]>? fittedItems;
    public Board()
    {
        Cursor = hiddenCursor;
        SizeChanged += (_, _) =>
        {
            if (fitted == View && fittedItems != null && fittedItems.TryGetTarget(out var current) && current == Items && !Held && Bounds is { Width: > 0, Height: > 0 })
                Fit();
        };
    }
    public void Fit() => SetView(FitView());
    public View FitView()
    {
        if (Items.Length == 0)
        return View.Default;
        var b = Item.Extent(Items);
        var s = Math.Clamp(Math.Min((Bounds.Width - 48) / Math.Max(1, b.Width), (Bounds.Height - 144) / Math.Max(1, b.Height)), .12, 1);
        var d = Center - b.Center * s;
        var goal = new View(d.X, d.Y, s);
        fitted = goal;
        fittedItems = new(Items);
        return goal;
    }
    public void Replay(bool redo)
    {
        Cancel();
        Clear();
        History.Replay(redo);
        Refresh();
    }
    public void All()
    {
        Cancel();
        Clear();
        Mode = Tool.Select;
        foreach (var i in Items)
            Selected[i.Id] = i;
        Refresh();
    }
    public void Add(params Item[] entries)
    {
        if (entries.Length == 0)
            return;
        History.Commit([.. Items, .. entries]);
        Clear();
        Mode = Tool.Select;
        foreach (var i in entries)
            Selected[i.Id] = i;
        Refresh();
    }
    public void Paste(Item[] entries)
    {
        if (entries.Length == 0)
            return;
        var center = Item.Extent(entries).Center;
        var anchor = Selected.Count == 0 ? center : Item.Extent(Selected.Values).Center;
        var p = View.Screen(anchor) + new P(24, 24);
        var d = View.World(Area.Contains(p) ? p : Center) - center;
        Add(entries.Select(i => i.Move(d) with { Id = Guid.NewGuid().ToString("N") }).ToArray());
    }
    public void Table(int rows, int columns, bool update)
    {
        if (rows is < 1 or > 50 || columns is < 1 or > 50)
            return;
        if (update && Only?.Kind == "table")
        { Replace(i => i with { Rows = rows, Columns = columns }); return; }
        var c = View.World(Center);
        double w = Math.Min(44 * columns, Bounds.Width * .76 / View.Scale), h = Math.Min(32 * rows, Bounds.Height * .76 / View.Scale);
        Add(new Item { Kind = "table", Rows = rows, Columns = columns, LineWidth = Math.Min(WidthPx, 4), Color = Tone, X = c.X - w / 2, Y = c.Y - h / 2, Width = w, Height = h });
    }
    public void Complete(Item edited)
    {
        bool exists = Items.Any(i => i.Id == edited.Id);
        Editing = null;
        Clear();
        Mode = Tool.Select;
        if (exists)
            Selected[edited.Id] = edited;
        if (string.IsNullOrWhiteSpace(edited.Text))
        { if (exists) Delete(); else Refresh(); }
        else if (exists)
            Replace(_ => edited);
        else
            Add(edited);
    }
    public void Replace(Func<Item, Item?> action)
    {
        if (Selected.Count == 0)
            return;
        var next = new List<Item>();
        var chosen = new Dictionary<string, Item>();
        foreach (var item in Items)
        {
            if (!Selected.TryGetValue(item.Id, out var selected))
            { next.Add(item); continue; }
            if (rests.TryGetValue(item.Id, out var rest))
                next.Add(rest);
            if (action(selected) is { } update)
            { next.Add(update); chosen[update.Id] = update; }
        }
        History.Commit(next.ToArray());
        rests.Clear();
        Selected = chosen;
        Refresh();
    }
    public void Delete() => Replace(_ => null);
    static Matrix ScaleAt(double x, double y, P p) => new(x, 0, 0, y, (1 - x) * p.X, (1 - y) * p.Y);
    public void Flip(bool horizontal)
    {
        var center = Item.Extent(Selected.Values).Center;
        var m = ScaleAt(horizontal ? -1 : 1, horizontal ? 1 : -1, center);
        Replace(i => i.Apply(m));
    }
    public void Colorize(string tone)
    {
        Tone = tone;
        if (Selected.Count > 0)
            Replace(i => i.Kind == "image" ? i : i with { Color = tone, TextColors = null });
        else
            Refresh();
    }

    enum Drag { None, Ink, Pan, Erase, Box, Move, Rotate, Scale }
    Drag drag;
    P start, last;
    Rect selection;
    P? cursor;
    readonly Cursor resizeCursor = new(StandardCursorType.BottomRightCorner);
    static Rect PaintedBounds(Item item) => item.Kind == "table"
        ? item.Box.Inflate(item.LineWidth / 2).TransformToAABB(item.Matrix)
        : item.Bounds;
    // A single rotated image keeps its handles in the image's coordinate frame.
    // Group selections and skewed items still use the enclosing screen rectangle.
    static Rect SelectionFrame(View view, Dictionary<string, Item> items, out double angle)
    {
        angle = 0;
        if (items.Count == 1 && items.Values.First() is { Kind: "image", Transform: not null } image)
        {
            var m = image.Matrix;
            if (m.M11*m.M22 > m.M12*m.M21 && Math.Abs(m.M11*m.M21 + m.M12*m.M22) < 1e-7)
            {
                angle = Math.Atan2(m.M12, m.M11);
                var center = image.Box.Center * m;
                var extent = new P(image.Width * Len(new(m.M11, m.M12)), image.Height * Len(new(m.M21, m.M22))) / 2;
                return SelectionFrame(view, new Rect(center - extent, center + extent));
            }
        }
        return SelectionFrame(view, items.Values.Select(PaintedBounds).DefaultIfEmpty().Aggregate((a, b) => a.Union(b)));
    }
    static P LocalPointer(P at, Rect frame, double angle) =>
        angle == 0 ? at : at * Matrix.CreateRotation(-angle, frame.Center);

    // Advance by elapsed time, even if the pointer pauses between samples.
    internal float DashPhase { get; private set; }
    int dashRevision;
    void MarchDashes()
    {
        if (Reduced || TopLevel.GetTopLevel(this) is not { } root) return;
        int token = ++dashRevision;
        TimeSpan? lastFrame = null;
        void Frame(TimeSpan now)
        {
            if (token != dashRevision || Reduced || !IsEffectivelyVisible) return;
            if (lastFrame is { } then)
            {
                DashPhase = (DashPhase + (float)(now - then).TotalSeconds * 24) % 10;
                InvalidateVisual();
            }
            lastFrame = now;
            root.RequestAnimationFrame(Frame);
        }
        root.RequestAnimationFrame(Frame);
    }
    // Apply padding after projection so the gap stays fixed in screen units.
    static Rect SelectionFrame(View view, Rect bounds) => view.Screen(bounds).Inflate(6);
    static bool OnResizeHandle(P at, Rect screenBounds) => Len(at - screenBounds.BottomRight) < 10;

    static P RotationHandle(Rect frame) => new(frame.Center.X, frame.Y - 22);
    static bool OnRotationHandle(P at, Rect frame) => Len(at - RotationHandle(frame)) < 10;
    static readonly Lazy<Cursor> RotateCursor = new(() =>
    {
        using var bitmap = new SKBitmap(32, 32);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Transparent);
        using var arrow = new SKPath();
        arrow.AddArc(new SKRect(6, 6, 26, 26), 42, 300);
        arrow.MoveTo(19, 11);
        arrow.LineTo(26, 14);
        arrow.LineTo(28, 6);
        using var pen = Ink.Pen(SKColors.Black, 5);
        canvas.DrawPath(arrow, pen);
        pen.Color = SKColors.White;
        pen.StrokeWidth = 2.5f;
        canvas.DrawPath(arrow, pen);
        using var png = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        using var stream = png.AsStream();
        using var image = new Avalonia.Media.Imaging.Bitmap(stream);
        return new Cursor(image, new PixelPoint(16, 16));
    });

    void UpdateSelectionCursor()
    {
        if (Mode != Tool.Select)
            return;
        if (drag == Drag.None && Editing == null && Selected.Count > 0 && cursor is P at)
        {
            var frame = SelectionFrame(View, Selected, out var angle);
            at = LocalPointer(at, frame, angle);
            if (OnRotationHandle(at, frame))
            { Cursor = RotateCursor.Value; return; }
            if (OnResizeHandle(at, frame))
            { Cursor = resizeCursor; return; }
        }
        Cursor = drag switch
        {
            Drag.Rotate => RotateCursor.Value,
            Drag.Scale => resizeCursor,
            _ => Cursor.Default
        };
    }

    bool straight;
    readonly List<P> points = [];
    readonly List<SKPath> segments = [];
    EraserStroke? erase;
    BoardPatch? patch;
    P previousRaw;
    public bool Smooth = true;
    Dictionary<string, Item>? transformed;
    const int Chunk = 96;
    void Select(Item item, P? at, Rect area)
    {
        var (chosen, rest) = Components.Select(item, at, area);
        if (chosen != null)
            Selected[item.Id] = chosen;
        if (rest != null)
            rests[item.Id] = rest;
    }
    bool OtherPart(Item hit) => rests.ContainsKey(hit.Id) && !Ink.Hit(Selected[hit.Id], start, 5 / View.Scale);
    protected override bool Panning => drag == Drag.Pan;
    protected override bool NeedsSamples => drag is Drag.Ink or Drag.Erase;
    protected override void Start(P at, bool middle, KeyModifiers mods, int clicks)
    {
        if (Editing is { } edit)
        { Edit(edit); return; }
        start = last = View.World(at);
        cursor = at;
        if (middle || Mode == Tool.Pan)
        { drag = Drag.Pan; return; }
        if (Mode is Tool.Line or Tool.Pen)
        {
            drag = Drag.Ink;
            straight = Mode == Tool.Line;
            previousRaw = start;
            points.Add(start);
        }
        else if (Mode == Tool.Eraser)
        {
            drag = Drag.Erase;
            erase = new EraserStroke(Items);
            Erase(start, start, Shift(mods));
        }
        else if (Mode == Tool.Text)
        {
            var note = Ink.NewText("", Tone);
            var edge = View.World(Area.BottomRight);
            Mode = Tool.Select;
            Clear();
            Edit(note with { X = Math.Min(start.X, edge.X - note.Width), Y = Math.Min(start.Y, edge.Y - note.Height) });
        }
        else
        {
            selection = Item.Extent(Selected.Values);
            var r = SelectionFrame(View, Selected, out var angle);
            at = LocalPointer(at, r, angle);
            if (Selected.Count > 0 && OnRotationHandle(at, r))
                drag = Drag.Rotate;
            else if (Ctrl(mods) || MultiSelect)
            {
                var hit = Items.LastOrDefault(i => Ink.Hit(i, start, 5 / View.Scale));
                if (hit == null)
                    drag = Drag.Box;
                else
                {
                    if (!Selected.ContainsKey(hit.Id))
                        Select(hit, start, default);
                    else if (OtherPart(hit))
                    {
                        Selected[hit.Id] = hit;
                        rests.Remove(hit.Id);
                    }
                    else
                        toggleOnClick = hit.Id;
                    selection = Item.Extent(Selected.Values);
                    drag = Drag.Move;
                }
            }
            else if (Selected.Count > 0 && OnResizeHandle(at, r))
                drag = Drag.Scale;
            else
            {
                var hit = Items.LastOrDefault(i => Ink.Hit(i, start, 5 / View.Scale));
                if (hit?.Kind == "text" && clicks >= 2)
                { Clear(); Selected[hit.Id] = hit; Edit(hit); return; }
                if (Selected.Count == 0 || !r.Contains(at) || (hit != null && OtherPart(hit)))
                {
                    Clear();
                    if (hit != null)
                        Select(hit, start, default);
                }
                selection = Item.Extent(Selected.Values);
                drag = Selected.Count == 0 ? Drag.Box : Drag.Move;
            }
            if (drag is Drag.Rotate or Drag.Scale) MarchDashes();
            UpdateSelectionCursor();
            ControlsChanged();
        }
        InvalidateVisual();
    }
    void Erase(P a, P b, bool whole) => erase!.Sweep(a, b, Eraser / View.Scale, Square, whole);

    void Sample(P p)
    {
        // Smooth only the interior sample once both neighbours exist. Keep the
        // raw tip, sharp fast corners and the first and last positions intact.
        if (Smooth && points.Count >= 2)
        {
            var offset = (previousRaw + p) * .5 - last;
            double distance = Len(offset) * View.Scale;
            double weight = .48 / (1 + distance * distance / 9);
            points[^1] = last + offset * weight;
        }
        previousRaw = last;
        points.Add(p);
    }
    protected override void Hover(P? at)
    {
        cursor = at;
        UpdateSelectionCursor();
        if (Mode is Tool.Pen or Tool.Eraser)
            InvalidateVisual();
    }
    protected override void Move(P at, KeyModifiers mods)
    {
        var p = View.World(at);
        if (drag == Drag.None)
            return;
        if (drag == Drag.Pan)
        { PanTo(View.Shift(at - View.Screen(start))); return; }
        switch (drag)
        {
            case Drag.Ink:
                straight = Mode == Tool.Line || Shift(mods);
                if (p != last)
                    Sample(p);
                break;
            case Drag.Erase:
                if (p != last)
                    Erase(last, p, Shift(mods));
                break;
            case Drag.Move:
                if (toggleOnClick != null && Len(p - start) * View.Scale < 3)
                    break;
                toggleOnClick = null;
                goto case Drag.Rotate;
            case Drag.Rotate:
            case Drag.Scale:
                if (p != start || transformed != null)
                    transformed = TransformItems(p, Shift(mods));
                break;
        }
        last = p;
        InvalidateVisual();
    }
    Dictionary<string, Item> TransformItems(P at, bool uniform)
    {
        var d = at - start;
        var c = selection.Center;
        var angle = Math.Atan2(at.Y - c.Y, at.X - c.X) - Math.Atan2(start.Y - c.Y, start.X - c.X);
        double w = Math.Max(.01, selection.Width), h = Math.Max(.01, selection.Height);
        double factor = 1 + (d.X * w + d.Y * h) / (w * w + h * h);
        var m = drag == Drag.Rotate ? Matrix.CreateRotation(angle, c) :
            ScaleAt(Math.Clamp(uniform ? factor : 1 + d.X / w, .05, 20), Math.Clamp(uniform ? factor : 1 + d.Y / h, .05, 20), selection.TopLeft);
        Item ChangeItem(Item i)
        {
            if (drag == Drag.Move)
                return i.Move(d);
            if (drag == Drag.Scale && Selected.Count == 1 && i.Kind == "text")
            {
                int size = (int)Math.Clamp(Math.Round(i.Size * factor), 8, 128);
                if (size == i.Size)
                    return i;
                var resized = Ink.FitText(i with { FontSize = size });
                return resized.Move(selection.TopLeft - resized.Bounds.TopLeft);
            }
            if (drag == Drag.Scale && Selected.Count == 1 && i.Kind == "image" && i.Transform != null &&
                i.Matrix.TryInvert(out var inverse))
            {
                SelectionFrame(View, Selected, out var tilt);
                if (tilt != 0)
                {
                    var local = at * inverse - start * inverse;
                    double ratio = 1 + (local.X*i.Width + local.Y*i.Height) / (i.Width*i.Width + i.Height*i.Height);
                    return i with { Width = Math.Clamp(uniform ? i.Width*ratio : i.Width+local.X, 1, 16000),
                        Height = Math.Clamp(uniform ? i.Height*ratio : i.Height+local.Y, 1, 16000) };
                }
            }
            if (drag == Drag.Scale && Selected.Count == 1 && i.Kind != "ink" && i.Transform == null)
            {
                double scale = Math.Clamp(factor, 16 / Math.Min(i.Width, i.Height), Math.Max(16 / Math.Min(i.Width, i.Height), 16000 / Math.Max(i.Width, i.Height)));
                return i with { Width = Math.Clamp(uniform ? i.Width * scale : i.Width + d.X, 1, 16000), Height = Math.Clamp(uniform ? i.Height * scale : i.Height + d.Y, 1, 16000) };
            }
            return i.Apply(m);
        }
        return Selected.Values.ToDictionary(i => i.Id, ChangeItem);
    }
    public void ChangeShift(bool on)
    {
        if (drag is Drag.Scale or Drag.Ink)
            Move(View.Screen(last), on ? KeyModifiers.Shift : 0);
    }
    protected override void Stop(P at, KeyModifiers mods, bool cancel)
    {
        if (!cancel)
            Move(at, mods);
        dashRevision++;
        var kind = drag;
        drag = Drag.None;
        if (!cancel)
            switch (kind)
            {
                case Drag.Ink:
                    History.Commit([.. Items, new Item { Kind = "ink", Width = WidthPx, Color = Tone, Points = straight && start != last ? [start, last] : points.ToArray() }]);
                    break;
                case Drag.Erase:
                    if (erase is { Changed: true })
                    {
                        var next = erase.Commit();
                        patch = erase.Trail == null ? erase.Removal : new BoardPatch(erase.BaseItems, next, erase.Damage);
                        History.Commit(next);
                    }
                    break;
                case Drag.Box:
                    var area = Box(start, last);
                    if (Len(last - start) * View.Scale >= 3)
                        foreach (var i in Items)
                            if (area.Intersects(i.Bounds) && !Selected.ContainsKey(i.Id))
                                Select(i, null, area);
                    break;
                case Drag.Move:
                case Drag.Rotate:
                case Drag.Scale:
                    if (toggleOnClick != null)
                    {
                        Selected.Remove(toggleOnClick);
                        rests.Remove(toggleOnClick);
                    }
                    else if (transformed != null)
                        Replace(i => transformed[i.Id]);
                    break;
            }
        toggleOnClick = null;
        points.Clear();
        segments.Clear();
        erase = null;
        transformed = null;
        Hover(cancel ? null : at);
        if (kind != Drag.None)
        { ControlsChanged(); Change(); }
        InvalidateVisual();
    }
    Item[] Visible()
    {
        if (erase != null)
            return erase.BaseItems;
        if (transformed == null && Editing == null)
            return Items;
        var list = new List<Item>();
        foreach (var i in Items)
        {
            if (i.Id == Editing?.Id)
                continue;
            if (transformed != null && transformed.TryGetValue(i.Id, out var next))
            {
                if (rests.TryGetValue(i.Id, out var rest))
                    list.Add(rest);
                list.Add(next);
            }
            else
                list.Add(i);
        }
        return list.ToArray();
    }
    readonly BoardLayer layer = new();
    internal override Action<SKCanvas> Snapshot() => Snapshot(true);
    internal Action<SKCanvas> Snapshot(bool showCursor)
    {
        var view = View;
        var size = Bounds.Size;
        var list = Visible();
        bool panning = Panning || PanAnimating;
        bool stable = !Zooming && (list == Items || erase != null);
        var preview = erase?.Trail;
        if (patch?.After != Items)
            patch = null;
        var update = erase?.Removal ?? patch;
        var select = Mode == Tool.Select && Selected.Count > 0 && Editing == null;
        double tilt = 0;
        var sel = select ? SelectionFrame(view, transformed ?? Selected, out tilt) : default;
        float phase = DashPhase;
        var individual = select && Selected.Count is > 1 and <= 256
            ? (transformed ?? Selected).Values.Select(i => SelectionFrame(view, PaintedBounds(i))).ToArray() : [];
        var box = drag == Drag.Box ? view.Screen(Box(start, last)) : default;
        var tip = showCursor && Mode == Tool.Pen ? cursor : null;
        var eraser = showCursor && Mode == Tool.Eraser ? cursor : null;
        var square = Square;
        double radius = Eraser * .5;
        var width = WidthPx;
        var color = Tone;
        // A segment ends at the midpoint shared with the next curve.
        // Only the moving tip needs rebuilding, even on a multi-minute drag.
        SKPath[] live = [];
        if (drag == Drag.Ink)
        {
            if (straight)
                live = [Ink.Curve([start, last], 0, 1)];
            else
            {
                int first = segments.Count * Chunk;
                while (first + Chunk + 1 < points.Count - 1)
                {
                    segments.Add(Ink.Curve(points, first, first + Chunk + 1));
                    first += Chunk;
                }
                live = [.. segments, Ink.Curve(points, first, points.Count - 1)];
            }
        }
        return c =>
        {
            layer.Paint(c, size, view, list, stable, panning, update);
            layer.Preview(c, size, view, list, preview);
            using var pen = Ink.Pen(SKColors.White, 1);
            c.Save();
            c.Translate((float)view.X, (float)view.Y);
            c.Scale((float)view.Scale);
            if (live.Length > 0)
            {
                pen.Style = SKPaintStyle.Stroke;
                pen.StrokeWidth = width;
                pen.Color = Tones.Get(color);
                foreach (var path in live)
                    c.DrawPath(path, pen);
            }
            c.Restore();
            pen.Color = SKColor.Parse(Primary);
            pen.StrokeWidth = 1.5f;
            pen.Style = SKPaintStyle.Stroke;
            if (select)
            {
                c.Save();
                if (tilt != 0) c.RotateRadians((float)tilt, (float)sel.Center.X, (float)sel.Center.Y);
                using var dash = SKPathEffect.CreateDash([6f, 4f], phase);
                pen.PathEffect = dash;
                pen.Color = pen.Color.WithAlpha(128);
                foreach (var outline in individual)
                    c.DrawRect(outline.Sk(), pen);
                pen.Color = pen.Color.WithAlpha(255);
                // Independent sides avoid shifting the other three dash patterns
                // when one side changes length during a resize.
                c.DrawLine(sel.TopLeft.Sk(), sel.TopRight.Sk(), pen);
                c.DrawLine(sel.TopRight.Sk(), sel.BottomRight.Sk(), pen);
                c.DrawLine(sel.BottomRight.Sk(), sel.BottomLeft.Sk(), pen);
                c.DrawLine(sel.BottomLeft.Sk(), sel.TopLeft.Sk(), pen);
                pen.PathEffect = null;
                var top = RotationHandle(sel);
                c.DrawLine(new P(sel.Center.X, sel.Y).Sk(), top.Sk(), pen);
                using var fill = new SKPaint { Color = SKColor.Parse(PanelColor), IsAntialias = true };
                foreach (var p in new[] { sel.BottomRight, top })
                { c.DrawCircle(p.Sk(), 6, fill); c.DrawCircle(p.Sk(), 6, pen); }
                c.Restore();
            }
            if (box.Width + box.Height > 0)
            {
                c.DrawRect(box.Sk(), pen);
                pen.Style = SKPaintStyle.Fill;
                pen.Color = pen.Color.WithAlpha(20);
                c.DrawRect(box.Sk(), pen);
            }
            if (tip is { } point)
            {
                // Keep the outside edge aligned with the round stroke cap.
                float r = (float)(width * view.Scale / 2);
                var tipColor = Tones.Get(color);
                pen.Color = tipColor;
                if (r <= 1)
                {
                    pen.Style = SKPaintStyle.Fill;
                    c.DrawCircle(point.Sk(), r, pen);
                }
                else
                {
                    pen.Style = SKPaintStyle.Stroke;
                    pen.StrokeWidth = 1;
                    c.DrawCircle(point.Sk(), r - .5f, pen);
                    if (r > 2)
                    {
                        // Preserve contrast for dark custom inks on the board.
                        bool dark = tipColor.Red * 299 + tipColor.Green * 587 + tipColor.Blue * 114 < 110000;
                        pen.Color = (dark ? SKColors.White : SKColors.Black).WithAlpha(190);
                        pen.StrokeWidth = Math.Min(1, r - 2);
                        c.DrawCircle(point.Sk(), r - 1 - pen.StrokeWidth / 2, pen);
                    }
                }
            }
            if (eraser is { } a)
            {
                pen.Style = SKPaintStyle.Stroke;
                void Outline(SKColor color, float thickness)
                {
                    pen.Color = color;
                    pen.StrokeWidth = thickness;
                    if (square)
                        c.DrawRect(new Rect(a.X - radius, a.Y - radius, 2 * radius, 2 * radius).Sk(), pen);
                    else
                        c.DrawCircle(a.Sk(), (float)radius, pen);
                }
                Outline(SKColors.Black.WithAlpha(155), 3);
                Outline(SKColors.White, 1.4f);
            }
        };
    }
}
