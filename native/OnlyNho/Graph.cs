namespace OnlyNho;

sealed class Graph : Surface
{
    public GraphModel Model = new();
    public GraphMode Mode;
    public string? From;
    readonly HashSet<string> vertices = [];
    // Equal records can represent separate parallel edges.
    readonly HashSet<Edge> edges = new(ReferenceEqualityComparer.Instance);
    public int VertexCount => vertices.Count;
    public int EdgeCount => edges.Count;
    public int Count => VertexCount + EdgeCount;
    public string? Vertex => Count == 1 ? vertices.FirstOrDefault() : null;
    public Edge? Edge => Count == 1 ? edges.FirstOrDefault() : null;
    public bool AllLocked => vertices.All(id => Model.Nodes[id].Locked);
    public IEnumerable<string?> SelectedTones => vertices.Select(id => Model.Nodes[id].Tone).Concat(edges.Select(e => e.Tone));
    public View SavedView => Destination;
    readonly Tween treeMotion = new();
    Dictionary<string, P>? starts;
    double progress;
    public P DisplayPosition(string id)
    {
        var goal = Model.Nodes[id].Position;
        return starts != null && starts.TryGetValue(id, out var old) ? old + (goal - old) * progress : goal;
    }
    public bool ArrangeTree(string root, double reserved)
    {
        var before = Model.Nodes.Keys.ToDictionary(id => id, DisplayPosition);
        if (!Model.Arrange(root)) return false;
        // Save the final layout immediately. Only rendering and hit tests interpolate.
        starts = before;
        treeMotion.Start(this, 300, t =>
        {
            progress = t;
            if (t == 1) starts = null;
            InvalidateVisual();
        });
        AnimateView(TreeFit(reserved));
        return true;
    }
    public View TreeFit(double reserved)
    {
        var fit = FitView();
        if (reserved > 0 && Bounds.Width - reserved > 180)
        {
            double available = (Bounds.Width - reserved) / Scale;
            double scale = Math.Min(fit.Scale, available / Model.Width);
            fit = new View(380 - reserved / (2 * Scale) - Model.Width * scale / 2,
                240 - Model.Height * scale / 2, scale);
        }
        return fit;
    }
    public void FinishLayout()
    {
        treeMotion.Cancel();
        starts = null;
    }
    public Action<bool> Updated = _ => { };
    double FitScale => Math.Min(760 / Model.Width, 480 / Model.Height);
    double Scale => Math.Max(.01, Math.Min(Bounds.Width / 760, Bounds.Height / 480));
    public View Actual => new(Center.X + Scale * (View.X - 380), Center.Y + Scale * (View.Y - 240), Scale * View.Scale);
    protected override double Max => 3;
    protected override double Min => Math.Min(.45, FitScale);
    protected override P AnchorFor(P p) => (p - Center) / Scale + new P(380, 240);
    P start, origin;
    string? pin;
    bool pan, dragged;
    protected override bool Panning => pan;
    bool queued;
    TimeSpan? previousFrame;
    double accumulated;
    int quiet, frames;
    public Graph()
    {
        Model.Parse(GraphModel.Example);
        Model.Draft = null;
        // Start the example with the two triangles on opposite sides.
        P[] layout = [new(418, 92), new(251, 156), new(379, 211), new(549, 204),
            new(228, 311), new(465, 324), new(338, 393)];
        foreach (var (key, node) in Model.Nodes)
            Model.Nodes[key] = node with { Position = layout[int.Parse(key) - 1] };
        AttachedToVisualTree += (_, _) => Wake();
    }
    // Integrate at a constant rate independently of the display refresh rate.
    // Only request a frame while the free layout still has work to do.
    public void Wake()
    {
        quiet = frames = 0;
        if (queued || !IsEffectivelyVisible || TopLevel.GetTopLevel(this) is not { } root ||
            Model.Nodes.Values.All(v => v.Locked))
            return;
        previousFrame = null;
        accumulated = 0;
        queued = true;
        root.RequestAnimationFrame(Advance);
    }
    void Advance(TimeSpan now)
    {
        queued = false;
        if (!IsEffectivelyVisible || TopLevel.GetTopLevel(this) is not { } root ||
            Model.Nodes.Values.All(v => v.Locked))
            return;
        const double step = 1000.0 / 60;
        accumulated += previousFrame is { } prior ? Math.Clamp((now - prior).TotalMilliseconds, 0, 3 * step) : step;
        previousFrame = now;
        bool changed = false;
        while (accumulated >= step)
        {
            accumulated -= step;
            quiet = Model.Tick(pin) < .15 && pin == null ? quiet + 1 : 0;
            changed = true;
            if (quiet >= 20 || ++frames > 520)
            {
                InvalidateVisual();
                Change();
                return;
            }
        }
        if (changed)
            InvalidateVisual();
        queued = true;
        root.RequestAnimationFrame(Advance);
    }
    public View FitView() => new((760 - Model.Width * FitScale) / 2, (480 - Model.Height * FitScale) / 2, FitScale);
    public void Fit() => SetView(FitView());
    void SelectOnly(string? vertex, Edge? edge)
    {
        vertices.Clear();
        edges.Clear();
        if (vertex != null) vertices.Add(vertex);
        if (edge != null) edges.Add(edge);
    }
    public void Clear() { SelectOnly(null, null); From = null; }
    public void SelectAll(bool nodes, bool links)
    {
        Clear();
        if (nodes) vertices.UnionWith(Model.Nodes.Keys);
        if (links) edges.UnionWith(Model.Edges);
        Refresh();
        Focus();
    }
    public void Refresh(bool sync = false)
    {
        if (sync)
        { if (Model.Error == "") Model.Draft = null; Model.Group(); Wake(); }
        Change();
        Updated(sync);
        InvalidateVisual();
    }
    public void Choose(GraphMode mode) { From = null; Mode = mode; Refresh(); Focus(); }
    public void Remove()
    {
        if (Count == 0) return;
        foreach (string id in vertices) Model.Nodes.Remove(id);
        Model.Edges.RemoveAll(e => edges.Contains(e) || vertices.Contains(e.A) || vertices.Contains(e.B));
        if (vertices.Contains(Model.Root)) Model.Root = "";
        if (Model.Nodes.Count == 0) Model.Tree = false;
        Clear();
        Refresh(true);
    }
    public void Colorize(string? color)
    {
        foreach (string id in vertices)
            Model.Nodes[id] = Model.Nodes[id] with { Tone = color };
        for (int i = 0; i < Model.Edges.Count; i++)
        {
            var e = Model.Edges[i];
            if (edges.Remove(e))
                edges.Add(Model.Edges[i] = e with { Tone = color });
        }
        Refresh();
    }
    public void LockSelected(bool locked)
    {
        if (VertexCount == 0) return;
        foreach (string id in vertices)
            Model.Nodes[id] = Model.Nodes[id] with { Locked = locked, Velocity = default };
        if (!locked) Model.Tree = false;
        Wake();
        Refresh();
    }
    public void Add(P at)
    {
        if (Model.Nodes.Count >= 100)
            return;
        string id = Enumerable.Range(1, 101).Select(n => n.ToString()).First(x => !Model.Nodes.ContainsKey(x));
        Model.Nodes[id] = new Node(id, Model.Bound(at), Reduced || Model.Tree);
        SelectOnly(id, null);
        Refresh(true);
    }
    LinkCurve Shape(Edge e) => LinkCurve.Of(DisplayPosition(e.A), DisplayPosition(e.B), e, Model.Directed);
    public void NextElement(bool reverse)
    {
        var labels = Model.Nodes.Keys.ToList();
        int n = labels.Count + Model.Edges.Count;
        if (n == 0)
            return;
        int index = Vertex != null ? labels.IndexOf(Vertex) : Edge != null ? labels.Count + Model.Edges.FindIndex(e => ReferenceEquals(e, Edge)) : -1;
        index = index < 0 ? (reverse ? n - 1 : 0) : (index + (reverse ? -1 : 1) + n) % n;
        SelectOnly(index < labels.Count ? labels[index] : null, index < labels.Count ? null : Model.Edges[index - labels.Count]);
        Refresh();
    }
    public void ActivateSelection()
    {
        if (Mode == GraphMode.Delete)
        {
            Remove();
            return;
        }
        if (Mode == GraphMode.Edge && Vertex != null && Model.Edges.Count < 400)
        {
            if (From == null)
                From = Vertex;
            else
            {
                var edge = new Edge(From, Vertex);
                Model.Edges.Add(edge);
                SelectOnly(null, edge);
                From = null;
                Refresh(true);
                return;
            }
        }
        if (Vertex == null && Edge == null)
            From = null;
        Refresh();
    }
    protected override void Start(P at, bool middle, KeyModifiers mods, int clicks)
    {
        start = at;
        var p = Actual.World(at);
        Node? hit = middle ? null : Model.Nodes.Values.LastOrDefault(v => Len(DisplayPosition(v.Label) - p) < 24);
        Edge? edge = middle || hit != null ? null : Model.Edges.LastOrDefault(e => Shape(e).Hit(p, 15));
        if (!middle && Ctrl(mods))
        {
            From = null;
            if (hit != null && !vertices.Add(hit.Label)) vertices.Remove(hit.Label);
            if (edge != null && !edges.Add(edge)) edges.Remove(edge);
            Refresh();
            return;
        }
        if (!middle && Mode == GraphMode.Vertex && hit == null && edge == null)
        { Add(p); return; }
        if (!middle)
        {
            SelectOnly(hit?.Label, edge);
            if (Mode is GraphMode.Delete or GraphMode.Edge)
            { ActivateSelection(); return; }
        }
        if (Mode == GraphMode.Move || middle)
        {
            if (hit != null)
            {
                if (clicks == 2)
                { LockSelected(!hit.Locked); return; }
                dragged = false;
                pin = hit.Label;
                origin = DisplayPosition(hit.Label);
            }
            else if (edge == null)
            { pan = true; origin = new(View.X, View.Y); }
        }
        Refresh();
    }
    protected override void Move(P at, KeyModifiers mods)
    {
        if (pin != null && Model.Nodes.ContainsKey(pin))
        {
            if (at == start && !dragged) return;
            dragged = true;
            starts?.Remove(pin);
            Model.Nodes[pin] = Model.Nodes[pin] with { Position = Model.Bound(origin + (at - start) / Actual.Scale), Velocity = default };
            Wake();
            InvalidateVisual();
        }
        else if (pan)
        {
            var offset = origin + (at - start) / Scale;
            PanTo(new View(offset.X, offset.Y, View.Scale));
        }
    }
    protected override void Stop(P at, KeyModifiers mods, bool cancel)
    {
        if (!cancel && (pin != null || pan))
            Move(at, mods);
        pin = null;
        pan = false;
        Change();
    }
    internal override Action<SKCanvas> Snapshot()
    {
        var size = Bounds.Size;
        var v = Actual;
        var nodes = Model.Nodes.Values.Select(n => (node: n, pos: DisplayPosition(n.Label), active: vertices.Contains(n.Label) || n.Label == From)).ToArray();
        var links = Model.Edges.Select(e => (curve: Shape(e), edge: e, active: edges.Contains(e))).ToArray();
        bool directed = Model.Directed;
        return c =>
        {
            Background(c, size, v, true);
            c.Save();
            c.Translate((float)v.X, (float)v.Y);
            c.Scale((float)v.Scale);
            using var pen = Ink.Pen(SKColors.White, 2);
            using var fill = new SKPaint { IsAntialias = true };
            using var text = new SKPaint
            {
                Typeface = Ink.InterBold.Value,
                IsAntialias = true,
                TextAlign = SKTextAlign.Center,
                FakeBoldText = false,
                TextSize = 13,
                Color = SKColors.White,
                SubpixelText = true
            };
            var normal = SKColor.Parse("#809CB9");
            var active = SKColor.Parse(Gold);
            foreach (var link in links)
            {
                var shape = link.curve;
                var edge = link.edge;
                pen.Color = edge.Tone != null ? Tones.Get(edge.Tone) : link.active ? active : normal;
                pen.StrokeWidth = link.active ? 3.4f : 1.8f;
                using var path = shape.Path();
                if (link.active)
                {
                    using var halo = Ink.Pen(active.WithAlpha(72), 9);
                    c.DrawPath(path, halo);
                }
                c.DrawPath(path, pen);
                if (directed)
                {
                    var d = shape.End - shape.C2;
                    d /= Math.Max(.01, Len(d));
                    var n = new P(-d.Y, d.X);
                    using var arrow = new SKPath();
                    arrow.AddPoly([(shape.End + 4 * d).Sk(), (shape.End - 7 * d + n * 5).Sk(), (shape.End - 7 * d - n * 5).Sk()], true);
                    fill.Color = pen.Color;
                    c.DrawPath(arrow, fill);
                }
                if (edge.Weight != "")
                {
                    float half = text.MeasureText(edge.Weight) / 2 + 7;
                    var center = shape.Label.Sk();
                    var pill = new SKRect(center.X - half, center.Y - 11, center.X + half, center.Y + 11);
                    fill.Color = SKColor.Parse("#273649");
                    c.DrawRoundRect(pill, 7, 7, fill);
                    text.Color = active;
                    c.DrawText(edge.Weight, center.X, center.Y + 4.5f, text);
                }
            }
            foreach (var (node, pos, selected) in nodes)
            {
                var p = pos.Sk();
                var tone = node.Tone != null ? Tones.Get(node.Tone) : active;
                pen.Color = tone;
                pen.StrokeWidth = selected ? 2.5f : 1.7f;
                if (selected)
                {
                    fill.Color = tone.WithAlpha(56);
                    c.DrawCircle(p, 29, fill);
                }
                fill.Color = selected ? tone : SKColor.Parse("#1A293B");
                c.DrawCircle(p, 21, fill);
                if (node.Tone != null && !selected)
                { fill.Color = tone.WithAlpha(65); c.DrawCircle(p, 21, fill); }
                c.DrawCircle(p, 21, pen);
                if (node.Locked)
                {
                    fill.Color = SKColor.Parse(GraphPaper);
                    c.DrawCircle(p.X + 15, p.Y - 15, 8, fill);
                    fill.Color = tone;
                    c.DrawRoundRect(new SKRect(p.X + 11, p.Y - 16, p.X + 19, p.Y - 10), 1, 1, fill);
                    pen.StrokeWidth = 1.5f;
                    c.DrawCircle(p.X + 15, p.Y - 17, 2.5f, pen);
                }
                text.Color = selected && tone.Red * .3 + tone.Green * .59 + tone.Blue * .11 > 144
                    ? SKColor.Parse(Bg) : SKColors.White;
                text.TextSize = 16;
                text.TextSize *= Math.Min(1, 35 / Math.Max(1, text.MeasureText(node.Label)));
                c.DrawText(node.Label, p.X, p.Y + text.TextSize * .35f, text);
            }
            c.Restore();
        };
    }
}
