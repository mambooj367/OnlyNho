namespace Mambo;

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
    public BoardState State() => new(Items, View, Mode, Tone, WidthPx, Eraser, Square, Palette, FileName);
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
    public void Refresh()
    {
        Cursor = Mode switch
        {
            Tool.Eraser => new Cursor(StandardCursorType.None),
            Tool.Pen or Tool.Line => new Cursor(StandardCursorType.Cross),
            Tool.Pan => new Cursor(StandardCursorType.Hand),
            Tool.Text => new Cursor(StandardCursorType.Ibeam),
            _ => Cursor.Default
        };
        UpdateSelectionCursor();
        InvalidateVisual();
        Change();
        ControlsChanged();
    }
    public void Clear() { Selected.Clear(); rests.Clear(); }
    public void Choose(Tool tool)
    {
        Cancel();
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
    public void Fit()
    {
        if (Items.Length == 0)
        { SetView(View.Default); return; }
        var b = Item.Extent(Items);
        var s = Math.Clamp(Math.Min((Bounds.Width - 48) / Math.Max(1, b.Width), (Bounds.Height - 48) / Math.Max(1, b.Height)), .12, 1);
        var d = Center - b.Center * s;
        SetView(new(d.X, d.Y, s));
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
    static bool OnResizeHandle(P at, Rect screenBounds) => Len(at - screenBounds.BottomRight) < 10;

    void UpdateSelectionCursor()
    {
        if (Mode != Tool.Select)
            return;
        bool resize = drag == Drag.Scale ||
            (drag == Drag.None && Editing == null && Selected.Count > 0 && cursor is P at &&
             OnResizeHandle(at, View.Screen(Item.Extent(Selected.Values))));
        Cursor = resize ? resizeCursor : Cursor.Default;
    }

    bool straight;
    readonly List<P> points = [];
    readonly List<SKPath> segments = [];
    readonly HashSet<string> removed = [];
    readonly Dictionary<string, List<Cut>> cuts = [];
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
            points.Add(start);
        }
        else if (Mode == Tool.Eraser)
        {
            drag = Drag.Erase;
            Erase(start, start, Shift(mods));
        }
        else if (Mode == Tool.Text)
        {
            double w = Math.Min(220, Bounds.Width * .90 / View.Scale), h = Math.Min(90, Bounds.Height * .90 / View.Scale);
            var edge = View.World(Area.BottomRight);
            Mode = Tool.Select;
            Clear();
            Edit(new Item { Kind = "text", Color = Tone, Text = "", X = Math.Min(start.X, edge.X - w), Y = Math.Min(start.Y, edge.Y - h), Width = w, Height = h });
        }
        else
        {
            selection = Item.Extent(Selected.Values);
            var r = View.Screen(selection);
            if (Selected.Count > 0 && OnResizeHandle(at, r))
                drag = Drag.Scale;
            else if (Selected.Count > 0 && Len(at - new P(r.Center.X, r.Y - 22)) < 10)
                drag = Drag.Rotate;
            else
            {
                var hit = Items.LastOrDefault(i => Ink.Hit(i, start, 5 / View.Scale));
                if (hit?.Kind == "text" && clicks >= 2)
                { Clear(); Selected[hit.Id] = hit; Edit(hit); return; }
                if (Selected.Count == 0 || !r.Contains(at) ||
                  (hit != null && rests.ContainsKey(hit.Id) && !Ink.Hit(Selected[hit.Id], start, 5 / View.Scale)))
                {
                    Clear();
                    if (hit != null)
                        Select(hit, start, default);
                }
                selection = Item.Extent(Selected.Values);
                drag = Selected.Count == 0 ? Drag.Box : Drag.Move;
            }
            UpdateSelectionCursor();
            ControlsChanged();
        }
        InvalidateVisual();
    }
    void Erase(P a, P b, bool whole)
    {
        double size = Eraser / View.Scale;
        var sweep = Box(a, b).Inflate(size / 2);
        foreach (var item in Items)
        {
            if (item.Kind != "ink" || removed.Contains(item.Id) || !item.Bounds.Intersects(sweep) || !item.Matrix.TryInvert(out var inv))
                continue;
            var cut = new Cut(a, b, size, Square ? "square" : "round", item.Transform == null ? null : Item.ArrayOf(inv));
            using var path = Ink.Sweep(cut);
            if (!Ink.Touches(item, path))
                continue;
            if (whole)
            { removed.Add(item.Id); continue; }
            if (!cuts.TryGetValue(item.Id, out var list))
                cuts[item.Id] = list = [];
            list.Add(cut);
        }
    }
    protected override void Hover(P? at)
    {
        cursor = at;
        UpdateSelectionCursor();
        if (Mode == Tool.Eraser)
            InvalidateVisual();
    }
    protected override void Move(P at, KeyModifiers mods)
    {
        var p = View.World(at);
        if (drag == Drag.None)
            return;
        if (drag == Drag.Pan)
        { View = View.Shift(at - View.Screen(start)); ChangedView(); return; }
        switch (drag)
        {
            case Drag.Ink:
                straight = Mode == Tool.Line || Shift(mods);
                if (p != last)
                    points.Add(p);
                break;
            case Drag.Erase:
                if (p != last)
                    Erase(last, p, Shift(mods));
                break;
            case Drag.Move:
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
        var kind = drag;
        drag = Drag.None;
        if (!cancel)
            switch (kind)
            {
                case Drag.Ink:
                    History.Commit([.. Items, new Item { Kind = "ink", Width = WidthPx, Color = Tone, Points = straight && start != last ? [start, last] : points.ToArray() }]);
                    break;
                case Drag.Erase:
                    if (cuts.Count + removed.Count > 0)
                    {
                        var next = new List<Item>();
                        foreach (var i in Items)
                        {
                            if (removed.Contains(i.Id))
                                continue;
                            if (cuts.TryGetValue(i.Id, out var list))
                            {
                                var result = i with { Cuts = [.. i.Cuts ?? [], .. list] };
                                if (!Ink.Mask(result).Region.IsEmpty)
                                    next.Add(result);
                            }
                            else
                                next.Add(i);
                        }
                        History.Commit(next.ToArray());
                    }
                    break;
                case Drag.Box:
                    var area = Box(start, last);
                    if (Len(last - start) * View.Scale >= 3)
                    foreach (var i in Items)
                    if (area.Intersects(i.Bounds))
                        Select(i, null, area);
                    break;
                case Drag.Move:
                case Drag.Rotate:
                case Drag.Scale:
                    if (transformed != null)
                        Replace(i => transformed[i.Id]);
                    break;
            }
        points.Clear();
        segments.Clear();
        cuts.Clear();
        removed.Clear();
        transformed = null;
        Hover(cancel ? null : at);
        if (kind != Drag.None)
        { ControlsChanged(); Change(); }
        InvalidateVisual();
    }
    Item[] Visible()
    {
        if (transformed == null && cuts.Count == 0 && removed.Count == 0 && Editing == null)
            return Items;
        var list = new List<Item>();
        foreach (var i in Items)
        {
            if (i.Id == Editing?.Id || removed.Contains(i.Id))
                continue;
            if (transformed != null && transformed.TryGetValue(i.Id, out var next))
            {
                if (rests.TryGetValue(i.Id, out var rest))
                    list.Add(rest);
                list.Add(next);
            }
            else if (cuts.TryGetValue(i.Id, out var added))
                list.Add(i with { Cuts = [.. i.Cuts ?? [], .. added] });
            else
                list.Add(i);
        }
        return list.ToArray();
    }
    readonly BoardLayer layer = new();
    internal override Action<SKCanvas> Snapshot()
    {
        var view = View;
        var size = Bounds.Size;
        var list = Visible();
        bool panning = drag == Drag.Pan;
        bool stable = !Zooming && list == Items;
        var select = Mode == Tool.Select && Selected.Count > 0 && Editing == null;
        var sel = select ? view.Screen(Item.Extent((transformed ?? Selected).Values)) : default;
        var box = drag == Drag.Box ? view.Screen(Box(start, last)) : default;
        var eraser = Mode == Tool.Eraser ? cursor : null;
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
            layer.Paint(c, size, view, list, stable, panning);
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
                c.DrawRect(sel.Sk(), pen);
                var top = new P(sel.Center.X, sel.Y - 22);
                c.DrawLine(new P(sel.Center.X, sel.Y).Sk(), top.Sk(), pen);
                using var fill = new SKPaint { Color = SKColor.Parse(PanelColor), IsAntialias = true };
                foreach (var p in new[] { sel.BottomRight, top })
                { c.DrawCircle(p.Sk(), 6, fill); c.DrawCircle(p.Sk(), 6, pen); }
            }
            if (box.Width + box.Height > 0)
            {
                c.DrawRect(box.Sk(), pen);
                pen.Style = SKPaintStyle.Fill;
                pen.Color = pen.Color.WithAlpha(20);
                c.DrawRect(box.Sk(), pen);
            }
            if (eraser is { } a)
            {
                pen.Style = SKPaintStyle.Stroke;
                pen.Color = SKColors.White;
                if (square)
                    c.DrawRect(new Rect(a.X - radius, a.Y - radius, 2 * radius, 2 * radius).Sk(), pen);
                else
                    c.DrawCircle(a.Sk(), (float)radius, pen);
            }
        };
    }
}
