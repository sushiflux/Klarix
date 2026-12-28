using System.Runtime.ExceptionServices;
using Klarix.Desktop.Hosting;
using Klarix.Desktop.Ui;

namespace Klarix.Desktop.Tests;

/// <summary>The size of the error window: the calculation alone and the real window laid out off every monitor, never activated.</summary>
[Collection("Process state")]
public sealed class ErrorDialogSizingTests : IDisposable
{
    private readonly string _language = Texts.Language;

    public void Dispose() => Texts.Language = _language;

    private static readonly Size Frame = new(16, 39);

    private static ErrorDialogSizing.Measure Fixed(int chrome, int text) => new(chrome, text);

    [Fact]
    public void A_short_text_keeps_the_default_size()
    {
        var result = ErrorDialogSizing.Compute(96, new Size(1920, 1040), Frame, _ => Fixed(210, 60));
        Assert.Equal(new Size(680, 360), result.ClientSize);
        Assert.False(result.Scrolls);
    }

    [Fact]
    public void A_long_text_makes_the_window_wider_and_as_tall_as_the_text()
    {
        // Wider means fewer wrapped lines
        var result = ErrorDialogSizing.Compute(96, new Size(1920, 1040), Frame, width => Fixed(210, width > 700 ? 380 : 460));
        Assert.Equal(new Size(820, 590), result.ClientSize);
        Assert.False(result.Scrolls);
    }

    [Fact]
    public void A_medium_text_grows_in_height_only()
    {
        var result = ErrorDialogSizing.Compute(96, new Size(1920, 1040), Frame, _ => Fixed(210, 220));
        Assert.Equal(new Size(680, 430), result.ClientSize);
    }

    [Fact]
    public void Beyond_the_share_of_the_working_area_the_text_scrolls()
    {
        var result = ErrorDialogSizing.Compute(96, new Size(1366, 728), Frame, _ => Fixed(210, 900));
        Assert.Equal((int)(728 * 0.8) - Frame.Height, result.ClientSize.Height);
        Assert.True(result.ClientSize.Width <= (int)(1366 * 0.8) - Frame.Width);
        Assert.True(result.Scrolls);
    }

    [Fact]
    public void A_high_scale_scales_the_sizes()
    {
        var result = ErrorDialogSizing.Compute(192, new Size(3840, 2080), Frame, _ => Fixed(420, 100));
        Assert.Equal(new Size(1360, 720), result.ClientSize);
    }

    [Fact]
    public void A_small_screen_at_a_high_scale_keeps_a_few_lines_of_text()
    {
        // 1366x768 at 200 percent: header, rows and footer alone need more than 80 percent of the height
        var result = ErrorDialogSizing.Compute(192, new Size(1366, 728), Frame, _ => Fixed(340, 2000));
        Assert.Equal(340 + 320, result.ClientSize.Height);
        Assert.True(result.ClientSize.Height + Frame.Height <= 728);
        Assert.True(result.ClientSize.Width + Frame.Width <= 1366);
        Assert.True(result.Scrolls);
    }

    [Theory]
    [InlineData(100, 100, 100, 100)]
    [InlineData(-50, -20, 0, 0)]
    [InlineData(900, 500, 600, 300)]
    public void The_window_is_moved_only_as_far_as_needed_to_stay_inside(int left, int top, int expectedLeft, int expectedTop)
    {
        var moved = ErrorDialogSizing.KeepInside(new Rectangle(left, top, 400, 300), new Rectangle(0, 0, 1000, 600));
        Assert.Equal(new Rectangle(expectedLeft, expectedTop, 400, 300), moved);
    }

    public static TheoryData<string, int, int, int> Screens { get; } = new()
    {
        { "de", 96, 1920, 1040 }, { "en", 96, 1366, 728 }, { "de", 120, 1366, 728 }, { "en", 144, 1366, 728 },
        { "de", 144, 1920, 1040 }, { "de", 192, 1366, 728 }, { "en", 192, 2560, 1400 },
        // The largest window of a 1024x768 screen
        { "en", 96, 1044, 788 }, { "de", 144, 1044, 788 }, { "en", 192, 1044, 788 },
    };

    [Theory]
    [MemberData(nameof(Screens))]
    public void The_real_window_shows_a_long_message_in_full_or_scrolls_at_the_limit(string language, int dpi, int areaWidth, int areaHeight)
    {
        Texts.Language = language;
        // Windows makes no window larger than the screens of the PC the test runs on, and a build machine may only have 1024x768
        var largest = SystemInformation.MaxWindowTrackSize;
        areaWidth = Math.Min(areaWidth, largest.Width);
        areaHeight = Math.Min(areaHeight, largest.Height);
        var area = new Rectangle(-30000, -30000, areaWidth, areaHeight);
        OnWindow(HostErrorCode.DataFolderNotOwn, area, dpi, window =>
        {
            var text = Find<TextBox>(window, "txtDescription");
            var fits = window.DescriptionTextHeight() <= text.Height;
            Assert.Equal(fits ? ScrollBars.None : ScrollBars.Vertical, text.ScrollBars);
            if (!fits) Assert.True(window.Height >= (int)(areaHeight * 0.8) - 2, $"scrolls at height {window.Height}");
            AssertButtonsVisible(window, area);

            var closed = window.Bounds;
            window.ToggleDetails();
            Application.DoEvents();
            Assert.True(Find<TextBox>(window, "txtDetails").Height >= ErrorDialogSizing.Scale(60, dpi));
            AssertButtonsVisible(window, area);
            window.ToggleDetails();
            Assert.Equal(closed.Size, window.Size);
        });
    }

    [Fact]
    public void The_real_window_keeps_the_default_size_for_a_short_message()
    {
        Texts.Language = "de";
        OnWindow(HostErrorCode.WebViewProcessFailed, new Rectangle(-30000, -30000, 1920, 1040), 96, window =>
        {
            Assert.Equal(new Size(680, 360), window.ClientSize);
            Assert.Equal(ScrollBars.None, Find<TextBox>(window, "txtDescription").ScrollBars);
        });
    }

    private static void AssertButtonsVisible(Form window, Rectangle area)
    {
        Assert.True(area.Contains(window.Bounds), $"{window.Bounds} is not inside {area}");
        foreach (var name in new[] { "btnCopy", "btnQuit", "btnDetails" })
        {
            var button = Find<Button>(window, name);
            Assert.True(window.RectangleToScreen(window.ClientRectangle).Contains(button.RectangleToScreen(button.ClientRectangle)), $"{name} is cut");
        }
    }

    private static T Find<T>(Control window, string name) where T : Control => Assert.IsType<T>(Assert.Single(window.Controls.Find(name, searchAllChildren: true)));

    private static void OnWindow(HostErrorCode code, Rectangle area, int dpi, Action<ErrorWindow> check)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                // An exception inside a window message must fail the test, not open the framework's own dialog
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException, threadScope: true);
                Application.ThreadException += (_, e) => failure ??= e.Exception;
                Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
                using var window = new ErrorWindow(HostErrors.Code(code), Texts.Title(code), Texts.Description(code), "details", action: null, new DialogEnvironment(area, dpi));
                window.Show();
                Application.DoEvents();
                check(window);
                Application.DoEvents();
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        // A window that hangs (a dialog of the framework, a layout loop) fails the test instead of blocking the run
        Assert.True(thread.Join(TimeSpan.FromSeconds(60)), "the window thread did not end");
        if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }
}
