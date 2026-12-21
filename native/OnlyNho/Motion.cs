namespace OnlyNho;

// Only the latest transition can commit its final frame, even on rapid reversals.
sealed class Tween
{
    int revision;
    public void Cancel() => revision++;

    public void Start(Control owner, int milliseconds, Action<double> apply)
    {
        int token = ++revision;
        if (UI.Reduced || !owner.IsEffectivelyVisible || TopLevel.GetTopLevel(owner) is not { } root)
        {
            apply(1);
            return;
        }
        TimeSpan? start = null;
        void Frame(TimeSpan now)
        {
            if (token != revision) return;
            start ??= now;
            double t = UI.Reduced || !owner.IsEffectivelyVisible ? 1 :
                Math.Clamp((now - start.Value).TotalMilliseconds / milliseconds, 0, 1);
            apply(1 - Math.Pow(1 - t, 3));
            if (t < 1 && token == revision) root.RequestAnimationFrame(Frame);
        }
        apply(0);
        root.RequestAnimationFrame(Frame);
    }
}
