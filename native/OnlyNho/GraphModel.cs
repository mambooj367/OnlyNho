using System.Text.RegularExpressions;

namespace OnlyNho;

readonly record struct Node(string Label, P Position, bool Locked = false, string? Tone = null)
{
    [JsonIgnore] public P Velocity { get; init; }
}
sealed record Edge(string A, string B, string Weight = "", string? Tone = null)
{
    [JsonIgnore] public string Key => A + "\n" + B + "\n" + Weight;
    [JsonIgnore] public double Bend;
    [JsonIgnore] public int Loop;
}
enum GraphMode { Move, Vertex, Edge, Delete, Pointer }
sealed record GraphState(Node[] Nodes, Edge[] Edges, bool Directed, string? Draft, string Root, bool Tree, View View,
    double Width, double Height, GraphMode Mode, bool ShowData);

sealed class GraphModel
{
    public const string Example = "1 2\n1 3\n1 4\n2 3\n2 5\n3 6\n4 6\n5 6\n5 7\n6 7";
    public Dictionary<string, Node> Nodes = new();
    public List<Edge> Edges = [];
    public double Width = 760, Height = 480;
    public string Root = "";
    public bool Directed, Tree;
    public string? Draft;
    public string Error = "";
    static readonly Regex ValidLabel = new(@"^[\p{L}\p{N}_-]{1,12}$", RegexOptions.CultureInvariant);
    public string Source()
    {
        var connected = Edges.SelectMany(e => new[] { e.A, e.B }).ToHashSet();
        string Line(Edge e)
        {
            var w = e.Weight;
            if (w.Any(char.IsWhiteSpace) || (w.StartsWith('"') && w.EndsWith('"')))
                w = "\"" + w + "\"";
            return e.A + " " + e.B + (w == "" ? "" : " " + w);
        }
        return string.Join("\n", Edges.Select(Line).Concat(Nodes.Keys.Where(x => !connected.Contains(x))));
    }
    public bool Parse(string source)
    {
        var nodes = new HashSet<string>();
        var edges = new List<Edge>();
        var colors = Edges.GroupBy(e => e.Key).ToDictionary(g => g.Key, g => new Queue<string?>(g.Select(e => e.Tone)));
        int n = 0;
        Draft = source;
        bool Fail(string error)
        { Error = T("Dòng ", "Line ") + n + " · " + error; return false; }
        if (source.Length > 20000)
            return Fail(T("Tối đa 20000 ký tự", "Maximum 20000 characters"));
        foreach (var line in source.Split('\n'))
        {
            n++;
            var words = line.Trim().Split((char[]?)null, 3, StringSplitOptions.RemoveEmptyEntries);
            if (words.Length == 0)
                continue;
            if (!words.Take(2).All(ValidLabel.IsMatch))
                return Fail(T("Cần u, u v hoặc u v w", "Expected u, u v or u v w"));
            nodes.Add(words[0]);
            if (words.Length > 1)
            {
                nodes.Add(words[1]);
                string weight = words.Length == 3 ? words[2] : "";
                if (weight.Length >= 2 && weight.StartsWith('"') && weight.EndsWith('"'))
                    weight = weight[1..^1];
                if (weight.EnumerateRunes().Count() > 18)
                    return Fail(T("Trọng số tối đa 18 ký tự", "Weights may have 18 characters"));
                var e = new Edge(words[0], words[1], weight);
                if (colors.TryGetValue(e.Key, out var queue) && queue.TryDequeue(out var color))
                    e = e with { Tone = color };
                edges.Add(e);
            }
            if (nodes.Count > 100 || edges.Count > 400)
                return Fail(T("Tối đa 100 đỉnh và 400 cạnh", "Maximum 100 vertices and 400 edges"));
        }
        Error = "";
        Edges = edges;
        int index = 0;
        var next = new Dictionary<string, Node>();
        foreach (var id in nodes)
        {
            double angle = -Math.PI / 2 + index++ * Math.Tau / nodes.Count;
            double r = nodes.Count == 1 ? 0 : Math.Min(157, 48 + nodes.Count * 12);
            next[id] = Nodes.TryGetValue(id, out var existing) ? existing : new Node(id, new P(380 + Math.Cos(angle) * r * 1.35, 240 + Math.Sin(angle) * r), Reduced);
        }
        Nodes = next;
        Group();
        return true;
    }
    public void Group()
    {
        IndexEdges();
        foreach (var pair in Edges.GroupBy(e => string.CompareOrdinal(e.A, e.B) <= 0 ? (e.A, e.B) : (e.B, e.A)))
        {
            int n = pair.Count(), i = 0;
            foreach (var e in pair)
            {
                e.Loop = i;
                e.Bend = (i++ - (n - 1) / 2.0) * (n < 4 ? 72 : 44) * (string.CompareOrdinal(e.A, e.B) <= 0 ? 1 : -1);
            }
        }
    }
    // The layout size sets the initial camera, not the limits of the workspace.
    const double Margin = 10000;
    public P Bound(P p) => new(Math.Clamp(p.X, -Margin, Width + Margin), Math.Clamp(p.Y, -Margin, Height + Margin));
    public Rect LayoutBounds()
    {
        double x = 0, y = 0, right = Width, bottom = Height;
        foreach (var node in Nodes.Values)
        {
            var p = node.Position;
            x = Math.Min(x, p.X - 32);
            y = Math.Min(y, p.Y - 32);
            right = Math.Max(right, p.X + 32);
            bottom = Math.Max(bottom, p.Y + 32);
        }
        return new(x, y, right-x, bottom-y);
    }
    public void Lock(bool value)
    {
        foreach (var (key, v) in Nodes)
            Nodes[key] = v with { Locked = value, Velocity = default };
        if (!value)
            Tree = false;
    }
    public static int Compare(string a, string b)
    {
        bool numA = long.TryParse(a, out long i), numB = long.TryParse(b, out long j);
        if (numA != numB)
            return numA ? -1 : 1;
        if (numA && i != j)
            return i.CompareTo(j);
        return string.CompareOrdinal(a, b);
    }
    public bool Arrange(string root)
    {
        if (root.Length > 0 && !Nodes.ContainsKey(root))
            return false;
        var sorted = Nodes.Keys.Order(Comparer<string>.Create(Compare)).ToList();
        if (sorted.Count == 0)
            return false;
        Root = root.Length > 0 ? root : sorted[0];
        var adjacent = Nodes.Keys.ToDictionary(x => x, _ => new HashSet<string>());
        foreach (var e in Edges)
        { adjacent[e.A].Add(e.B); adjacent[e.B].Add(e.A); }
        var visited = new HashSet<string>();
        int leaf = 0, maxDepth = 0;
        foreach (var start in sorted.Prepend(Root))
        {
            if (!visited.Add(start))
                continue;
            var queue = new List<(string name, int depth)> { (start, 0) };
            var children = new Dictionary<string, List<string>>();
            for (int k = 0; k < queue.Count; k++)
            {
                var (id, depth) = queue[k];
                children[id] = [];
                foreach (var other in adjacent[id].Order(Comparer<string>.Create(Compare)))
                {
                    if (!visited.Add(other))
                        continue;
                    children[id].Add(other);
                    queue.Add((other, depth + 1));
                }
            }
            double Place(string id, int d)
            {
                maxDepth = Math.Max(d, maxDepth);
                var branches = children[id].Select(x => Place(x, d + 1)).ToArray();
                double x = branches.Length == 0 ? leaf++ * 112 : (branches[0] + branches[^1]) / 2;
                Nodes[id] = Nodes[id] with { Position = new(x, d * 114), Locked = true, Velocity = default };
                return x;
            }
            Place(start, 0);
        }
        double w = (leaf - 1) * 112, h = maxDepth * 114;
        Width = Math.Max(760, w + 132);
        Height = Math.Max(480, h + 132);
        foreach (var (id, v) in Nodes)
            Nodes[id] = v with { Position = v.Position + new P((Width - w) / 2, (Height - h) / 2) };
        Tree = true;
        return true;
    }
    // Node order stays fixed between topology edits. Reuse endpoint indices in
    // both the solver and the render snapshot, even when labels are long.
    Node[] particles = [];
    (int A, int B)[] endpoints = [];
    public ReadOnlySpan<(int A, int B)> Endpoints
    {
        get
        {
            if (particles.Length != Nodes.Count || endpoints.Length != Edges.Count)
                IndexEdges();
            return endpoints;
        }
    }
    void IndexEdges()
    {
        var index = new Dictionary<string,int>(Nodes.Count);
        foreach (var id in Nodes.Keys) index.Add(id, index.Count);
        particles = new Node[Nodes.Count];
        endpoints = new (int, int)[Edges.Count];
        for (int i = 0; i < Edges.Count; i++)
            endpoints[i] = (index[Edges[i].A], index[Edges[i].B]);
    }

    // dt is in 60 Hz frames. The pin is already at the cursor. Interpolate its
    // path for the solver only, so a late frame cannot teleport it through a node.
    public double Tick(string? pin, double dt = 1, P dragDelta = default)
    {
        if (dt <= 0 || Nodes.Count == 0) return 0;
        var links = Endpoints;
        var list = particles;
        Nodes.Values.CopyTo(list, 0);
        int held = -1;
        for (int i = 0; i < list.Length; i++)
            if (list[i].Label == pin) { held = i; break; }
        P target = held < 0 ? default : list[held].Position;
        int steps = Math.Clamp((int)Math.Ceiling(dt * (held < 0 ? 1 : 2) - .01), 1, 4);
        double step = dt / steps;
        double damping = held < 0 ? .79 : .72;
        double decay = Math.Pow(damping, step);
        double impulse = damping * (1 - decay) / (1 - damping);
        // Transmit a bounded part of the cursor velocity to immediate neighbors.
        // The coupling vanishes at rest, leaving the equilibrium distances alone.
        var drive = dragDelta * ((1 - decay) / Math.Max(dt, Len(dragDelta) / 16));
        var center = new P(Width / 2, Height / 2);
        Span<P> velocity = stackalloc P[list.Length];
        Span<P> coupling = stackalloc P[list.Length];
        double movement = 0;
        for (int s = 1; s <= steps; s++)
        {
            if (held >= 0)
                list[held] = list[held] with { Position = target - dragDelta * ((steps - s) / (double)steps) };
            coupling.Clear();
            for (int i = 0; i < list.Length; i++)
                velocity[i] = list[i].Velocity * decay;
            for (int i = 0; i < list.Length; i++)
            {
                ref readonly var a = ref list[i];
                var v = velocity[i];
                for (int j = i + 1; j < list.Length; j++)
                {
                    ref readonly var b = ref list[j];
                    if (a.Locked && b.Locked) continue;
                    var d = b.Position - a.Position;
                    if (d == default) d = new P(.1, .1);
                    double r2 = d.X*d.X + d.Y*d.Y;
                    double l = Math.Sqrt(r2);
                    var f = d * (impulse * (3600 / (r2 + 380) + Math.Max(0, 53 - l) * .15) / l);
                    v -= f;
                    velocity[j] += f;
                }
                velocity[i] = v;
            }
            foreach (var (a, b) in links)
            {
                if (a == b) continue;
                var d = list[b].Position - list[a].Position;
                double l = Math.Max(1, Len(d));
                var f = d * (impulse * (l - 130) * .018 / l);
                velocity[a] += f;
                velocity[b] -= f;
                if (a == held || b == held)
                {
                    // Stronger along the edge than across it. Assign once per
                    // neighbor, even for parallel and opposite directed edges.
                    double along = (drive.X*d.X + drive.Y*d.Y) / (l*l);
                    coupling[a == held ? b : a] = drive * .20 + d * (.52 * along);
                }
            }
            for (int i = 0; i < list.Length; i++)
            {
                ref var node = ref list[i];
                if (node.Locked || i == held)
                { node = node with { Velocity = default }; continue; }
                var v = velocity[i] + coupling[i] + (center - node.Position) * (.003 * impulse);
                v = new P(Math.Clamp(v.X, -14, 14), Math.Clamp(v.Y, -14, 14));
                var p = Bound(node.Position + v * step);
                movement = Math.Max(movement, Len(p - node.Position) / step);
                node = node with { Position = p, Velocity = v };
            }
        }
        foreach (var node in list) Nodes[node.Label] = node;
        return movement;
    }
}

readonly record struct LinkCurve(P Start, P C1, P C2, P End, P Label, bool Loop)
{
    public static LinkCurve Of(P a, P b, Edge e, bool directed) =>
        Of(a, b, e.Bend, e.A == e.B ? e.Loop : -1, directed);
    public static LinkCurve Of(P a, P b, double bend, int loop, bool directed)
    {
        if (loop >= 0)
        {
            int reach = 54 + loop * 18;
            return new(a + new P(-15, -15), a + new P(-reach, -reach), a + new P(reach, -reach), a + new P(directed ? 18 : 16, -16),
                a + new P(0, -(6 * reach + 31) / 8.0), true);
        }
        var d = b - a;
        var center = (a + b) / 2 + new P(-d.Y, d.X) * (bend / Math.Max(1, Len(d)));
        P Trim(P n, int offset) => n + (center - n) * Math.Min(.9, offset / Math.Max(1, Len(center - n)));
        return new(Trim(a, 22), center, center, Trim(b, directed ? 27 : 22), (a + 2 * center + b) / 4, false);
    }
    public SKPath Path()
    {
        var path = new SKPath();
        Trace(path);
        return path;
    }
    public void Trace(SKPath path)
    {
        path.MoveTo(Start.Sk());
        if (Loop)
            path.CubicTo(C1.Sk(), C2.Sk(), End.Sk());
        else
            path.QuadTo(C1.Sk(), End.Sk());
    }
    public bool Hit(P p, double width)
    {
        // A Bezier curve is contained by its control points.
        double r = width / 2;
        if (p.X < Math.Min(Math.Min(Start.X, End.X), Math.Min(C1.X, C2.X)) - r ||
            p.X > Math.Max(Math.Max(Start.X, End.X), Math.Max(C1.X, C2.X)) + r ||
            p.Y < Math.Min(Math.Min(Start.Y, End.Y), Math.Min(C1.Y, C2.Y)) - r ||
            p.Y > Math.Max(Math.Max(Start.Y, End.Y), Math.Max(C1.Y, C2.Y)) + r)
            return false;
        if (!Loop && C1 == (Start + End) / 2)
        {
            var d = End - Start;
            double t = Math.Clamp(((p.X-Start.X)*d.X + (p.Y-Start.Y)*d.Y) / Math.Max(1e-12, d.X*d.X + d.Y*d.Y), 0, 1);
            return Len(p - (Start + d*t)) <= r;
        }
        using var pen = Ink.Pen(SKColors.White, width);
        using var path = Path();
        using var hit = pen.GetFillPath(path);
        return hit.Contains((float)p.X, (float)p.Y);
    }
}
