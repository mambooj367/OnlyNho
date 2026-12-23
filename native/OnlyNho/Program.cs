using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Primitives;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Themes.Fluent;
using Avalonia.VisualTree;
using Avalonia.Interactivity;

namespace OnlyNho;

sealed class App : Application
{
    [STAThread]
    public static void Main(string[] args)
    {
        try
        {
            var builder = AppBuilder.Configure<App>().UsePlatformDetect().WithInterFont();
            if (OperatingSystem.IsLinux()) LinuxDesktop.Configure(builder, args);
            if (OperatingSystem.IsWindows())
                builder.With(new Win32PlatformOptions { DpiAwareness = Win32DpiAwareness.PerMonitorDpiAware });
            builder.StartWithClassicDesktopLifetime(args);
        }
        catch (Exception ex)
        {
            try
            {
                Directory.CreateDirectory(Storage.DirectoryPath);
                File.WriteAllText(Path.Combine(Storage.DirectoryPath, "startup-error.txt"), ex.ToString());
            }
            catch { }
            if (!OperatingSystem.IsLinux()) throw;
            Console.Error.WriteLine(ex.Message);
            Environment.ExitCode = 1;
        }
    }
    public override void Initialize()
    {
        RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Dark;
        Styles.Add(new FluentTheme());
        Styles.Add(new StyleInclude(new Uri("avares://OnlyNho/")) { Source = new Uri("avares://Avalonia.Controls.ColorPicker/Themes/Fluent/Fluent.xaml") });
        Resources["SystemAccentColor"] = Color.Parse(Primary);
    }
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.MainWindow = OperatingSystem.IsLinux() && LinuxDesktop.Bundled &&
                (desktop.Args?.Contains("--install") == true ||
                 Environment.ProcessPath?.EndsWith(".run", StringComparison.OrdinalIgnoreCase) == true)
                ? new LinuxSetup() : new Studio(new Storage(Storage.DirectoryPath));
        base.OnFrameworkInitializationCompleted();
    }
}

sealed class Studio : Window
{
    public readonly BoardPane Pad = new();
    public readonly GraphPane Network = new();
    readonly Border divider = new()
    {
        Cursor = new Cursor(StandardCursorType.SizeWestEast),
        Background = B(Bg),
        Focusable = true,
        Child = new Border { Background = B("#51647C"), Width = 4, Height = 44, VerticalAlignment = V.Center, CornerRadius = new(3) }
    };
    readonly Grid body = new() { ColumnDefinitions = new("*,12,*"), Margin = new(12, 0, 12, 12) };
    readonly Grid root = new() { RowDefinitions = new("66,*") };
    readonly Border header = new();
    readonly Border padFrame, networkFrame;
    Button shortcutsButton = null!, settingsButton = null!;
    bool showingShortcuts;
    readonly Border menu = PanelBox(new Grid(), H.Right, V.Top, 18), toast = PanelBox(new Grid(), H.Center, V.Bottom, 10);
    readonly DispatcherTimer noticeTimer = new() { Interval = TimeSpan.FromSeconds(3) };
    readonly DispatcherTimer saveTimer = new() { Interval = TimeSpan.FromMilliseconds(700) };
    readonly Storage? storage;
    int tab;
    public double Split = .5;
    bool closing, closed;
    double? start;
    double initial;
    bool graphFocus, graphTabHeld;
    public Studio(Storage? store)
    {
        storage = store;
        Title = "OnlyNho";
        Width = 1320;
        Height = 850;
        MinWidth = 810;
        MinHeight = 550;
        Background = B(Bg);
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        // Some X11 and XWayland servers expose screens without marking a primary.
        if ((Screens.Primary ?? Screens.All.FirstOrDefault()) is { } screen)
        {
            // Leave room for the title bar and task bar at 125–200% scale.
            double maxWidth = Math.Max(420, screen.WorkingArea.Width / screen.Scaling - 32);
            double maxHeight = Math.Max(340, screen.WorkingArea.Height / screen.Scaling - 56);
            MinWidth = Math.Min(MinWidth, maxWidth);
            MinHeight = Math.Min(MinHeight, maxHeight);
            Width = Math.Min(Width, maxWidth);
            Height = Math.Min(Height, maxHeight);
        }
        using (var ico = Asset("app.ico"))
            Icon = new WindowIcon(ico);
        Content = root;
        root.Children.Add(header);
        Grid.SetRow(body, 1);
        root.Children.Add(body);
        body.Children.Add(padFrame = Workspace(Pad));
        Grid.SetColumn(divider, 1);
        body.Children.Add(divider);
        networkFrame = Workspace(Network);
        Grid.SetColumn(networkFrame, 2);
        body.Children.Add(networkFrame);
        menu.Margin = new(8, 0, 16, 12);
        toast.Margin = new(10, 0, 10, 94);
        toast.IsHitTestVisible = false;
        foreach (var c in new[] { menu, toast })
        { c.IsVisible = false; Grid.SetRow(c, 1); root.Children.Add(c); }
        noticeTimer.Tick += (_, _) => { noticeTimer.Stop(); Dismiss(toast); };
        Pad.Notice = Notice;
        // Shift + wheel targets the pane under the mouse, even before a click.
        Pad.Board.Cycle += (_, _) => { graphFocus = false; Network.CloseQuick(false); };
        Network.Graph.Cycle += (_, _) => { graphFocus = true; Pad.CloseQuick(false); };
        Pad.Dirty = Network.Dirty = Dirty;
        saveTimer.Tick += async (_, _) => { saveTimer.Stop(); await Save(); };
        try
        {
            if (storage?.Read() is { } state)
            {
                English = state.English;
                Pad.Board.Smooth = state.Smooth;
                Reduced = state.Reduced;
                Split = Math.Clamp(state.Split, .34, .66);
                if (state.Colors is { Length: 6 })
                    Pad.Colors = state.Colors.Select(c => Tones.Valid(c) ? c : null).ToArray();
                Pad.Board.Restore(state.Board);
                Network.Restore(state.Graph);
            }
        }
        catch
        {
            try
            { storage?.PreserveInvalid(); }
            catch { storage = null; }
            Notice(T("Không thể đọc bản nháp cũ.", "Could not read the last draft."));
        }
        Network.Localize();
        divider.PointerEntered += (_, _) => ((Border)divider.Child!).Background = B(Primary);
        divider.PointerExited += (_, _) => ((Border)divider.Child!).Background = B("#51647C");
        divider.PointerPressed += (_, e) =>
        {
            if (e.ClickCount == 2)
            {
                Resize(.5);
                e.Handled = true;
                return;
            }
            start = e.GetPosition(body).X;
            initial = Split;
            e.Pointer.Capture(divider);
            divider.Focus();
            e.Handled = true;
        };
        divider.PointerMoved += (_, e) =>
        {
            if (start.HasValue)
                Resize(initial + (e.GetPosition(body).X - start.Value) / Math.Max(1, body.Bounds.Width - 12));
        };
        divider.PointerCaptureLost += (_, _) => start = null;
        divider.PointerReleased += (_, e) => { start = null; e.Pointer.Capture(null); };
        divider.KeyDown += (_, e) =>
        {
            if (e.Key is Key.Left or Key.Right or Key.Home or Key.End)
            {
                Resize(e.Key switch { Key.Home => .34, Key.End => .66, Key.Left => Split - .03, _ => Split + .03 });
                e.Handled = true;
            }
        };
        AddHandler(PointerPressedEvent, (_, e) =>
        {
            if (e.Source is not Visual v)
                return;
            // Let the trigger handle its own click before treating it as an outside press.
            var trigger = showingShortcuts ? shortcutsButton : settingsButton;
            if (!menu.IsVisualAncestorOf(v) && menu != v && trigger != v && !trigger.IsVisualAncestorOf(v))
                Dismiss(menu);
            if (Pad.IsVisualAncestorOf(v))
                graphFocus = false;
            if (Network.IsVisualAncestorOf(v))
                graphFocus = true;
        }, RoutingStrategies.Tunnel, true);
        AddHandler(KeyDownEvent, (_, e) => Keys(e, false), RoutingStrategies.Tunnel);
        AddHandler(KeyUpEvent, (_, e) => Keys(e, true), RoutingStrategies.Tunnel);
        Deactivated += (_, _) => { graphTabHeld = focusKeyDown = false; Pad.CloseQuick(false); Network.CloseQuick(false); Dismiss(menu); };
        Closing += async (_, e) =>
        {
            if (storage == null || closed)
                return;
            e.Cancel = true;
            if (closing)
                return;
            closing = true;
            saveTimer.Stop();
            Pad.Finish();
            IsEnabled = false;
            if (!await Save())
            {
                IsEnabled = true;
                var confirm = new Window { Title = Title, SizeToContent = SizeToContent.WidthAndHeight, WindowStartupLocation = WindowStartupLocation.CenterOwner };
                var prompt = Col(Label(T("Không thể tự lưu bản nháp.", "Could not save the draft.")),
                    Row(Btn("", "", () => confirm.Close(false), true, T("Quay lại", "Back")),
                        Btn("", "", () => confirm.Close(true), false, T("Đóng không lưu", "Close without saving"))));
                prompt.Margin = new(18);
                confirm.Content = prompt;
                if (!await confirm.ShowDialog<bool>(this))
                { closing = false; return; }
            }
            closed = true;
            Dispatcher.UIThread.Post(Close);
        };
        Closed += (_, _) => { noticeTimer.Stop(); saveTimer.Stop(); };
        SizeChanged += (_, _) => AdaptHeader();
        Header();
        Select(tab);
    }
    void Keys(KeyEventArgs e, bool up)
    {
        if (Network.Previewing && e.Key is Key.LeftShift or Key.RightShift)
        {
            if (up) Network.CloseQuick(true);
            return;
        }
        if (!up && Network.Previewing && e.Key is Key.Enter or Key.Escape)
        {
            Network.CloseQuick(e.Key == Key.Enter);
            e.Handled = true;
            return;
        }
        // Tab is a regular key, so its release must be observed even if focus moved.
        if (up && e.Key is Key.Tab or Key.LeftCtrl or Key.RightCtrl)
            graphTabHeld = false;
        if (!up && e.Key == Key.F1)
        { Options(true); e.Handled = true; return; }
        if (e.Key == Key.F11)
        {
            if (!up && !focusKeyDown)
                SetFocusMode(!focusMode);
            focusKeyDown = !up;
            e.Handled = true;
            return;
        }
        if (!up && e.Key == Key.Escape && UI.Opened(menu))
        { Dismiss(menu); e.Handled = true; return; }
        if (e.Source is Visual v && (v is TextBox or ComboBox || v.FindAncestorOfType<TextBox>() != null || v.FindAncestorOfType<ComboBox>() != null))
        {
            if (!up && e.Key == Key.Escape)
            {
                if (Network.IsVisualAncestorOf(v))
                    e.Handled = Network.KeyEvent(Key.Escape);
                else if (Pad.IsVisualAncestorOf(v) && Pad.Board.Editing == null)
                    e.Handled = Pad.KeyEvent(Key.Escape, 0, false);
            }
            return;
        }
        if (tab == 1 || (tab == 2 && graphFocus && !Pad.Board.Held))
        {
            if (!up && e.Key == Key.Tab && e.KeyModifiers == KeyModifiers.Control)
            {
                graphTabHeld = true;
                e.Handled = true;
            }
            else if (!up)
                e.Handled = Network.KeyEvent(e.Key, e.KeyModifiers, graphTabHeld);
        }
        else
            e.Handled = Pad.KeyEvent(e.Key, e.KeyModifiers, up);
    }
    readonly TranslateTransform marker = new();
    readonly Button[] tabs = new Button[3];
    readonly TextBlock status = Label("", 12);
    readonly Border signal = new() { Width = 7, Height = 7, CornerRadius = new(4) };
    Control? saveStatus;
    bool focusMode, focusKeyDown;
    WindowState previousState;
    readonly Tween focusTransition = new();
    double chrome = 1;

    void SetFocusMode(bool enabled)
    {
        if (focusMode == enabled)
            return;
        if (enabled)
            previousState = WindowState;
        focusMode = enabled;
        Dismiss(menu);
        Pad.FocusMode(enabled);
        Network.FocusMode(enabled);
        WindowState = enabled ? WindowState.FullScreen : previousState;
        double from = chrome, goal = enabled ? 0 : 1;
        focusTransition.Start(root, 230, t =>
        {
            chrome = from + (goal - from) * t;
            SetHeader(header, root.RowDefinitions[0], 66, chrome);
            body.Margin = new Thickness(12 * chrome, 0, 12 * chrome, 12 * chrome);
            foreach (var frame in new[] { padFrame, networkFrame })
            {
                frame.CornerRadius = new CornerRadius(15 * chrome);
                frame.BorderThickness = new Thickness(chrome);
            }
            Pad.HeaderProgress(chrome);
            Network.HeaderProgress(chrome);
        });
    }
    void AdaptHeader()
    {
        if (saveStatus != null)
            saveStatus.IsVisible = Bounds.Width >= 945;
    }
    void Header()
    {
        using var stream = Asset("header.png");
        var logo = new Image
        {
            Source = Avalonia.Media.Imaging.Bitmap.DecodeToWidth(stream, 342),
            Width = 42, Height = 42, Stretch = Stretch.Uniform
        };
        RenderOptions.SetBitmapInterpolationMode(logo, Avalonia.Media.Imaging.BitmapInterpolationMode.HighQuality);
        Avalonia.Automation.AutomationProperties.SetName(logo, "OnlyNho");
        var capsule = new Grid();
        capsule.Children.Add(new Border
        {
            Width = 116, Height = 34, Background = B(Highlight), CornerRadius = new(10),
            HorizontalAlignment = H.Left, RenderTransform = marker
        });
        var nav = Stack(false, 0);
        for (int i = 0; i < tabs.Length; i++)
        {
            int n = i;
            var tabButton = Btn("", new[] { T("Bảng vẽ", "Whiteboard"), T("Đồ thị", "Graph Editor"), T("Không gian tiện ích", "Workspace") }[i], () => Select(n));
            tabButton.Width = 116;
            tabButton.Height = 34;
            tabButton.Resources["ButtonBackgroundPointerOver"] = B("#14FFFFFF");
            nav.Children.Add(tabs[i] = tabButton);
        }
        capsule.Children.Add(nav);
        var selector = new Border
        {
            Child = capsule, Padding = new(4), Background = B(Chrome),
            BorderBrush = B(Line), BorderThickness = new(1), CornerRadius = new(14),
            HorizontalAlignment = H.Center, VerticalAlignment = V.Center
        };
        if (signal.Parent is StackPanel oldStatus)
            oldStatus.Children.Clear();
        saveStatus = Stack(false, 7, signal, status);
        saveStatus.Margin = new(0, 0, 12, 0);
        Tip(saveStatus, T("Bản nháp trên máy", "Draft on this device"));
        var focusButton = Btn("focus", T("Toàn màn hình", "Full screen") + "   F11", () => SetFocusMode(true));
        var actions = Stack(false, 3, saveStatus, focusButton,
            shortcutsButton = Btn("keyboard", T("Phím tắt", "Shortcuts") + "   F1", () => ToggleOptions(true)),
            settingsButton = Btn("gear", T("Cài đặt", "Settings"), () => ToggleOptions(false)));
        var layout = new Grid { ColumnDefinitions = new("*,Auto,*"), Margin = new(18, 0) };
        var left = FitRow(Stack(false, 9, logo, Strong("OnlyNho", 19)));
        left.HorizontalAlignment = H.Left;
        var right = FitRow(actions);
        right.HorizontalAlignment = H.Right;
        Grid.SetColumn(selector, 1);
        Grid.SetColumn(right, 2);
        layout.Children.Add(left);
        layout.Children.Add(selector);
        layout.Children.Add(right);
        header.Child = layout;
        AdaptHeader();
        Tip(divider, T("Kéo để chia lại · Nhấp đúp để chia đều", "Drag to resize · Double-click to center"));
        UpdateTabs(false);
        Status(T("Bản nháp", "Draft"), Subtle);
    }
    void UpdateTabs(bool animate)
    {
        string[] labels = [T("Bảng vẽ", "Board"), T("Đồ thị", "Graph"), T("Chia đôi", "Split")];
        string[] icons = ["draw", "graph", "columns"];
        for (int i = 0; i < tabs.Length; i++)
        {
            string color = i == tab ? Primary : Muted;
            tabs[i].Content = Stack(false, 7, Glyph(icons[i], color, 17), Strong(labels[i], 13, color));
        }
        if (animate)
            SlideTo(marker, tab * 116);
        else
        {
            marker.Transitions = null;
            marker.X = tab * 116;
        }
    }
    void Status(string text, string color)
    {
        status.Text = text;
        signal.Background = B(color);
    }
    public void Select(int next)
    {
        Pad.Board.Cancel();
        Network.Graph.Cancel();
        Pad.Finish();
        Pad.CloseQuick(false);
        Network.CloseQuick(false);
        Dismiss(menu);
        graphTabHeld = false;
        tab = next;
        graphFocus = tab == 1;
        padFrame.IsVisible = tab != 1;
        networkFrame.IsVisible = tab != 0;
        divider.IsVisible = tab == 2;
        body.ColumnDefinitions[1].Width = new GridLength(tab == 2 ? 12 : 0);
        Resize(Split);
        Pad.Refresh();
        UpdateTabs(true);
        if (tab != 0)
            Network.Graph.Wake();
        (graphFocus ? (Control)Network.Graph : Pad.Board).Focus();
    }
    void Resize(double value)
    {
        Split = Math.Clamp(value, .34, .66);
        body.ColumnDefinitions[0].Width = tab == 1 ? new GridLength(0) : new GridLength(Split, GridUnitType.Star);
        body.ColumnDefinitions[2].Width = tab == 0 ? new GridLength(0) : new GridLength(1 - Split, GridUnitType.Star);
        Dirty();
    }
    void Notice(string message)
    {
        toast.Child = Label(message, 13, TextColor);
        Reveal(toast, 6);
        toast.IsHitTestVisible = false;
        noticeTimer.Stop();
        noticeTimer.Start();
    }
    void ToggleOptions(bool shortcuts)
    {
        if (UI.Opened(menu) && showingShortcuts == shortcuts)
            Dismiss(menu);
        else
            Options(shortcuts);
    }
    void Options(bool shortcuts)
    {
        showingShortcuts = shortcuts;
        var content = Stack(true, 13);
        content.Width = 330;
        // Fluent overlays its scrollbar on the content, including the wide hover state.
        content.Margin = new Thickness(0, 0, 20, 0);
        content.Children.Add(Ends(Strong(shortcuts ? T("Phím tắt", "Shortcuts") : T("Cài đặt", "Settings"), 18),
            Btn("close", T("Đóng", "Close"), () => Dismiss(menu))));
        if (shortcuts)
        {
            void Shortcut(string keys, string vi, string en)
            {
                var key = new Border { CornerRadius = new(6), Padding = new(7, 4), Background = B(Bg), Child = Strong(keys, 12, Primary) };
                content.Children.Add(Ends(Label(T(vi, en), 13, TextColor), key));
            }
            Shortcut("Shift + 1 … 4", "Đổi công cụ", "Change tool");
            Shortcut(T("Shift + cuộn", "Shift + wheel"), "Chọn nhanh", "Quick tools");
            Shortcut("Ctrl + (+)", "Bật/tắt chọn nhiều", "Toggle multi-select");
            Shortcut(T("Ctrl + nhấp", "Ctrl + click"), "Thêm hoặc bỏ chọn", "Toggle selection");
            Shortcut("Ctrl + / −", "Cỡ bút hoặc tẩy", "Brush or eraser size");
            Shortcut(T("Shift + vẽ", "Shift + draw"), "Đường thẳng", "Straight line");
            Shortcut(T("Shift + tẩy", "Shift + erase"), "Xóa cả nét", "Whole stroke");
            Shortcut(T("Chuột giữa", "Middle mouse"), "Kéo bảng", "Pan");
            Shortcut("Ctrl + Shift + S", "Xuất PNG", "Export PNG");
            Shortcut("Ctrl + M", "Ký hiệu toán học khi gõ chữ", "Math symbols while typing");
            Shortcut("Ctrl + Enter", "Lưu ô chữ", "Apply text");
            Shortcut("Tab / Shift + Tab", "Chọn đỉnh hoặc cạnh", "Traverse graph");
            Shortcut(T("Kéo chuột trái", "Left drag"), "Con trỏ chọn vùng", "Pointer selection");
            Shortcut("Ctrl + A", "Chọn toàn bộ đồ thị", "Select entire graph");
            Shortcut("Ctrl + Shift + A", "Chọn mọi đỉnh", "Select all vertices");
            Shortcut("Ctrl + Tab + A", "Chọn mọi cạnh", "Select all edges");
            Shortcut("L", "Khóa hoặc mở khóa đỉnh đã chọn", "Toggle selected locks");
            Shortcut("Del", "Xóa vùng chọn", "Delete selection");
            Shortcut("F11", "Bật hoặc tắt toàn màn hình", "Toggle full screen");
        }
        else
        {
            var language = Choices(["Tiếng Việt", "English"], English ? "English" : "Tiếng Việt", s =>
            {
                English = s == "English";
                Dismiss(menu);
                Header();
                Pad.Refresh(true);
                Network.Localize();
                Dirty();
            }, 148);
            content.Children.Add(Ends(Label(T("Ngôn ngữ", "Language"), 13, TextColor), language));
            var smooth = new CheckBox { Content = T("Làm mượt nét vẽ", "Smooth pen strokes"), IsChecked = Pad.Board.Smooth, FontSize = 13 };
            smooth.IsCheckedChanged += (_, _) => { Pad.Board.Smooth = smooth.IsChecked == true; Dirty(); };
            content.Children.Add(smooth);
            var reduce = new CheckBox { Content = T("Giảm chuyển động", "Reduce motion"), IsChecked = Reduced, FontSize = 13 };
            reduce.IsCheckedChanged += (_, _) => { Reduced = reduce.IsChecked == true; Dirty(); };
            content.Children.Add(reduce);
            content.Children.Add(new Border { Height = 1, Background = B(Line) });
            content.Children.Add(Strong(OperatingSystem.IsLinux() ? "OnlyNho    3.1.1 Linux Preview" : "OnlyNho    3.1.1", 14));
            if (OperatingSystem.IsLinux() && LinuxDesktop.Bundled)
            {
                string title = T("Quản lý cài đặt Linux", "Manage Linux installation");
                content.Children.Add(Btn("download", title, async () =>
                {
                    if (!OperatingSystem.IsLinux()) return;
                    Dismiss(menu);
                    try { await new LinuxSetup { WindowStartupLocation = WindowStartupLocation.CenterOwner }.ShowDialog(this); }
                    catch { Notice(T("Không thể mở bộ cài.", "Cannot open setup.")); }
                }, false, title));
            }
            content.Children.Add(Label(T("Cập nhật thủ công.", "Updates are manual.")));
            content.Children.Add(Btn("book", "Licenses", async () =>
            {
                using var stream = Asset("Notices.txt");
                using var reader = new StreamReader(stream);
                var dialog = new Window
                {
                    Title = T("Giấy phép thư viện", "Licenses"),
                    Width = Math.Min(650, Bounds.Width),
                    Height = Math.Min(525, Bounds.Height),
                    WindowStartupLocation = WindowStartupLocation.CenterOwner,
                    Content = new TextBox { Text = reader.ReadToEnd(), IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, FontSize = 12 }
                };
                await dialog.ShowDialog(this);
            }, false, T("Giấy phép thư viện", "Licenses")));
        }
        menu.Child = new ScrollViewer { Content = content, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        Reveal(menu);
    }
    int revision;
    void Dirty()
    {
        if (storage == null || closing)
            return;
        if (!saveTimer.IsEnabled)
            Status(T("Đang lưu", "Saving"), Gold);
        revision++;
        saveTimer.Stop();
        saveTimer.Start();
    }
    public Session Snapshot() => new(Pad.Draft(), Network.State(), tab, Split, English, Reduced, Pad.Colors.ToArray(), Pad.Board.Smooth);
    async Task<bool> Save()
    {
        if (storage == null)
            return true;
        int current = revision;
        try
        {
            await storage.Save(Snapshot());
            if (current == revision)
                Status(T("Đã lưu nháp", "Draft saved"), Primary);
            return true;
        }
        catch
        {
            Status(T("Lỗi lưu nháp", "Save failed"), "#FF8896");
            Notice(T("Không thể lưu bản nháp. Hãy lưu tệp riêng.", "Cannot save draft. Save a separate file."));
            return false;
        }
    }
}
