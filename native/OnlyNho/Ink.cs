using System.Runtime.CompilerServices;
using System.Globalization;

namespace OnlyNho;

// Paths and images belong to immutable arrays/strings shared between history snapshots.
// Never change a path that may already be in use by Avalonia's render thread.
static class Ink
{
    static readonly ConditionalWeakTable<P[], SKPath> paths = new();
    static readonly ConditionalWeakTable<string, SKImage> images = new();
    static readonly ConditionalWeakTable<Cut[], SKPath> holes = new();
    static readonly ConditionalWeakTable<double[][], SKPath> clips = new();
    static readonly ConditionalWeakTable<Item, HitMask> regions = new();
    static readonly ConditionalWeakTable<Item, SKPicture> notes = new();

    public static SKPoint Sk(this P p) => new((float)p.X, (float)p.Y);
    public static SKRect Sk(this Rect r) => new((float)r.Left, (float)r.Top, (float)r.Right, (float)r.Bottom);
    public static Rect ToRect(this SKRect r) => new(r.Left, r.Top, r.Width, r.Height);
    public static SKMatrix Sk(this Matrix m) => new((float)m.M11, (float)m.M21, (float)m.M31, (float)m.M12, (float)m.M22, (float)m.M32, 0, 0, 1);
    public static SKImage Image(string src) => images.GetValue(src, static s =>
    {
        using var data = SKData.CreateCopy(Convert.FromBase64String(s[(s.IndexOf(',') + 1)..]));
        using var codec = SKCodec.Create(data) ?? throw new InvalidDataException();
        if ((long)codec.Info.Width * codec.Info.Height > 40000000)
            throw new InvalidDataException();
        return SKImage.FromEncodedData(data) ?? throw new InvalidDataException();
    });
    public static SKPath PathFor(P[] a) => paths.GetValue(a, static points => Curve(points, 0, points.Length - 1));
    public static SKPath Curve(IReadOnlyList<P> points, int first, int end)
    {
        var path = new SKPath();
        path.MoveTo((first == 0 ? points[0] : (points[first] + points[first + 1]) / 2).Sk());
        for (int i = first + 1; i < end; i++)
            path.QuadTo(points[i].Sk(), ((points[i] + points[i + 1]) / 2).Sk());
        if (end == points.Count - 1)
            path.LineTo(points[end].Sk());
        return path;
    }
    public static SKPaint Pen(SKColor color, double width) => new()
    {
        Style = SKPaintStyle.Stroke,
        StrokeWidth = (float)width,
        StrokeCap = SKStrokeCap.Round,
        StrokeJoin = SKStrokeJoin.Round,
        IsAntialias = true,
        Color = color
    };
    public static SKPath Sweep(Cut cut)
    {
        var a = cut.From;
        var b = cut.To;
        double r = cut.Size / 2;
        var p = new SKPath();
        if (cut.Shape == "square")
        {
            double sx = b.X < a.X ? -r : r, sy = b.Y < a.Y ? -r : r;
            P[] v = [a + new P(-sx, -sy), a + new P(sx, -sy), b + new P(sx, -sy), b + new P(sx, sy), b + new P(-sx, sy), a + new P(-sx, sy)];
            if (sx * sy < 0)
                Array.Reverse(v);
            p.AddPoly(v.Select(x => x.Sk()).ToArray(), true);
        }
        else
        {
            var delta = b - a;
            var length = Math.Sqrt(delta.X * delta.X + delta.Y * delta.Y);
            p.AddRoundRect(new SKRect((float)-r, (float)-r, (float)(length + r), (float)r), (float)r, (float)r);
            p.Transform((Matrix.CreateRotation(Math.Atan2(delta.Y, delta.X)) * Matrix.CreateTranslation(a.X, a.Y)).Sk());
        }
        if (cut.Transform != null)
        {
            var m = Item.MatrixOf(cut.Transform);
            p.Transform(m.Sk());
            if (m.M11 * m.M22 < m.M12 * m.M21)
            {
                var reversed = new SKPath();
                reversed.AddPathReverse(p);
                p.Dispose();
                return reversed;
            }
        }
        return p;
    }
    static SKPath Holes(Cut[] cuts) => holes.GetValue(cuts, static list =>
    {
        var all = new SKPath();
        foreach (var cut in list)
        { using var one = Sweep(cut); all.AddPath(one); }
        return all;
    });
    static SKPath Clip(double[][] layer) => clips.GetValue(layer, static list =>
    {
        var path = new SKPath();
        foreach (var r in list)
            path.AddRect(new Rect(r[0], r[1], r[2], r[3]).Sk());
        return path;
    });
    // A long stroke with many self-intersections can turn pairwise path
    // boolean operations into seconds of work per sample. For picking only,
    // index horizontal scanline runs. Display and export stay fully vector.
    public sealed class HitMask
    {
        public readonly SKRegion Region = new();
        public readonly Rect Bounds;
        public readonly double Scale;
        readonly SKMatrix matrix;
        public HitMask(Item item)
        {
            Bounds = item.LocalBounds.Inflate(1);
            Scale = Math.Min(6, Math.Min(16380 / Math.Max(Bounds.Width, Bounds.Height),
                Math.Sqrt(8000000 / (Bounds.Width * Bounds.Height))));
            matrix = (Matrix.CreateTranslation(-Bounds.Left, -Bounds.Top) * Matrix.CreateScale(Scale, Scale)).Sk();
            using var pen = Pen(SKColors.White, item.Width);
            using var path = pen.GetFillPath(PathFor(item.Points!), 2f);
            if (item.Points!.Length == 1)
                path.AddCircle((float)item.Points[0].X, (float)item.Points[0].Y, (float)item.Width / 2);
            path.Transform(matrix);
            Region.SetPath(path);
            void Combine(SKPath other, SKRegionOperation op)
            {
                using var projected = new SKPath();
                other.Transform(matrix, projected);
                using var mask = new SKRegion();
                mask.SetPath(projected, Region);
                Region.Op(mask, op);
            }
            if (item.Cuts is { Length: > 0 })
                Combine(Holes(item.Cuts), SKRegionOperation.Difference);
            if (item.ClipLayers != null)
            foreach (var layer in item.ClipLayers)
                Combine(Clip(layer), SKRegionOperation.Intersect);
        }
        HitMask(HitMask original)
        {
            Bounds = original.Bounds;
            Scale = original.Scale;
            matrix = original.matrix;
            Region.SetRegion(original.Region);
        }

        public HitMask? Subtract(SKPath path, bool owned)
        {
            using var projected = new SKPath();
            path.Transform(matrix, projected);
            using var overlap = new SKRegion();
            if (!overlap.SetPath(projected, Region))
                return null;
            var target = owned ? this : new HitMask(this);
            target.Region.Op(overlap, SKRegionOperation.Difference);
            return target;
        }
        public bool Contains(P p) => Region.Contains((int)Math.Floor((p.X - Bounds.X) * Scale), (int)Math.Floor((p.Y - Bounds.Y) * Scale));
        public bool Touches(SKPath path)
        {
            using var projected = new SKPath();
            path.Transform(matrix, projected);
            using var overlap = new SKRegion();
            return overlap.SetPath(projected, Region);
        }
    }
    public static void Remember(Item before, Item after, HitMask mask)
    {
        regions.Remove(before);
        regions.Add(after, mask);
    }
    public static HitMask Mask(Item item) => regions.GetValue(item, static i => new HitMask(i));
    public static bool Touches(Item item, SKPath local) => Mask(item).Touches(local);
    public static bool Hit(Item item, P world, double radius)
    {
        if (!item.Bounds.Inflate(radius).Contains(world) || !item.Matrix.TryInvert(out var inv))
            return false;
        var p = world * inv;
        if (item.Kind != "ink")
            return item.Box.Contains(p);
        if (Mask(item).Contains(p))
            return true;
        if (item.Cuts != null && Holes(item.Cuts).Contains((float)p.X, (float)p.Y))
            return false;
        using var dot = new SKPath();
        dot.AddCircle((float)world.X, (float)world.Y, (float)radius);
        dot.Transform(inv.Sk());
        return Touches(item, dot);
    }
    public static void DrawItem(SKCanvas canvas, Item item, SKPaint paint)
    {
        canvas.Save();
        var matrix = item.Matrix.Sk();
        if (item.Transform != null)
            canvas.Concat(ref matrix);
        if (item.Kind == "ink")
        {
            if (item.ClipLayers != null)
            foreach (var layer in item.ClipLayers)
                canvas.ClipPath(Clip(layer), SKClipOperation.Intersect, false);
            if (item.Cuts is { Length: > 0 })
                canvas.ClipPath(Holes(item.Cuts), SKClipOperation.Difference, true);
            paint.Color = Tones.Get(item.Color);
            paint.StrokeWidth = (float)item.Width;
            paint.Style = SKPaintStyle.Stroke;
            if (item.Points!.Length == 1)
                canvas.DrawPoint(item.Points[0].Sk(), paint);
            else
                canvas.DrawPath(PathFor(item.Points), paint);
        }
        else if (item.Kind == "table")
        {
            paint.Style = SKPaintStyle.Stroke;
            paint.Color = Tones.Get(item.Color);
            paint.StrokeWidth = (float)item.LineWidth;
            var b = item.Box.Sk();
            canvas.DrawRect(b, paint);
            for (int r = 1; r < item.Rows; r++)
            {
                float y = b.Top + r * b.Height / item.Rows;
                canvas.DrawLine(b.Left, y, b.Right, y, paint);
            }
            for (int c = 1; c < item.Columns; c++)
            {
                float x = b.Left + c * b.Width / item.Columns;
                canvas.DrawLine(x, b.Top, x, b.Bottom, paint);
            }
        }
        else if (item.Kind == "image")
        {
            using var filter = new SKPaint { IsAntialias = true, FilterQuality = SKFilterQuality.Medium };
            canvas.DrawImage(Image(item.Src!), item.Box.Sk(), filter);
        }
        else if (item.Kind == "text")
        {
            canvas.DrawPicture(notes.GetValue(item, RecordText));
        }
        canvas.Restore();
    }
    static SKPicture RecordText(Item item)
    {
        using var recorder = new SKPictureRecorder();
        var b = item.Box.Sk();
        var canvas = recorder.BeginRecording(b);
        canvas.ClipRect(b);
        // A board from another OS can have narrower glyph metrics. Keep the
        // original box and line breaks instead of wrapping off its bottom.
        if (OperatingSystem.IsLinux() && item.FontFamily is "Arial" or "Georgia" or "Consolas")
        {
            var natural = LayoutText(item, null);
            if (natural.Width > item.Width || natural.Height > item.Height)
            {
                float scale = (float)Math.Min(item.Width / natural.Width, item.Height / natural.Height);
                canvas.Scale(scale, scale, b.Left, b.Top);
                item = item with { Width = natural.Width, Height = natural.Height };
            }
        }
        LayoutText(item, canvas);
        return recorder.EndRecording();
    }

    public static Item NewText(string text, string tone) =>
        FitText(new Item { Kind = "text", Text = text, Color = tone, FontFamily = "Consolas" });

    public static Item FitText(Item item)
    {
        var size = LayoutText(item, null);
        return item with { Width = size.Width, Height = size.Height };
    }

    // Use identical grapheme advances for measurement, color runs and export.
    static Size LayoutText(Item item, SKCanvas? canvas)
    {
        var font = item.FontFamily ?? "Inter";
        using var fallback = font == "Inter" || OperatingSystem.IsLinux() ? null :
            SKTypeface.FromFamilyName(!OperatingSystem.IsWindows() && font == "Consolas" ? "monospace" : font);
        var face = fallback ?? font switch
        {
            "Consolas" => Mono.Value,
            "Georgia" => Serif.Value,
            "Arial" => SymbolFace.Value,
            _ => Inter.Value
        };
        using var paint = new SKPaint { Typeface = face, TextSize = item.Size, IsAntialias = true, SubpixelText = true };
        var metrics = paint.FontMetrics;
        bool usingSymbols = false;
        float x = 0, width = 0, line = 0;
        float limit = canvas == null ? float.PositiveInfinity : (float)item.Width - 8;
        var text = item.Text!;
        var parts = StringInfo.GetTextElementEnumerator(text);
        while (parts.MoveNext() && (canvas == null || line + 4 < item.Height))
        {
            string part = parts.GetTextElement();
            if (part == "\r")
                continue;
            bool newline = part.Contains('\n');
            bool needsFallback = part.Length == 1 && part[0] > 127 && !face.ContainsGlyph(part[0])
                && SymbolFace.Value.ContainsGlyph(part[0]);
            if (usingSymbols != needsFallback)
            {
                usingSymbols = needsFallback;
                paint.Typeface = needsFallback ? SymbolFace.Value : face;
            }
            float advance = newline ? 0 : paint.MeasureText(part);
            if (newline || (x > 0 && x + advance > limit))
            {
                x = 0;
                line += 1.35f * item.Size;
                if (newline)
                    continue;
            }
            if (canvas != null)
            {
                paint.Color = Tones.Get(item.TextColors?[parts.ElementIndex] ?? item.Color);
                canvas.DrawText(part, (float)item.X + 4 + x, (float)item.Y + 4 + line - metrics.Ascent, paint);
            }
            x += advance;
            width = Math.Max(width, x);
        }
        return new Size(8 + Math.Ceiling(Math.Max(width, item.Size * .5)),
            8 + Math.Ceiling(line + metrics.Descent - metrics.Ascent));
    }
    internal static readonly Lazy<SKTypeface> SymbolFace = Embedded("DejaVuSans");
    static readonly Lazy<SKTypeface> Mono = Embedded("DejaVuSansMono");
    static readonly Lazy<SKTypeface> Serif = Embedded("DejaVuSerif");
    static Lazy<SKTypeface> Embedded(string name) => new(() =>
    {
        using var stream = Asset("Fonts/" + name + ".ttf");
        return SKTypeface.FromStream(stream);
    });
    static readonly Lazy<SKTypeface> Inter = new(() => TypefaceInter("Regular"));
    public static readonly Lazy<SKTypeface> InterBold = new(() => TypefaceInter("Bold"));
    static SKTypeface TypefaceInter(string weight)
    {
        using var stream = Avalonia.Platform.AssetLoader.Open(new Uri("avares://Avalonia.Fonts.Inter/Assets/Inter-" + weight + ".ttf"));
        return SKTypeface.FromStream(stream);
    }

    public static byte[] Export(Item[] items)
    {
        if (items.Length == 0)
            throw new InvalidDataException();
        var area = Item.Extent(items).Inflate(12);
        double scale = Math.Min(2, Math.Min(8192 / Math.Max(area.Width, area.Height), Math.Sqrt(16777216 / (area.Width * area.Height))));
        using var bitmap = new SKBitmap(Math.Max(1, (int)Math.Ceiling(area.Width * scale)), Math.Max(1, (int)Math.Ceiling(area.Height * scale)));
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Transparent);
        canvas.Scale((float)scale);
        canvas.Translate((float)-area.Left, (float)-area.Top);
        using var pen = Pen(SKColors.White, 1);
        foreach (var item in items)
            DrawItem(canvas, item, pen);
        using var result = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        return result.ToArray();
    }
}
