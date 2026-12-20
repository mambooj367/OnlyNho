namespace OnlyNho;

// Only split eraser remnants when the user actually selects a fragment.
// Region scan lines index connectivity; the stored geometry remains vector ink.
static class Components
{
    static List<double[][]> Find(Item item)
    {
        if (item.Kind != "ink" || item.Cuts is not { Length: > 0 })
            return [];
        var mask = Ink.Mask(item);
        var b = mask.Bounds;
        var scale = mask.Scale;
        using var iterator = mask.Region.CreateRectIterator();
        var boxes = new List<SKRectI>();
        var parent = new List<int>();
        int Root(int k)
        {
            while (k != parent[k])
            { parent[k] = parent[parent[k]]; k = parent[k]; }
            return k;
        }
        int prev = 0, row = 0;
        while (iterator.Next(out var r))
        {
            int index = boxes.Count;
            if (index > 100000)
                return [];
            if (index > 0 && boxes[^1].Top != r.Top)
            { prev = row; row = index; }
            parent.Add(index);
            while (prev < row && boxes[prev].Right < r.Left)
                prev++;
            for (int j = prev; j < row && boxes[j].Left <= r.Right; j++)
            {
                if (boxes[j].Bottom == r.Top)
                    parent[Root(j)] = index;
            }
            boxes.Add(r);
        }
        return Enumerable.Range(0, boxes.Count).GroupBy(Root).Select(g => g.Select(k =>
        {
            var r = boxes[k];
            return new[] { b.Left + (r.Left - .5) / scale, b.Top + (r.Top - .5) / scale, (r.Width + 1) / scale, (r.Height + 1) / scale };
        }).ToArray()).ToList();
    }
    public static (Item? chosen, Item? rest) Select(Item item, P? click, Rect area)
    {
        if (click == null && area.Contains(item.Bounds))
            return (item, null);
        var parts = Find(item);
        if (parts.Count < 2)
            return click != null ? (item, null) : (null, null);
        var keep = new List<double[]>();
        var rest = new List<double[]>();
        double[][]? closest = null;
        if (click is { } world && item.Matrix.TryInvert(out var inv))
        {
            var p = world * inv;
            closest = parts.MinBy(part => part.Min(r => Len(p - new P(Math.Clamp(p.X, r[0], r[0] + r[2]), Math.Clamp(p.Y, r[1], r[1] + r[3])))));
        }
        foreach (var part in parts)
        {
            bool chosen = click != null ? part == closest : area.Contains((item with { ClipLayers = [part] }).Bounds);
            (chosen ? keep : rest).AddRange(part);
        }
        if (keep.Count == 0)
            return (null, null);
        if (rest.Count == 0)
            return (item, null);
        return (item with { ClipLayers = [.. item.ClipLayers ?? [], keep.ToArray()] },
            item with { Id = Guid.NewGuid().ToString("N"), ClipLayers = [.. item.ClipLayers ?? [], rest.ToArray()] });
    }
}
