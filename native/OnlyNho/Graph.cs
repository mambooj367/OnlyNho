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
    // Each grab owns its own position. The compositor can use mouse events
    // received since the UI captured the frame without touching the live model.
    sealed class DragPoint
    {
        readonly System.Threading.Lock gate = new();
        P position;
        public P Position
        {
            get { lock (gate) return position; }
            set { lock (gate) position = value; }
        }
    }
    DragPoint? grab;
    // Render the current sample immediately. Only the solver runs once per frame.
    // Retain a final delta if mouse-up arrives before that frame.
    string? driven;
    P dragDelta;
    bool pan, boxing, additive;
    Rect? box;
    public Action<P, int> Cycle = (_, _) => { };
    protected override bool Wheel(P at, double delta, KeyModifiers mods)
    {
        if (!Shift(mods) || Ctrl(mods)) return false;
        Cycle(at, -Math.Sign(delta));
        return true;
    }
    protected override bool Panning => pan;
    protected override double PanDecay => Held ? 14 : 24;
    bool queued;
    TimeSpan? previousFrame;
    double quiet, frames;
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
    // Integrate every display frame, subdividing long frames for stability.
    // Only request a frame while the free layout still has work to do.
    public void Wake()
    {
        quiet = frames = 0;
        if (queued) return;
        if (!IsEffectivelyVisible || TopLevel.GetTopLevel(this) is not { } root ||
            Model.Nodes.Values.All(v => v.Locked))
        {
            ClearDrive();
            return;
        }
        previousFrame = null;
        queued = true;
        root.RequestAnimationFrame(Advance);
    }
    void ClearDrive()
    {
        driven = null;
        dragDelta = default;
    }
    void Advance(TimeSpan now)
    {
        queued = false;
        if (!IsEffectivelyVisible || TopLevel.GetTopLevel(this) is not { } root ||
            Model.Nodes.Values.All(v => v.Locked))
        {
            ClearDrive();
            return;
        }
        double elapsed = previousFrame is { } prior
            ? Math.Clamp((now - prior).TotalSeconds * 60, 0, 2) : 1;
        previousFrame = now;
        if (elapsed > 0 && !boxing)
        {
            var speed = Model.Tick(pin ?? driven, elapsed, dragDelta);
            ClearDrive();
            quiet = speed < .15 ? quiet + elapsed : 0;
            frames += elapsed;
            InvalidateVisual();
            if (quiet >= 20 || frames >= 520)
            {
                Change();
                return;
            }
        }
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
    (Node? Node, Edge? Edge) Hit(P p)
    {
        Node? hit = null;
        foreach (var node in Model.Nodes.Values)
            if (Len(DisplayPosition(node.Label) - p) < 24) hit = node;
        return (hit, hit == null ? Model.Edges.LastOrDefault(e => Shape(e).Hit(p, 15)) : null);
    }
    void Toggle(Node? hit, Edge? edge)
    {
        From = null;
        if (hit is { } node && !vertices.Add(node.Label)) vertices.Remove(node.Label);
        if (edge != null && !edges.Add(edge)) edges.Remove(edge);
    }
    protected override void Start(P at, bool middle, KeyModifiers mods, int clicks)
    {
        start = at;
        if (middle)
        {
            pan = true;
            origin = new(View.X, View.Y);
            return;
        }
        var p = Actual.World(at);
        var (hit, edge) = Mode == GraphMode.Pointer ? (null, null) : Hit(p);
        if (Mode == GraphMode.Pointer || (Mode == GraphMode.Move && hit == null && edge == null))
        {
            boxing = true;
            additive = Ctrl(mods);
            return;
        }
        if (Ctrl(mods))
        {
            Toggle(hit, edge);
            Refresh();
            return;
        }
        if (Mode == GraphMode.Vertex && hit == null && edge == null)
        { Add(p); return; }
        SelectOnly(hit?.Label, edge);
        if (Mode is GraphMode.Delete or GraphMode.Edge)
        { ActivateSelection(); return; }
        if (Mode == GraphMode.Move && hit is { } node)
        {
            if (clicks == 2)
            { LockSelected(!node.Locked); return; }
            pin = node.Label;
            ClearDrive();
            origin = DisplayPosition(pin);
        }
        Refresh();
    }
    protected override void Move(P at, KeyModifiers mods)
    {
        if (boxing)
        {
            box = Len(at - start) < 3 ? null : new Rect(start, at).Normalize();
            InvalidateVisual();
        }
        else if (pin != null && Model.Nodes.TryGetValue(pin, out var node))
        {
            if (at == start && grab == null) return;
            var next = Model.Bound(origin + (at - start) / Actual.Scale);
            var delta = next - (grab == null ? origin : node.Position);
            if (delta == default) return;
            starts?.Remove(pin);
            (grab ??= new DragPoint()).Position = next;
            Model.Nodes[pin] = node with { Position = next, Velocity = default };
            driven = pin;
            dragDelta += delta;
            InvalidateVisual();
            Wake();
        }
        else if (pan)
        {
            var offset = origin + (at - start) / Scale;
            PanTo(new View(offset.X, offset.Y, View.Scale));
        }
    }
    protected override void Stop(P at, KeyModifiers mods, bool cancel)
    {
        if (boxing)
        {
            boxing = false;
            box = null;
            if (!cancel && Len(at - start) < 3)
            {
                var (hit, edge) = Hit(Actual.World(start));
                if (additive) Toggle(hit, edge);
                else SelectOnly(hit?.Label, edge);
                Refresh();
            }
            else if (!cancel)
            {
                if (!additive) Clear();
                var camera = Actual;
                var area = new Rect(camera.World(start), camera.World(at)).Normalize();
                foreach (var id in Model.Nodes.Keys)
                    if (area.Contains(DisplayPosition(id))) vertices.Add(id);
                foreach (var edge in Model.Edges)
                    if (area.Contains(Shape(edge).Label)) edges.Add(edge);
                Refresh();
            }
            else InvalidateVisual();
            return;
        }
        if (!cancel && (pin != null || pan))
            Move(at, mods);
        if (grab != null) Wake();
        pin = null;
        grab = null;
        pan = false;
        Change();
    }
    static readonly SKColor active = SKColor.Parse(Gold), paper = SKColor.Parse(GraphPaper), dark = SKColor.Parse(Bg);
    readonly GraphLayer layer = new();
    GraphConnection[] lastLinks = [];
    // Never mutate arrays already handed off to Avalonia's render thread.
    GraphConnection[] CaptureLinks()
    {
        var endpoints = Model.Endpoints;
        var result = lastLinks.Length == Model.Edges.Count ? lastLinks : new GraphConnection[Model.Edges.Count];
        for (int i = 0; i < result.Length; ++i)
        {
            var edge = Model.Edges[i];
            var next = new GraphConnection(endpoints[i].A, endpoints[i].B, edge.Bend,
                edge.A == edge.B ? edge.Loop : -1, edge.Tone, edge.Weight, edges.Contains(edge));
            if (result == lastLinks)
            {
                if (result[i] == next) continue;
                result = (GraphConnection[])lastLinks.Clone();
            }
            result[i] = next;
        }
        return lastLinks = result;
    }
    internal override Action<SKCanvas> Snapshot()
    {
        var size = Bounds.Size;
        var v = Actual;
        var nodes = new GraphVertex[Model.Nodes.Count];
        var live = grab;
        int i = 0, held = -1;
        foreach (var n in Model.Nodes.Values)
        {
            if (live != null && n.Label == pin) held = i;
            nodes[i++] = new GraphVertex(n.Label, n.Tone, n.Locked, starts == null ? n.Position : DisplayPosition(n.Label),
                vertices.Contains(n.Label) || n.Label == From);
        }
        var links = CaptureLinks();
        var selection = box;
        bool directed = Model.Directed, zooming = Zooming;
        return c =>
        {
            // This vertex buffer belongs only to this render operation. Both
            // the edges and the circle use the same late sample.
            if (held >= 0 && live != null)
                nodes[held] = nodes[held] with { Position = live.Position };
            layer.Paint(c, size, v, nodes, links, directed, zooming);
            c.Save();
            c.Translate((float)v.X, (float)v.Y);
            c.Scale((float)v.Scale);
            using var pen = Ink.Pen(SKColors.White, 2);
            using var fill = new SKPaint { IsAntialias = true };
            using var text = new SKPaint { IsAntialias = true };
            foreach (var node in nodes)
            {
                var pos = node.Position;
                bool selected = node.Active;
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
                var label = layer.GetLabel(node.Label, true);
                c.DrawText(label.Blob, p.X - label.HalfWidth, p.Y + label.Size * .35f, text);
            }
            c.Restore();
            if (selection is { } rect)
            {
                fill.Color = active.WithAlpha(32);
                c.DrawRect(rect.Sk(), fill);
                pen.Color = active;
                pen.StrokeWidth = 1.4f;
                using var dash = SKPathEffect.CreateDash([6, 4], 0);
                pen.PathEffect = dash;
                c.DrawRect(rect.Sk(), pen);
            }
        };
    }
}
