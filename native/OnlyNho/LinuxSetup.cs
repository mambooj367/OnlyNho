using Avalonia.Platform.Storage;
using System.Runtime.Versioning;

namespace OnlyNho;

[SupportedOSPlatform("linux")]
sealed class LinuxSetup : Window
{
    readonly LinuxInstallation install = new(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.Create),
        Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
    readonly TextBlock path = Label("", 13, TextColor), info = Label("", 13), heading = Strong("", 21);
    readonly StackPanel content = Stack(true, 15);
    readonly CheckBox desktop;
    readonly Button change, apply, remove, cancel;
    readonly ProgressBar progress = new() { Height = 3, IsVisible = false, Foreground = B(Primary) };
    readonly string? current;
    bool busy, removing, complete;

    public LinuxSetup()
    {
        Title = T("Cài đặt OnlyNho", "OnlyNho setup");
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Width = 540;
        SizeToContent = SizeToContent.Height;
        if ((Screens.Primary ?? Screens.All.FirstOrDefault()) is { } screen)
        {
            Width = Math.Min(Width, Math.Max(380, screen.WorkingArea.Width / screen.Scaling - 32));
            MaxHeight = Math.Max(240, screen.WorkingArea.Height / screen.Scaling - 56);
        }
        CanResize = false;
        Background = B(Bg);
        using var icon = Asset("app.ico");
        Icon = new WindowIcon(icon);
        using var logo = Asset("header.png");
        var image = new Image { Source = Avalonia.Media.Imaging.Bitmap.DecodeToWidth(logo, 100), Width = 48, Height = 48 };
        current = install.Current;
        path.Text = current ?? install.Default;
        desktop = new CheckBox
        {
            Content = T("Tạo lối tắt trên màn hình nền", "Create a desktop shortcut"),
            IsVisible = install.HasDesktop, IsChecked = install.HasShortcut, FontSize = 13
        };
        change = ActionButton("folder", T("Đổi thư mục", "Change folder"), Browse);
        var location = new Border
        {
            Child = Col(Ends(Strong(T("Thư mục cài đặt", "Installation folder"), 13), change), path),
            Background = B(PanelColor), Padding = new(15, 8, 8, 14), CornerRadius = new(12)
        };
        remove = ActionButton("trash", T("Gỡ cài đặt", "Uninstall"), () => { removing = true; Update(); });
        cancel = ActionButton("", T("Hủy", "Cancel"), () => { if (removing) { removing = false; Update(); } else Close(); });
        apply = ActionButton("check", "", Apply, true);
        content.Margin = new(25);
        content.Children.Add(Stack(false, 14, image, Col(heading, Label("Linux   ·   x86-64   ·   3.1.1 Preview", 12, Primary))));
        content.Children.Add(info);
        content.Children.Add(location);
        content.Children.Add(desktop);
        content.Children.Add(progress);
        content.Children.Add(new Border { Height = 1, Background = B(Line) });
        content.Children.Add(Ends(remove, Row(cancel, apply)));
        Content = new ScrollViewer { Content = content };
        Update();
        Closing += (_, e) => e.Cancel = busy;
        Opened += (_, _) =>
        {
            Reveal(content, 8);
            change.Focus();
        };
        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (busy || e.Key != Key.Escape) return;
            e.Handled = true;
            Close();
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel, true);
    }

    static Button ActionButton(string icon, string label, Action click, bool primary = false)
    {
        var b = Btn(icon, label, click, primary, label);
        b.Focusable = true;
        return b;
    }
    void Update()
    {
        bool moving = current != null && path.Text != current;
        cancel.IsVisible = !complete;
        remove.IsVisible = current != null && !removing && !complete;
        change.IsVisible = !removing && !complete;
        desktop.IsVisible = install.HasDesktop && !removing && !complete;
        if (removing) path.Text = current;
        heading.Text = complete ? T("Đã hoàn tất", "All done") : removing ? T("Gỡ OnlyNho?", "Uninstall OnlyNho?") :
            current == null ? Title : T("Quản lý OnlyNho", "Manage OnlyNho");
        string label = complete ? T("Đóng", "Close") : removing ? T("Xác nhận gỡ", "Confirm removal") :
            moving ? T("Chuyển và cài", "Move and install") :
            current == null ? T("Cài đặt", "Install") : T("Cài lại", "Reinstall");
        apply.Content = Strong(label, 13, OnAccent);
        apply.Background = B(removing && !complete ? "#FF909C" : Primary);
        Tip(apply, label);
        info.Foreground = B(Muted);
        info.Text = removing ? T("Chỉ gỡ ứng dụng và lối tắt. Bản nháp và tài liệu của bạn sẽ được giữ lại.",
            "Remove the app and shortcuts. Keep your drafts and documents.") :
            moving ? T("OnlyNho sẽ chuyển các tệp trong thư mục cũ sang vị trí mới. Bản nháp vẫn ở chỗ cũ.",
                "Files in your old folder will move here. Drafts stay in their current location.") :
            T("Cài cho tài khoản hiện tại và thêm OnlyNho vào menu ứng dụng. Không cần quyền quản trị.",
                "Install for this account and add OnlyNho to your apps menu. No administrator access needed.");
    }
    async void Browse()
    {
        try
        {
            var folders = await StorageProvider.OpenFolderPickerAsync(new()
            { Title = T("Chọn thư mục chứa OnlyNho", "Choose a parent folder"), AllowMultiple = false });
            if (folders.FirstOrDefault()?.TryGetLocalPath() is not { } folder) return;
            path.Text = LinuxInstallation.Destination(folder);
            Update();
        }
        catch { info.Text = T("Không mở được trình chọn thư mục.", "The folder picker is unavailable."); }
    }
    async void Apply()
    {
        if (complete) { Close(); return; }
        if (busy) return;
        busy = true;
        content.IsEnabled = false;
        progress.IsVisible = progress.IsIndeterminate = true;
        var target = path.Text!;
        var link = desktop.IsChecked == true;
        try
        {
            bool moved = await Task.Run(() =>
            {
                if (!removing) return install.Install(Environment.ProcessPath!, target, link);
                install.Uninstall();
                return true;
            });
            complete = true;
            Update();
            info.Foreground = B(moved ? Primary : Gold);
            info.Text = !moved ? T("Đã cài đặt. Một số tệp vẫn nằm trong thư mục cũ. Hãy kiểm tra trước khi xóa.",
                "Installed. Some files remain in the old folder. Check it before deleting.") :
                removing ? T("Đã gỡ OnlyNho. Bản nháp vẫn còn trên máy.", "OnlyNho removed. Drafts kept.") :
                T("Đã cài đặt. Bạn có thể mở OnlyNho từ menu ứng dụng.", "Installed. Open OnlyNho from your apps menu.");
        }
        catch (Exception ex)
        {
            info.Foreground = B("#FF909C");
            info.Text = T("Chưa hoàn tất. ", "Could not finish. ") + ex.Message;
        }
        finally
        {
            progress.IsVisible = progress.IsIndeterminate = false;
            content.IsEnabled = true;
            busy = false;
            (complete ? apply : cancel).Focus();
        }
    }
}
