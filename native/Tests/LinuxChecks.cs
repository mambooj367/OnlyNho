using System.Runtime.Versioning;
using OnlyNho;
using SkiaSharp;

[SupportedOSPlatform("linux")]
static class LinuxChecks
{
    public static void Run(Action<bool, string> check)
    {
        var wide = Ink.NewText("WWWWWW", "expert");
        check(wide.FontFamily == "Consolas" && wide.Width == Ink.NewText("iiiiii", "expert").Width,
            "Linux mono metrics and portable font identifier");
        foreach (var name in new[] { "Consolas", "Georgia", "Arial" })
        {
            var note = Ink.FitText(wide with { Text = "Đồ thị ∑ X", FontFamily = name, FontSize = 32 });
            var colors = new string?[note.Text!.Length];
            colors[^1] = "#FF0000";
            using var image = SKBitmap.Decode(Ink.Export([note with { Width = note.Width * .7, TextColors = colors }]));
            check(image.Pixels.Any(c => c.Alpha > 128 && c.Red > 200 && c.Blue < 20),
                "Last glyph of a narrow imported Windows note survives PNG export " + name);
        }

        string home = Directory.CreateTempSubdirectory("onlynho-test-").FullName;
        try
        {
            string desktop = Directory.CreateDirectory(Path.Combine(home, "Desktop")).FullName;
            string data = Directory.CreateDirectory(Path.Combine(home, "data")).FullName;
            var install = new LinuxInstallation(home, data, desktop);
            string source = Path.Combine(home, "sample");
            File.WriteAllText(source, "sample");
            string old = install.Default;
            string app = Path.Combine(old, "OnlyNho");
            check(install.Install(source, old, true) && install.HasShortcut && install.Current == old &&
                File.GetUnixFileMode(app).HasFlag(UnixFileMode.UserExecute), "User install and executable launcher");
            string draft = Path.Combine(data, "OnlyNho", "keep");
            File.WriteAllText(draft, "draft");
            Directory.CreateDirectory(Path.Combine(old, "extras"));
            File.WriteAllText(Path.Combine(old, "extras", "keep"), "extra");
            check(install.Install(app, old, false) && !install.HasShortcut && File.ReadAllText(app) == "sample",
                "Reinstall in place, remove desktop shortcut");
            bool Reject(string dest)
            {
                try { install.Install(source, dest, false); return false; }
                catch (IOException) { return install.Current == old && File.Exists(app); }
            }
            var alias = Directory.CreateSymbolicLink(Path.Combine(home, "alias"), old);
            check(Reject(Path.Combine(alias.FullName, "nested", "OnlyNho")), "Refuse a recursive move through an alias");
            var occupied = Directory.CreateDirectory(Path.Combine(home, "occupied", "OnlyNho"));
            File.WriteAllText(Path.Combine(occupied.FullName, "mine"), "unrelated");
            check(Reject(occupied.FullName) && Reject(Path.GetDirectoryName(draft)!), "Protect occupied and data directories");
            string target = LinuxInstallation.Destination(Path.Combine(home, "Đồ thị 100% $1"));
            var menu = Directory.GetFiles(Path.Combine(data, "applications")).Single();
            string original = File.ReadAllText(menu);
            var conflict = Directory.CreateDirectory(Path.Combine(desktop, Path.GetFileName(menu)));
            bool failed = false;
            try { install.Install(app, target, true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { failed = true; }
            check(failed && install.Current == old && File.Exists(app) && File.ReadAllText(menu) == original &&
                !Directory.EnumerateFileSystemEntries(target).Any(), "Roll back an interrupted installation and keep the old launcher");
            conflict.Delete();
            string extra = Path.Combine(target, "extras", "keep");
            check(install.Install(app, target, true) && !Directory.Exists(old) && install.Current == target &&
                File.ReadAllText(extra) == "extra", "Move application and nested files to a Unicode path");
            string launcher = File.ReadAllText(menu);
            check(launcher.Contains("Exec=/usr/bin/env ") && launcher.Contains("100%%") && launcher.Contains(@"\\$1"),
                "Escape desktop entry field codes and reserved characters");
            install.Uninstall();
            check(install.Current == null && !File.Exists(menu) && !install.HasShortcut &&
                !File.Exists(Path.Combine(target, "OnlyNho")) && File.ReadAllText(draft) == "draft" &&
                File.ReadAllText(extra) == "extra", "Uninstall leaves drafts and user files intact");
        }
        finally { Directory.Delete(home, true); }
    }
}
