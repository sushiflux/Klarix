using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Klarix.Desktop.Hosting;

namespace Klarix.Desktop.Ui;

/// <summary>An extra button of the error dialog next to "Quit" (named after what it does, e.g. "Open data folder").</summary>
internal sealed record DialogAction(string Text, Action Run);

/// <summary>
/// The only place that shows an error: the program's own window, never a system message box (ui-regeln). Headline with the stable error
/// code, the description in plain words, the technical details folded away, selectable text, a "Copy" button whose result sits in a
/// slot reserved from the start (nothing moves), actions named after what they do. In an inactive test run it never takes the focus.
/// </summary>
internal static class Dialogs
{
    /// <summary>The readable program version for the copied report; set once at start.</summary>
    public static string? Version { get; set; }

    /// <summary>The theme the page last reported (<c>program.json</c>); null before the first start: Windows' app mode.</summary>
    public static string? Theme { get; set; }

    /// <summary>
    /// Shows an error and returns when the user closes the window. <paramref name="detail"/> is the technical text (the cause as the host
    /// found it, an exception); it is shown folded away and copied with the rest. <paramref name="finding"/> says what exactly was found this
    /// time and stands above the description of the code.
    /// </summary>
    public static void ShowError(IWin32Window? owner, HostErrorCode code, string? detail, DialogAction? action = null, string? finding = null)
    {
        var codeText = HostErrors.Code(code);
        var details = detail;
        if (DesktopLog.File is { } log) details = (details is null ? string.Empty : details + Environment.NewLine + Environment.NewLine) + Texts.LogFileLine(log);
        DesktopLog.Error($"{codeText}: {Texts.Title(code)}{(detail is null ? string.Empty : " | " + detail.Replace(Environment.NewLine, " / "))}");

        var description = finding is null ? Texts.Description(code) : finding + Environment.NewLine + Environment.NewLine + Texts.Description(code);
        using var window = new ErrorWindow(codeText, Texts.Title(code), description, details, action, owner: owner);
        window.StartPosition = DevMonitor.Active ? FormStartPosition.Manual : owner is null ? FormStartPosition.CenterScreen : FormStartPosition.CenterParent;
        if (owner is null) window.ShowDialog();
        else window.ShowDialog(owner);
    }

    /// <summary>The complete text for the clipboard: headline with the code, description, details, then a line with product, version and time.</summary>
    public static string BuildReport(string code, string title, string description, string? details, string? version, DateTimeOffset at)
    {
        var text = new StringBuilder();
        text.AppendLine($"{code} – {title}").AppendLine().AppendLine(description.Trim());
        if (!string.IsNullOrWhiteSpace(details)) text.AppendLine().AppendLine(details.Trim());
        text.AppendLine().AppendLine($"Code: {code}");
        text.Append(Brand.ProductName);
        if (!string.IsNullOrWhiteSpace(version)) text.Append(' ').Append(version);
        text.Append(" · ").Append(at.ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture));
        return text.ToString();
    }

    /// <summary>Opens an http/https address in the default browser; in a test run only the log line is written.</summary>
    public static void OpenInBrowser(string url)
    {
        switch (ExternalLinks.Decide(url, TestRun.Active, out var uri))
        {
            case ExternalOpenAction.Ignore:
                return;
            case ExternalOpenAction.LogOnly:
                DesktopLog.Info(ExternalLinks.TestLogLine(uri!));
                return;
        }
        try { Process.Start(new ProcessStartInfo(uri!.AbsoluteUri) { UseShellExecute = true })?.Dispose(); }
        catch (System.ComponentModel.Win32Exception ex) { DesktopLog.Warn($"Link konnte nicht geöffnet werden: {ex.Message}"); }
    }
}

/// <summary>The error window: header with logo and headline, the description, folded technical details, a "Copy" button with its status slot, an optional action, "Quit".</summary>
internal sealed class ErrorWindow : Form
{
    private const int HeaderHeight = 84;
    private const int ToggleHeight = 40;
    private const int FooterHeight = 66;
    private const int DetailsHeight = 170;
    private const int EmGetLineCount = 0x00BA;
    private const int EmPosFromChar = 0x00D6;

    private readonly Label _copiedLabel;
    private readonly Button _toggle;
    private readonly TextBox _detailsBox;
    private readonly string _code;
    private readonly string _title;
    private readonly string _description;
    private readonly string? _details;

    public ErrorWindow(string code, string title, string description, string? details, DialogAction? action, DialogEnvironment? environment = null, IWin32Window? owner = null)
    {
        _environment = environment;
        _owner = owner;
        _code = code;
        _title = title;
        _description = description;
        _details = details;
        var palette = Palette.For(Dialogs.Theme);

        // Built in 96-dpi units with the layout suspended, so that the scaling to the monitor's dpi reaches every control exactly once
        SuspendLayout();
        // A test can ask for another scale than this PC's: the metrics follow from the dimensions, the fonts from the factor
        var fontScale = environment?.Dpi is { } wantedDpi ? wantedDpi / (float)DeviceDpi : 1f;
        AutoScaleDimensions = new SizeF(96f / fontScale, 96f / fontScale);
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = Texts.Product;
        Icon = Chrome.IconAt(32);
        BackColor = palette.Page;
        ForeColor = palette.Text;
        Font = new Font("Segoe UI", 9.5f * fontScale);
        FormBorderStyle = FormBorderStyle.Sizable;
        MaximizeBox = false;
        MinimizeBox = false;
        // A test run of the real program shows no taskbar button (see DevMonitor.TestWindowInactive)
        ShowInTaskbar = !DevMonitor.TestWindowInactive && environment is null;
        KeyPreview = true;
        ClientSize = new Size(ErrorDialogSizing.DefaultWidth, ErrorDialogSizing.DefaultHeight);

        // Header: logo and the headline with the code (a long headline wraps instead of being cut)
        var header = new Panel { Dock = DockStyle.Top, Height = HeaderHeight, BackColor = palette.Surface, Padding = new Padding(20, 14, 20, 14) };
        var logo = new PictureBox { Image = Chrome.LogoBitmap(ErrorDialogSizing.Scale(56, environment?.Dpi ?? DeviceDpi)), SizeMode = PictureBoxSizeMode.Zoom, Size = new Size(56, 56), Dock = DockStyle.Left };
        var titleLabel = new Label
        {
            Text = $"{code} – {title}",
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI Semibold", 12.5f * fontScale),
            ForeColor = palette.Text,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(16, 0, 0, 0),
            Name = "lblTitle",
        };
        header.Controls.Add(titleLabel);
        header.Controls.Add(logo);
        _header = header;
        _headline = titleLabel;
        _logo = logo;

        // Body: the description, read-only but selectable; it has a scrollbar only when the window cannot hold the whole text
        var body = new Panel { Dock = DockStyle.Fill, Padding = new Padding(20, 16, 20, 4) };
        var descriptionBox = MakeTextBox(palette, description, "txtDescription", fontScale);
        descriptionBox.ScrollBars = ScrollBars.None;
        descriptionBox.Dock = DockStyle.Fill;
        _descriptionBox = descriptionBox;
        _body = body;
        body.Controls.Add(descriptionBox);

        // Technical details: folded away behind a button, selectable when open
        var toggleRow = new Panel { Dock = DockStyle.Bottom, Height = ToggleHeight, Padding = new Padding(20, 4, 20, 4) };
        _toggle = new Button
        {
            Text = Texts.ShowDetails,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlatStyle = FlatStyle.Flat,
            UseVisualStyleBackColor = false,
            BackColor = palette.Page,
            ForeColor = palette.Text,
            Dock = DockStyle.Left,
            Name = "btnDetails",
            Padding = new Padding(8, 0, 8, 0),
        };
        _toggle.FlatAppearance.BorderSize = 0;
        _toggle.Click += (_, _) => ToggleDetails();
        toggleRow.Controls.Add(_toggle);
        _detailsBox = MakeTextBox(palette, details ?? string.Empty, "txtDetails", fontScale);
        _detailsBox.Dock = DockStyle.Bottom;
        _detailsBox.Height = DetailsHeight;
        _detailsBox.Visible = false;
        var detailsHost = new Panel { Dock = DockStyle.Bottom, Height = 0, Padding = new Padding(20, 0, 20, 8), Name = "detailsHost" };
        detailsHost.Controls.Add(_detailsBox);
        _detailsHost = detailsHost;

        // Footer: [Copy] [status slot ...] [action] [Quit]; the status slot is reserved from the start, nothing moves when it fills
        var footer = new TableLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = FooterHeight,
            ColumnCount = 4,
            RowCount = 1,
            Padding = new Padding(20, 10, 20, 16),
            BackColor = palette.Page,
        };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var copy = MakeButton(Texts.Copy, primary: false, palette, fontScale);
        copy.Name = "btnCopy";
        copy.Click += (_, _) => CopyToClipboard();
        _copiedLabel = new Label
        {
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            ForeColor = palette.Muted,
            Padding = new Padding(12, 0, 0, 0),
            Name = "lblCopied",
            Text = string.Empty,
        };
        footer.Controls.Add(copy, 0, 0);
        footer.Controls.Add(_copiedLabel, 1, 0);
        if (action is not null)
        {
            var extra = MakeButton(action.Text, primary: false, palette, fontScale);
            extra.Name = "btnAction";
            extra.Margin = new Padding(0, 0, 10, 0);
            extra.Click += (_, _) => action.Run();
            footer.Controls.Add(extra, 2, 0);
        }
        var close = MakeButton(Texts.Quit, primary: true, palette, fontScale);
        close.Name = "btnQuit";
        close.DialogResult = DialogResult.OK;
        footer.Controls.Add(close, 3, 0);

        // Docking: the controls added last are laid out first. Visual order, top to bottom: header, description, toggle, details, footer
        Controls.Add(body);
        Controls.Add(toggleRow);
        Controls.Add(detailsHost);
        Controls.Add(footer);
        Controls.Add(header);

        AcceptButton = close;
        CancelButton = close;
        ResumeLayout(true);
        // Only now: during the scaling above a refit would be scaled a second time
        header.SizeChanged += (_, _) => FitHeader();
        descriptionBox.SizeChanged += (_, _) => QueueScrollBarUpdate();
        // Size and scroll bar are decided here, before any handle of this window exists
        FitToText();
        if (DevMonitor.Active || environment is not null)
        {
            // Position before the first paint, so the dialog never flashes up on another monitor
            StartPosition = FormStartPosition.Manual;
            CenterIn(TargetArea());
        }
        if (palette.IsDark)
        {
            descriptionBox.HandleCreated += (_, _) => Native.SetWindowTheme(descriptionBox.Handle, "DarkMode_Explorer", null);
            _detailsBox.HandleCreated += (_, _) => Native.SetWindowTheme(_detailsBox.Handle, "DarkMode_Explorer", null);
        }
        Shown += (_, _) =>
        {
            descriptionBox.SelectionStart = 0;
            descriptionBox.SelectionLength = 0;
            descriptionBox.ScrollToCaret();
            close.Focus();
        };
    }

    private readonly Panel _detailsHost;
    private readonly Panel _body;
    private readonly TextBox _descriptionBox;
    private readonly DialogEnvironment? _environment;
    private Panel? _header;
    private Label? _headline;
    private PictureBox? _logo;
    private readonly IWin32Window? _owner;
    private int _heightBeforeDetails;
    private int _fittedDpi;
    private bool _shown;

    /// <summary>The dpi the window is laid out for.</summary>
    private int Dpi => _environment?.Dpi ?? DeviceDpi;

    private int Px(int logical) => ErrorDialogSizing.Scale(logical, Dpi);

    /// <summary>The working area of the monitor the window opens on (or stands on once it is shown).</summary>
    private Rectangle TargetArea() =>
        _environment?.WorkingArea
        ?? DevMonitor.WorkingArea()
        ?? (_shown ? Screen.FromControl(this)
            : _owner is not null && Control.FromHandle(_owner.Handle) is { } owner ? Screen.FromControl(owner)
            : Screen.FromPoint(Cursor.Position)).WorkingArea;

    private void CenterIn(Rectangle area) => Location = new Point(area.Left + (area.Width - Width) / 2, area.Top + (area.Height - Height) / 2);

    /// <summary>
    /// The headline wraps when it is long (the code plus a title such as "Klarix konnte nicht gestartet werden" is wider than a narrow
    /// window or a large font scale): the header grows to the wrapped text.
    /// </summary>
    private void FitHeader()
    {
        if (_header is null || _headline is null || _logo is null) return;
        var available = _header.ClientSize.Width - _header.Padding.Horizontal - _logo.Width - _headline.Padding.Horizontal;
        if (available <= 0) return;
        var measured = TextRenderer.MeasureText(_headline.Text, _headline.Font, new Size(available, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
        var wanted = Math.Max(Px(HeaderHeight), measured.Height + _header.Padding.Vertical + Px(8));
        if (wanted != _header.Height) _header.Height = wanted;
    }

    /// <summary>The height the description box needs to show every line without a scroll bar, at its current width and font.</summary>
    internal int DescriptionTextHeight() => TextHeight(_descriptionBox.Width);

    /// <summary>
    /// Counted by an edit control of its own that is never shown: the same font, border and wrapping as the description box, without
    /// touching the window's handles.
    /// </summary>
    private int TextHeight(int boxWidth)
    {
        using var probe = new TextBox
        {
            Multiline = true,
            ReadOnly = true,
            WordWrap = true,
            BorderStyle = _descriptionBox.BorderStyle,
            Font = _descriptionBox.Font,
            Text = "a\r\nb",
            Width = boxWidth,
        };
        // The line pitch as this control draws it: from the first line's first character to the second line's
        var line = LineTop(probe, 3) - LineTop(probe, 0);
        probe.Text = _descriptionBox.Text;
        var lines = (int)Native.SendMessage(probe.Handle, EmGetLineCount, 0, 0);
        // Border and the inner margin of the edit control, plus a little air under the last line
        return lines * line + Px(10);
    }

    /// <summary>The y position of a character, the high word of what EM_POSFROMCHAR returns.</summary>
    private static int LineTop(TextBox box, int character) => (short)((long)Native.SendMessage(box.Handle, EmPosFromChar, character, 0) >> 16);

    private ErrorDialogSizing.Measure MeasureAt(int clientWidth)
    {
        ClientSize = new Size(clientWidth, ClientSize.Height);
        PerformLayout();
        FitHeader();
        PerformLayout();
        var chrome = ClientSize.Height - _body.Height + _body.Padding.Vertical;
        return new ErrorDialogSizing.Measure(chrome, TextHeight(clientWidth - _body.Padding.Horizontal));
    }

    /// <summary>Sizes the window to its text before it is first painted; from then on nothing changes by itself.</summary>
    private void FitToText()
    {
        var area = TargetArea();
        _fittedDpi = DeviceDpi;
        MinimumSize = Size.Empty;
        var result = ErrorDialogSizing.Compute(Dpi, area.Size, Size - ClientSize, MeasureAt);
        ClientSize = result.ClientSize;
        PerformLayout();
        FitHeader();
        PerformLayout();
        MinimumSize = new Size(
            Math.Min(Px(520) + Width - ClientSize.Width, area.Width),
            Math.Min(Px(300) + Height - ClientSize.Height, area.Height));
        // Setting the property replaces the handle of an existing box, which fails while the window is being shown
        if (!_descriptionBox.IsHandleCreated) _descriptionBox.ScrollBars = result.Scrolls ? ScrollBars.Vertical : ScrollBars.None;
    }

    /// <summary>After the window is shown (resized by hand, details opened, another scale): posted, so it never runs inside a layout.</summary>
    private void QueueScrollBarUpdate()
    {
        if (_shown && IsHandleCreated) BeginInvoke(UpdateScrollBar);
    }

    private void UpdateScrollBar()
    {
        // Without a bar the text is wider, so "fits with the bar" implies "fits without": the two states cannot alternate
        var wanted = DescriptionTextHeight() > _descriptionBox.Height ? ScrollBars.Vertical : ScrollBars.None;
        if (_descriptionBox.ScrollBars != wanted) _descriptionBox.ScrollBars = wanted;
    }

    internal void ToggleDetails()
    {
        var open = !_detailsBox.Visible;
        var area = TargetArea();
        if (open)
        {
            // The window grows by what the details need, at most to the working area; beyond that the description gives up room
            _heightBeforeDetails = Height;
            var chrome = ClientSize.Height - _body.Height + _body.Padding.Vertical;
            var room = area.Height - (Height - ClientSize.Height) - chrome - Px(ErrorDialogSizing.MinTextHeightBesideDetails) - _detailsHost.Padding.Bottom;
            var detailsHeight = Math.Clamp(Px(DetailsHeight), Px(60), Math.Max(Px(60), room));
            var newHeight = Math.Min(Height + detailsHeight + _detailsHost.Padding.Bottom, area.Height);
            _detailsBox.Height = detailsHeight;
            _detailsBox.Visible = true;
            _detailsHost.Height = detailsHeight + _detailsHost.Padding.Bottom;
            Height = newHeight;
        }
        else
        {
            _detailsBox.Visible = false;
            _detailsHost.Height = 0;
            Height = _heightBeforeDetails;
        }
        _toggle.Text = open ? Texts.HideDetails : Texts.ShowDetails;
        // Moves only when the grown window would reach past the edge of the screen
        Bounds = ErrorDialogSizing.KeepInside(Bounds, area);
    }

    /// <summary>With <c>KLARIX_DEV_MONITOR</c> set the dialog opens on that monitor without taking the focus.</summary>
    protected override bool ShowWithoutActivation => DevMonitor.Active || _environment is not null;

    /// <summary>A modal dialog is activated by Windows however it is shown; in this mode it carries WS_EX_NOACTIVATE so it never takes the focus.</summary>
    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            if (DevMonitor.Active) cp.ExStyle |= DevMonitor.NoActivateStyle;
            cp.ExStyle = DevMonitor.InactiveExStyle(cp.ExStyle, DevMonitor.TestWindowInactive || _environment is not null, DevMonitor.TestTaskbarButton);
            return cp;
        }
    }

    protected override void OnLoad(EventArgs e)
    {
        // The monitor turned out to have another scale than the one measured with
        if (DeviceDpi != _fittedDpi) FitToText();
        // Centres on the owner or the screen (StartPosition)
        base.OnLoad(e);
        var area = TargetArea();
        if (StartPosition == FormStartPosition.Manual) CenterIn(area);
        else Bounds = ErrorDialogSizing.KeepInside(Bounds, area);
    }

    protected override void OnShown(EventArgs e)
    {
        _shown = true;
        // Normally nothing changes here; only where the shown window differs from what was computed (another scale)
        UpdateScrollBar();
        base.OnShown(e);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Native.UseDarkTitleBar(Handle, Palette.For(Dialogs.Theme).IsDark);
    }

    private void CopyToClipboard()
    {
        var report = Dialogs.BuildReport(_code, _title, _description, _details, Dialogs.Version, DateTimeOffset.Now);
        try
        {
            Clipboard.SetDataObject(report, copy: true, retryTimes: 5, retryDelay: 100);
            _copiedLabel.Text = Texts.Copied;
        }
        catch (Exception ex) when (ex is ExternalException or ThreadStateException or ArgumentException)
        {
            // Another program holds the clipboard: say so, never throw into the window
            _copiedLabel.Text = Texts.CopyFailed;
        }
    }

    private static TextBox MakeTextBox(Palette palette, string text, string name, float fontScale) => new()
    {
        Multiline = true,
        ReadOnly = true,
        ScrollBars = ScrollBars.Vertical,
        WordWrap = true,
        BorderStyle = BorderStyle.FixedSingle,
        BackColor = palette.Surface,
        ForeColor = palette.Text,
        Font = new Font("Segoe UI", 10f * fontScale),
        Text = text.Trim().ReplaceLineEndings("\r\n"),
        Name = name,
    };

    private static Button MakeButton(string text, bool primary, Palette palette, float fontScale)
    {
        var button = new Button
        {
            Text = text,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            MinimumSize = new Size(110, 36),
            Padding = new Padding(14, 0, 14, 0),
            FlatStyle = FlatStyle.Flat,
            UseVisualStyleBackColor = false,
            Anchor = AnchorStyles.Right,
            Margin = new Padding(0),
            Font = new Font("Segoe UI Semibold", 9.5f * fontScale),
            BackColor = primary ? palette.Accent : palette.Surface,
            ForeColor = primary ? palette.AccentText : palette.Text,
        };
        button.FlatAppearance.BorderSize = primary ? 0 : 1;
        button.FlatAppearance.BorderColor = palette.Border;
        return button;
    }
}
