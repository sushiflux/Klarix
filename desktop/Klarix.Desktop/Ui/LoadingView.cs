using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace Klarix.Desktop.Ui;

/// <summary>
/// What the window shows until the app has loaded (and while it closes): the wordmark, what is happening right now and a slim indeterminate
/// bar, in the colours of the theme the page last reported. Fixed layout around the centre - the status line has its slot from the start,
/// so a new text never moves anything. With Windows' animation effects switched off the bar stands still.
/// </summary>
internal sealed class LoadingView : Control
{
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 30 };
    private Palette _palette;
    private Bitmap _wordmark;
    private Bitmap? _scaled;
    private int _scaledWidth;
    private string _status = Texts.Starting;
    private float _phase;

    public LoadingView(Palette palette)
    {
        _palette = palette;
        _wordmark = Chrome.Wordmark(palette.IsDark);
        DoubleBuffered = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
        Dock = DockStyle.Fill;
        Name = "loadingView";
        _timer.Tick += (_, _) =>
        {
            _phase = (_phase + 0.012f) % 1f;
            Invalidate();
        };
    }

    /// <summary>The colours follow the theme the page last reported (the closing view is shown after the page has told).</summary>
    public void ApplyPalette(Palette palette)
    {
        if (palette == _palette) return;
        _palette = palette;
        _wordmark.Dispose();
        _wordmark = Chrome.Wordmark(palette.IsDark);
        _scaled?.Dispose();
        _scaled = null;
        Invalidate();
    }

    public string Status
    {
        get => _status;
        set
        {
            if (_status == value) return;
            _status = value;
            Invalidate();
        }
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        _timer.Enabled = Visible && SystemInformation.UIEffectsEnabled;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        var s = DeviceDpi / 96f;
        g.Clear(_palette.Page);

        // The block sits around the vertical centre, slightly above it
        var centreX = Width / 2f;
        var top = Math.Max(24 * s, Height / 2f - 110 * s);

        // The wordmark, 260 epx wide, scaled once per width with the high quality filter
        var width = (int)Math.Round(260 * s);
        var height = (int)Math.Round(width * (double)_wordmark.Height / _wordmark.Width);
        if (_scaled is null || _scaledWidth != width)
        {
            _scaled?.Dispose();
            _scaled = new Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using var gs = Graphics.FromImage(_scaled);
            gs.InterpolationMode = InterpolationMode.HighQualityBicubic;
            gs.PixelOffsetMode = PixelOffsetMode.HighQuality;
            gs.DrawImage(_wordmark, 0, 0, width, height);
            _scaledWidth = width;
        }
        g.DrawImage(_scaled, centreX - width / 2f, top, width, height);

        var centred = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis;
        using var statusFont = new Font("Segoe UI", 15 * s, FontStyle.Regular, GraphicsUnit.Pixel);
        var statusTop = top + height + 28 * s;
        TextRenderer.DrawText(g, _status, statusFont, new Rectangle((int)(centreX - 300 * s), (int)statusTop, (int)(600 * s), (int)(28 * s)), _palette.Muted, centred);

        // Progress bar: a track and a segment gliding along it
        var trackWidth = 280 * s;
        var track = new RectangleF(centreX - trackWidth / 2, statusTop + 46 * s, trackWidth, 4 * s);
        using (var trackBrush = new SolidBrush(Color.FromArgb(70, _palette.Accent)))
        {
            g.FillRectangle(trackBrush, track);
        }
        var segment = trackWidth * 0.32f;
        var x = SystemInformation.UIEffectsEnabled
            ? track.Left + (trackWidth + segment) * _phase - segment
            : track.Left + (trackWidth - segment) / 2;
        var clip = RectangleF.Intersect(track, new RectangleF(x, track.Top, segment, track.Height));
        if (clip.Width > 0)
        {
            using var accent = new SolidBrush(_palette.Accent);
            g.FillRectangle(accent, clip);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _timer.Dispose();
            _scaled?.Dispose();
            _wordmark.Dispose();
        }
        base.Dispose(disposing);
    }
}
