namespace Mambo;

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
    // Shift only by an exact number of physical pixels. Paint the strips
    // exposed at the edges with fresh geometry, without filtering the ink.
    bool TryPan(SKCanvas c, Size size, View v, Item[] items, SKMatrix m, int width, int height, float ox, float oy)
    {
        if (surface == null || snapshot == null || m.TransX != 0 || m.TransY != 0)
            return false;
        double x = (v.X - camera.X) * m.ScaleX, y = (v.Y - camera.Y) * m.ScaleY;
        int dx = (int)Math.Round(x), dy = (int)Math.Round(y);
        if (Math.Abs(x - dx) > .0001 || Math.Abs(y - dy) > .0001 || Math.Abs(x) >= width || Math.Abs(y) >= height)
            return false;
        c.Save();
        c.ResetMatrix();
        c.Translate(ox, oy);
        c.DrawImage(snapshot, dx, dy);
        void Redraw(int l, int t, int r, int b)
        {
            c.Save();
            c.ClipRect(new SKRect(l, t, r, b));
            c.Scale(m.ScaleX, m.ScaleY);
            Draw(c, size, v, items, 0, new Rect(l / m.ScaleX, t / m.ScaleY, (r - l) / m.ScaleX, (b - t) / m.ScaleY));
            c.Restore();
        }
        if (dx != 0)
            Redraw(dx > 0 ? 0 : width + dx, 0, dx > 0 ? dx : width, height);
        if (dy != 0)
            Redraw(0, dy > 0 ? 0 : height + dy, width, dy > 0 ? dy : height);
        c.Restore();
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
    public void Paint(SKCanvas target, Size size, View v, Item[] items, bool stable, bool panning = false)
    {
        var m = target.TotalMatrix;
        var ox = MathF.Floor(m.TransX);
        var oy = MathF.Floor(m.TransY);
        m.TransX -= ox;
        m.TransY -= oy;
        int width = (int)Math.Ceiling(size.Width * m.ScaleX + m.TransX);
        int height = (int)Math.Ceiling(size.Height * m.ScaleY + m.TransY);
        if (items.Length < 96 || !stable || width < 1 || height < 1 || m.SkewX != 0 || m.SkewY != 0 || (long)width * height > 16000000)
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
            if (start == 0)
                c.Clear(SKColors.Transparent);
            c.SetMatrix(m);
            Draw(c, size, v, items, start);
            snapshot = surface.Snapshot();
            previous = items;
        }
        target.Save();
        target.ResetMatrix();
        target.DrawImage(snapshot, ox, oy);
        target.Restore();
    }
}
