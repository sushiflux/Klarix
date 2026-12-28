namespace Klarix.Desktop.Ui;

/// <summary>Where and at which scale the error window lays itself out; only tests set it (the window then stays off every monitor and never takes the focus).</summary>
internal sealed record DialogEnvironment(Rectangle WorkingArea, int? Dpi = null);

/// <summary>
/// The size of the error window, computed from its text: a short message keeps the default size, a long one makes the window grow (and
/// moderately wider) up to a share of the monitor's working area; only beyond that the description scrolls. All values are physical pixels
/// except the constants, which are logical (96 dpi).
/// </summary>
internal static class ErrorDialogSizing
{
    public const int DefaultWidth = 680;
    public const int DefaultHeight = 360;
    public const int WideWidth = 820;

    /// <summary>A message that would make the default width taller than this is long enough to be set wider.</summary>
    public const int WidenAbove = 480;

    /// <summary>The height a long description gets at least, even when that needs more than the usual share of the screen.</summary>
    public const int MinTextHeight = 160;

    /// <summary>What the description keeps when the opened details need the room.</summary>
    public const int MinTextHeightBesideDetails = 90;

    public const double WorkingAreaShare = 0.8;

    /// <summary>What a layout at one client width needs: the parts around the description (header, rows, paddings) and the description's text.</summary>
    internal readonly record struct Measure(int Chrome, int Text)
    {
        public int Total => Chrome + Text;
    }

    /// <summary>The client size; <see cref="Scrolls"/> when not even that holds the whole text.</summary>
    internal readonly record struct Result(Size ClientSize, bool Scrolls);

    public static int Scale(int logical, int dpi) => (int)Math.Round(logical * dpi / 96.0);

    /// <param name="workingArea">Working area of the window's monitor.</param>
    /// <param name="frame">What the window adds around its client area (title bar and borders).</param>
    /// <param name="measure">Lays the window out at a client width and says what it needs.</param>
    public static Result Compute(int dpi, Size workingArea, Size frame, Func<int, Measure> measure)
    {
        var shareWidth = (int)(workingArea.Width * WorkingAreaShare) - frame.Width;
        var shareHeight = (int)(workingArea.Height * WorkingAreaShare) - frame.Height;
        var width = Math.Min(Scale(DefaultWidth, dpi), workingArea.Width - frame.Width);
        var needed = measure(width);
        if (needed.Total > Scale(WidenAbove, dpi))
        {
            var wide = Math.Min(Scale(WideWidth, dpi), shareWidth);
            if (wide > width)
            {
                width = wide;
                needed = measure(width);
            }
        }

        // A small screen at a high scale: the fixed parts plus a few lines may exceed the usual share, then up to the whole working area
        var minimum = needed.Chrome + Math.Min(needed.Text, Scale(MinTextHeight, dpi));
        var maximum = Math.Max(shareHeight, Math.Min(minimum, workingArea.Height - frame.Height));
        var height = Math.Clamp(needed.Total, Math.Min(Scale(DefaultHeight, dpi), maximum), maximum);
        return new Result(new Size(width, height), needed.Total > height);
    }

    /// <summary>The window moved as little as needed to lie inside the working area (its size is already smaller or gets cut to it).</summary>
    public static Rectangle KeepInside(Rectangle window, Rectangle area)
    {
        var width = Math.Min(window.Width, area.Width);
        var height = Math.Min(window.Height, area.Height);
        return new Rectangle(
            Math.Clamp(window.Left, area.Left, area.Right - width),
            Math.Clamp(window.Top, area.Top, area.Bottom - height),
            width,
            height);
    }
}
