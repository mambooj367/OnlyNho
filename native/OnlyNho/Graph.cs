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
        var bounds = Model.LayoutBounds();
        double inset = Bounds.Width - reserved > 180 ? reserved / Scale : 0;
        double width = inset > 0 ? Math.Min(760, Bounds.Width / Scale - inset) : 760;
        double scale = Math.Min(width / bounds.Width, 480 / bounds.Height);
        return new View(380 - inset/2 - bounds.Center.X * scale, 240 - bounds.Center.Y * scale, scale);
    }
    public void FinishLayout()
    {
        treeMotion.Cancel();
        starts = null;
    }
    public Action<bool> Updated = _ => { };
    double Scale => Math.Max(.01, Math.Min(Bounds.Width / 760, Bounds.Height / 480));
    public View Actual => new(Center.X + Scale * (View.X - 380), Center.Y + Scale * (View.Y - 240), Scale * View.Scale);
    protected override double Max => 3;
    protected override double Min => Math.Min(.1, FitView().Scale);
    protected override P AnchorFor(P p) => (p - Center) / Scale + new P(380, 240);
    P start, origin;
    string? pin;
    bool pan, dragged;
    protected override bool Panning => pan;
    protected override double PanDecay => Held ? 14 : 24;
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
    public View FitView() => TreeFit(0);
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
            { pan = true; origin = new(View.X, View.Y); if (middle) return; }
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
    readonly GraphLayer layer = new();
    GraphLink[] lastLinks = [];
    // Never mutate arrays already handed off to Avalonia's render thread.
    GraphLink[] CaptureLinks()
    {
        var result = lastLinks.Length == Model.Edges.Count ? lastLinks : new GraphLink[Model.Edges.Count];
        for (int i = 0; i < result.Length; ++i)
        {
            var edge = Model.Edges[i];
            var next = new GraphLink(DisplayPosition(edge.A), DisplayPosition(edge.B), edge.Bend,
                edge.A == edge.B ? edge.Loop : -1, edge.Tone, edge.Weight, edges.Contains(edge));
            if (result == lastLinks)
            {
                if (result[i] == next) continue;
                result = (GraphLink[])lastLinks.Clone();
            }
            result[i] = next;
        }
        return lastLinks = result;
    }
    internal override Action<SKCanvas> Snapshot()
    {
        var size = Bounds.Size;
        var v = Actual;
        var nodes = Model.Nodes.Values.Select(n => (node: n, pos: DisplayPosition(n.Label), active: vertices.Contains(n.Label) || n.Label == From)).ToArray();
        var links = CaptureLinks();
        bool directed = Model.Directed, zooming = Zooming;
        return c =>
        {
            layer.Paint(c, size, v, links, directed, zooming);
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
            var active = SKColor.Parse(Gold);
            var paper = SKColor.Parse(GraphPaper);
            var dark = SKColor.Parse(Bg);
            foreach (var (node, pos, selected) in nodes)
            {
                var point = v.Screen(pos);
                double margin = 32*v.Scale;
                if (point.X < -margin || point.Y < -margin || point.X > size.Width + margin || point.Y > size.Height + margin)
                    continue;
                var p = pos.Sk();
                var tone = node.Tone != null ? Tones.Get(node.Tone) : active;
                pen.Color = tone;
                pen.StrokeWidth = selected ? 2.5f : 1.7f;
                if (selected)
                {
                    fill.Color = tone.WithAlpha(56);
                    c.DrawCircle(p, 29, fill);
                }
                fill.Color = selected ? tone : new SKColor(26,41,59);
                c.DrawCircle(p, 21, fill);
                if (node.Tone != null && !selected)
                { fill.Color = tone.WithAlpha(65); c.DrawCircle(p, 21, fill); }
                c.DrawCircle(p, 21, pen);
                if (node.Locked)
                {
                    fill.Color = paper;
                    c.DrawCircle(p.X + 15, p.Y - 15, 8, fill);
                    fill.Color = tone;
                    c.DrawRoundRect(new SKRect(p.X + 11, p.Y - 16, p.X + 19, p.Y - 10), 1, 1, fill);
                    pen.StrokeWidth = 1.5f;
                    c.DrawCircle(p.X + 15, p.Y - 17, 2.5f, pen);
                }
                text.Color = selected && tone.Red * .3 + tone.Green * .59 + tone.Blue * .11 > 144
                    ? dark : SKColors.White;
                text.TextSize = 16;
                if (node.Label.Length > 2)
                    text.TextSize *= Math.Min(1, 35 / Math.Max(1, text.MeasureText(node.Label)));
                c.DrawText(node.Label, p.X, p.Y + text.TextSize * .35f, text);
            }
            c.Restore();
        };
    }
}
