namespace OnlyNho;

readonly record struct ToolInfo(string Icon, string Caption, string Tip);

// Both selectors preview the same tool, without committing until Shift is released.
sealed class ToolStrip(bool vertical, bool expanded, Func<int, ToolInfo> describe,
    double expandedWidth = 86, string highlight = Highlight, string active = Primary, int dividerBefore = -1) : Grid
{
    readonly TranslateTransform marker = new();
    readonly Dictionary<int, (Button Button, double Offset)> buttons = [];
    int selected = -1;
    public void Build(IEnumerable<int> order, Action<int> select, int initial)
    {
        double width = expanded ? expandedWidth : 36;
        var row = Stack(vertical, 3);
        double offset = 0;
        foreach (int i in order)
        {
            if (!vertical && i == dividerBefore)
            {
                row.Children.Add(Rule());
                offset += 14;
            }
            var button = Btn("", describe(i).Tip, () => select(i));
            button.Width = width;
            button.Padding = new(0);
            button.Resources["ButtonBackgroundPointerOver"] = B("#14FFFFFF");
            buttons.Add(i, (button, offset));
            row.Children.Add(button);
            offset += (vertical ? 36 : width) + 3;
        }
        Children.Add(new Border
        {
            Width = width, Height = 36, Background = B(highlight), CornerRadius = new(9),
            HorizontalAlignment = H.Left, VerticalAlignment = V.Top, RenderTransform = marker
        });
        Children.Add(row);
        HighlightTool(initial);
    }
    public void HighlightTool(int index)
    {
        if (index == selected)
            return;
        var offset = buttons[index].Offset;
        if (selected < 0)
        {
            if (vertical) marker.Y = offset;
            else marker.X = offset;
        }
        else
            SlideTo(marker, offset, vertical);
        foreach (var (i, entry) in buttons)
        {
            if (selected >= 0 && i != selected && i != index)
                continue;
            string color = i == index ? active : Muted;
            var tool = describe(i);
            var icon = Glyph(tool.Icon, color, 19);
            entry.Button.Content = expanded ? Stack(false, 7, icon, Strong(tool.Caption, 12.5, color)) : icon;
        }
        selected = index;
    }
}
