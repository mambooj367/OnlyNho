namespace OnlyNho;

// A frame captures an immutable tail. The renderer can skip any number of
// intermediate input frames and still append just the newly exposed sweeps.
sealed class EraseTrail(EraseTrail? previous, Cut cut)
{
    public readonly EraseTrail? Previous = previous;
    public readonly Cut Cut = cut;
}

// One mutable index per gesture. Nothing here is read on the render thread.
// Large boxes take a separate path so zooming far out cannot allocate a huge grid.
sealed class EraserStroke
{
    const int Cell = 96;
    readonly Dictionary<(int, int), List<int>> grid = [];
    readonly List<int> large = [];
    readonly Item[] source;
    readonly int[] seen;
    int visit;
    readonly Dictionary<int, (Ink.HitMask Mask, List<Cut> Cuts)> touched = [];
    readonly HashSet<int> removed = [];
    Item[] baseItems;
    Rect? removedArea;
    public EraseTrail? Trail { get; private set; }
    public BoardPatch? Removal { get; private set; }
    public Rect Damage { get; private set; }
    public bool Changed => removed.Count > 0 || touched.Count > 0;
    public Item[] BaseItems
    {
        get
        {
            if (removedArea is { } area)
            {
                var prior = baseItems;
                baseItems = source.Where((_, i) => !removed.Contains(i)).ToArray();
                Removal = new BoardPatch(prior, baseItems, area);
                removedArea = null;
            }
            return baseItems;
        }
    }

    static (int x, int y, int right, int bottom) Cells(Rect r) =>
        ((int)Math.Floor(r.Left / Cell), (int)Math.Floor(r.Top / Cell),
         (int)Math.Floor(r.Right / Cell), (int)Math.Floor(r.Bottom / Cell));

    public EraserStroke(Item[] items)
    {
        source = baseItems = items;
        seen = new int[items.Length];
        for (int i = 0; i < items.Length; i++)
        {
            if (items[i].Kind != "ink")
                continue;
            var bounds = items[i].Bounds;
            var (l, t, r, b) = Cells(bounds);
            if (items.Length < 64 || bounds.Width > Cell * 32 || bounds.Height > Cell * 32 ||
                (r - l + 1) * (b - t + 1) > 64 || r == int.MaxValue || b == int.MaxValue)
            { large.Add(i); continue; }
            for (int y = t; y <= b; y++)
            for (int x = l; x <= r; x++)
            {
                if (!grid.TryGetValue((x, y), out var bucket))
                    grid[(x, y)] = bucket = [];
                bucket.Add(i);
            }
        }
    }

    public void Sweep(P a, P b, double size, bool square, bool whole)
    {
        var area = Box(a, b).Inflate(size * .5);
        var cut = new Cut(a, b, size, square ? "square" : "round");
        using var path = Ink.Sweep(cut);
        bool hit = false;
        visit++;
        void Test(int index)
        {
            if (seen[index] == visit)
                return;
            seen[index] = visit;
            var item = source[index];
            if (!item.Bounds.Intersects(area) || removed.Contains(index))
                return;
            var local = cut;
            if (item.Transform != null)
            {
                if (!item.Matrix.TryInvert(out var inv))
                    return;
                local = cut with { Transform = Item.ArrayOf(inv) };
            }
            using var transformed = item.Transform == null ? null : Ink.Sweep(local);
            var shape = transformed ?? path;
            bool existing = touched.TryGetValue(index, out var entry);
            var mask = existing ? entry.Mask : Ink.Mask(item);
            if (whole)
            {
                if (!mask.Touches(shape))
                    return;
                removed.Add(index);
                removedArea = removedArea?.Union(item.Bounds) ?? item.Bounds;
                return;
            }
            // Subtract only new pixels. A pass back over the gap costs no
            // history, and committing never has to rasterize the stroke again.
            var next = mask.Subtract(shape, existing);
            if (next == null)
                return;
            if (!existing)
                touched[index] = entry = (next, []);
            Append(entry.Cuts, local);
            hit = true;
        }
        var (left, top, right, bottom) = Cells(area);
        if (area.Width > Cell * 32 || area.Height > Cell * 32 || right == int.MaxValue || bottom == int.MaxValue)
        {
            for (int i = 0; i < source.Length; i++)
                if (source[i].Kind == "ink")
                    Test(i);
        }
        else
        {
            foreach (int i in large)
                Test(i);
            for (int y = top; y <= bottom; y++)
            for (int x = left; x <= right; x++)
                if (grid.TryGetValue((x, y), out var bucket))
                    foreach (int i in bucket)
                        Test(i);
        }
        if (!hit)
            return;
        Damage = Trail == null ? area : Damage.Union(area);
        Trail = new EraseTrail(Trail, cut);
    }

    // Coalesce exact straight runs, including the dot on pointer-down.
    static void Append(List<Cut> cuts, Cut next)
    {
        if (cuts.Count > 0 && cuts[^1] is var prev && prev.To == next.From &&
            prev.Size == next.Size && prev.Shape == next.Shape)
        {
            var u = prev.To - prev.From;
            var v = next.To - next.From;
            if (u.X * v.Y == v.X * u.Y && u.X * v.X + u.Y * v.Y >= 0)
            {
                cuts[^1] = next with { From = prev.From };
                return;
            }
        }
        cuts.Add(next);
    }

    public Item[] Commit()
    {
        if (Trail == null)
            return BaseItems;
        var next = new List<Item>(source.Length);
        for (int i = 0; i < source.Length; i++)
        {
            if (removed.Contains(i))
                continue;
            var item = source[i];
            if (touched.TryGetValue(i, out var entry))
            {
                if (entry.Mask.Region.IsEmpty)
                    continue;
                var result = item with { Cuts = [.. item.Cuts ?? [], .. entry.Cuts] };
                Ink.Remember(item, result, entry.Mask);
                next.Add(result);
            }
            else
                next.Add(item);
        }
        return next.ToArray();
    }
}
