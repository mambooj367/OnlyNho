using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using Avalonia.Platform;

namespace Mambo;

// Draw in Avalonia logical coordinates. The Skia lease already carries the
// monitor scale, so pointer coordinates need no extra DPI conversion.
sealed class SkiaFrame(Rect bounds, Action<SKCanvas> draw) : ICustomDrawOperation
{
    public Rect Bounds => bounds;
    public bool HitTest(P p) => bounds.Contains(p);
    public bool Equals(ICustomDrawOperation? other) => false;
    public void Dispose() { }
    public void Render(ImmediateDrawingContext context)
    {
        if (context.TryGetFeature<ISkiaSharpApiLeaseFeature>() is not { } feature)
            return;
        using var lease = feature.Lease();
        var canvas = lease.SkCanvas;
        int count = canvas.Save();
        try
        { canvas.ClipRect(bounds.Sk()); draw(canvas); }
        finally { canvas.RestoreToCount(count); }
    }
}

abstract class Surface : Control
{
    protected Surface() { Focusable = true; ClipToBounds = true; }
    public View View = View.Default;
    public Action Change = () => { };
    public Action<int> ShowZoom = _ => { };
    public P Center => new(Bounds.Width / 2, Bounds.Height / 2);
    public Rect Area => new(Bounds.Size);
    public bool Held => pointer != null;
    IPointer? pointer;
    double target;
    protected bool Zooming => target != 0;
    P anchor;
    bool queued;
    TimeSpan? last;
    protected virtual double Min => .12;
    protected virtual double Max => 5;
    internal abstract Action<SKCanvas> Snapshot();
    protected abstract void Start(P at, bool middle, KeyModifiers mods, int clicks);
    protected abstract void Move(P at, KeyModifiers mods);
    protected abstract void Stop(P at, KeyModifiers mods, bool cancel);
    protected virtual void Hover(P? at) { }
    protected virtual bool Wheel(P at, double delta, KeyModifiers mods) => false;
    public override void Render(DrawingContext ctx)
    {
        ctx.DrawRectangle(Brushes.Transparent, null, Area);
        ctx.Custom(new SkiaFrame(Area, Snapshot()));
    }
    public void SetView(View v)
    {
        target = 0;
        last = null;
        View = v;
        ChangedView();
    }
    protected void ChangedView()
    {
        ShowZoom((int)Math.Round(View.Scale * 100));
        InvalidateVisual();
        Change();
    }
    protected virtual P AnchorFor(P p) => p;
    public void Zoom(P at, double factor)
    {
        if (Held)
            return;
        anchor = AnchorFor(at);
        target = Math.Clamp((target == 0 ? View.Scale : target) * factor, Min, Max);
        if (Reduced || TopLevel.GetTopLevel(this) is not { } root)
        { SetView(View.At(anchor, target)); return; }
        if (!queued)
        { queued = true; root.RequestAnimationFrame(Animate); }
    }
    void Animate(TimeSpan now)
    {
        queued = false;
        if (target == 0)
            return;
        var remaining = Math.Log(target / View.Scale);
        if (Math.Abs(remaining) < .001 || TopLevel.GetTopLevel(this) is not { } root)
        { SetView(View.At(anchor, target)); return; }
        var ms = last is { } when ? Math.Clamp((now - when).TotalMilliseconds, 2, 60) : 16;
        last = now;
        View = View.At(anchor, View.Scale * Math.Exp(remaining * (1 - Math.Exp(-ms / 48))));
        ChangedView();
        queued = true;
        root.RequestAnimationFrame(Animate);
    }
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        if (!Held && e.Delta.Y != 0)
        {
            var at = e.GetPosition(this);
            if (!Wheel(at, e.Delta.Y, e.KeyModifiers) && !Ctrl(e.KeyModifiers))
                Zoom(at, Math.Exp(Math.Clamp(.13 * e.Delta.Y, -.45, .45)));
        }
        e.Handled = true;
    }
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        var p = e.GetCurrentPoint(this);
        if (Held || (!p.Properties.IsLeftButtonPressed && !p.Properties.IsMiddleButtonPressed))
            return;
        Focus();
        target = 0;
        last = null;
        pointer = e.Pointer;
        pointer.Capture(this);
        Start(p.Position, p.Properties.IsMiddleButtonPressed, e.KeyModifiers, e.ClickCount);
        e.Handled = true;
    }
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        if (pointer == e.Pointer)
        {
            var samples = e.GetIntermediatePoints(this);
            foreach (var p in samples)
                Move(p.Position, e.KeyModifiers);
            if (samples.Count == 0 || samples[^1].Position != e.GetPosition(this))
                Move(e.GetPosition(this), e.KeyModifiers);
        }
        if (!Held || pointer == e.Pointer)
            Hover(e.GetPosition(this));
    }
    protected override void OnPointerExited(PointerEventArgs e) => Hover(null);
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        if (pointer != e.Pointer)
            return;
        pointer = null;
        Stop(e.GetPosition(this), e.KeyModifiers, false);
        e.Pointer.Capture(null);
        e.Handled = true;
    }
    public void Cancel()
    {
        if (pointer is not { } p)
            return;
        pointer = null;
        Stop(default, 0, true);
        p.Capture(null);
    }
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        if (pointer == e.Pointer)
        { pointer = null; Stop(default, 0, true); }
    }
    internal static void Background(SKCanvas c, Size size, View v, bool graph)
    {
        using var paint = new SKPaint { Color = graph ? new SKColor(24, 20, 39) : new SKColor(18, 15, 27) };
        c.DrawRect(0, 0, (float)size.Width, (float)size.Height, paint);
        double step = (graph ? 22 : 28) * v.Scale;
        while (step < 12)
            step *= 2;
        paint.Color = new SKColor(57, 46, 81);
        paint.StrokeWidth = 1.65f;
        paint.StrokeCap = SKStrokeCap.Round;
        paint.IsAntialias = true;
        double x0 = (v.X + step / 2) % step, y0 = (v.Y + step / 2) % step;
        int nx = (int)Math.Ceiling((size.Width - x0) / step);
        if (nx <= 0)
            return;
        var row = new SKPoint[nx];
        for (int x = 0; x < nx; x++)
            row[x] = new SKPoint((float)(x0 + x * step), 0);
        c.Save();
        c.Translate(0, (float)y0);
        for (double y = y0; y < size.Height; y += step)
        {
            c.DrawPoints(SKPointMode.Points, row, paint);
            c.Translate(0, (float)step);
        }
        c.Restore();
    }
}
