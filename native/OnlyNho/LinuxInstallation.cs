using System.Runtime.Versioning;
using System.Runtime.InteropServices;

namespace OnlyNho;

// Per-user, single-file Linux package. Keep draft storage independent of the install path.
[SupportedOSPlatform("linux")]
sealed class LinuxInstallation(string home, string data, string desktop)
{
    const string Entry = "io.github.mambooj367.OnlyNho.desktop";
    const string Signature = "# OnlyNho user installation";
    const string Marker = ".onlynho-install";
    const string Exe = "OnlyNho";
    const string Icon = "OnlyNho.png";
    readonly string location = Path.Combine(data, "OnlyNho", "linux-install");
    readonly string menu = Path.Combine(data, "applications", Entry);
    readonly string? shortcut = desktop.Length > 0 && desktop != home && Directory.Exists(desktop)
        ? Path.Combine(desktop, Entry) : null;
    public bool HasDesktop => shortcut != null;
    public bool HasShortcut => shortcut != null && OwnEntry(shortcut);
    public string Default => Path.Combine(home, ".local", "opt", Exe);
    public string? Current
    {
        get
        {
            if (!File.Exists(location)) return null;
            try
            {
                string folder = File.ReadAllText(location);
                if (!Path.IsPathFullyQualified(folder) || Path.GetFileName(folder) != Exe ||
                    !Directory.Exists(folder) || new DirectoryInfo(folder).LinkTarget != null) return null;
                var mark = Path.Combine(folder, Marker);
                return File.Exists(mark) && File.ReadAllText(mark) == Signature ? folder : null;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
        }
    }
    public static string Destination(string parent)
    {
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(parent));
        return Path.GetFileName(full) == Exe ? full : Path.Combine(full, Exe);
    }

    [DllImport("libc")] static extern nint realpath(string path, nint buffer);
    [DllImport("libc")] static extern void free(nint buffer);
    [DllImport("libc")] static extern int access(string path, int mode);

    // Resolve aliases even when the last few components do not exist yet.
    // Otherwise a link to the old folder can make a move recurse into itself.
    static string Resolve(string path)
    {
        var tail = new Stack<string>();
        while (!Directory.Exists(path))
        {
            tail.Push(Path.GetFileName(path));
            path = Path.GetDirectoryName(path) ?? throw new IOException(path);
        }
        var buffer = realpath(path, 0);
        if (buffer == 0) throw new IOException(path);
        try
        {
            path = Marshal.PtrToStringUTF8(buffer)!;
            while (tail.TryPop(out var part)) path = Path.Combine(path, part);
            return path;
        }
        finally { free(buffer); }
    }

    static bool OwnEntry(string file) => File.Exists(file) && File.ReadLines(file).FirstOrDefault() == Signature;
    // Each replacement and its backup live on the same filesystem. A failure
    // writing a later file (e.g. the desktop shortcut) leaves the old setup usable.
    sealed class InstallFiles : IDisposable
    {
        readonly Stack<(string Path, string? Backup)> changes = new();
        bool committed;
        public void Write(string path, Action<string> create, bool executable = false, bool replace = true)
        {
            string temp = path + "." + Guid.NewGuid().ToString("N");
            try
            {
                create(temp);
                if (executable)
                {
                    File.SetUnixFileMode(temp, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
                    if (access(temp, 1) != 0)
                        throw new IOException(T("Ổ này không cho phép chạy ứng dụng.", "This drive does not allow running applications."));
                }
                string? backup = replace && File.Exists(path) ? temp + ".old" : null;
                if (backup != null) File.Replace(temp, path, backup);
                else File.Move(temp, path);
                changes.Push((path, backup));
            }
            finally { File.Delete(temp); }
        }
        public void Commit() => committed = true;
        public void Dispose()
        {
            while (changes.TryPop(out var change))
            {
                try
                {
                    if (committed)
                    {
                        if (change.Backup != null) File.Delete(change.Backup);
                    }
                    else if (change.Backup != null) File.Move(change.Backup, change.Path, true);
                    else File.Delete(change.Path);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // Keep any remaining backup for recovery and finish the other files.
                }
            }
        }
    }
    static string Launcher(string folder)
    {
        // Desktop Entry Exec quoting has two layers: argument quoting, then key escaping.
        var cmd = Path.Combine(folder, Exe).Replace("%", "%%").Replace("\\", "\\\\")
            .Replace("\"", "\\\"").Replace("$", "\\$").Replace("`", "\\`").Replace("\\", "\\\\");
        var icon = Path.Combine(folder, Icon).Replace("\\", "\\\\");
        // GIO checks the first executable before decoding %% field escapes.
        // Pass such paths as a single argument, without evaluating them in a shell.
        string prefix = folder.Contains('%') ? "/usr/bin/env " : "";
        return $"""
            {Signature}
            [Desktop Entry]
            Type=Application
            Name=OnlyNho
            Comment=Whiteboard and graph editor
            Comment[vi]=Bảng vẽ và trình chỉnh sửa đồ thị
            Exec={prefix}"{cmd}"
            Icon={icon}
            Terminal=false
            StartupWMClass=OnlyNho
            Categories=Education;Math;
            """;
    }
    // Called off the UI thread. Only remove the old copy after the launcher and
    // registration both point to a working replacement.
    public bool Install(string source, string target, bool onDesktop)
    {
        var old = Current;
        var update = old == target;
        if (target.Any(char.IsControl) || Destination(target) != target ||
            Resolve(target) == Resolve(Path.GetDirectoryName(location)!) ||
            (old != null && Resolve(target).StartsWith(Resolve(old) + "/", StringComparison.Ordinal)) ||
            (!update && Directory.Exists(target) &&
             (new DirectoryInfo(target).LinkTarget != null || Directory.EnumerateFileSystemEntries(target).Any())))
            throw new IOException(T("Hãy chọn thư mục trống bên ngoài thư mục cũ.", "Choose an empty folder outside the old one."));
        if ((File.Exists(menu) && !OwnEntry(menu)) ||
            (onDesktop && shortcut != null && File.Exists(shortcut) && !HasShortcut))
            throw new IOException(T("Đã có lối tắt khác cùng tên.", "A different shortcut already uses this name."));

        Directory.CreateDirectory(Path.GetDirectoryName(location)!);
        Directory.CreateDirectory(Path.GetDirectoryName(menu)!);
        Directory.CreateDirectory(target);
        var app = Path.Combine(target, Exe);
        string link = Launcher(target);
        using var files = new InstallFiles();
        if (!File.Exists(source) && old != null) source = Path.Combine(old, Exe);
        if (source != app) files.Write(app, tmp => File.Copy(source, tmp), true, update);
        files.Write(Path.Combine(target, Icon), tmp =>
        {
            using var icon = Asset("header.png");
            using var file = File.Create(tmp);
            icon.CopyTo(file);
        }, replace: update);
        files.Write(Path.Combine(target, Marker), tmp => File.WriteAllText(tmp, Signature), replace: update);
        files.Write(menu, tmp => File.WriteAllText(tmp, link));
        files.Write(location, tmp => File.WriteAllText(tmp, target));
        if (onDesktop && shortcut != null)
            files.Write(shortcut, tmp => File.WriteAllText(tmp, link), true);
        else if (HasShortcut) File.Delete(shortcut!);
        files.Commit();
        if (old == null || update) return true;

        try
        {
            MoveExtras(old, target);
            RemoveProgram(old);
            return !Directory.Exists(old);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }
    static void MoveExtras(string from, string to, bool root = true)
    {
        foreach (var item in new DirectoryInfo(from).EnumerateFileSystemInfos())
        {
            if (root && item.Name is Exe or Icon or Marker) continue;
            if (item.LinkTarget != null) continue;
            var dest = Path.Combine(to, item.Name);
            if (item is DirectoryInfo)
            {
                if (Directory.Exists(dest)) continue;
                Directory.CreateDirectory(dest);
                MoveExtras(item.FullName, dest, false);
                if (!Directory.EnumerateFileSystemEntries(item.FullName).Any()) Directory.Delete(item.FullName);
            }
            else File.Move(item.FullName, dest);
        }
    }
    static void RemoveProgram(string folder)
    {
        foreach (string name in new[] { Exe, Icon, Marker }) File.Delete(Path.Combine(folder, name));
        if (!Directory.EnumerateFileSystemEntries(folder).Any()) Directory.Delete(folder);
    }
    public void Uninstall()
    {
        if (Current is not { } folder) return;
        if (HasShortcut) File.Delete(shortcut!);
        if (OwnEntry(menu)) File.Delete(menu);
        RemoveProgram(folder);
        File.Delete(location);
    }
}
