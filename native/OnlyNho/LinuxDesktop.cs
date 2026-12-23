using System.Runtime.InteropServices;

namespace OnlyNho;

static class LinuxDesktop
{
    public static bool Bundled =>
#if LINUX_PACKAGE
        true;
#else
        false;
#endif

    // Avalonia 11 caches X11 selections at startup. In a new X session
    // CLIPBOARD and TARGETS may not exist yet, especially without a clipboard manager.
    // Register the protocol names without taking ownership or touching clipboard data.
    [DllImport("libX11.so.6")] static extern int XInitThreads();
    [DllImport("libX11.so.6")] static extern nint XOpenDisplay(nint name);
    [DllImport("libX11.so.6")] static extern int XCloseDisplay(nint display);
    [DllImport("libX11.so.6")] static extern int XInternAtoms(nint display,
        [In, MarshalAs(UnmanagedType.LPArray, ArraySubType = UnmanagedType.LPStr)] string[] names,
        int count, int onlyIfExists, [Out] nint[] atoms);

    public static void Configure(AppBuilder builder, string[] args)
    {
        XInitThreads();
        nint display = XOpenDisplay(0);
        if (display == 0)
            throw new InvalidOperationException("OnlyNho cần phiên đồ họa X11 hoặc Wayland có XWayland. Kiểm tra DISPLAY.");
        // A bare X server resets all atoms when its last client disconnects.
        // Retain this connection until Avalonia opens its own display.
        builder.AfterSetup(_ => XCloseDisplay(display));
        string[] names = ["CLIPBOARD", "CLIPBOARD_MANAGER", "TARGETS", "UTF8_STRING", "INCR",
            "MULTIPLE", "ATOM_PAIR", "SAVE_TARGETS", "UTF16_STRING", "UNICODETEXT", "OEMTEXT"];
        XInternAtoms(display, names, names.Length, 0, new nint[names.Length]);

        var options = new X11PlatformOptions { EnableIme = true, UseRetainedFramebuffer = true };
        if (args.Contains("--software"))
            options.RenderingMode = [X11RenderingMode.Software];
        builder.With(options);
    }
}
