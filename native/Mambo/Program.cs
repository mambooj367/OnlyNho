using System.Text;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Primitives;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Themes.Fluent;
using Avalonia.VisualTree;
using Avalonia.Interactivity;

namespace Mambo;

sealed class App : Application
{
    [STAThread]
    public static void Main(string[] args)
    {
        try
        {
            AppBuilder.Configure<App>().UsePlatformDetect().WithInterFont()
                .With(new Win32PlatformOptions { DpiAwareness = Win32DpiAwareness.PerMonitorDpiAware })
                .StartWithClassicDesktopLifetime(args);
        }
        catch (Exception ex)
        {
            try
            {
                Directory.CreateDirectory(Storage.DirectoryPath);
                File.WriteAllText(Path.Combine(Storage.DirectoryPath, "startup-error.txt"), ex.ToString());
            }
            catch { }
            throw;
        }
    }
    public override void Initialize()
    {
        RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Dark;
        Styles.Add(new FluentTheme());
        Styles.Add(new StyleInclude(new Uri("avares://MamboOJ-Utilities/")) { Source = new Uri("avares://Avalonia.Controls.ColorPicker/Themes/Fluent/Fluent.xaml") });
        Resources["SystemAccentColor"] = Color.Parse(Primary);
    }
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.MainWindow = new Studio(new Storage(Storage.DirectoryPath));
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
        Background = B("#181426"),
        Focusable = true,
        Child = new Border { Background = B("#514268"), Width = 3, Height = 48, VerticalAlignment = V.Center, CornerRadius = new(3) }
    };
    readonly Grid body = new() { ColumnDefinitions = new("*,8,*") };
    readonly Grid root = new() { RowDefinitions = new("52,*") };
    readonly Border header = new() { Background = B(PanelColor), BorderBrush = B(Line), BorderThickness = new Thickness(0, 0, 0, 1) };
    readonly Border menu = PanelBox(new Grid(), H.Right, V.Top, 12), toast = PanelBox(new Grid(), H.Center, V.Bottom, 10);
    readonly DispatcherTimer noticeTimer = new() { Interval = TimeSpan.FromSeconds(3) };
    readonly DispatcherTimer saveTimer = new() { Interval = TimeSpan.FromMilliseconds(700) };
    readonly Storage? storage;
    int tab = 2;
    public double Split = .5;
    bool closing, closed;
    double? start;
    double initial;
    bool graphFocus;
    public Studio(Storage? store)
    {
        storage = store;
        Title = "MamboOJ Utilities";
        Width = 1320;
        Height = 850;
        MinWidth = 810;
        MinHeight = 550;
        Background = B(Bg);
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        if (Screens.Primary is { } screen)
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
        body.Children.Add(Pad);
        Grid.SetColumn(divider, 1);
        body.Children.Add(divider);
        Grid.SetColumn(Network, 2);
        body.Children.Add(Network);
        menu.Margin = new(0, 4, 12, 0);
        toast.Margin = new(10, 0, 10, 144);
        toast.IsHitTestVisible = false;
        foreach (var c in new[] { menu, toast })
        { c.IsVisible = false; Grid.SetRow(c, 1); root.Children.Add(c); }
        noticeTimer.Tick += (_, _) => { noticeTimer.Stop(); toast.IsVisible = false; };
        Pad.Notice = Notice;
        Pad.Dirty = Network.Dirty = Dirty;
        saveTimer.Tick += async (_, _) => { saveTimer.Stop(); await Save(); };
        try
        {
            if (storage?.Read() is { } state)
            {
                English = state.English;
                Reduced = state.Reduced;
                tab = Math.Clamp(state.Tab, 0, 2);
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
        divider.PointerPressed += (_, e) =>
        {
            start = e.GetPosition(body).X;
            initial = Split;
            e.Pointer.Capture(divider);
            divider.Focus();
            e.Handled = true;
        };
        divider.PointerMoved += (_, e) =>
        {
            if (start.HasValue)
                Resize(initial + (e.GetPosition(body).X - start.Value) / Math.Max(1, body.Bounds.Width - 8));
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
            if (!menu.IsVisualAncestorOf(v) && menu != v)
                menu.IsVisible = false;
            if (Pad.IsVisualAncestorOf(v))
                graphFocus = false;
            if (Network.IsVisualAncestorOf(v))
                graphFocus = true;
        }, RoutingStrategies.Tunnel, true);
        AddHandler(KeyDownEvent, (_, e) => Keys(e, false), RoutingStrategies.Tunnel);
        AddHandler(KeyUpEvent, (_, e) => Keys(e, true), RoutingStrategies.Tunnel);
        Deactivated += (_, _) => { Pad.CloseQuick(false); menu.IsVisible = false; };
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
        Select(tab);
    }
    void Keys(KeyEventArgs e, bool up)
    {
        if (!up && e.Key == Key.Escape && menu.IsVisible)
        { menu.IsVisible = false; e.Handled = true; return; }
        if (e.Source is Visual v && (v is TextBox or ComboBox || v.FindAncestorOfType<TextBox>() != null || v.FindAncestorOfType<ComboBox>() != null))
        {
            if (!up && e.Key == Key.Escape && Network.IsVisualAncestorOf(v))
                e.Handled = Network.KeyEvent(Key.Escape);
            return;
        }
        if (tab == 1 || (tab == 2 && graphFocus && !Pad.Board.Held))
        {
            if (!up && !Ctrl(e.KeyModifiers))
                e.Handled = Network.KeyEvent(e.Key, Shift(e.KeyModifiers));
        }
        else
            e.Handled = Pad.KeyEvent(e.Key, e.KeyModifiers, up);
    }
    void Header()
    {
        var nav = Stack(false, 4);
        using var stream = Asset("header.png");
        var logo = new Image { Source = Avalonia.Media.Imaging.Bitmap.DecodeToWidth(stream, 342), Width = 114, Height = 40, Margin = new(0, 0, 13, 0) };
        RenderOptions.SetBitmapInterpolationMode(logo, Avalonia.Media.Imaging.BitmapInterpolationMode.HighQuality);
        logo.PointerPressed += (_, _) => Select(2);
        nav.Children.Add(logo);
        string[] labels = ["Whiteboard", "Graph Editor", T("Không gian tiện ích", "Workspace")];
        for (int i = 0; i < 3; i++)
        {
            int k = i;
            var b = Btn(new[] { "pen", "graph", "columns" }[i], labels[i], () => Select(k), k == tab, labels[i]);
            b.Padding = new Thickness(11, 4);
            nav.Children.Add(b);
        }
        var actions = Row(Btn("gear", T("Cài đặt", "Settings"), () => Options(true)), Btn("menu", T("Tùy chọn", "Options"), () => Options(false)));
        var title = new DockPanel { Margin = new(13, 0, 13, 0) };
        DockPanel.SetDock(actions, Dock.Right);
        title.Children.Add(actions);
        title.Children.Add(new Viewbox { Child = nav, HorizontalAlignment = H.Left, StretchDirection = StretchDirection.DownOnly });
        header.Child = title;
    }
    public void Select(int next)
    {
        Pad.Board.Cancel();
        Network.Graph.Cancel();
        Pad.Finish();
        Pad.CloseQuick(false);
        menu.IsVisible = false;
        tab = next;
        graphFocus = tab == 1;
        Pad.IsVisible = tab != 1;
        Network.IsVisible = tab != 0;
        divider.IsVisible = tab == 2;
        body.ColumnDefinitions[1].Width = new GridLength(tab == 2 ? 8 : 0);
        Resize(Split);
        Pad.LayoutFor(tab == 2);
        Header();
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
        toast.IsVisible = true;
        noticeTimer.Stop();
        noticeTimer.Start();
    }
    void Options(bool settings)
    {
        var content = Col();
        content.Width = 310;
        if (settings)
        {
            content.Children.Add(Label("MamboOJ Utilities  ·  2.0.0 Preview", 15, TextColor));
            content.Children.Add(Label("Avalonia  ·  Skia  ·  " + System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture));
            content.Children.Add(Label(T("Phím tắt Whiteboard", "Whiteboard shortcuts"), 13, Primary));
            content.Children.Add(Label(T("Shift + 1–4 hoặc Shift + cuộn   Đổi công cụ\nCtrl + / − hoặc Ctrl + cuộn   Cỡ bút, tẩy\nShift + vẽ   Kẻ thẳng\nShift + tẩy   Xóa cả nét\nChuột giữa   Kéo bảng\nCtrl + Shift + S   Xuất PNG\nNhấp đúp đỉnh   Khóa / mở khóa",
                "Shift + 1–4 or Shift + wheel   Tools\nCtrl + / − or Ctrl + wheel   Pen, eraser size\nShift + draw   Straight line\nShift + erase   Whole stroke\nMiddle button   Pan\nCtrl + Shift + S   Export PNG\nDouble-click vertex   Toggle lock")));
            var status = Label(T("Bản thử nghiệm cập nhật thủ công.", "Preview builds update manually."));
            content.Children.Add(Btn("refresh", T("Kiểm tra cập nhật", "Check updates"), async () =>
            {
                status.Text = T("Đang kiểm tra…", "Checking…");
                try
                {
                    using var client = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(8), MaxResponseContentBufferSize = 65536 };
                    var json = await client.GetStringAsync("https://mambooj.io.vn/updates/latest.json");
                    using var envelope = JsonDocument.Parse(json);
                    var payload = envelope.RootElement.GetProperty("payload").GetString()!;
                    using var release = JsonDocument.Parse(payload.StartsWith('{') ? payload : Encoding.UTF8.GetString(Convert.FromBase64String(payload)));
                    var version = Version.Parse(release.RootElement.GetProperty("version").GetString()!);
                    status.Text = T("Bản ổn định trên website: ", "Stable website version: ") + version;
                }
                catch { status.Text = T("Không thể kiểm tra phiên bản.", "Cannot check the current version."); }
            }, false, T("Kiểm tra cập nhật", "Check updates")));
            content.Children.Add(status);
        }
        else
        {
            var language = Choices(["Tiếng Việt", "English"], English ? "English" : "Tiếng Việt", s =>
            {
                English = s == "English";
                menu.IsVisible = false;
                Header();
                Pad.Refresh(true);
                Network.Localize();
                Dirty();
            }, 148);
            content.Children.Add(Row(Label(T("Ngôn ngữ  ", "Language  ")), language));
            var reduce = new CheckBox { Content = T("Giảm chuyển động", "Reduce motion"), IsChecked = Reduced, FontSize = 13 };
            reduce.IsCheckedChanged += (_, _) => { Reduced = reduce.IsChecked == true; Dirty(); };
            content.Children.Add(reduce);
            content.Children.Add(Btn("book", "Licenses", async () =>
            {
                using var stream = Asset("Notices.txt");
                using var reader = new StreamReader(stream);
                var dialog = new Window
                {
                    Title = T("Giấy phép thư viện", "Licenses"),
                    Width = 650,
                    Height = 525,
                    WindowStartupLocation = WindowStartupLocation.CenterOwner,
                    Content = new TextBox { Text = reader.ReadToEnd(), IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, FontSize = 12 }
                };
                await dialog.ShowDialog(this);
            }, false, T("Giấy phép thư viện", "Licenses")));
        }
        menu.Child = content;
        menu.IsVisible = true;
    }
    void Dirty() { if (storage == null || closing) return; saveTimer.Stop(); saveTimer.Start(); }
    public Session Snapshot() => new(Pad.Draft(), Network.State(), tab, Split, English, Reduced, Pad.Colors.ToArray());
    async Task<bool> Save()
    {
        if (storage == null)
            return true;
        try
        { await storage.Save(Snapshot()); return true; }
        catch { Notice(T("Không thể lưu bản nháp. Hãy lưu tệp riêng.", "Cannot save draft. Save a separate file.")); return false; }
    }
}
