using System.Reflection;
using Klarix.Desktop.Hosting;
using Microsoft.Win32;

namespace Klarix.Desktop.Ui;

/// <summary>
/// The colours of the program's own surfaces (loading view, error dialog, window frame) - the app's own tokens (frontend/src/styles/tokens.css:
/// <c>--c-bg</c>, <c>--c-surface</c>, <c>--c-text</c>, <c>--c-text-2</c>, <c>--c-border-strong</c>, <c>--c-primary</c>, <c>--c-topbar-bg</c>), light and dark.
/// Contrast: text on page 15:1 (light) and 15:1 (dark), muted text above 7:1, the primary button carries its label at 6.3:1 and 4.7:1,
/// control borders above 3.7:1.
/// </summary>
internal sealed record Palette(
    Color Page, Color Surface, Color Text, Color Muted, Color Border, Color Accent, Color AccentText, Color TopBar, Color TopBarBorder, bool IsDark)
{
    public static readonly Palette Dark = new(
        Page: Color.FromArgb(0x0F, 0x0F, 0x0F),
        Surface: Color.FromArgb(0x1A, 0x1A, 0x1A),
        Text: Color.FromArgb(0xE8, 0xE8, 0xE8),
        Muted: Color.FromArgb(0xA3, 0xA3, 0xA3),
        Border: Color.FromArgb(0x76, 0x76, 0x76),
        Accent: Color.FromArgb(0x4A, 0x6B, 0xDF),
        AccentText: Color.White,
        TopBar: Color.FromArgb(0x1A, 0x1A, 0x1A),
        TopBarBorder: Color.FromArgb(0x2E, 0x2E, 0x2E),
        IsDark: true);

    public static readonly Palette Light = new(
        Page: Color.FromArgb(0xF7, 0xF8, 0xFA),
        Surface: Color.White,
        Text: Color.FromArgb(0x11, 0x18, 0x27),
        Muted: Color.FromArgb(0x4B, 0x55, 0x63),
        Border: Color.FromArgb(0x7D, 0x85, 0x90),
        Accent: Color.FromArgb(0x34, 0x57, 0xD5),
        AccentText: Color.White,
        TopBar: Color.White,
        TopBarBorder: Color.FromArgb(0xE5, 0xE7, 0xEB),
        IsDark: false);

    /// <summary>The page's choice from <c>program.json</c> (<c>dark</c> or <c>light</c>); on the very first start Windows' app mode decides once.</summary>
    public static Palette For(string? theme) => theme switch
    {
        "dark" => Dark,
        "light" => Light,
        _ => WindowsUsesDarkApps() ? Dark : Light,
    };

    public static bool WindowsUsesDarkApps()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is int light && light == 0;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }
}

/// <summary>The program's icon and logo images, read from the exe's own resources.</summary>
internal static class Chrome
{
    /// <summary>
    /// The Klarix icon at the given square size: the PNG of the nearest bigger entry of klarix.ico (16, 20, 24, 32, 40, 48, 64, 256 px), scaled
    /// to exactly that size, as a real icon handle.
    /// </summary>
    public static Icon IconAt(int size)
    {
        using var bitmap = ImageAt(size);
        // The handle belongs to the window that shows it for the rest of the program's life (a few icons per DPI change); it is not destroyed here
        return Icon.FromHandle(bitmap.GetHicon());
    }

    /// <summary>The icon image as a square bitmap of exactly <paramref name="size"/> pixels (transparent where the mark does not reach).</summary>
    public static Bitmap ImageAt(int size)
    {
        var ico = IconBytes();
        var entry = IcoFile.Pick(IcoFile.Entries(ico), size);
        using var source = new MemoryStream(ico, entry.Offset, entry.Size);
        using var image = Image.FromStream(source);
        if (image.Width == size && image.Height == size) return new Bitmap(image);
        var bitmap = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bitmap);
        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.HighQuality;
        g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
        g.DrawImage(image, 0, 0, size, size);
        return bitmap;
    }

    /// <summary>The embedded klarix.ico, whole.</summary>
    public static byte[] IconBytes()
    {
        using var stream = Resource("klarix.ico");
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    /// <summary>The wordmark ("Klarix" with the coloured x) for a light or dark surface.</summary>
    public static Bitmap Wordmark(bool dark)
    {
        using var stream = Resource(dark ? "wordmark-white.png" : "wordmark.png");
        using var image = Image.FromStream(stream);
        return new Bitmap(image);
    }

    /// <summary>The icon image scaled to <paramref name="size"/> pixels (dialog header).</summary>
    public static Bitmap LogoBitmap(int size) => ImageAt(size);

    /// <summary>
    /// Gives the window its small and big icon at the sizes this monitor's scale asks for (title bar, Alt+Tab and taskbar match; at 150 % the
    /// taskbar wants 36 px and the title bar 24 px). Called when the handle exists and again after a DPI change.
    /// </summary>
    public static void ApplyWindowIcons(Form form)
    {
        if (!form.IsHandleCreated) return;
        var dpi = (uint)form.DeviceDpi;
        var small = Native.GetSystemMetricsForDpi(Native.SM_CXSMICON, dpi);
        var big = Native.GetSystemMetricsForDpi(Native.SM_CXICON, dpi);
        // The icons stay alive as long as the window: Windows holds the handles
        _icons.Add(Send(form.Handle, Native.ICON_SMALL, small));
        _icons.Add(Send(form.Handle, Native.ICON_BIG, big));
    }

    private static readonly List<Icon> _icons = [];

    private static Icon Send(nint handle, int kind, int size)
    {
        var icon = IconAt(size);
        Native.SendMessage(handle, Native.WM_SETICON, kind, icon.Handle);
        return icon;
    }

    private static Stream Resource(string name) =>
        Assembly.GetExecutingAssembly().GetManifestResourceStream(name) ?? throw new InvalidOperationException($"The embedded resource {name} is missing.");
}
