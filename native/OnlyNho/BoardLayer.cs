namespace OnlyNho;

sealed record BoardPatch(Item[] Before, Item[] After, Rect Area);

// Render thread only. Keep finished strokes at device resolution. Never
// rescale the bitmap, even on a fractional-DPI monitor or across a zoom.
sealed class BoardLayer
{
    SKSurface? surface;
    SKImage? snapshot;
    Item[]? previous;
    (Size, float, float, float, float, double) key;
    View camera;

    static void Draw(SKCanvas c, Size size, View v, Item[] items, int start, Rect? exposed = null)
    {
        if (start == 0)
            Surface.Background(c, size, v, false);
        c.Save();
        c.Translate((float)v.X, (float)v.Y);
        c.Scale((float)v.Scale);
        using var pen = Ink.Pen(SKColors.White, 1);
        var area = exposed ?? new Rect(size);
        var visible = new Rect(v.World(area.TopLeft), v.World(area.BottomRight)).Inflate(2 / v.Scale);
        for (int i = start; i < items.Length; i++)
        {
            var item = items[i];
            if (visible.Intersects(item.Bounds.Inflate(item.LineWidth)))
                Ink.DrawItem(c, item, pen);
        }
        c.Restore();
    }
    // Show partial erasure by restoring the paper and all non-ink layers
    // through one world-space stencil. Never rebuild every cut path per frame.
    EraseTrail? rendered;
    SKPath? stencil;
    public void Preview(SKCanvas c, Size size, View view, Item[] items, EraseTrail? preview)
    {
        if (preview == null)
        {
            stencil?.Dispose();
            stencil = null;
            rendered = null;
            return;
        }
        if (preview != rendered)
        {
            // Winding is consistent across all cuts, so their order is immaterial.
            var first = preview;
            while (first != null && first != rendered)
                first = first.Previous;
            stencil ??= new SKPath();
            if (first == null)
                stencil.Reset();
            for (var step = preview; step != first; step = step!.Previous)
            {
                using var sweep = Ink.Sweep(step!.Cut);
                stencil.AddPath(sweep);
            }
            rendered = preview;
        }
        c.Save();
        var matrix = c.TotalMatrix;
        c.Translate((float)view.X, (float)view.Y);
        c.Scale((float)view.Scale);
        c.ClipPath(stencil, SKClipOperation.Intersect, true);
        c.SetMatrix(matrix);
        Surface.Background(c, size, view, false);
        c.Translate((float)view.X, (float)view.Y);
        c.Scale((float)view.Scale);
        using var pen = Ink.Pen(SKColors.White, 1);
        foreach (var item in items)
            if (item.Kind != "ink")
                Ink.DrawItem(c, item, pen);
        c.Restore();
    }

    // Sample the original snapshot at subpixel offsets during motion only.
    bool TryPan(SKCanvas c, Size size, View v, Item[] items, SKMatrix m, int width, int height, float ox, float oy)
    {
        if (surface == null || snapshot == null)
            return false;
        double x = (v.X - camera.X) * m.ScaleX, y = (v.Y - camera.Y) * m.ScaleY;
        if (Math.Abs(x) >= width - 1 || Math.Abs(y) >= height - 1)
            return false;
        c.Save();
        c.ResetMatrix();
        c.Translate(ox, oy);
        // Keep partially covered edge pixels out of the filtered area.
        int left = x > 0 ? (int)Math.Ceiling(x + m.TransX) : 0;
        int top = y > 0 ? (int)Math.Ceiling(y + m.TransY) : 0;
        int right = x < 0 ? (int)Math.Floor(x + size.Width * m.ScaleX + m.TransX) : width;
        int bottom = y < 0 ? (int)Math.Floor(y + size.Height * m.ScaleY + m.TransY) : height;
        c.Save();
        c.ClipRect(new SKRect(left, top, right, bottom));
        if (x == Math.Round(x) && y == Math.Round(y))
            c.DrawImage(snapshot, (float)x, (float)y);
        else
        {
            using var filter = new SKPaint { FilterQuality = SKFilterQuality.Low };
            c.DrawImage(snapshot, (float)x, (float)y, filter);
        }
        c.Restore();
        void Redraw(int l, int t, int r, int b)
        {
            c.Save();
            c.ClipRect(new SKRect(l, t, r, b));
            c.Translate(m.TransX, m.TransY);
            c.Scale(m.ScaleX, m.ScaleY);
            Draw(c, size, v, items, 0, new Rect((l - m.TransX) / m.ScaleX, (t - m.TransY) / m.ScaleY, (r - l) / m.ScaleX, (b - t) / m.ScaleY));
            c.Restore();
        }
        if (left > 0) Redraw(0, 0, left, height);
        if (right < width) Redraw(right, 0, width, height);
        if (top > 0) Redraw(left, 0, right, top);
        if (bottom < height) Redraw(left, bottom, right, height);
        c.Restore();
        return true;
    }
    // Skia can round antialias coverage at the edge of a hard clip. Rasterize
    // with a guard band and copy only the interior at integral device pixels.
    static bool Repaint(SKCanvas canvas, Size size, View view, Item[] items, Rect area, SKMatrix m, int width, int height)
    {
        var dirty = view.Screen(area).Inflate(3);
        int left = (int)Math.Clamp(Math.Floor(dirty.Left * m.ScaleX + m.TransX), 0, width);
        int top = (int)Math.Clamp(Math.Floor(dirty.Top * m.ScaleY + m.TransY), 0, height);
        int right = (int)Math.Clamp(Math.Ceiling(dirty.Right * m.ScaleX + m.TransX), 0, width);
        int bottom = (int)Math.Clamp(Math.Ceiling(dirty.Bottom * m.ScaleY + m.TransY), 0, height);
        if (right <= left || bottom <= top)
            return true;
        int w = right - left, h = bottom - top;
        if ((long)w * h > (long)width * height / 2)
            return false;
        const int pad = 4;
        using var buffer = SKSurface.Create(new SKImageInfo(w + 2 * pad, h + 2 * pad));
        if (buffer == null)
            return false;
        m.TransX += pad - left;
        m.TransY += pad - top;
        buffer.Canvas.SetMatrix(m);
        Draw(buffer.Canvas, size, view, items, 0, dirty);
        using var patch = buffer.Snapshot();
        canvas.Save();
        canvas.ResetMatrix();
        canvas.ClipRect(new SKRect(left, top, right, bottom));
        canvas.DrawImage(patch, left - pad, top - pad);
        canvas.Restore();
        return true;
    }

    void Clear()
    {
        snapshot?.Dispose();
        snapshot = null;
        surface?.Dispose();
        surface = null;
        previous = null;
    }
    public void Paint(SKCanvas target, Size size, View v, Item[] items, bool stable, bool panning = false, BoardPatch? patch = null)
    {
        var m = target.TotalMatrix;
        var ox = MathF.Floor(m.TransX);
        var oy = MathF.Floor(m.TransY);
        m.TransX -= ox;
        m.TransY -= oy;
        int width = (int)Math.Ceiling(size.Width * m.ScaleX + m.TransX);
        int height = (int)Math.Ceiling(size.Height * m.ScaleY + m.TransY);
        if (items.Length == 0 || !stable || width < 1 || height < 1 || m.SkewX != 0 || m.SkewY != 0 || (long)width * height > 16000000)
        {
            if (stable)
                Clear();
            Draw(target, size, v, items, 0);
            return;
        }
        var next = (size, m.ScaleX, m.ScaleY, m.TransX, m.TransY, v.Scale);
        if (next != key)
        {
            Clear();
            key = next;
        }
        // Always reference the original snapshot, never a shifted copy.
        // The first stationary frame re-rasterizes the vector paths.
        if (panning && previous == items && TryPan(target, size, v, items, m, width, height, ox, oy))
            return;
        if (camera != v)
        { previous = null; camera = v; }
        if (previous != items)
        {
            int start = 0;
            if (previous != null && items.Length > previous.Length)
            {
                // Array elements are immutable. Only append if every prefix
                // reference matches, including after undo, load and erase.
                while (start < previous.Length && ReferenceEquals(previous[start], items[start]))
                    start++;
                if (start != previous.Length)
                    start = 0;
            }
            snapshot?.Dispose();
            snapshot = null;
            surface ??= SKSurface.Create(new SKImageInfo(width, height));
            if (surface == null)
            { Draw(target, size, v, items, 0); return; }
            var c = surface.Canvas;
            c.SetMatrix(m);
            // Only patch the exact snapshot that was on screen before this
            // edit. Skipped frames, undo, zoom and DPI changes use a full draw.
            bool updated = patch != null && previous == patch.Before && items == patch.After &&
                patch.Area.Width > 0 && Repaint(c, size, v, items, patch.Area, m, width, height);
            if (!updated)
            {
                if (start == 0)
                    c.Clear(SKColors.Transparent);
                Draw(c, size, v, items, start);
            }
            snapshot = surface.Snapshot();
            previous = items;
        }
        target.Save();
        target.ResetMatrix();
        target.DrawImage(snapshot, ox, oy);
        target.Restore();
    }
}
