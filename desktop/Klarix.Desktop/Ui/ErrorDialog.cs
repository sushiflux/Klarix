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
    /// found it, an exception); it is shown folded away and copied with the rest.
    /// </summary>
    public static void ShowError(IWin32Window? owner, HostErrorCode code, string? detail, DialogAction? action = null)
    {
        var codeText = HostErrors.Code(code);
        var details = detail;
        if (DesktopLog.File is { } log) details = (details is null ? string.Empty : details + Environment.NewLine + Environment.NewLine) + Texts.LogFileLine(log);
        DesktopLog.Error($"{codeText}: {Texts.Title(code)}{(detail is null ? string.Empty : " | " + detail.Replace(Environment.NewLine, " / "))}");

        using var window = new ErrorWindow(codeText, Texts.Title(code), Texts.Description(code), details, action);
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
    private const int DetailsHeight = 170;

    private readonly Label _copiedLabel;
    private readonly Button _toggle;
    private readonly TextBox _detailsBox;
    private readonly string _code;
    private readonly string _title;
    private readonly string _description;
    private readonly string? _details;

    public ErrorWindow(string code, string title, string description, string? details, DialogAction? action)
    {
        _code = code;
        _title = title;
        _description = description;
        _details = details;
        var palette = Palette.For(Dialogs.Theme);

        AutoScaleDimensions = new SizeF(96f, 96f);
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = Texts.Product;
        Icon = Chrome.IconAt(32);
        BackColor = palette.Page;
        ForeColor = palette.Text;
        Font = new Font("Segoe UI", 9.5f);
        FormBorderStyle = FormBorderStyle.Sizable;
        MaximizeBox = false;
        MinimizeBox = false;
        // A test run of the real program shows no taskbar button (see DevMonitor.TestWindowInactive)
        ShowInTaskbar = !DevMonitor.TestWindowInactive;
        KeyPreview = true;
        ClientSize = new Size(680, 360);
        MinimumSize = SizeFromClientSize(new Size(520, 300));

        // Header: logo and the headline with the code (a long headline wraps instead of being cut)
        var header = new Panel { Dock = DockStyle.Top, Height = 84, BackColor = palette.Surface, Padding = new Padding(20, 14, 20, 14) };
        var logo = new PictureBox { Image = Chrome.LogoBitmap(56), SizeMode = PictureBoxSizeMode.Zoom, Size = new Size(56, 56), Dock = DockStyle.Left };
        var titleLabel = new Label
        {
            Text = $"{code} – {title}",
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI Semibold", 12.5f),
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

        // Body: the description, read-only but selectable
        var body = new Panel { Dock = DockStyle.Fill, Padding = new Padding(20, 16, 20, 4) };
        var descriptionBox = MakeTextBox(palette, description, "txtDescription");
        descriptionBox.Dock = DockStyle.Fill;
        body.Controls.Add(descriptionBox);

        // Technical details: folded away behind a button, selectable when open
        var toggleRow = new Panel { Dock = DockStyle.Bottom, Height = 40, Padding = new Padding(20, 4, 20, 4) };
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
        _detailsBox = MakeTextBox(palette, details ?? string.Empty, "txtDetails");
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
            Height = 66,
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

        var copy = MakeButton(Texts.Copy, primary: false, palette);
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
            var extra = MakeButton(action.Text, primary: false, palette);
            extra.Name = "btnAction";
            extra.Margin = new Padding(0, 0, 10, 0);
            extra.Click += (_, _) => action.Run();
            footer.Controls.Add(extra, 2, 0);
        }
        var close = MakeButton(Texts.Quit, primary: true, palette);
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
        if (DevMonitor.Active)
        {
            // Position before the first paint, so the dialog never flashes up on another monitor
            StartPosition = FormStartPosition.Manual;
            DevMonitor.Center(this);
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
            close.Focus();
        };
    }

    private readonly Panel _detailsHost;
    private Panel? _header;
    private Label? _headline;
    private PictureBox? _logo;
    private int _headerGrownBy;

    /// <summary>
    /// The headline wraps when it is long (the code plus a title such as "Klarix konnte nicht gestartet werden" is wider than a narrow
    /// window or a large font scale): the header grows to the wrapped text, and the window grows with it once, so the description keeps its room.
    /// </summary>
    private void FitHeader()
    {
        if (_header is null || _headline is null || _logo is null) return;
        var available = _header.ClientSize.Width - _header.Padding.Horizontal - _logo.Width - _headline.Padding.Horizontal;
        if (available <= 0) return;
        var measured = TextRenderer.MeasureText(_headline.Text, _headline.Font, new Size(available, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
        var wanted = Math.Max(_header.Height - _headerGrownBy, measured.Height + _header.Padding.Vertical + 8);
        var delta = wanted - _header.Height;
        if (delta == 0) return;
        _header.Height = wanted;
        if (_headerGrownBy == 0 && delta > 0)
        {
            // Only the first fit enlarges the window; resizing by hand afterwards is the person's choice
            Height += delta;
            _headerGrownBy = delta;
        }
    }

    private void ToggleDetails()
    {
        var open = !_detailsBox.Visible;
        var delta = (int)Math.Round(DetailsHeight * DeviceDpi / 96.0) + _detailsHost.Padding.Bottom;
        _detailsBox.Visible = open;
        _detailsHost.Height = open ? delta : 0;
        _toggle.Text = open ? Texts.HideDetails : Texts.ShowDetails;
        // The window grows by what the details need and shrinks back, so the description keeps its room
        Height += open ? delta : -delta;
        if (DevMonitor.Active) DevMonitor.Center(this);
    }

    /// <summary>With <c>KLARIX_DEV_MONITOR</c> set the dialog opens on that monitor without taking the focus.</summary>
    protected override bool ShowWithoutActivation => DevMonitor.Active;

    /// <summary>A modal dialog is activated by Windows however it is shown; in this mode it carries WS_EX_NOACTIVATE so it never takes the focus.</summary>
    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            if (DevMonitor.Active) cp.ExStyle |= DevMonitor.NoActivateStyle;
            cp.ExStyle = DevMonitor.InactiveExStyle(cp.ExStyle, DevMonitor.TestWindowInactive, DevMonitor.TestTaskbarButton);
            return cp;
        }
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        FitHeader();
        if (DevMonitor.Active) DevMonitor.Center(this);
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

    private static TextBox MakeTextBox(Palette palette, string text, string name) => new()
    {
        Multiline = true,
        ReadOnly = true,
        ScrollBars = ScrollBars.Vertical,
        WordWrap = true,
        BorderStyle = BorderStyle.FixedSingle,
        BackColor = palette.Surface,
        ForeColor = palette.Text,
        Font = new Font("Segoe UI", 10f),
        Text = text.Trim().ReplaceLineEndings("\r\n"),
        Name = name,
    };

    private static Button MakeButton(string text, bool primary, Palette palette)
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
            Font = new Font("Segoe UI Semibold", 9.5f),
            BackColor = primary ? palette.Accent : palette.Surface,
            ForeColor = primary ? palette.AccentText : palette.Text,
        };
        button.FlatAppearance.BorderSize = primary ? 0 : 1;
        button.FlatAppearance.BorderColor = palette.Border;
        return button;
    }
}
