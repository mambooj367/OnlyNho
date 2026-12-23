namespace OnlyNho;

readonly record struct GraphVertex(string Label, string? Tone, bool Locked, P Position, bool Active);
readonly record struct GraphConnection(int A, int B, double Bend, int Loop, string? Tone, string Weight, bool Active);

readonly record struct GraphLink(P Start, P End, double Bend, int Loop, string? Tone, string Weight, bool Active)
{
    public bool Plain => !Active && Tone == null && Weight.Length == 0;
}

// Render-thread cache. Keep the grid and stationary edges at device resolution.
// Nodes, drag previews and all changes to the simulation stay live.
sealed class GraphLayer
{
    GraphLink[] previous = [], cached = [];
    bool[]? moving;
    bool directed;
    SKImage? image;
    View camera;
    static readonly SKColor GoldColor = SKColor.Parse(Gold);
    const int Pad = 160;

    // Text shaping and measuring depend on the label, not on the positions.
    // Reuse device-independent glyphs while the layout moves or zooms.
    internal readonly record struct Label(SKTextBlob Blob, float HalfWidth, float Size);
    readonly Dictionary<string,Label> names = [], weights = [];
    internal Label GetLabel(string value, bool vertex)
    {
        var cache = vertex ? names : weights;
        if (cache.TryGetValue(value, out var label)) return label;
        // Bound native memory even when editing a stream of different graphs.
        if (cache.Count >= (vertex ? 200 : 800))
        {
            foreach (var entry in cache.Values) entry.Blob.Dispose();
            cache.Clear();
        }
        using var paint = new SKPaint { Typeface = Ink.InterBold.Value, IsAntialias = true,
            TextSize = vertex ? 16 : 13, SubpixelText = true };
        var width = paint.MeasureText(value);
        if (vertex && value.Length > 2 && width > 35)
        {
            paint.TextSize *= 35 / width;
            width = paint.MeasureText(value);
        }
        using var font = paint.ToFont();
        return cache[value] = new Label(SKTextBlob.Create(value, font), width * .5f, paint.TextSize);
    }

    void Clear()
    {
        image?.Dispose();
        image = null;
        cached = [];
        moving = null;
    }

    bool Matches(GraphLink[] links)
    {
        if (links == cached) return true;
        if (moving == null || links.Length != cached.Length) return false;
        for (int i = 0; i < links.Length; ++i)
            if (moving[i] ? !links[i].Plain : cached[i] != links[i]) return false;
        return true;
    }

    bool CanCache(GraphLink[] links)
    {
        if (links == previous) return true;
        if (links.Length != previous.Length) return false;
        // Only reorder unlabelled edges of the same color. Weighted and
        // multi-color graphs retain their exact stacking order.
        int changed = 0;
        for (int i = 0; i < links.Length; ++i)
        {
            ref readonly var e = ref links[i];
            if (!e.Plain) return false;
            if (e != previous[i] && ++changed > links.Length / 5) return false;
        }
        moving = new bool[links.Length];
        for (int i = 0; i < links.Length; ++i) moving[i] = links[i] != previous[i];
        return true;
    }

    // Only the render thread expands topology into line endpoints. Reuse its
    // buffers without overwriting the previous frame or the cached bitmap's key.
    GraphLink[] spare = [];
    public void Paint(SKCanvas c, Size size, View v, GraphVertex[] nodes, GraphConnection[] links, bool arrows, bool zooming)
    {
        if (spare.Length != links.Length) spare = new GraphLink[links.Length];
        bool changed = previous.Length != links.Length;
        for (int i = 0; i < links.Length; i++)
        {
            ref readonly var e = ref links[i];
            spare[i] = new GraphLink(nodes[e.A].Position, nodes[e.B].Position, e.Bend, e.Loop, e.Tone, e.Weight, e.Active);
            changed = changed || spare[i] != previous[i];
        }
        var old = previous;
        Paint(c, size, v, changed ? spare : previous, arrows, zooming);
        if (changed) spare = old == cached ? [] : old;
    }

    public void Paint(SKCanvas c, Size size, View v, GraphLink[] links, bool arrows, bool zooming)
    {
        var m = c.TotalMatrix;
        int w = (int)Math.Ceiling(size.Width*m.ScaleX) + 2*Pad;
        int h = (int)Math.Ceiling(size.Height*m.ScaleY) + 2*Pad;
        var device = new View(v.X*m.ScaleX, v.Y*m.ScaleY, v.Scale*m.ScaleX);
        double dx = device.X - camera.X, dy = device.Y - camera.Y;
        if (image != null && (w != image.Width || h != image.Height || camera.Scale != device.Scale ||
            Math.Abs(dx) >= Pad-1 || Math.Abs(dy) >= Pad-1 || arrows != directed || !Matches(links)))
            Clear();
        if (image == null && !zooming && links.Length >= 80 && m.ScaleX == m.ScaleY && m.SkewX == 0 && m.SkewY == 0 &&
            (long)w*h <= 6000000 && CanCache(links))
        {
            using var surface = SKSurface.Create(new SKImageInfo(w, h, SKImageInfo.PlatformColorType, SKAlphaType.Opaque));
            if (surface != null)
            {
                var shifted = device.Shift(new P(Pad, Pad));
                surface.Canvas.Save();
                surface.Canvas.Scale(m.ScaleX);
                Surface.Background(surface.Canvas, new Size(w/m.ScaleX,h/m.ScaleY),
                    v.Shift(new P(Pad/m.ScaleX, Pad/m.ScaleY)), true);
                surface.Canvas.Restore();
                Draw(surface.Canvas, shifted, links, arrows, moving, false);
                image = surface.Snapshot();
                cached = links;
                camera = device;
                directed = arrows;
                dx = dy = 0;
            }
            else Clear();
        }
        previous = links;
        if (image == null)
        {
            Surface.Background(c, size, v, true);
            Draw(c, v, links, arrows, null, false);
            return;
        }
        c.Save();
        c.ResetMatrix();
        float x = m.TransX + (float)dx - Pad, y = m.TransY + (float)dy - Pad;
        using var filter = x == MathF.Round(x) && y == MathF.Round(y) ? null : new SKPaint { FilterQuality = SKFilterQuality.Low };
        c.DrawImage(image, x, y, filter);
        c.Restore();
        if (moving != null) Draw(c, v, links, arrows, moving, true);
    }

    SKPoint[] segments = [];
    void Draw(SKCanvas c, View v, GraphLink[] links, bool directed, bool[]? moving, bool dynamicPass)
    {
        if (links.Length == 0) return;
        c.Save();
        c.Translate((float)v.X, (float)v.Y);
        c.Scale((float)v.Scale);
        using var pen = Ink.Pen(SKColors.White, 2);
        using var fill = new SKPaint { IsAntialias = true };
        using var text = new SKPaint { IsAntialias = true, Color = GoldColor };
        using var path = new SKPath();
        using var arrow = new SKPath();
        using var halo = Ink.Pen(GoldColor.WithAlpha(72), 9);
        var normal = new SKColor(128, 156, 185);
        var active = GoldColor;
        bool batch = !directed && moving == null && links.Length >= 32 && Array.TrueForAll(links, static e => e.Plain);
        if (batch)
        {
            // Batch plain lines in one Skia call. Trim the ends underneath the node outlines.
            int count = 0;
            foreach (ref readonly var link in links.AsSpan())
                if (link.Loop < 0 && link.Bend == 0) count += 2;
            if (segments.Length != count) segments = new SKPoint[count];
            int k = 0;
            for (int i = 0; i < links.Length; i++)
            {
                ref readonly var e = ref links[i];
                if (e.Loop >= 0 || e.Bend != 0) continue;
                var d = e.End - e.Start;
                var trim = d * Math.Min(.45, 21 / Math.Max(1, Len(d)));
                segments[k++] = (e.Start + trim).Sk();
                segments[k++] = (e.End - trim).Sk();
            }
            pen.StrokeWidth = 1.8f;
            pen.StrokeCap = SKStrokeCap.Butt;
            pen.Color = normal;
            if (count > 0) c.DrawPoints(SKPointMode.Lines, segments, pen);
            pen.StrokeCap = SKStrokeCap.Round;
        }
        for (int i = 0; i < links.Length; i++)
        {
            if (moving != null && moving[i] != dynamicPass) continue;
            ref readonly var link = ref links[i];
            if (batch && link.Loop < 0 && link.Bend == 0) continue;
            var shape = LinkCurve.Of(link.Start, link.End, link.Bend, link.Loop, directed);
            pen.Color = link.Tone != null ? Tones.Get(link.Tone) : link.Active ? active : normal;
            pen.StrokeWidth = link.Active ? 3.4f : 1.8f;
            if (!shape.Loop && link.Bend == 0)
            {
                if (link.Active) c.DrawLine(shape.Start.Sk(), shape.End.Sk(), halo);
                c.DrawLine(shape.Start.Sk(), shape.End.Sk(), pen);
            }
            else
            {
                path.Rewind();
                shape.Trace(path);
                if (link.Active) c.DrawPath(path, halo);
                c.DrawPath(path, pen);
            }
            if (directed)
            {
                var d = shape.End - shape.C2;
                d /= Math.Max(.01, Len(d));
                var n = new P(-d.Y, d.X);
                arrow.Rewind();
                arrow.MoveTo((shape.End + 4 * d).Sk());
                arrow.LineTo((shape.End - 7 * d + n * 5).Sk());
                arrow.LineTo((shape.End - 7 * d - n * 5).Sk());
                arrow.Close();
                fill.Color = pen.Color;
                c.DrawPath(arrow, fill);
            }
            if (link.Weight != "")
            {
                var label = GetLabel(link.Weight, false);
                float half = label.HalfWidth + 7;
                var center = shape.Label.Sk();
                var pill = new SKRect(center.X - half, center.Y - 11, center.X + half, center.Y + 11);
                fill.Color = new SKColor(39,54,73);
                c.DrawRoundRect(pill, 7, 7, fill);
                c.DrawText(label.Blob, center.X - label.HalfWidth, center.Y + 4.5f, text);
            }
        }
        c.Restore();
    }
}
